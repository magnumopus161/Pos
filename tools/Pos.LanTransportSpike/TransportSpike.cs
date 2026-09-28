using System.Net;
using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using SQLite;
using WatsonWebserver;
using WatsonWebserver.Core;

namespace Pos.LanTransportSpike;

/// <summary>Isolated transport feasibility test. NEVER mount POS routes or use POS credentials here.</summary>
public sealed class TransportSpike : IDisposable
{
    private readonly Webserver _server;
    private int _liveReaders;

    public TransportSpike(string host, int port, X509Certificate2 certificate, string? journalPath = null)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (!certificate.HasPrivateKey || !IPAddress.TryParse(host, out var address) ||
            !IPAddress.IsLoopback(address) || port is < 1 or > 65535)
            throw new ArgumentException("The spike only accepts an HTTPS loopback endpoint and a private-key certificate.");
        var settings = new WebserverSettings(host, port, true);
        settings.Ssl.SslCertificate = certificate;
        // The library defaults to wildcard CORS. A shop/private host must never inherit it.
        settings.Headers.DefaultHeaders.Remove("Access-Control-Allow-Origin");
        settings.Headers.DefaultHeaders.Remove("Access-Control-Allow-Methods");
        settings.Headers.DefaultHeaders.Remove("Access-Control-Allow-Headers");
        _server = new Webserver(settings, ctx =>
        {
            ctx.Response.StatusCode = 404;
            return ctx.Response.Send("Not found", ctx.Token);
        });
        if (journalPath is not null)
            _server.Routes.PreAuthentication.Static.Add(WatsonWebserver.Core.HttpMethod.GET, "/spike/replay", async ctx =>
            {
                // This route exists only on loopback for the disposable synthetic journal.
                // A real LAN route must authorize the actor BEFORE reading any events.
                var raw = ctx.Request.Headers.Get("Last-Event-ID");
                long cursor = 0;
                string? epoch = null;
                if (!string.IsNullOrEmpty(raw))
                {
                    var parts = raw.Split(':');
                    if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "N", out _) ||
                        !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out cursor) ||
                        cursor < 0)
                    {
                        ctx.Response.StatusCode = 400;
                        await ctx.Response.Send("Invalid event cursor", ctx.Token);
                        return;
                    }
                    epoch = parts[0];
                }
                SpikeEventBatch batch;
                try
                {
                    using var database = new SQLiteConnection(journalPath, SQLiteOpenFlags.ReadOnly);
                    batch = SpikeEventJournal.After(database, cursor, epoch);
                }
                catch (InvalidOperationException)
                {
                    ctx.Response.StatusCode = 409;
                    await ctx.Response.Send("Full state resync required", ctx.Token);
                    return;
                }
                ctx.Response.StatusCode = 200;
                ctx.Response.ServerSentEvents = true;
                foreach (var item in batch.Events)
                    await ctx.Response.SendEvent(new ServerSentEvent
                    {
                        Id = $"{batch.Epoch}:{item.Sequence}", Event = "changed",
                        Data = $"{item.EntityId} {item.Revision}"
                    }, false, ctx.Token);
                // Explicit terminal checkpoint: this finite catch-up is NOT a live subscription.
                await ctx.Response.SendEvent(new ServerSentEvent
                {
                    Id = $"{batch.Epoch}:{(batch.Events.LastOrDefault()?.Sequence ?? cursor)}",
                    Event = "checkpoint", Data = "catch-up-only"
                }, true, ctx.Token);
            });
        if (journalPath is not null)
            _server.Routes.PreAuthentication.Static.Add(WatsonWebserver.Core.HttpMethod.GET, "/spike/live", async ctx =>
            {
                if (Interlocked.Increment(ref _liveReaders) > 8)
                {
                    Interlocked.Decrement(ref _liveReaders);
                    ctx.Response.StatusCode = 429;
                    await ctx.Response.Send("Too many experimental streams", ctx.Token);
                    return;
                }
                try
                {
                    var raw = ctx.Request.Headers.Get("Last-Event-ID");
                    var parts = raw?.Split(':');
                    long cursor = 0;
                    string? epoch = null;
                    if (!string.IsNullOrEmpty(raw))
                    {
                        if (parts?.Length != 2 || !Guid.TryParseExact(parts[0], "N", out _) ||
                            !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out cursor) || cursor < 0)
                        {
                            ctx.Response.StatusCode = 400;
                            await ctx.Response.Send("Invalid event cursor", ctx.Token);
                            return;
                        }
                        epoch = parts[0];
                    }
                    SpikeEventBatch initial;
                    try
                    {
                        using var database = new SQLiteConnection(journalPath, SQLiteOpenFlags.ReadOnly);
                        initial = SpikeEventJournal.After(database, cursor, epoch);
                    }
                    catch (InvalidOperationException)
                    {
                        ctx.Response.StatusCode = 409;
                        await ctx.Response.Send("Full state resync required", ctx.Token);
                        return;
                    }
                    epoch = initial.Epoch;
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ServerSentEvents = true;
                    await ctx.Response.SendEvent(new ServerSentEvent
                    {
                        Id = $"{epoch}:{cursor}", Event = "ready", Data = "experimental-stream"
                    }, false, ctx.Token);
                    var end = DateTimeOffset.UtcNow.AddSeconds(5);
                    while (DateTimeOffset.UtcNow < end)
                    {
                        SpikeEventBatch batch;
                        try
                        {
                            using var database = new SQLiteConnection(journalPath, SQLiteOpenFlags.ReadOnly);
                            batch = SpikeEventJournal.After(database, cursor, epoch);
                        }
                        catch (Exception error) when (error is InvalidOperationException or SQLiteException)
                        {
                            // The HTTP status is already 200. Do not silently reconnect
                            // with this cursor, or mislabel another database's changes.
                            await ctx.Response.SendEvent(new ServerSentEvent
                            {
                                Event = "resync-required", Data = "journal-unavailable-or-replaced"
                            }, true, ctx.Token);
                            return;
                        }
                        foreach (var item in batch.Events)
                        {
                            await ctx.Response.SendEvent(new ServerSentEvent
                            {
                                Id = $"{epoch}:{item.Sequence}", Event = "changed",
                                Data = $"{item.EntityId} {item.Revision}"
                            }, false, ctx.Token);
                            cursor = item.Sequence;
                        }
                        if (batch.Events.Length == 0)
                            await Task.Delay(150, ctx.Token);
                    }
                    await ctx.Response.SendEvent(new ServerSentEvent
                    {
                        Id = $"{epoch}:{cursor}", Event = "checkpoint", Data = "reconnect"
                    }, true, ctx.Token);
                }
                catch (OperationCanceledException) when (ctx.Token.IsCancellationRequested) { }
                finally { Interlocked.Decrement(ref _liveReaders); }
            });
        _server.Routes.PreAuthentication.Static.Add(WatsonWebserver.Core.HttpMethod.GET, "/spike/events", async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ServerSentEvents = true;
            await ctx.Response.SendEvent(new ServerSentEvent
            {
                Id = "1", Event = "spike", Data = "transport-only"
            }, false, ctx.Token);
            await Task.Delay(TimeSpan.FromMilliseconds(500), ctx.Token);
            await ctx.Response.SendEvent(new ServerSentEvent
            {
                Id = "2", Event = "spike", Data = "transport-only"
            }, true, ctx.Token);
        });
    }

    public void Start() => _server.Start();
    public void Dispose() => _server.Dispose();
}
