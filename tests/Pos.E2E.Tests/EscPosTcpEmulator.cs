using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using CrossEscPos.Emulator;
using CrossEscPos.Rendering.ImageSharp;

namespace Pos.E2E.Tests;

/// <summary>
/// A loopback network printer backed by the real CrossEscPos interpreter and renderer.
/// The application connects to this server exactly as it connects to a TCP 9100 printer.
/// </summary>
internal sealed class EscPosTcpEmulator : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stopping = new();
    private readonly SemaphoreSlim _received = new(0);
    private readonly List<byte[]> _payloads = [];
    private readonly Task _acceptLoop;

    public EscPosTcpEmulator(int codePage = 1258)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Printer = new ReceiptPrinter(
            PaperConfiguration.Default,
            new ImageSharpImageFactory(),
            new ImageSharpTypefaceProvider());

        // CrossEscPos 1.2.0 publicly models only a subset of ESC/POS tables and otherwise
        // defaults to Latin-1. Configure its virtual printer to the same Windows-1258 table
        // selected in the POS printer profile, just as a physical printer must be configured.
        var activeCodePage = typeof(ReceiptPrinter).GetField("_codePage", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("CrossEscPos no longer exposes its active code-page field.");
        activeCodePage.SetValue(Printer, Encoding.GetEncoding(codePage));

        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = AcceptLoopAsync();
    }

    public int Port { get; }
    public ReceiptPrinter Printer { get; }
    public IReadOnlyList<byte[]> Payloads
    {
        get { lock (_payloads) return _payloads.ToArray(); }
    }

    public async Task<byte[]> WaitForPayloadAsync(TimeSpan timeout)
    {
        using var cancellation = new CancellationTokenSource(timeout);
        await _received.WaitAsync(cancellation.Token);
        lock (_payloads) return _payloads[^1];
    }

    public string ParsedText()
    {
        var receipt = Printer.ReceiptStack.First(item => !item.IsEmpty);
        var linesField = typeof(Receipt).GetField("_renderLines", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("CrossEscPos receipt lines are unavailable.");
        var result = new StringBuilder();
        foreach (var line in (IEnumerable)(linesField.GetValue(receipt) ?? Array.Empty<object>()))
        {
            var stringsField = line.GetType().GetField("_strings", BindingFlags.Instance | BindingFlags.NonPublic);
            if (stringsField?.GetValue(line) is not IEnumerable runs) continue;
            foreach (var run in runs)
                result.Append(run.GetType().GetField("Item1")?.GetValue(run));
            result.AppendLine();
        }
        return result.ToString().Normalize(NormalizationForm.FormC);
    }

    public string RenderFirstReceipt(string path)
    {
        var receipt = Printer.ReceiptStack.First(item => !item.IsEmpty);
        using var image = receipt.Render();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var output = File.Create(path);
        new ImageSharpImageEncoder().EncodePng(image, output);
        return path;
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_stopping.IsCancellationRequested)
            {
                using var client = await _listener.AcceptTcpClientAsync(_stopping.Token);
                await using var stream = client.GetStream();
                using var payload = new MemoryStream();
                await stream.CopyToAsync(payload, _stopping.Token);
                var bytes = payload.ToArray();
                if (bytes.Length == 0) continue;
                Printer.FeedEscPos(bytes);
                lock (_payloads) _payloads.Add(bytes);
                _received.Release();
            }
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (_stopping.IsCancellationRequested) { }
    }

    public async ValueTask DisposeAsync()
    {
        _stopping.Cancel();
        _listener.Stop();
        try { await _acceptLoop; }
        catch (SocketException) when (_stopping.IsCancellationRequested) { }
        _received.Dispose();
        _stopping.Dispose();
    }
}
