using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

/// <summary>
/// Decides whether a real-app scenario runs. The real suites used to need `POS_RUN_UNO_E2E=1`, so a plain
/// `dotnet test` was green while no window, printer or LAN socket ever opened. They now run by default and
/// can be switched off explicitly.
///
/// `POS_RUN_UNO_E2E` accepts:
///   unset      → run (the default)
///   `1`/`true` → run, even when a prerequisite probe is inconclusive
///   `0`/`false`/`skip` → skip everything (fast inner loop, unit suites only)
/// </summary>
public static class E2eSwitch
{
    public static bool RealAppDisabled =>
        Environment.GetEnvironmentVariable("POS_RUN_UNO_E2E") is { } value
        && value.Trim().ToLowerInvariant() is "0" or "false" or "skip";

    public static bool RealAppForced =>
        Environment.GetEnvironmentVariable("POS_RUN_UNO_E2E") is { } value
        && value.Trim().ToLowerInvariant() is "1" or "true";

    /// <summary>Skips only when the run was opted out; the harness builds or locates the app itself.</summary>
    public static void RequireRealApp(string action)
    {
        if (RealAppDisabled)
        {
            Assert.Ignore($"POS_RUN_UNO_E2E=0 — skipping the real-app step that would {action}. Unset it to run this suite.");
        }
    }
}
