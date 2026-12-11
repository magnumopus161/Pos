using System.Collections.Immutable;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record FunctionGroupRow(
    string GroupTitle,
    IImmutableList<PosNavDestination> Items);

[ReactiveBindable]
public sealed partial class FunctionsModel
{
    private readonly NavigationCoordinator _nav;
    private readonly IPosSession _auth;

    public FunctionsModel(NavigationCoordinator nav, IPosSession auth)
    {
        _nav = nav ?? throw new ArgumentNullException(nameof(nav));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
    }

    public IState<string> AccountTitle => State<string>.Value(this, () => string.Empty);
    public IState<string> AccountDescription => State<string>.Value(this, () => string.Empty);
    [Value] public IState<IImmutableList<FunctionGroupRow>> Groups => State.Value(this, () => (IImmutableList<FunctionGroupRow>)ImmutableList<FunctionGroupRow>.Empty);
    [Value] public IState<IImmutableList<PosNavDestination>> Items => State.Value(this, () => (IImmutableList<PosNavDestination>)ImmutableList<PosNavDestination>.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var user = _auth.User;
        await AccountTitle.UpdateAsync(_ => user?.DisplayName ?? "Tài khoản POS", ct);
        var shiftText = _auth.WorkSession is null ? "Chưa mở ca" : _auth.WorkSession.ShiftDisplayName;
        await AccountDescription.UpdateAsync(_ => user is null ? shiftText : $"{user.RoleName} · {shiftText}", ct);

        var visible = await _nav.GetVisibleDestinationsAsync().ConfigureAwait(false);
        await Items.UpdateAsync(_ => visible.ToImmutableList(), ct);

        var groupOrder = new[]
        {
            "Bán hàng & đơn",
            "Ca làm & tài chính",
            "Thực đơn & kho",
            "Khách hàng & giá",
            "Hệ thống"
        };

        var grouped = visible
            .GroupBy(GroupFor)
            .OrderBy(g =>
            {
                var idx = Array.IndexOf(groupOrder, g.Key);
                return idx < 0 ? int.MaxValue : idx;
            })
            .Select(g => new FunctionGroupRow(g.Key, g.ToImmutableList()))
            .ToImmutableList();

        await Groups.UpdateAsync(_ => grouped, ct);
    }

    public async ValueTask NavigateToAsync(PosNavDestination destination, CancellationToken ct = default)
    {
        await _nav.NavigateToDestinationAsync(destination).ConfigureAwait(false);
    }

    public async ValueTask GoHomeAsync(CancellationToken ct = default)
    {
        await _nav.ResolveAndNavigateAsync("/").ConfigureAwait(false);
    }

    private static string GroupFor(PosNavDestination item) => item.Href switch
    {
        "/" or "/bills" or "/reservations" or "/kitchen" or "/tables" or "/online-orders" => "Bán hàng & đơn",
        "/orders" or "/history" or "/cash-ledger" or "/close-shift" or "/reports/daily"
            or "/financial-corrections" or "/payment-reconciliation" or "/einvoices" or "/branch-reports" => "Ca làm & tài chính",
        "/menu-management" or "/inventory" => "Thực đơn & kho",
        "/customers" or "/promotions" or "/pricing" => "Khách hàng & giá",
        _ => "Hệ thống"
    };
}
