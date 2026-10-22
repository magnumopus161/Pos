using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class DailyRevenueReportPageTests : BunitContext
{
    [Fact]
    public void Renders_daily_metrics_breakdowns_and_truthful_inventory_state()
    {
        var date = DateOnly.FromDateTime(DateTime.Today);
        var report = new DailyRevenueReport(
            new DailyRevenueFilter(date),
            DateTimeOffset.Now,
            100_000m,
            110_000m,
            2,
            55_000m,
            10_000m,
            [new ProductSalesRow("coffee", "Cà phê sữa", 2, 70_000m, 2, 63.64m, 1)],
            [],
            [new EmployeeSalesRow("cashier", "Thu ngân A", "Thu ngân", "shift", WorkShift.Morning, 2, 110_000m, 55_000m)],
            [new PaymentMethodRow(PaymentMethod.Cash, 110_000m, 2, 100m, false)],
            [new DiscountSourceRow(PriceAdjustmentSource.Coupon, 10_000m, 1, 100m)]);
        Services.AddSingleton<IDailyRevenueReportService>(new ReportServiceFake(report));
        var auth = new AuthSession(new EmptyUsers(), new EmptySessions(), new NoopHasher());
        Services.AddSingleton(auth);
        Services.AddSingleton<IPosSession>(auth);

        var cut = Render<Pos.App.Components.Pages.DailyRevenueReport>();

        cut.WaitForAssertion(() => Assert.Contains("110.000", cut.Markup));
        Assert.Contains("Cà phê sữa", cut.Markup);
        Assert.Contains("Thu ngân A", cut.Markup);
        Assert.Contains("Tiền mặt", cut.Markup);
        Assert.Contains("Giảm giá theo nguồn", cut.Markup);
        Assert.Contains("Coupon", cut.Markup);
        Assert.Contains("Chưa bật tồn kho", cut.Markup);
        Assert.Contains("POS chưa có module tồn kho/định lượng đáng tin cậy nên không giả lập số liệu tồn.", cut.Markup);
    }

    private sealed class ReportServiceFake(DailyRevenueReport report) : IDailyRevenueReportService
    {
        public Task<DailyRevenueReport> GenerateAsync(DailyRevenueFilter filter) => Task.FromResult(report with { Filter = filter });
    }

    private sealed class EmptyUsers : IUserStore
    {
        public Task<int> CountAsync() => Task.FromResult(0);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>([]);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) => Task.FromResult<UserAccount?>(null);
        public Task<bool> TryCreateFirstAsync(UserAccount user) => Task.FromResult(false);
        public Task SaveAsync(UserAccount user) => Task.CompletedTask;
    }

    private sealed class EmptySessions : IWorkSessionStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
    }

    private sealed class NoopHasher : IPasswordHasher
    {
        public string Hash(string password) => password;
        public bool Verify(string password, string encodedHash) => false;
        public bool NeedsRehash(string encodedHash) => false;
    }
}
