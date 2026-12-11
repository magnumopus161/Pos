using System.Collections.Immutable;
using Pos.Core;

namespace Pos.Uno.Services;

/// <summary>
/// Immutable representation of a single cart line projected for MVUX UI binding.
/// </summary>
public sealed record CartLineSnapshot(
    int Index,
    string ProductId,
    string ProductName,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    string UnitPriceFormatted,
    string LineTotalFormatted,
    string OptionsSummary,
    string Note,
    bool CanIncrement)
{
    public bool HasOptions => !string.IsNullOrWhiteSpace(OptionsSummary);
    public bool HasNote => !string.IsNullOrWhiteSpace(Note);
}

/// <summary>
/// Immutable projection of <see cref="Cart"/> state so MVUX models and XAML views observe
/// deterministic snapshots without rewriting the financial math or pricing invariants in Pos.Core.
/// </summary>
public sealed record CartSnapshot(
    ImmutableList<CartLineSnapshot> Lines,
    int ItemCount,
    bool IsEmpty,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal ServiceChargeTotal,
    decimal VatRate,
    VatPricingMode VatMode,
    long VatPolicyRevision,
    decimal Tax,
    decimal Total,
    string SubtotalFormatted,
    string DiscountFormatted,
    string ServiceChargeFormatted,
    string TaxFormatted,
    string TotalFormatted,
    bool ShowDiscountRow,
    bool ShowServiceChargeRow,
    bool ShowVatRow,
    string VatLabel,
    SalesChannel SalesChannel,
    string ServiceModeLabel,
    string? DiningTableId,
    string? DiningTableName,
    string CustomerDisplayName,
    string? OrderCode,
    string? OpenBillId,
    bool IsPaymentLocked)
{
    public static CartSnapshot Empty { get; } = FromCart(new Cart());

    public static CartSnapshot FromCart(Cart cart)
    {
        ArgumentNullException.ThrowIfNull(cart);

        var lines = cart.Lines
            .Select((line, index) =>
            {
                var optionsSummary = line.IsCombo
                    ? string.Join(", ", line.ComboComponents.Select(c => c.ProductName))
                    : string.Join(", ", line.SelectedOptions.Select(o => $"{o.GroupLabel}: {o.ValueLabel}"));

                return new CartLineSnapshot(
                    Index: index,
                    ProductId: line.Product.Id,
                    ProductName: line.Product.Name,
                    Quantity: line.Quantity,
                    UnitPrice: line.UnitPrice,
                    LineTotal: line.LineTotal,
                    UnitPriceFormatted: Money.Format(line.UnitPrice),
                    LineTotalFormatted: Money.Format(line.LineTotal),
                    OptionsSummary: optionsSummary,
                    Note: line.Note,
                    CanIncrement: line.InventoryOverride is null);
            })
            .ToImmutableList();

        return new CartSnapshot(
            Lines: lines,
            ItemCount: cart.ItemCount,
            IsEmpty: cart.IsEmpty,
            Subtotal: cart.Subtotal,
            DiscountTotal: cart.DiscountTotal,
            ServiceChargeTotal: cart.ServiceChargeTotal,
            VatRate: cart.VatRate,
            VatMode: cart.VatMode,
            VatPolicyRevision: cart.VatPolicyRevision,
            Tax: cart.Tax,
            Total: cart.Total,
            SubtotalFormatted: Money.Format(cart.Subtotal),
            DiscountFormatted: "-" + Money.Format(cart.DiscountTotal),
            ServiceChargeFormatted: Money.Format(cart.ServiceChargeTotal),
            TaxFormatted: Money.Format(cart.Tax),
            TotalFormatted: Money.Format(cart.Total),
            ShowDiscountRow: cart.DiscountTotal > 0m,
            ShowServiceChargeRow: cart.ServiceChargeTotal > 0m,
            ShowVatRow: Vat.ShowTransactionalRow(cart.VatRate),
            VatLabel: Vat.Label(cart.VatRate, cart.VatMode),
            SalesChannel: cart.SalesChannel,
            ServiceModeLabel: ServiceModes.Label(cart),
            DiningTableId: cart.DiningTable?.TableId,
            DiningTableName: cart.DiningTable?.TableName,
            CustomerDisplayName: cart.CustomerSnapshot?.DisplayName ?? "Khách lẻ",
            OrderCode: cart.OrderCode,
            OpenBillId: cart.OpenBillId,
            IsPaymentLocked: cart.IsPaymentLocked);
    }
}

/// <summary>
/// Bridges the mutable <see cref="Cart"/> singleton in Pos.Core to Uno MVUX immutable state feeds.
/// Every mutation on <see cref="Cart"/> triggers <see cref="SnapshotChanged"/> with a fresh <see cref="CartSnapshot"/>.
/// </summary>
public sealed class CartMvuxBridge : IDisposable
{
    private readonly Cart _cart;
    private readonly object _gate = new();
    private CartSnapshot _current;

    public CartMvuxBridge(Cart cart)
    {
        _cart = cart ?? throw new ArgumentNullException(nameof(cart));
        _current = CartSnapshot.FromCart(_cart);
        _cart.Changed += OnCartChanged;
    }

    public Cart Cart => _cart;

    public CartSnapshot Current
    {
        get
        {
            lock (_gate) return _current;
        }
    }

    public event Action<CartSnapshot>? SnapshotChanged;

    public CartSnapshot Refresh()
    {
        var snapshot = CartSnapshot.FromCart(_cart);
        lock (_gate) _current = snapshot;
        return snapshot;
    }

    public void AddProduct(Product product) => _cart.Add(product);

    public void AddConfigured(Product product, IReadOnlyList<CartSelectedOption> options, string note = "", int quantity = 1)
        => _cart.AddConfigured(product, options, note, quantity);

    public void IncrementLine(int index)
    {
        if (index < 0 || index >= _cart.Lines.Count) return;
        _cart.Change(_cart.Lines[index], +1);
    }

    public void DecrementLine(int index)
    {
        if (index < 0 || index >= _cart.Lines.Count) return;
        _cart.Change(_cart.Lines[index], -1);
    }

    public void RemoveLine(int index)
    {
        if (index < 0 || index >= _cart.Lines.Count) return;
        var line = _cart.Lines[index];
        _cart.Change(line, -line.Quantity);
    }

    public void Clear() => _cart.Clear();

    public ServiceModeChange ApplyServiceMode(SalesChannel channel, DiningTableSnapshot? table = null)
        => _cart.ApplyServiceMode(channel, table);

    public bool DefaultForNewCart(bool? hasTables) => _cart.DefaultForNewCart(hasTables);

    public void SetVatPolicy(VatPolicy policy) => _cart.SetVatPolicy(policy);

    public void TrackBill(OpenBill bill)
    {
        _cart.TrackBill(bill);
        NotifyChanged();
    }

    public void LoadBill(OpenBill bill)
    {
        _cart.LoadBill(bill);
        NotifyChanged();
    }

    public void NotifyChanged() => OnCartChanged();

    private void OnCartChanged()
    {
        var next = Refresh();
        SnapshotChanged?.Invoke(next);
    }

    public void Dispose() => _cart.Changed -= OnCartChanged;
}
