namespace Pos.Core;

/// <summary>
/// Cash-drawer hardware is not supported in the current product. Keep legacy
/// settings readable, but never turn them into a physical open command.
/// A future enablement requires an adapter and physical certification first.
/// </summary>
public static class CashDrawerFeature
{
    public static readonly bool Enabled = false;
}
