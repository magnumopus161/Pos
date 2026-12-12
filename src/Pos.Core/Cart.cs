using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pos.Core;

public sealed record CartSelectedOption(
    string GroupId,
    string GroupLabel,
    string ValueId,
    string ValueLabel,
    decimal PriceAdjustment);

public sealed record CartComboComponent(
    string SlotId,
    string SlotLabel,
    string ProductId,
    string ProductName,
    decimal BasePrice,
    IReadOnlyList<CartSelectedOption>? SelectedOptions = null,
    string Note = "",
    int SlotIndex = 0,
    decimal PriceAdjustment = 0m)
{
    public IReadOnlyList<CartSelectedOption> SelectedOptions { get; init; } = SelectedOptions ?? [];
}

public sealed record CartValidationResult(bool Success, string? Error = null)
{
    public static CartValidationResult Ok { get; } = new(true);
    public static CartValidationResult Fail(string error) => new(false, error);
}

public sealed class CartLine
{
    public required Product Product { get; init; }
    public int Quantity { get; set; }
    public IReadOnlyList<CartSelectedOption> SelectedOptions { get; init; } = [];
    public IReadOnlyList<CartComboComponent> ComboComponents { get; init; } = [];
    public string Note { get; set; } = "";
    public PreparationLineStatus PreparationStatus { get; set; } = PreparationLineStatus.New;
    public decimal? OverrideUnitPrice { get; init; }
    [JsonInclude] public decimal? ScheduledUnitPrice { get; internal set; }
    [JsonInclude] public PriceOverrideSnapshot? PriceOverride { get; internal set; }
    [JsonInclude] public InventoryOverrideSnapshot? InventoryOverride { get; internal set; }
    public bool IsCombo => ComboComponents.Count > 0;
    public decimal UnitPrice => PriceOverride?.AfterUnitPrice
        ?? (ScheduledUnitPrice ?? OverrideUnitPrice ?? Product.Price)
            + (IsCombo ? ComboComponents.Sum(component => component.PriceAdjustment) : SelectedOptions.Sum(option => option.PriceAdjustment));
    public decimal LineTotal => UnitPrice * Quantity;
}

/// <summary>
/// The cart of the open order. A till only has one cart at a time, so this is
/// a singleton shared by the sales screen and the checkout screen.
/// </summary>
public sealed class Cart
{
    private readonly List<CartLine> _lines = [];
    private readonly List<PriceAdjustment> _adjustments = [];
    private decimal _vatRate = Vat.DefaultRate;
    private VatPricingMode _vatMode = VatPricingMode.TaxExclusive;
    private long _vatRevision;
    private bool _serviceModeChosen;
    private IReadOnlyList<PriceBook> _priceBooks = [];
    private IReadOnlyList<ServiceChargeRule> _serviceChargeRules = [];
    private IReadOnlyList<AppliedPriceRuleSnapshot> _appliedPrices = [];
    private IReadOnlyList<AppliedServiceChargeSnapshot> _appliedServiceCharges = [];
    private TimeProvider _pricingClock = TimeProvider.System;
    private string _branchId = "*";

    public event Action? Changed;
    private void NotifyChanged() { Reprice(); Changed?.Invoke(); }

    public IReadOnlyList<CartLine> Lines => _lines;
    public IReadOnlyList<PriceAdjustment> Adjustments => _adjustments;
    public CustomerSnapshot? CustomerSnapshot { get; private set; }
    public ReservationSnapshot? Reservation { get; private set; }
    public DiningTableSnapshot? DiningTable { get; private set; }
    public string? OrderCode { get; private set; }
    public string? OpenBillId { get; private set; }
    public int OpenBillRevision { get; private set; }
    public bool IsPaymentLocked { get; private set; }
    public SalesChannel SalesChannel { get; private set; } = SalesChannel.Takeaway;
    public OrderSource Source { get; private set; } = OrderSource.Counter;
    public string BranchId => _branchId;
    public IReadOnlyList<AppliedPriceRuleSnapshot> AppliedPrices => _appliedPrices;
    public IReadOnlyList<AppliedServiceChargeSnapshot> AppliedServiceCharges => _appliedServiceCharges;
    public IReadOnlyList<PriceOverrideSnapshot> PriceOverrides => _lines.Where(x => x.PriceOverride is not null).Select(x => x.PriceOverride!).ToList();

    public void LoadBill(OpenBill bill)
    {
        var restored = bill.RestoreCart();
        RestoreOpenBill(new(restored.Lines, restored.Adjustments, restored.VatRate, restored.CustomerSnapshot,
            restored.DiningTable, restored.Reservation, restored.Source, restored.SalesChannel, restored.BranchId,
            restored.AppliedPrices, restored.AppliedServiceCharges, restored.VatMode, restored.VatPolicyRevision), bill.OrderCode);
        TrackBill(bill);
    }

