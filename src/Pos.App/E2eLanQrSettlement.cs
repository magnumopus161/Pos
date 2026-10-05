#if DEBUG
namespace Pos.App;

/// <summary>Explicit disposable E2E bootstrap only. Never mounts QR settlement in a normal
/// Debug launch, and the entire seam is absent from Release binaries.</summary>
internal static class E2eLanQrSettlement
{
    private static int _dropFirstReply;

    internal static bool IsEnabled(IEnumerable<string> arguments)
    {
        var args = arguments.ToArray();
        return args.Contains("--e2e-bootstrap", StringComparer.OrdinalIgnoreCase)
            && args.Contains("--e2e-lan-qr-settlement", StringComparer.OrdinalIgnoreCase);
    }

    internal static void Configure(IEnumerable<string> arguments)
    {
        var args = arguments.ToArray();
        Interlocked.Exchange(ref _dropFirstReply, IsEnabled(args)
            && args.Contains("--e2e-lan-drop-first-qr-settlement-response", StringComparer.OrdinalIgnoreCase) ? 1 : 0);
    }

    internal static bool TryConsumeLostReply() => Interlocked.Exchange(ref _dropFirstReply, 0) == 1;
}
#endif
