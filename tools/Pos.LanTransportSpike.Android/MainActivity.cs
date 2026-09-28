using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Android.App;
using Android.OS;
using Android.Widget;
using Pos.LanTransportSpike;
using SQLite;

namespace Pos.LanTransportSpike.Android;

// Disposable emulator-only transport check: loopback, no POS database/users/routes.
[Activity(Label = "ORKOI transport experiment", MainLauncher = true, Exported = true)]
public sealed class MainActivity : Activity
{
    private TransportSpike? _server;
    private X509Certificate2? _certificate;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var display = new TextView(this) { Text = "Starting loopback HTTPS/SSE transport experiment…" };
        SetContentView(display);
        try
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=127.0.0.1", key,
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
                new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, true));
            var names = new SubjectAlternativeNameBuilder();
            names.AddIpAddress(IPAddress.Loopback);
            request.CertificateExtensions.Add(names.Build());
            using var issued = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1),
                DateTimeOffset.UtcNow.AddHours(1));
            _certificate = X509CertificateLoader.LoadPkcs12(issued.Export(X509ContentType.Pfx), null);
            _server = new TransportSpike("127.0.0.1", 18443, _certificate,
                Path.Combine(FilesDir!.AbsolutePath, "transport-spike.db3"));
            _server.Start();
            display.Text = "HTTPS/SSE running on Android loopback :18443 (foreground only)";
            global::Android.Util.Log.Info("OrkoiTransportSpike", "HTTPS/SSE ready on 127.0.0.1:18443");
            var (cursor, expectedSequence) = CheckLocalJournal();
            // Streaming socket disposal may perform synchronous TLS I/O on Android;
            // never resume this disposable probe on the Activity/UI synchronization context.
            _ = Task.Run(() => ProbeAsync(_certificate, cursor, expectedSequence));
        }
        catch (Exception error)
        {
            display.Text = "Transport spike failed: " + error.GetType().Name + " " + error.Message;
            global::Android.Util.Log.Error("OrkoiTransportSpike", error.ToString());
        }
    }

    private (string Cursor, long ExpectedSequence) CheckLocalJournal()
    {
        // Disposable experiment DB, not the POS database. Use the exact same SQLite
        // connection/transaction for simulated mutation and outbox insert.
        using var database = new SQLiteConnection(Path.Combine(FilesDir!.AbsolutePath, "transport-spike.db3"));
        SpikeEventJournal.Initialize(database);
        database.Execute("CREATE TABLE IF NOT EXISTS spike_business (id TEXT PRIMARY KEY, revision INTEGER NOT NULL)");
        database.RunInTransaction(() =>
        {
            var current = database.ExecuteScalar<long>("SELECT COALESCE(MAX(revision), 0) FROM spike_business");
            var revision = checked(current + 1);
            database.Execute("INSERT INTO spike_business (id, revision) VALUES (?, ?)", Guid.NewGuid().ToString("N"), revision);
            SpikeEventJournal.Append(database, "simulated-bill", revision);
        });
        var batch = SpikeEventJournal.After(database, 0);
        global::Android.Util.Log.Info("OrkoiTransportSpike",
            $"SQLite journal replay after app start: epoch={batch.Epoch} latest={batch.LatestSequence} events={batch.Events.Length}");
        return ($"{batch.Epoch}:{batch.LatestSequence - 1}", batch.LatestSequence);
    }

    private static async Task ProbeAsync(X509Certificate2 certificate, string cursor, long expectedSequence)
    {
        try
        {
            using var handler = new HttpClientHandler { UseProxy = false };
            handler.ServerCertificateCustomValidationCallback = (_, peer, _, _) => peer is not null &&
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(peer.RawData), SHA256.HashData(certificate.RawData));
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
            using (var replay = new HttpRequestMessage(System.Net.Http.HttpMethod.Get,
                "https://127.0.0.1:18443/spike/replay"))
            {
                replay.Headers.TryAddWithoutValidation("Last-Event-ID", cursor);
                using var response = await client.SendAsync(replay);
                response.EnsureSuccessStatusCode();
                var text = await response.Content.ReadAsStringAsync();
                var expected = cursor.Split(':')[0] + ":" + expectedSequence;
                if (!text.Contains("id: " + expected + "\n", StringComparison.Ordinal) ||
                    !text.Contains("event: changed\n", StringComparison.Ordinal))
                    throw new InvalidOperationException("Committed SQLite event missing from SSE catch-up.");
                global::Android.Util.Log.Info("OrkoiTransportSpike",
                    $"Pinned HTTPS journal SSE catch-up: committed sequence={expectedSequence}");
            }
            using (var live = new HttpRequestMessage(System.Net.Http.HttpMethod.Get,
                "https://127.0.0.1:18443/spike/live"))
            {
                live.Headers.TryAddWithoutValidation("Last-Event-ID",
                    cursor.Split(':')[0] + ":" + expectedSequence);
                using var response = await client.SendAsync(live, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                await using var body = await response.Content.ReadAsStreamAsync();
                using var reader = new StreamReader(body);
                var ready = await ReadEventAsync(reader);
                if (!ready.Contains("event: ready", StringComparison.Ordinal))
                    throw new InvalidOperationException("SSE stream did not start.");
                using (var writer = new SQLiteConnection(
                    Path.Combine(global::Android.App.Application.Context.FilesDir!.AbsolutePath, "transport-spike.db3")))
                    writer.RunInTransaction(() => SpikeEventJournal.Append(writer, "simulated-live-bill", expectedSequence + 1));
                var change = await ReadEventAsync(reader);
                if (!change.Contains("event: changed", StringComparison.Ordinal) ||
                    !change.Contains("data: simulated-live-bill " + (expectedSequence + 1), StringComparison.Ordinal))
                    throw new InvalidOperationException("Committed change was not delivered while stream was open.");
                global::Android.Util.Log.Info("OrkoiTransportSpike",
                    $"Pinned HTTPS live SSE observed committed change sequence={expectedSequence + 1}");
            }
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                using var response = await client.GetAsync("https://127.0.0.1:18443/spike/events",
                    HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentType?.MediaType != "text/event-stream")
                    throw new InvalidOperationException("Not an SSE response.");
                var result = await response.Content.ReadAsStringAsync();
                if (!result.Contains("id: 1\n", StringComparison.Ordinal) ||
                    !result.Contains("id: 2\n", StringComparison.Ordinal))
                    throw new InvalidOperationException("Incomplete SSE response.");
                global::Android.Util.Log.Info("OrkoiTransportSpike",
                    $"Loopback pinned SSE attempt {attempt}: received both frames");
            }
        }
        catch (Exception error)
        {
            global::Android.Util.Log.Error("OrkoiTransportSpike", "Loopback SSE failed: " + error);
        }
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

    protected override void OnDestroy()
    {
        _server?.Dispose();
        _certificate?.Dispose();
        base.OnDestroy();
    }
}
