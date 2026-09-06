using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class OpenBillTests
{
    private static async Task SeedTablesAsync(string path)
    {
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
        await tables.SaveTableAsync(new("table-2", "area", "Bàn 2"));
    }

    private static Cart CreateCart()
    {
        var cart = new Cart();
        cart.AssignOrderCode("ORD-1");
        cart.SetVatRate(.1m);
        cart.AttachDiningTable(new("table", "Bàn 1", "area", "Trệt"));
        cart.AttachCustomer(new("customer", "An", "***123", "Gold"));
        cart.AddConfigured(new Product("tea", "Trà", 20_000m, "Trà"),
            [new("size", "Size", "l", "L", 5_000m)], "ít đá", 2);
        cart.AddCombo(new ComboProduct("combo", "Hai ly", 45_000m, 0),
            [new("drink", "Ly", "tea", "Trà", 20_000m, Note: "nóng")]);
        cart.MarkPreparationSent(cart.Lines);
        cart.ApplyAdjustment(new("discount", PriceAdjustmentSource.Manual, PriceAdjustmentKind.FixedAmount,
            "Giảm", 1000, 1000, "Khách quen", "cashier"));
        return cart;
    }

    [Fact]
    public void Snapshot_roundtrip_preserves_options_combo_customer_table_discount_tax_and_is_isolated()
    {
        var cart = CreateCart();
        var bill = OpenBill.Capture("bill-1", cart);
        var restored = bill.RestoreCart();
        Assert.Equal(cart.PaymentSnapshotKey(), restored.PaymentSnapshotKey());
        Assert.Equal(cart.OrderCode, restored.OrderCode);
        Assert.Equal(cart.Total, restored.Total);
        Assert.All(restored.Lines, line => Assert.Equal(PreparationLineStatus.Sent, line.PreparationStatus));
        restored.Change(restored.Lines[0], 1);
        Assert.Equal(2, cart.Lines[0].Quantity);
        Assert.Equal(cart.PaymentSnapshotKey(), bill.RestoreCart().PaymentSnapshotKey());
    }

    [Fact]
    public async Task Restart_retains_draft_and_audit_and_rejects_stale_or_payment_locked_writes()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-{Guid.NewGuid():N}.db");
        var store = new SqliteOpenBillStore(path);
        await SeedTablesAsync(path);
        var saved = await store.SaveAsync(OpenBill.Capture("bill", CreateCart()), "cashier", "shift");
        var restarted = new SqliteOpenBillStore(path);
        Assert.Equal(saved, await restarted.FindAsync("bill"));
        Assert.Equal(saved, Assert.Single(await restarted.ActiveAsync()));
        var updated = await restarted.SaveAsync(saved, "cashier", "shift");
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(saved, "stale"));
        var locked = await store.TransitionAsync("bill", updated.Revision, OpenBillState.PaymentInProgress, "cashier");
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SaveAsync(updated, "cashier"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(locked with { State = OpenBillState.Open }, "cashier"));
        var paid = await restarted.TransitionAsync("bill", locked.Revision, OpenBillState.Paid, "cashier");
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TransitionAsync("bill", paid.Revision, OpenBillState.Open, "cashier"));
        Assert.Empty(await store.ActiveAsync());
        var audit = await store.AuditAsync("bill");
        Assert.Equal(4, audit.Count);
        Assert.Equal("shift", audit[0].WorkSessionId);
        Assert.Equal("cashier", audit[0].ActorId);
        Assert.Equal(saved.CartJson, (await store.FindAsync("bill"))!.CartJson);
    }

    [Fact]
    public async Task Invalid_actor_duplicate_code_and_illegal_state_do_not_write_audit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-{Guid.NewGuid():N}.db");
        var store = new SqliteOpenBillStore(path);
        await SeedTablesAsync(path);
        var draft = OpenBill.Capture("bill", CreateCart());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => store.SaveAsync(draft, ""));
        Assert.Empty(await store.ActiveAsync());
        var saved = await store.SaveAsync(draft, "cashier");
        await Assert.ThrowsAnyAsync<Exception>(() => store.SaveAsync(draft with { Id = "duplicate" }, "cashier"));
        Assert.Null(await store.FindAsync("duplicate"));
        Assert.Empty(await store.AuditAsync("duplicate"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TransitionAsync(saved.Id, saved.Revision, OpenBillState.Paid, "cashier"));
        Assert.Single(await store.AuditAsync(saved.Id));
    }
}