    public void TrackBill(OpenBill bill)
    {
        OpenBillId = bill.Id;
        OpenBillRevision = bill.Revision;
        IsPaymentLocked = bill.State != OpenBillState.Open;
        // Tracking persistence metadata must not recalculate or discard the bill's immutable pricing snapshot.
        Changed?.Invoke();
    }
    public bool IsEmpty => _lines.Count == 0;
    public int ItemCount => _lines.Sum(l => l.Quantity);
    public decimal VatRate => _vatRate;
    public VatPricingMode VatMode => _vatMode;
    public long VatPolicyRevision => _vatRevision;
    public VatPolicy VatPolicy => new(_vatRate, _vatMode, _vatRevision);

    public decimal Subtotal => _lines.Sum(l => l.LineTotal);
    public decimal DiscountTotal => _adjustments.Sum(adjustment => adjustment.Amount);
    public decimal NetSubtotal => Math.Max(Subtotal - DiscountTotal, 0m);
    public decimal ServiceChargeTotal => _appliedServiceCharges.Sum(x => x.Amount);
    public decimal TaxableServiceChargeTotal => _appliedServiceCharges.Where(x => x.VatTreatment == ServiceChargeVatTreatment.Taxable).Sum(x => x.Amount);
    /// <summary>One order-level VAT amount: added on top (exclusive) or extracted from the taxable gross (inclusive).</summary>
    public decimal Tax => Vat.Compute(NetSubtotal + TaxableServiceChargeTotal, _vatRate, _vatMode);
    /// <summary>Taxable net + VAT + non-taxable charges always equals this charged total.</summary>
    public decimal Total => NetSubtotal + ServiceChargeTotal + Vat.AddedToTotal(Tax, _vatMode);
    /// <summary>Taxable amount before VAT (sale lines after discount plus taxable charges, VAT removed when inclusive).</summary>
    public decimal TaxableNet => NetSubtotal + TaxableServiceChargeTotal - (_vatMode == VatPricingMode.TaxInclusive ? Tax : 0m);

    public void ConfigurePricing(IReadOnlyList<PriceBook> priceBooks, IReadOnlyList<ServiceChargeRule> serviceCharges,
        string branchId = "*", TimeProvider? clock = null)
    {
        _priceBooks = priceBooks.Select(PricingRules.Validate).ToList();
        _serviceChargeRules = serviceCharges.Select(PricingRules.Validate).ToList();
        _branchId = string.IsNullOrWhiteSpace(branchId) ? "*" : branchId.Trim();
        _pricingClock = clock ?? TimeProvider.System;
        NotifyChanged();
    }

    public void SetSalesChannel(SalesChannel channel)
    {
        if (SalesChannel == channel) return;
        SalesChannel = channel;
        _adjustments.Clear(); // contextual base changed; stale discount allocations must be explicitly re-evaluated
        NotifyChanged();
    }

    public void OverridePrice(CartLine line, decimal unitPrice, string reason, UserAccount actor, UserAccount? approver = null)
    {
        if (!actor.Permissions.Contains(PosPermission.PriceOverride)
            && approver?.Permissions.Contains(PosPermission.PriceOverride) != true)
            throw new UnauthorizedAccessException("Tài khoản không có quyền đổi giá bán và chưa có quản lý phê duyệt.");
        if (!_lines.Contains(line)) throw new InvalidOperationException("Dòng hàng không còn trong giỏ.");
        if (unitPrice < 0m || decimal.Truncate(unitPrice) != unitPrice) throw new InvalidOperationException("Giá override phải là VND nguyên không âm.");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Lý do đổi giá là bắt buộc.");
        line.PriceOverride = new(Guid.NewGuid().ToString("N"), line.Product.Id, line.UnitPrice, unitPrice,
            reason.Trim(), actor.Id, actor.DisplayName, _pricingClock.GetUtcNow(), approver?.Id, approver?.DisplayName);
        NotifyChanged();
    }

    public void ClearPriceOverride(CartLine line)
    {
        if (!_lines.Contains(line)) return;
        line.PriceOverride = null;
        NotifyChanged();
    }

    private void Reprice()
    {
        if (_priceBooks.Count == 0 && _serviceChargeRules.Count == 0)
        {
            foreach (var line in _lines) line.ScheduledUnitPrice = null;
            _appliedPrices = [];
            _appliedServiceCharges = [];
            return;
        }
        var preview = PricingEngine.Evaluate(this, _priceBooks, _serviceChargeRules, SalesChannel, _branchId, _pricingClock.GetUtcNow());
        _appliedPrices = preview.Prices;
        _appliedServiceCharges = preview.ServiceCharges;
        foreach (var line in _lines)
            line.ScheduledUnitPrice = _appliedPrices.FirstOrDefault(x => x.ProductId == line.Product.Id)?.AppliedUnitPrice;
    }

