using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Pos.LanTransportSpike;
using Xunit;

public sealed class TransportTests
{
    [Fact]
    public void Cannot_bind_to_a_shop_interface_or_accept_a_certificate_without_private_key()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1),
            DateTimeOffset.UtcNow.AddHours(1));
        Assert.Throws<ArgumentException>(() => new TransportSpike("0.0.0.0", 18443, certificate));
        using var publicOnly = X509CertificateLoader.LoadCertificate(certificate.Export(X509ContentType.Cert));
        Assert.Throws<ArgumentException>(() => new TransportSpike("127.0.0.1", 18443, publicOnly));
    }

    [Fact]
    public async Task Tls_loopback_streams_two_sse_events_and_reconnects_without_exposing_pos_data()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, true));
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
        using var certificate = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx),
            null, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.Exportable);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var server = new TransportSpike("127.0.0.1", port, certificate);
        server.Start();
        using var handler = new HttpClientHandler { UseProxy = false };
        handler.ServerCertificateCustomValidationCallback = (_, peer, _, _) =>
            peer is not null && CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(peer.RawData), SHA256.HashData(certificate.RawData));
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await client.GetAsync($"https://127.0.0.1:{port}/spike/events",
                HttpCompletionOption.ResponseHeadersRead);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
            Assert.False(response.Headers.Contains("Access-Control-Allow-Methods"));
            Assert.False(response.Headers.Contains("Access-Control-Allow-Headers"));
            await using var body = await response.Content.ReadAsStreamAsync();
            using var reader = new StreamReader(body);
            var first = await ReadEventAsync(reader);
            Assert.Contains("id: 1", first);
            Assert.Contains("event: spike", first);
            Assert.Contains("data: transport-only", first);
            var second = await ReadEventAsync(reader);
            Assert.Contains("id: 2", second);
            Assert.Contains("data: transport-only", second);
        }
    }

    [Fact]
    public async Task Pinned_https_replay_rejects_foreign_cursor_and_catches_up_from_committed_journal()
    {
        var path = Path.Combine(Path.GetTempPath(), "orkoi-spike-http-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            string epoch;
            using (var db = new SQLite.SQLiteConnection(path))
            {
                SpikeEventJournal.Initialize(db);
                db.RunInTransaction(() => SpikeEventJournal.Append(db, "simulated-bill", 1));
                epoch = SpikeEventJournal.After(db, 0).Epoch;
            }
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1),
                DateTimeOffset.UtcNow.AddHours(1));
            using var certificate = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx),
                null, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.Exportable);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            using var server = new TransportSpike("127.0.0.1", port, certificate, path);
            server.Start();
            using var handler = new HttpClientHandler { UseProxy = false };
            handler.ServerCertificateCustomValidationCallback = (_, peer, _, _) => peer is not null &&
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(peer.RawData), SHA256.HashData(certificate.RawData));
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
            var url = $"https://127.0.0.1:{port}/spike/replay";
            Assert.Contains($"id: {epoch}:1", await client.GetStringAsync(url));
            using (var db = new SQLite.SQLiteConnection(path))
                db.RunInTransaction(() => SpikeEventJournal.Append(db, "simulated-bill", 2));
            using var catchUp = new HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
            catchUp.Headers.TryAddWithoutValidation("Last-Event-ID", $"{epoch}:1");
            using var response = await client.SendAsync(catchUp);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var text = await response.Content.ReadAsStringAsync();
            Assert.Contains($"id: {epoch}:2", text);
            Assert.DoesNotContain($"id: {epoch}:1", text);
            using var invalid = new HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
            invalid.Headers.TryAddWithoutValidation("Last-Event-ID", $"{Guid.NewGuid():N}:1");
            using var conflict = await client.SendAsync(invalid);
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            using (var db = new SQLite.SQLiteConnection(path))
                for (var revision = 3; revision <= 130; revision++)
                    db.RunInTransaction(() => SpikeEventJournal.Append(db, "simulated-bill", revision));
            async Task<string> ReplayAsync(long after)
            {
                using var requestPage = new HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
                requestPage.Headers.TryAddWithoutValidation("Last-Event-ID", $"{epoch}:{after}");
                using var page = await client.SendAsync(requestPage);
                page.EnsureSuccessStatusCode();
                return await page.Content.ReadAsStringAsync();
            }
            var firstPage = await ReplayAsync(2);
            Assert.Equal(64, firstPage.Split("event: changed").Length - 1);
            Assert.Contains($"id: {epoch}:66", firstPage);
            Assert.DoesNotContain($"id: {epoch}:67", firstPage);
            var secondPage = await ReplayAsync(66);
            Assert.Equal(64, secondPage.Split("event: changed").Length - 1);
            Assert.Contains($"id: {epoch}:67", secondPage);
            Assert.Contains($"id: {epoch}:130", secondPage);
            Assert.DoesNotContain("event: changed", await ReplayAsync(130));
            using (var db = new SQLite.SQLiteConnection(path))
                db.RunInTransaction(() => SpikeEventJournal.TrimThrough(db, 130));
            using var stale = new HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
            stale.Headers.TryAddWithoutValidation("Last-Event-ID", $"{epoch}:129");
            using var expired = await client.SendAsync(stale);
            Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);
            Assert.DoesNotContain("event: changed", await ReplayAsync(130));
            using var malformed = new HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
            malformed.Headers.TryAddWithoutValidation("Last-Event-ID", $"{epoch}:-1");
            using var rejected = await client.SendAsync(malformed);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Live_sse_observes_post_commit_change_on_another_sqlite_connection()
    {
        var path = Path.Combine(Path.GetTempPath(), "orkoi-spike-live-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            using var writer = new SQLite.SQLiteConnection(path);
            SpikeEventJournal.Initialize(writer);
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=127.0.0.1", key, HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            using var issued = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
            using var certificate = X509CertificateLoader.LoadPkcs12(issued.Export(X509ContentType.Pfx),
                null, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.Exportable);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            using var server = new TransportSpike("127.0.0.1", port, certificate, path);
            server.Start();
            using var handler = new HttpClientHandler { UseProxy = false };
            handler.ServerCertificateCustomValidationCallback = (_, peer, _, _) => peer is not null &&
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(peer.RawData), SHA256.HashData(certificate.RawData));
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
            using var response = await client.GetAsync($"https://127.0.0.1:{port}/spike/live",
                HttpCompletionOption.ResponseHeadersRead);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await using var body = await response.Content.ReadAsStreamAsync();
            using var reader = new StreamReader(body);
            var ready = await ReadEventAsync(reader);
            Assert.Contains("event: ready", ready);
            writer.RunInTransaction(() => SpikeEventJournal.Append(writer, "simulated-bill", 1));
            var changed = await ReadEventAsync(reader);
            Assert.Contains("event: changed", changed);
            Assert.Contains("data: simulated-bill 1", changed);
            Assert.Contains("id: " + SpikeEventJournal.After(writer, 0).Epoch + ":1", changed);
            // Simulate an activated replacement journal while the stream is open.
            writer.Execute("UPDATE spike_journal_identity SET epoch = ? WHERE id = 1", Guid.NewGuid().ToString("N"));
            var resync = await ReadEventAsync(reader);
            Assert.Contains("event: resync-required", resync);
            Assert.DoesNotContain("id:", resync);
            // No payment success implied: the event only tells a client to fetch state.
        }
        finally { File.Delete(path); }
    }

    private static async Task<string> ReadEventAsync(StreamReader reader)
    {
        var lines = new List<string>();
        while (await reader.ReadLineAsync() is { } line)
        {
            if (line.Length == 0) break;
            lines.Add(line);
        }
        return string.Join("\n", lines);
    }
}
