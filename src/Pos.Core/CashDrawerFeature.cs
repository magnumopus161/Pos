namespace Pos.Core;

/// <summary>
/// Cash drawer support is on: the drawer fires from the ESC/POS pulse sent through the configured receipt
/// printer (Windows RAW queue, TCP:9100 or the file-preview artefact). Opening is always an explicit,
/// audited action guarded by <see cref="PosPermission.CashDrawerOpen"/>.
/// </summary>
public static class CashDrawerFeature
{
    public static readonly bool Enabled = true;
}
