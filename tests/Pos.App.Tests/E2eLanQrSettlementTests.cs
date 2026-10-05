using Pos.App;

namespace Pos.App.Tests;

public sealed class E2eLanQrSettlementTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void Optional_settlement_mount_requires_disposable_bootstrap_and_explicit_QR_switch(bool bootstrap, bool qr, bool enabled)
    {
        var arguments = new List<string>();
        if (bootstrap) arguments.Add("--e2e-bootstrap");
        if (qr) arguments.Add("--e2e-lan-qr-settlement");
        Assert.Equal(enabled, E2eLanQrSettlement.IsEnabled(arguments));
        Assert.False(E2eLanQrSettlement.IsEnabled(["--e2e-lan-drop-first-qr-settlement-response"]));
    }

    [Fact]
    public void Lost_reply_seam_requires_full_bootstrap_is_single_use_and_can_be_reset()
    {
        E2eLanQrSettlement.Configure(["--e2e-lan-drop-first-qr-settlement-response"]);
        Assert.False(E2eLanQrSettlement.TryConsumeLostReply());
        E2eLanQrSettlement.Configure(["--e2e-bootstrap", "--e2e-lan-qr-settlement", "--e2e-lan-drop-first-qr-settlement-response"]);
        Assert.True(E2eLanQrSettlement.TryConsumeLostReply());
        Assert.False(E2eLanQrSettlement.TryConsumeLostReply());
        E2eLanQrSettlement.Configure([]);
        Assert.False(E2eLanQrSettlement.TryConsumeLostReply());
    }

    [Fact]
    public void Bootstrap_and_fault_seams_are_inside_Debug_guards_and_never_advertise_QR_capability()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, ".git"))) directory = directory.Parent;
        var root = directory?.FullName ?? throw new InvalidOperationException("Repository root missing");
        var seam = File.ReadAllText(Path.Combine(root, "src", "Pos.App", "E2eLanQrSettlement.cs"));
        Assert.StartsWith("#if DEBUG", seam);
        Assert.EndsWith("#endif\n", seam);
        var registration = File.ReadAllText(Path.Combine(root, "src", "Pos.App", "MauiProgram.LanServer.cs"));
        Assert.Contains("#if DEBUG\n            , qrPayments: E2eLanQrSettlement.IsEnabled", registration.Replace("\r\n", "\n"));
        var host = File.ReadAllText(Path.Combine(root, "src", "Pos.App", "LanServerHost.cs"));
        Assert.Contains("result.Outcome == LanQrSettlementOutcome.Applied && E2eLanQrSettlement.TryConsumeLostReply()", host);
        Assert.DoesNotContain("actions.Add(\"payment.qr\")", host);
    }
}
