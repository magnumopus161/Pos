using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class ShiftOpeningGateTests : BunitContext
{
    [Fact]
    public async Task Authenticated_user_without_work_session_is_redirected_to_open_shift_for_protected_route()
    {
        var auth = await SignedInSession();
        Services.AddSingleton(auth);
        Services.AddSingleton(new Cart());
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/history");

        Render<AppRouteView>(parameters => parameters.Add(
            component => component.RouteData,
            new RouteData(typeof(TransactionHistory), new Dictionary<string, object?>())));

        Assert.EndsWith("/open-shift", nav.Uri);
        Assert.True(auth.IsAuthenticated);
        Assert.False(auth.HasOpenShift);
    }

    [Fact]
    public async Task Open_shift_route_does_not_redirect_back_to_itself_before_shift_selection()
    {
        var auth = await SignedInSession();
        Services.AddSingleton(auth);
        Services.AddSingleton(new Cart());
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/open-shift");

        Render<AppRouteView>(parameters => parameters.Add(
            component => component.RouteData,
            new RouteData(typeof(OpenShift), new Dictionary<string, object?>())));

        Assert.EndsWith("/open-shift", nav.Uri);
        Assert.True(auth.IsAuthenticated);
        Assert.False(auth.HasOpenShift);
    }

    [Fact]
    public async Task Open_shift_requires_exactly_one_shift_selection_with_accessible_vietnamese_validation()
    {
        var shifts = new ShiftWorkSessionStore();
        var auth = await SignedInSession(shifts);
        Services.AddSingleton(auth);
        Services.AddSingleton(new Cart());

        var cut = Render<OpenShift>();
        var shiftButtons = cut.FindAll("[role='radio']");
        Assert.Equal(3, shiftButtons.Count);
        Assert.Contains(shiftButtons, button => button.TextContent.Contains("Ca sáng"));
        Assert.Contains(shiftButtons, button => button.TextContent.Contains("Ca chiều"));
        Assert.Contains(shiftButtons, button => button.TextContent.Contains("Ca tối"));
        Assert.All(shiftButtons, button => Assert.Equal("false", button.GetAttribute("aria-checked")));

        cut.Find("form").Submit();

        var alert = cut.Find("[role='alert']");
        Assert.Contains("Vui lòng chọn ca làm việc.", alert.TextContent);
        Assert.Equal("assertive", alert.GetAttribute("aria-live"));
        Assert.False(auth.HasOpenShift);
        Assert.Empty(shifts.Saved);
    }

    [Fact]
    public async Task Configured_shift_is_auto_selected_with_status_and_snapshot()
    {
        var shifts = new ShiftWorkSessionStore();
        var auth = await SignedInSession(shifts);
        Services.AddSingleton(auth);
        Services.AddSingleton(new Cart());
        Services.AddSingleton<TimeProvider>(new FixedTimeProvider(new DateTimeOffset(2026, 9, 7, 11, 30, 0, TimeSpan.FromHours(7))));
        Services.AddSingleton<ISettingsStore>(new ShiftSettingsStore([
            new WorkShiftTemplate("lunch", WorkShift.Morning, "lunch", "Ca trưa", new TimeOnly(10, 0), new TimeOnly(14, 0))
        ]));

        var cut = Render<OpenShift>();

        Assert.Contains("Đã tự chọn Ca trưa theo giờ hiện tại 11:30", cut.Markup);
        Assert.Equal("Automatic", cut.Find("[role='radiogroup']").GetAttribute("data-selection-source"));
        Assert.Equal("true", cut.Find("[role='radio']").GetAttribute("aria-checked"));
        cut.Find("#opening-cash").Change("250000");
        cut.Find("form").Submit();

        var saved = Assert.Single(shifts.Saved);
        Assert.Equal("lunch", saved.ShiftTemplateId);
        Assert.Equal("Ca trưa", saved.ShiftDisplayName);
    }

    [Fact]
    public async Task Outside_configured_hours_has_no_selection_and_shows_actionable_warning()
    {
        var auth = await SignedInSession();
        Services.AddSingleton(auth);
        Services.AddSingleton(new Cart());
        Services.AddSingleton<TimeProvider>(new FixedTimeProvider(new DateTimeOffset(2026, 9, 7, 18, 0, 0, TimeSpan.FromHours(7))));
        Services.AddSingleton<ISettingsStore>(new ShiftSettingsStore([
            new WorkShiftTemplate("lunch", WorkShift.Morning, "lunch", "Ca trưa", new TimeOnly(10, 0), new TimeOnly(14, 0))
        ]));

        var cut = Render<OpenShift>();

        Assert.Contains("Không có ca phù hợp với giờ hiện tại", cut.Markup);
        Assert.Contains("liên hệ quản trị viên", cut.Markup);
        Assert.Equal("false", cut.Find("[role='radio']").GetAttribute("aria-checked"));
        Assert.Null(cut.Find("[role='radiogroup']").GetAttribute("data-selection-source"));

        await cut.InvokeAsync(() => cut.Find("[role='radio']").Click());
        Assert.Contains("Chọn thủ công Ca trưa", cut.Markup);
        Assert.Equal("Manual", cut.Find("[role='radiogroup']").GetAttribute("data-selection-source"));
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("1000000", 1_000_000)]
    public async Task Open_shift_accepts_zero_and_positive_integer_opening_cash(string input, long expectedCash)
    {
        var shifts = new ShiftWorkSessionStore();
        var auth = await SignedInSession(shifts);
        Services.AddSingleton(auth);
        Services.AddSingleton(new Cart());

        var cut = Render<OpenShift>();
        await SelectMorningShift(cut);
        cut.Find("#opening-cash").Change(input);
        cut.Find("form").Submit();

        Assert.True(auth.HasOpenShift);
        var saved = Assert.Single(shifts.Saved);
        Assert.Equal(expectedCash, saved.OpeningCash);
    }

    [Theory]
    [InlineData("", "Vui lòng nhập tiền mặt đầu ca")]
    [InlineData("   ", "Vui lòng nhập tiền mặt đầu ca")]
    [InlineData("-1", "không được nhỏ hơn 0")]
    [InlineData("1000.5", "số nguyên VND")]
    [InlineData("1e6", "số nguyên VND")]
    [InlineData("abc1000", "số nguyên VND")]
    [InlineData("1,000đ", "số nguyên VND")]
    [InlineData("1000000000000", "không được vượt quá")]
    public async Task Open_shift_rejects_invalid_opening_cash_without_saving_work_session(string input, string expectedMessage)
    {
        var shifts = new ShiftWorkSessionStore();
        var auth = await SignedInSession(shifts);
        Services.AddSingleton(auth);
        Services.AddSingleton(new Cart());

        var cut = Render<OpenShift>();
        await SelectMorningShift(cut);
        cut.Find("#opening-cash").Change(input);
        cut.Find("form").Submit();

        var alert = cut.Find("[role='alert']");
        Assert.Contains(expectedMessage, alert.TextContent);
        Assert.Equal("assertive", alert.GetAttribute("aria-live"));
        Assert.False(auth.HasOpenShift);
        Assert.Empty(shifts.Saved);
    }

    private static Task SelectMorningShift(IRenderedComponent<OpenShift> cut) =>
        cut.InvokeAsync(() => cut.FindAll("[role='radio']").Single(button => button.TextContent.Contains("Ca sáng")).Click());

    private static async Task<AuthSession> SignedInSession(ShiftWorkSessionStore? shifts = null)
    {
        var auth = new AuthSession(new ShiftUserStore(OneAdministrator()), shifts ?? new ShiftWorkSessionStore(), new ShiftPasswordHasher());
        Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
        return auth;
    }

    private static UserAccount OneAdministrator()
    {
        var now = DateTimeOffset.Now;
        return new UserAccount(
            "admin", "admin", "ADMIN", "Quản trị", UserRole.Administrator,
            new ShiftPasswordHasher().Hash("admin-password"), AccessPolicy.Defaults(UserRole.Administrator), true, now, now);
    }

    private sealed class FixedTimeProvider(DateTimeOffset localNow) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("test-local", localNow.Offset, "test-local", "test-local");
        public override DateTimeOffset GetUtcNow() => localNow.ToUniversalTime();
    }

    private sealed class ShiftSettingsStore(IReadOnlyList<WorkShiftTemplate> templates) : ISettingsStore
    {
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<IReadOnlyList<WorkShiftTemplate>> GetWorkShiftTemplatesAsync() => Task.FromResult(templates);
    }

    private sealed class ShiftPasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => $"hash:{password}";
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password);
        public bool NeedsRehash(string encodedHash) => false;
    }

    private sealed class ShiftWorkSessionStore : IWorkSessionStore
    {
        public List<WorkSession> Saved { get; } = [];
        public Task SaveAsync(WorkSession session)
        {
            Saved.Add(session);
            return Task.CompletedTask;
        }
    }

    private sealed class ShiftUserStore(params UserAccount[] users) : IUserStore
    {
        private readonly List<UserAccount> _values = [.. users];
        public Task<int> CountAsync() => Task.FromResult(_values.Count);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_values);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) =>
            Task.FromResult(_values.FirstOrDefault(user => user.NormalizedUsername == normalizedUsername));
        public Task<bool> TryCreateFirstAsync(UserAccount user)
        {
            if (_values.Count != 0) return Task.FromResult(false);
            _values.Add(user);
            return Task.FromResult(true);
        }
        public Task SaveAsync(UserAccount user)
        {
            _values.RemoveAll(value => value.Id == user.Id);
            _values.Add(user);
            return Task.CompletedTask;
        }
    }
}