    /// <summary>Restores Server-computed pricing snapshots EXACTLY as given. The Client has no price books and no
    /// service-charge rules, so it can never compute these: this only reproduces the bill the Server priced, which is
    /// what makes the total and the payment snapshot key survive the round trip. Assigns directly on purpose -
    /// <c>NotifyChanged()</c> would call <c>Reprice()</c>, which clears both lists when no rules are configured.</summary>
    internal void ApplyServerPricing(IReadOnlyList<AppliedPriceRuleSnapshot> prices,
        IReadOnlyList<AppliedServiceChargeSnapshot> charges)
    {
        _appliedPrices = prices;
        _appliedServiceCharges = charges;
        foreach (var line in _lines)
            line.ScheduledUnitPrice = prices.FirstOrDefault(price => price.ProductId == line.Product.Id)?.AppliedUnitPrice;
    }

    public string PaymentSnapshotKey()
    {
        // Mode/revision only enter the key when non-legacy, so payment sessions persisted before the VAT policy
        // upgrade keep matching their restored (legacy exclusive, revision 0) cart.
        var vatPolicySuffix = _vatMode == VatPricingMode.TaxExclusive && _vatRevision == 0
            ? ""
            : $"|vat-policy:{(int)_vatMode}:{_vatRevision}";
        var snapshot = new
        {
            VatRate,
            SalesChannel,
            Source,
            BranchId,
            AppliedPrices = _appliedPrices,
            AppliedServiceCharges = _appliedServiceCharges,
            PriceOverrides,
            Customer = CustomerSnapshot,
            Reservation,
            DiningTable,
            Adjustments = _adjustments.Select(adjustment => new
            {
                adjustment.Source,
                adjustment.Kind,
                adjustment.Label,
                adjustment.RequestedValue,
                adjustment.Amount,
                adjustment.Reason,
                adjustment.ActorId,
                adjustment.ApproverId,
                adjustment.RuleId,
                adjustment.RuleVersion,
                adjustment.CouponCodeMasked,
                Allocations = adjustment.Allocations.Select(allocation => new { allocation.LineId, allocation.Amount })
            }),
            Lines = _lines.Select(line => new
            {
                line.Product.Id,
                line.Product.Name,
                line.Quantity,
                line.UnitPrice,
                line.Note,
                Options = line.SelectedOptions.Select(option => new { option.GroupId, option.ValueId, option.PriceAdjustment }),
                Components = line.ComboComponents.Select(component => new
                {
                    component.SlotId, component.SlotIndex, component.ProductId, component.BasePrice,
                    component.PriceAdjustment, component.Note,
                    Options = component.SelectedOptions.Select(option => new { option.GroupId, option.ValueId, option.PriceAdjustment })
                })
            })
        };
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(snapshot) + vatPolicySuffix)));
    }

    internal void RestoreOpenBill(OpenBillCartSnapshot snapshot, string orderCode)
    {
        if (snapshot.Lines is null || snapshot.Lines.Count == 0 || snapshot.Adjustments is null
            || snapshot.Lines.Any(line => line is null || line.Product is null || line.Quantity <= 0 || line.UnitPrice < 0)
            || snapshot.Adjustments.Any(adjustment => adjustment is null || adjustment.Amount <= 0)
            || snapshot.Adjustments.Sum(adjustment => adjustment.Amount) > snapshot.Lines.Sum(line => line.LineTotal))
            throw new InvalidOperationException("Snapshot bill có số lượng hoặc giảm giá không hợp lệ.");
        // The bill's captured VAT policy is restored as a whole; legacy snapshots without a mode are exclusive/rev 0.
        SetVatPolicy(new VatPolicy(snapshot.VatRate, snapshot.VatMode, snapshot.VatPolicyRevision).Validate());
        Clear();
        AssignOrderCode(orderCode);
        _lines.AddRange(snapshot.Lines);
        _adjustments.AddRange(snapshot.Adjustments);
        CustomerSnapshot = snapshot.Customer;
        Reservation = snapshot.Reservation;
        DiningTable = snapshot.Table;
        SalesChannel = snapshot.SalesChannel ?? (snapshot.Table is null ? SalesChannel.Takeaway : SalesChannel.DineIn);
        _branchId = string.IsNullOrWhiteSpace(snapshot.BranchId) ? "*" : snapshot.BranchId;
        _appliedPrices = snapshot.AppliedPrices ?? [];
        _appliedServiceCharges = snapshot.AppliedServiceCharges ?? [];
        Source = snapshot.Source;
        // The bill owns this evaluated pricing snapshot. Repricing is explicit when current rules are configured.
        Changed?.Invoke();
    }

    public CartRecoverySnapshot CaptureRecoverySnapshot() => new(
        Lines.ToList(), Adjustments.ToList(), VatRate, CustomerSnapshot, DiningTable,
        OrderCode, OpenBillId, OpenBillRevision, IsPaymentLocked, SalesChannel, BranchId,
        AppliedPrices, AppliedServiceCharges, Reservation, Source, _vatMode, _vatRevision);

    public void RestoreRecoverySnapshot(CartRecoverySnapshot snapshot)
    {
        if (snapshot.Lines.Count == 0 || snapshot.Lines.Any(line => line.Product is null || line.Quantity <= 0 || line.UnitPrice < 0)
            || snapshot.Adjustments.Any(adjustment => adjustment.Amount <= 0)
            || snapshot.Adjustments.Sum(adjustment => adjustment.Amount) > snapshot.Lines.Sum(line => line.LineTotal))
            throw new InvalidOperationException("Draft phục hồi có số lượng hoặc giảm giá không hợp lệ.");
        _lines.Clear();
        _adjustments.Clear();
        var policy = new VatPolicy(snapshot.VatRate, snapshot.VatMode, snapshot.VatPolicyRevision).Validate();
        _vatRate = policy.Rate;
        _vatMode = policy.Mode;
        _vatRevision = policy.Revision;
        // Recovery snapshots may also be used to build an isolated evaluation cart in-process.
        // Clone mutable lines so repricing that copy cannot clear scheduled prices on the live cart.
        _lines.AddRange(snapshot.Lines.Select(CloneLine));
        _adjustments.AddRange(snapshot.Adjustments);
        CustomerSnapshot = snapshot.Customer;
        Reservation = snapshot.Reservation;
        DiningTable = snapshot.Table;
        OrderCode = snapshot.OrderCode;
        OpenBillId = snapshot.OpenBillId;
        OpenBillRevision = snapshot.OpenBillRevision;
        IsPaymentLocked = snapshot.IsPaymentLocked;
        SalesChannel = snapshot.SalesChannel;
        _branchId = string.IsNullOrWhiteSpace(snapshot.BranchId) ? "*" : snapshot.BranchId;
        _appliedPrices = snapshot.AppliedPrices ?? [];
        _appliedServiceCharges = snapshot.AppliedServiceCharges ?? [];
        Source = snapshot.Source;
        // Recovery restores the exact draft snapshot; callers can explicitly configure current pricing afterward.
        Changed?.Invoke();
    }

    private static CartLine CloneLine(CartLine line) => new()
    {
        Product = line.Product,
        Quantity = line.Quantity,
        SelectedOptions = line.SelectedOptions.ToList(),
        ComboComponents = line.ComboComponents.ToList(),
        Note = line.Note,
        PreparationStatus = line.PreparationStatus,
        OverrideUnitPrice = line.OverrideUnitPrice,
        ScheduledUnitPrice = line.ScheduledUnitPrice,
        PriceOverride = line.PriceOverride,
        InventoryOverride = line.InventoryOverride
    };

    public void SetVatRate(decimal rate) { _vatRate = Vat.ValidateRate(rate); NotifyChanged(); }

    /// <summary>Captures the whole VAT policy (rate + mode + revision) atomically.</summary>
    public void SetVatPolicy(VatPolicy policy)
    {
        policy.Validate();
        _vatRate = policy.Rate;
        _vatMode = policy.Mode;
        _vatRevision = policy.Revision;
        NotifyChanged();
    }
    public void SetSource(OrderSource source) { Source = source; NotifyChanged(); }

    public void AssignOrderCode(string orderCode)
    {
        if (string.IsNullOrWhiteSpace(orderCode)) throw new InvalidOperationException("Mã order không hợp lệ.");
        OrderCode = orderCode.Trim();
        NotifyChanged();
    }

    public void AttachCustomer(CustomerSnapshot customer) { CustomerSnapshot = customer; NotifyChanged(); }
    public void DetachCustomer() { CustomerSnapshot = null; NotifyChanged(); }
    public void AttachReservation(ReservationSnapshot reservation) { Reservation = reservation; NotifyChanged(); }
    public void DetachReservation() { Reservation = null; NotifyChanged(); }
    public void AttachDiningTable(DiningTableSnapshot table)
    {
        DiningTable = table;
        if (SalesChannel == SalesChannel.DineIn) NotifyChanged(); else SetSalesChannel(SalesChannel.DineIn);
    }
    public void DetachDiningTable()
    {
        DiningTable = null;
        if (SalesChannel == SalesChannel.Takeaway) NotifyChanged(); else SetSalesChannel(SalesChannel.Takeaway);
    }

    /// <summary>
    /// The single synchronous service-mode transition. Reservation release/reserve is asynchronous and owned by the
    /// caller (page/gateway) and must succeed BEFORE this call. This sets the table snapshot and channel together and
    /// reprices exactly once when the channel changes; a same-channel attach/detach (`Tại chỗ` ↔ table) only notifies,
    /// keeping discounts and applied prices. Refuses tracked bills, payment-locked carts and Delivery carts.
    /// </summary>
    public ServiceModeChange ApplyServiceMode(SalesChannel target, DiningTableSnapshot? table = null)
    {
        if (!Enum.IsDefined(target)) throw new InvalidOperationException("Hình thức phục vụ không hợp lệ.");
        if (OpenBillId is not null)
            throw new InvalidOperationException("Bill đã lưu giữ hình thức phục vụ đã chọn. Mở Bill đang mở để thao tác.");
        if (IsPaymentLocked)
            throw new InvalidOperationException("Đơn đang thanh toán; không thể đổi hình thức phục vụ.");
        if (SalesChannel == SalesChannel.Delivery || target == SalesChannel.Delivery)
            throw new InvalidOperationException("Đơn giao hàng thuộc đơn online; không đổi hình thức phục vụ tại quầy.");
        if (target == SalesChannel.Takeaway && table is not null)
            throw new InvalidOperationException("Đơn mang đi không gắn bàn.");
        _serviceModeChosen = true;
        if (SalesChannel == target)
        {
            DiningTable = table;
            Changed?.Invoke(); // Same channel: no money changes, no repricing, discounts kept.
            return new(true, ServiceModes.From(target, table is not null), []);
        }
        var dropped = _adjustments.ToList();
        DiningTable = table;
        SalesChannel = target;
        _adjustments.Clear(); // The pricing context changed; stale allocations are reported, never silently kept.
        NotifyChanged();      // Exactly one repricing pass.
        return new(true, ServiceModes.From(target, table is not null), dropped);
    }

    /// <summary>
    /// New-cart default (never runs inside <see cref="Clear"/> or <see cref="RestoreOpenBill"/>). `Tại chỗ` only when the
    /// table catalog was read successfully and has no non-archived table; tables present or an unknown catalog
    /// (<c>null</c>, read failed) keep `Mang đi`. A cart with lines, a tracked bill or a locked cart is never touched.
    /// </summary>
    public bool DefaultForNewCart(bool? hasTables)
    {
        // Applied once per new cart: an explicit choice made on this (still empty) cart is never overridden.
        if (_serviceModeChosen || !IsEmpty || OpenBillId is not null || IsPaymentLocked || DiningTable is not null ||
            Reservation is not null || SalesChannel == SalesChannel.Delivery) return false;
        var target = hasTables == false ? SalesChannel.DineIn : SalesChannel.Takeaway;
        if (SalesChannel == target) return false;
        SalesChannel = target;
        _adjustments.Clear();
        NotifyChanged();
        return true;
    }

    public void ApplyAdjustment(PriceAdjustment adjustment)
    {
        if (adjustment.Amount <= 0m || adjustment.Amount > NetSubtotal)
            throw new InvalidOperationException("Giảm giá không hợp lệ với tổng hiện tại.");
        if (adjustment.Source == PriceAdjustmentSource.Manual)
            _adjustments.RemoveAll(item => item.Source == PriceAdjustmentSource.Manual);
        if (adjustment.Source == PriceAdjustmentSource.Coupon)
            _adjustments.RemoveAll(item => item.Source == PriceAdjustmentSource.Coupon);
        if (adjustment.Source == PriceAdjustmentSource.Loyalty)
            _adjustments.RemoveAll(item => item.Source == PriceAdjustmentSource.Loyalty);
        _adjustments.Add(adjustment);
        NotifyChanged();
    }

    public void RemoveAdjustments(PriceAdjustmentSource source) { _adjustments.RemoveAll(item => item.Source == source); NotifyChanged(); }
    public void ReplaceAdjustments(PriceAdjustmentSource source, IReadOnlyList<PriceAdjustment> replacements)
    {
        var current = _adjustments.Where(item => item.Source == source)
            .Select(item => (item.RuleId, item.RuleVersion, item.Amount)).ToArray();
        var next = replacements.Select(item => (item.RuleId, item.RuleVersion, item.Amount)).ToArray();
        if (current.SequenceEqual(next)) return;
        _adjustments.RemoveAll(item => item.Source == source);
        _adjustments.AddRange(replacements);
        NotifyChanged();
    }
    public void ClearAdjustments() { _adjustments.Clear(); NotifyChanged(); }

    public void Add(Product product) => AddConfigured(product, [], quantity: 1);

    public void AddCombo(ComboProduct combo, IReadOnlyList<CartComboComponent> components, string note = "", int quantity = 1,
        InventoryOverrideSnapshot? inventoryOverride = null)
    {
        if (quantity <= 0) return;
        ClearAdjustments();
        var normalizedNote = NormalizeNote(note);
        var normalizedComponents = components
            .OrderBy(component => component.SlotId, StringComparer.Ordinal)
            .ThenBy(component => component.SlotIndex)
            .ThenBy(component => component.ProductId, StringComparer.Ordinal)
            .Select(component => component with { Note = NormalizeNote(component.Note), SelectedOptions = NormalizeOptions(component.SelectedOptions) })
            .ToList();
        var line = inventoryOverride is null ? _lines.FirstOrDefault(l => l.InventoryOverride is null
            && l.Product.Id == combo.Id
            && string.Equals(l.Note, normalizedNote, StringComparison.Ordinal)
            && SameComponents(l.ComboComponents, normalizedComponents)) : null;
        if (line is null)
        {
            _lines.Add(new CartLine
            {
                Product = new Product(combo.Id, combo.Name, combo.Price, "Combo", isAvailable: combo.IsAvailable, isArchived: combo.IsArchived),
                Quantity = quantity,
                OverrideUnitPrice = combo.Price,
                ComboComponents = normalizedComponents,
                Note = normalizedNote,
                InventoryOverride = inventoryOverride,
            });
        }
        else
        {
            line.Quantity += quantity;
            line.PreparationStatus = PreparationLineStatus.New;
        }
        NotifyChanged();
    }

    public void AddConfigured(Product product, IReadOnlyList<CartSelectedOption> selectedOptions, string note = "", int quantity = 1,
        InventoryOverrideSnapshot? inventoryOverride = null)
    {
        if (quantity <= 0) return;
        ClearAdjustments();
        var normalizedNote = NormalizeNote(note);
        var normalizedOptions = NormalizeOptions(selectedOptions);
        var line = inventoryOverride is null ? _lines.FirstOrDefault(l => l.InventoryOverride is null
            && l.Product.Id == product.Id
            && string.Equals(l.Note, normalizedNote, StringComparison.Ordinal)
            && SameOptions(l.SelectedOptions, normalizedOptions)) : null;
        if (line is null) _lines.Add(new CartLine { Product = product, Quantity = quantity, SelectedOptions = normalizedOptions, Note = normalizedNote, InventoryOverride = inventoryOverride });
        else
        {
            line.Quantity += quantity;
            line.PreparationStatus = PreparationLineStatus.New;
        }
        NotifyChanged();
    }

    /// <summary>Replace options without merging line identity. Caller validates catalogue and pricing.</summary>
    public bool ReplaceLineOptions(CartLine line, IReadOnlyList<CartSelectedOption> options)
    {
        var index = _lines.IndexOf(line);
        if (index < 0 || line.IsCombo || line.InventoryOverride is not null || line.OverrideUnitPrice is not null ||
            line.ScheduledUnitPrice is not null || line.PriceOverride is not null ||
            line.PreparationStatus != PreparationLineStatus.New) return false;
        var normalized = NormalizeOptions(options);
        if (_lines.Any(other => !ReferenceEquals(other, line) && other.Product.Id == line.Product.Id &&
            other.Note == line.Note && SameOptions(other.SelectedOptions, normalized))) return false;
        _lines[index] = new CartLine
        {
            Product = line.Product, Quantity = line.Quantity, Note = line.Note,
            SelectedOptions = normalized, PreparationStatus = line.PreparationStatus
        };
        NotifyChanged();
        return true;
    }

    public void SetNote(CartLine line, string note)
    {
        if (!_lines.Contains(line)) return;
        ClearAdjustments();
        var normalizedNote = NormalizeNote(note);
        var mergeTarget = _lines.FirstOrDefault(candidate => !ReferenceEquals(candidate, line)
            && candidate.InventoryOverride is null && line.InventoryOverride is null
            && candidate.Product.Id == line.Product.Id
            && string.Equals(candidate.Note, normalizedNote, StringComparison.Ordinal)
            && (line.IsCombo
                ? SameComponents(candidate.ComboComponents, line.ComboComponents)
                : SameOptions(candidate.SelectedOptions, line.SelectedOptions)));
        if (mergeTarget is null)
        {
            line.Note = normalizedNote;
            line.PreparationStatus = PreparationLineStatus.New;
            NotifyChanged();
            return;
        }

        mergeTarget.Quantity += line.Quantity;
        mergeTarget.PreparationStatus = PreparationLineStatus.New;
        _lines.Remove(line);
        NotifyChanged();
    }

    /// <summary>Changes the quantity. Zero or negative drops the line from the cart.</summary>
    public void Change(CartLine line, int delta)
    {
        if (delta > 0 && line.InventoryOverride is not null)
            throw new InvalidOperationException("Dòng bán vượt tồn chỉ được tăng qua thao tác phê duyệt mới.");
        ClearAdjustments();
        line.Quantity += delta;
        line.PreparationStatus = PreparationLineStatus.New;
        if (line.Quantity <= 0) _lines.Remove(line);
        NotifyChanged();
    }

    public void MarkPreparationSent(IEnumerable<CartLine> lines)
    {
        foreach (var line in lines)
        {
            if (_lines.Contains(line)) line.PreparationStatus = PreparationLineStatus.Sent;
        }
        NotifyChanged();
    }

    public void Clear()
    {
        _lines.Clear();
        _adjustments.Clear();
        _serviceModeChosen = false;
        CustomerSnapshot = null;
        Reservation = null;
        DiningTable = null;
        OrderCode = null;
        OpenBillId = null;
        OpenBillRevision = 0;
        IsPaymentLocked = false;
        SalesChannel = SalesChannel.Takeaway;
        Source = OrderSource.Counter;
        NotifyChanged();
    }

    public CartValidationResult ValidateAgainstCatalog(
        IReadOnlyList<Product> products,
        IReadOnlyList<MenuOptionGroup> optionGroups,
        IReadOnlyList<ProductOptionAssignment> assignments,
        IReadOnlyList<ComboProduct>? combos = null)
    {
        foreach (var line in _lines)
        {
            if (line.IsCombo)
            {
                var combo = combos?.FirstOrDefault(item => item.Id == line.Product.Id && item.IsAvailable && !item.IsArchived);
                if (combo is null) return CartValidationResult.Fail($"Combo '{line.Product.Name}' hiện không còn bán. Vui lòng bỏ khỏi giỏ.");
                var comboResult = ValidateComboLine(line, combo, products, optionGroups, assignments);
                if (!comboResult.Success) return comboResult;
                continue;
            }

            var product = products.FirstOrDefault(item => item.Id == line.Product.Id && item.IsAvailable && !item.IsArchived);
            if (product is null) return CartValidationResult.Fail($"Món '{line.Product.Name}' hiện không còn bán. Vui lòng bỏ khỏi giỏ.");

            var productAssignments = assignments.Where(assignment => assignment.ProductId == line.Product.Id)
                .OrderBy(assignment => assignment.SortOrder)
                .ToList();
            var selectedByGroup = line.SelectedOptions.GroupBy(option => option.GroupId).ToDictionary(group => group.Key, group => group.ToList());

            foreach (var assignment in productAssignments)
            {
                var group = optionGroups.FirstOrDefault(item => item.Id == assignment.OptionGroupId && item.IsAvailable && !item.IsArchived);
                if (group is null) return CartValidationResult.Fail($"Nhóm tùy chọn của '{line.Product.Name}' đã ngừng dùng. Vui lòng cấu hình lại món.");

                selectedByGroup.TryGetValue(group.Id, out var selected);
                var count = selected?.Count ?? 0;
                var minimum = assignment.IsRequired ? Math.Max(1, group.MinSelections) : 0;
                if (count < minimum)
                    return CartValidationResult.Fail($"Món '{line.Product.Name}' thiếu lựa chọn cho {group.Label}. Vui lòng cấu hình lại món.");
                if (count > group.MaxSelections)
                    return CartValidationResult.Fail($"Món '{line.Product.Name}' vượt quá số lựa chọn cho {group.Label}. Vui lòng cấu hình lại món.");

                foreach (var option in selected ?? [])
                {
                    var value = group.Values.FirstOrDefault(item => item.Id == option.ValueId && item.IsAvailable && !item.IsArchived);
                    if (value is null)
                        return CartValidationResult.Fail($"Tùy chọn '{option.ValueLabel}' của '{line.Product.Name}' đã ngừng dùng. Vui lòng cấu hình lại món.");
                }
            }

            var assignedIds = productAssignments.Select(assignment => assignment.OptionGroupId).ToHashSet(StringComparer.Ordinal);
            var orphan = line.SelectedOptions.FirstOrDefault(option => !assignedIds.Contains(option.GroupId));
            if (orphan is not null)
                return CartValidationResult.Fail($"Tùy chọn '{orphan.ValueLabel}' không còn áp dụng cho '{line.Product.Name}'. Vui lòng cấu hình lại món.");
        }

        return CartValidationResult.Ok;
    }

    private static string NormalizeNote(string note) =>
        string.Join(' ', (note ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static IReadOnlyList<CartSelectedOption> NormalizeOptions(IReadOnlyList<CartSelectedOption> selectedOptions) =>
        selectedOptions
            .OrderBy(option => option.GroupId, StringComparer.Ordinal)
            .ThenBy(option => option.ValueId, StringComparer.Ordinal)
            .ToList();

    private static bool SameOptions(IReadOnlyList<CartSelectedOption> left, IReadOnlyList<CartSelectedOption> right) =>
        left.Count == right.Count
        && left.OrderBy(option => option.GroupId, StringComparer.Ordinal).ThenBy(option => option.ValueId, StringComparer.Ordinal)
            .Zip(right.OrderBy(option => option.GroupId, StringComparer.Ordinal).ThenBy(option => option.ValueId, StringComparer.Ordinal))
            .All(pair => pair.First.GroupId == pair.Second.GroupId && pair.First.ValueId == pair.Second.ValueId);

    private static CartValidationResult ValidateComboLine(
        CartLine line,
        ComboProduct combo,
        IReadOnlyList<Product> products,
        IReadOnlyList<MenuOptionGroup> optionGroups,
        IReadOnlyList<ProductOptionAssignment> assignments)
    {
        foreach (var slot in combo.Slots)
        {
            var components = line.ComboComponents.Where(component => component.SlotId == slot.Id).ToList();
            if (components.Count != slot.RequiredQuantity
                || components.Select(component => component.SlotIndex).Distinct().Order().SequenceEqual(Enumerable.Range(0, slot.RequiredQuantity)) is false)
                return CartValidationResult.Fail($"Combo '{line.Product.Name}' cần {slot.RequiredQuantity} món cho {slot.Label}. Vui lòng cấu hình lại combo.");

            foreach (var component in components)
            {
                var componentProduct = products.FirstOrDefault(item => item.Id == component.ProductId && item.IsAvailable && !item.IsArchived);
                if (componentProduct is null) return CartValidationResult.Fail($"Món '{component.ProductName}' trong combo '{line.Product.Name}' hiện không còn bán. Vui lòng bỏ khỏi giỏ.");
                var eligible = slot.EligibleProductIds.Contains(component.ProductId)
                    || (componentProduct.CategoryId is not null && slot.EligibleCategoryIds.Contains(componentProduct.CategoryId));
                if (!eligible) return CartValidationResult.Fail($"Món '{component.ProductName}' không còn hợp lệ cho {slot.Label}. Vui lòng cấu hình lại combo.");

                if (!slot.AllowProductOptions && component.SelectedOptions.Count > 0)
                    return CartValidationResult.Fail($"Slot '{slot.Label}' không còn cho phép tùy chọn. Vui lòng cấu hình lại combo.");
                if (!slot.AllowProductOptions) continue;

                var productAssignments = assignments.Where(assignment => assignment.ProductId == component.ProductId).OrderBy(assignment => assignment.SortOrder).ToList();
                var selectedByGroup = component.SelectedOptions.GroupBy(option => option.GroupId).ToDictionary(group => group.Key, group => group.ToList());
                foreach (var assignment in productAssignments)
                {
                    var group = optionGroups.FirstOrDefault(item => item.Id == assignment.OptionGroupId && item.IsAvailable && !item.IsArchived);
                    if (group is null) return CartValidationResult.Fail($"Nhóm tùy chọn của '{component.ProductName}' đã ngừng dùng. Vui lòng cấu hình lại combo.");
                    selectedByGroup.TryGetValue(group.Id, out var selected);
                    var count = selected?.Count ?? 0;
                    var minimum = assignment.IsRequired ? Math.Max(1, group.MinSelections) : 0;
                    if (count < minimum) return CartValidationResult.Fail($"Món '{component.ProductName}' trong combo thiếu lựa chọn cho {group.Label}.");
                    if (count > group.MaxSelections) return CartValidationResult.Fail($"Món '{component.ProductName}' trong combo vượt quá số lựa chọn cho {group.Label}.");
                    foreach (var option in selected ?? [])
                    {
                        var value = group.Values.FirstOrDefault(item => item.Id == option.ValueId && item.IsAvailable && !item.IsArchived);
                        if (value is null) return CartValidationResult.Fail($"Tùy chọn '{option.ValueLabel}' của '{component.ProductName}' đã ngừng dùng. Vui lòng cấu hình lại combo.");
                    }
                }
                var assignedIds = productAssignments.Select(assignment => assignment.OptionGroupId).ToHashSet(StringComparer.Ordinal);
                var orphan = component.SelectedOptions.FirstOrDefault(option => !assignedIds.Contains(option.GroupId));
                if (orphan is not null) return CartValidationResult.Fail($"Tùy chọn '{orphan.ValueLabel}' không còn áp dụng cho '{component.ProductName}'. Vui lòng cấu hình lại combo.");
            }
        }

        var orphanComponent = line.ComboComponents.FirstOrDefault(component => combo.Slots.All(slot => slot.Id != component.SlotId));
        return orphanComponent is null
            ? CartValidationResult.Ok
            : CartValidationResult.Fail($"Slot '{orphanComponent.SlotLabel}' không còn tồn tại trong combo '{line.Product.Name}'. Vui lòng cấu hình lại combo.");
    }

    private static bool SameComponents(IReadOnlyList<CartComboComponent> left, IReadOnlyList<CartComboComponent> right) =>
        left.Count == right.Count
        && left.Zip(right).All(pair =>
            pair.First.SlotId == pair.Second.SlotId &&
            pair.First.SlotIndex == pair.Second.SlotIndex &&
            pair.First.ProductId == pair.Second.ProductId &&
            pair.First.PriceAdjustment == pair.Second.PriceAdjustment &&
            string.Equals(pair.First.Note, pair.Second.Note, StringComparison.Ordinal) &&
            SameOptions(pair.First.SelectedOptions, pair.Second.SelectedOptions));
}
