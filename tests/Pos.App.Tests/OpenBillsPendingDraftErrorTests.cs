using System.Reflection;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class OpenBillsPendingDraftErrorTests : BunitContext
{
    private const string UnknownMessage = "Chưa rõ kết quả lưu bill. Giữ nguyên yêu cầu ban đầu và kiểm tra biên nhận; không tạo mã yêu cầu mới.";

    [Fact]
    public async Task Failed_draft_save_keeps_error_visible_and_prevents_bill_switch_after_list_refresh()
    {
        var cart = new Cart();
        cart.Add(new Product("tea", "Trà", 35_000m, "Nước"));
        cart.AssignOrderCode("ORD-UNKNOWN");
        var bill = OpenBill.Capture("bill-1", cart);

        var bills = DispatchProxy.Create<IOpenBillStore, BillsProxy>();
        ((BillsProxy)(object)bills).ActiveBills = [bill];
        Services.AddSingleton(bills);
        Services.AddSingleton<IWaiterWorkflow>(DispatchProxy.Create<IWaiterWorkflow, WaiterProxy>());
        var workspace = new FailingWorkspace();
        Services.AddSingleton<ISalesBillWorkspace>(workspace);
        Services.AddSingleton(new Cart());
        Services.AddSingleton<IDiningTableStore>(DispatchProxy.Create<IDiningTableStore, TablesProxy>());
        JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = Render<OpenBills>();
        void AssertPendingState()
        {
            Assert.Contains(UnknownMessage, cut.Find("[role='alert']").TextContent);
            Assert.Single(cut.FindAll("[data-testid='open-bill']"));
            var buttons = cut.FindAll("button");
            var retry = Assert.Single(buttons, button => button.TextContent.Contains("Lưu bill hiện tại / làm mới", StringComparison.Ordinal));
            Assert.False(retry.HasAttribute("disabled"));
            Assert.True(Assert.Single(buttons, button => button.TextContent.Contains("Mở bill bán hàng", StringComparison.Ordinal)).HasAttribute("disabled"));
            Assert.True(Assert.Single(buttons, button => button.TextContent.Contains("Xem trước tách bill", StringComparison.Ordinal)).HasAttribute("disabled"));
            Assert.All(buttons.Where(button => !ReferenceEquals(button, retry)), button => Assert.True(button.HasAttribute("disabled")));
            Assert.True(cut.Find("#bill-transfer-table").HasAttribute("disabled"));
            Assert.True(cut.Find("#bill-merge-target").HasAttribute("disabled"));
            Assert.True(cut.Find("#bill-split-0").HasAttribute("disabled"));
        }

        cut.WaitForAssertion(AssertPendingState);
        Assert.Equal(1, workspace.SaveCalls);
        await cut.InvokeAsync(() => cut.FindAll("button").Single(button =>
            button.TextContent.Contains("Lưu bill hiện tại / làm mới", StringComparison.Ordinal)).Click());
        cut.WaitForAssertion(AssertPendingState);
        Assert.Equal(2, workspace.SaveCalls);
    }

    private sealed class FailingWorkspace : ISalesBillWorkspace
    {
        public int SaveCalls { get; private set; }

        public Task<OpenBill?> SaveCurrentAsync()
        {
            SaveCalls++;
            return Task.FromException<OpenBill?>(new InvalidOperationException(UnknownMessage));
        }
    }

    public class BillsProxy : DispatchProxy
    {
        public IReadOnlyList<OpenBill> ActiveBills { get; set; } = [];

        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            nameof(IOpenBillStore.FindAsync) => Task.FromResult<OpenBill?>(null),
            nameof(IOpenBillStore.ActiveAsync) => Task.FromResult(ActiveBills),
            _ => throw new NotSupportedException(method.Name)
        };
    }

    public class WaiterProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "add_BillsChanged" or "remove_BillsChanged" => null,
            _ => throw new NotSupportedException(method.Name)
        };
    }

    public class TablesProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            nameof(IDiningTableStore.TablesAsync) => Task.FromResult<IReadOnlyList<DiningTable>>([]),
            _ => throw new NotSupportedException(method.Name)
        };
    }
}
