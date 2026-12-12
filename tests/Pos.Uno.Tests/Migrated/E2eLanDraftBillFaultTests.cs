using Pos.Uno.Presentation;
using Pos.Uno.Services;

namespace Pos.Uno.Tests.Migrated;

public sealed class E2eLanDraftBillFaultTests
{
    [Fact]
    public void Lost_reply_seam_is_single_use_and_resettable()
    {
        E2eLanDraftBillFault.Configure([]);
        Assert.False(E2eLanDraftBillFault.TryConsumeAfterCommit());
        E2eLanDraftBillFault.Configure(["--e2e-lan-drop-first-draft-response"]);
        Assert.True(E2eLanDraftBillFault.TryConsumeAfterCommit());
        Assert.False(E2eLanDraftBillFault.TryConsumeAfterCommit());
        E2eLanDraftBillFault.Configure([]);
        Assert.False(E2eLanDraftBillFault.TryConsumeAfterCommit());
    }

    [Fact]
    public void Lost_reply_seam_is_Debug_only_and_runs_after_commit_before_reply()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, ".git"))) directory = directory.Parent;
        var root = directory?.FullName ?? throw new InvalidOperationException("Repository root missing");
        // The host is split across partials: fault configuration/classes stay in LanServerHost.cs,
        // the draft-bill route (save -> hold -> reply) lives in LanServerHost.Routes.cs.
        var host = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno.Presentation", "Services", "Lan", "LanServerHost.cs")).Replace("\r\n", "\n");
        var routes = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno.Presentation", "Services", "Lan", "LanServerHost.Routes.cs")).Replace("\r\n", "\n");

        Assert.Contains("#if DEBUG\n        E2eLanCashFault.Configure(args);\n        E2eLanSplitFault.Configure(args);\n        E2eLanCheckoutFault.Configure(args);\n        E2eLanDraftBillFault.Configure(args);", host);
        Assert.Contains("#if DEBUG\n                // Hold only the first Applied reply after the durable Server commit; receipt lookups stay available.\n                if (result.Outcome == LanDraftBillOutcome.Applied && E2eLanDraftBillFault.TryConsumeAfterCommit())", routes);

        var debugStart = host.LastIndexOf("#if DEBUG", StringComparison.Ordinal);
        var debugEnd = host.IndexOf("#endif", debugStart, StringComparison.Ordinal);
        Assert.True(debugStart >= 0 && debugEnd > debugStart);
        Assert.Contains("internal static class E2eLanDraftBillFault", host[debugStart..debugEnd]);

        var save = routes.IndexOf("var result = await _draftBills.SaveDraftBillAsync", StringComparison.Ordinal);
        var hold = routes.IndexOf("E2eLanDraftBillFault.TryConsumeAfterCommit()", save, StringComparison.Ordinal);
        var reply = routes.IndexOf("await JsonAsync(context, result.Outcome switch", save, StringComparison.Ordinal);
        Assert.True(save >= 0 && hold > save && reply > hold, "The fault may hold only the response after the durable save.");
    }
}