using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;
using Pos.Data;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// One-tap enrolment over the real pinned-HTTPS host: the client asks to join, the operator approves on the
/// server, and the approved secret leaves the server exactly once. The operator's side is reached through the
/// same host members the Settings card calls, so the wire contract and the card cannot drift apart.
/// </summary>
public sealed class LanServerHostOneTapPairingTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 12 };

    [Fact]
    public async Task Join_is_refused_while_closed_then_approved_once_and_enrols_the_client()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-lan-onetap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var database = Path.Combine(root, "pos.db3");
        try
        {
            var now = DateTimeOffset.UtcNow;
            await new SqliteUserStore(database).TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, new Pbkdf2PasswordHasher().Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now));
            var port = FreePort();
            var host = new LanServerHost(new LanSessionRegistry(new SqliteUserStore(database), new SqliteWorkSessionStore(database),
                    new Pbkdf2PasswordHasher()),
                new FixedLicenseSource(new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "active",
                    LicensedModules: [LicenseModules.Sales])),
                root, ["app", "--lan-listen=127.0.0.1", $"--lan-port={port}"]);
            await using var lifetime = new Lifetime(host);
            await host.StartAsync();
            var pin = Assert.IsType<string>(host.CertificateSha256);
            using var http = Pinned(host.Origin, pin);

            // Shop switch off: the same request the client sends is refused, so nothing can raise a prompt.
            host.PairingEnabled = false;
            using (var refused = await http.PostAsJsonAsync("api/v1/pairing/request",
                new LanJoinRequestCommand("Máy quầy 2"), Json))
                Assert.Equal(System.Net.HttpStatusCode.NotFound, refused.StatusCode);
            host.PairingEnabled = true;

            

            var ticket = await PostAsync<LanJoinTicketReply>(http, "api/v1/pairing/request", new LanJoinRequestCommand("Máy quầy 2"));
            // Started after the reply, so it never over-estimates the time since the server accepted the request.
            var firstRequestAt = System.Diagnostics.Stopwatch.StartNew();
            var request = Assert.IsType<LanJoinTicketReply>(ticket);
            Assert.Equal("Máy quầy 2", request.DeviceName);

            // Operator's prompt shows exactly this device, and nothing is handed over before the decision.
            var shown = Assert.IsType<LanJoinRequestView>(host.PendingJoin());
            Assert.Equal(request.RequestId, shown.RequestId);
            Assert.Equal(LanJoinState.Pending, shown.State);
            var pending = Assert.IsType<LanJoinStatusReply>(await PostAsync<LanJoinStatusReply>(http,
                "api/v1/pairing/request/status", new LanJoinStatusCommand(request.RequestId)));
            Assert.Equal(LanJoinStatusReply.Pending, pending.State);
            Assert.Null(pending.Otp6);

            Assert.True(host.ApproveJoin(request.RequestId));
            var approved = Assert.IsType<LanJoinStatusReply>(await PostAsync<LanJoinStatusReply>(http,
                "api/v1/pairing/request/status", new LanJoinStatusCommand(request.RequestId)));
            Assert.Equal(LanJoinStatusReply.Approved, approved.State);
            var hint = Assert.IsType<LanPairingHint>(approved.Hint);
            Assert.Equal(host.Origin.GetLeftPart(UriPartial.Authority), hint.Endpoint);
            Assert.Equal(pin, hint.CertificateSha256);

            // The approved secret is the same one the SRP proof needs, and it is collected only once.
            using var client = new LanPairingClient(hint, Assert.IsType<string>(approved.Otp6));
            var second = Assert.IsType<LanJoinStatusReply>(await PostAsync<LanJoinStatusReply>(http,
                "api/v1/pairing/request/status", new LanJoinStatusCommand(request.RequestId)));
            Assert.Equal(LanJoinStatusReply.Unknown, second.State);
            Assert.Null(second.Otp6);

            var begin = Assert.IsType<LanPairingBeginReply>(await PostAsync<LanPairingBeginReply>(http,
                "api/v1/pairing/begin", client.BeginRequest));
            var evidence = Assert.IsType<LanPairingEvidenceRequest>(client.ComputeEvidence(begin));
            var proof = Assert.IsType<LanPairingEvidenceReply>(await PostAsync<LanPairingEvidenceReply>(http,
                "api/v1/pairing/prove", evidence));
            Assert.Equal(new LanPairingEnrollment(hint.Endpoint, pin), client.VerifyServerEvidence(proof));

            // The shop-level switch is still on, so another device may ask and get its own prompt. The
            // request debounce (LanPairingServer.MinimumJoinInterval) is wall-clock based; the old NotFound
            // expectation only held when the SRP hand-over above finished inside that window, so it was
            // timing-dependent. Wait out the debounce to assert the documented contract deterministically.
            Assert.True(host.PairingEnabled);
            var remaining = LanPairingServer.MinimumJoinInterval - firstRequestAt.Elapsed;
            if (remaining > TimeSpan.Zero) await Task.Delay(remaining + TimeSpan.FromMilliseconds(100));
            var next = Assert.IsType<LanJoinTicketReply>(await PostAsync<LanJoinTicketReply>(http, "api/v1/pairing/request",
                new LanJoinRequestCommand("Máy quầy 3")));
            Assert.Equal("Máy quầy 3", next.DeviceName);
            Assert.NotEqual(request.RequestId, next.RequestId);
            Assert.Equal(next.RequestId, Assert.IsType<LanJoinRequestView>(host.PendingJoin()).RequestId);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Denied_device_never_receives_a_secret()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-lan-onetap-deny-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var database = Path.Combine(root, "pos.db3");
        try
        {
            var now = DateTimeOffset.UtcNow;
            await new SqliteUserStore(database).TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, new Pbkdf2PasswordHasher().Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now));
            var port = FreePort();
            var host = new LanServerHost(new LanSessionRegistry(new SqliteUserStore(database), new SqliteWorkSessionStore(database),
                    new Pbkdf2PasswordHasher()),
                new FixedLicenseSource(new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "active",
                    LicensedModules: [LicenseModules.Sales])),
                root, ["app", "--lan-listen=127.0.0.1", $"--lan-port={port}"]);
            await using var lifetime = new Lifetime(host);
            await host.StartAsync();
            var pin = Assert.IsType<string>(host.CertificateSha256);
            using var http = Pinned(host.Origin, pin);
            
            var request = Assert.IsType<LanJoinTicketReply>(await PostAsync<LanJoinTicketReply>(http,
                "api/v1/pairing/request", new LanJoinRequestCommand("Máy lạ")));
            Assert.True(host.DenyJoin(request.RequestId));
            var status = Assert.IsType<LanJoinStatusReply>(await PostAsync<LanJoinStatusReply>(http,
                "api/v1/pairing/request/status", new LanJoinStatusCommand(request.RequestId)));
            Assert.Equal(LanJoinStatusReply.Denied, status.State);
            Assert.Null(status.Otp6);
            Assert.Null(status.Hint);
            Assert.Null(host.Pairing.GetHint());
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    private sealed class Lifetime(LanServerHost host) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() { host.Dispose(); return ValueTask.CompletedTask; }
    }

    private sealed class FixedLicenseSource(LicenseStatus status) : ILicenseStatusSource
    {
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(status);
    }

    private static HttpClient Pinned(Uri origin, string pin)
    {
        var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
        handler.ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate is not null &&
            CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData), Convert.FromHexString(pin));
        return new(handler) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(20) };
    }

    private static async Task<T?> PostAsync<T>(HttpClient http, string path, object body)
    {
        using var reply = await http.PostAsJsonAsync(path, body, Json);
        Assert.True(reply.IsSuccessStatusCode, $"{path} answered {(int)reply.StatusCode}.");
        return await reply.Content.ReadFromJsonAsync<T>(Json);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }
}