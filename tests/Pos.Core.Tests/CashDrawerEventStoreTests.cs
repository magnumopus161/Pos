using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class CashDrawerEventStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "pos-drawer-tests", Guid.NewGuid().ToString("N"));
    private string DatabasePath => Path.Combine(_directory, "pos.db3");

    [Fact]
    public async Task Drawer_events_survive_store_recreation_and_remain_scoped_to_shift()
    {
        var at = DateTimeOffset.Parse("2026-09-07T10:15:00+07:00");
        var first = new SqliteCashDrawerEventStore(DatabasePath);
        await first.AppendAsync(new CashDrawerEvent("event-1", CashDrawerReason.Payment, "ORD-1", "cashier", "shift-1", at, true, "OK", "Đã mở"));
        await first.AppendAsync(new CashDrawerEvent("event-2", CashDrawerReason.Test, "", "admin", "shift-2", at.AddSeconds(1), false, "OFFLINE", "Không kết nối"));

        var reopened = new SqliteCashDrawerEventStore(DatabasePath);
        var events = await reopened.ForWorkSessionAsync("shift-1");

        var drawerEvent = Assert.Single(events);
        Assert.Equal("event-1", drawerEvent.Id);
        Assert.Equal("ORD-1", drawerEvent.OrderCode);
        Assert.True(drawerEvent.Success);
        Assert.Equal("OK", drawerEvent.ResultCode);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
