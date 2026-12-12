using Pos.Core;

namespace Pos.WebDemo;

public sealed record DemoCatalogEntry(
    Product Product,
    IReadOnlyList<MenuOptionGroup> OptionGroups)
{
    public string PriceFormatted => Money.Format(Product.Price);
    public string ImageUri => string.IsNullOrWhiteSpace(Product.Image)
        ? string.Empty
        : $"ms-appx:///Assets/img/products/{Product.Image}";
    public bool HasOptions => OptionGroups.Count > 0;
}

public sealed record DemoOpenBill(
    string Id,
    string OrderCode,
    string ServiceLabel,
    string SummaryText,
    string TotalFormatted,
    DateTimeOffset SavedAt,
    OpenBill Snapshot);

public sealed record DemoCompletedOrder(
    Order Order,
    string MethodLabel,
    string TotalFormatted,
    string TimeText,
    string SummaryText,
    string ReceiptText);

public sealed class DemoWorkspace
{
    private int _orderSeq = 1;
    private readonly List<DemoOpenBill> _openBills = [];
    private readonly List<DemoCompletedOrder> _orders = [];

    public DemoWorkspace()
    {
        OptionGroups = CreateOptionGroups();
        Catalog = CreateCatalog(OptionGroups);
        Cart.SetVatPolicy(new VatPolicy(0.08m, VatPricingMode.TaxInclusive, 1));
        Cart.ApplyServiceMode(SalesChannel.DineIn, null);
        SeedInitialDemoActivity();
    }

    public string ShopName => "ORKOI Tea House (Demo Web)";
    public Cart Cart { get; } = new();
    public IReadOnlyList<MenuOptionGroup> OptionGroups { get; }
    public IReadOnlyList<DemoCatalogEntry> Catalog { get; }
    public IReadOnlyList<DiningTableSnapshot> Tables { get; } =
    [
        new("t-01", "Bàn 1", "a-1", "Tầng 1"),
        new("t-02", "Bàn 2", "a-1", "Tầng 1"),
        new("t-03", "Bàn 3", "a-2", "Sân vườn"),
        new("t-04", "Bàn 4", "a-2", "Sân vườn"),
    ];

    public IReadOnlyList<DemoOpenBill> OpenBills => _openBills;
    public IReadOnlyList<DemoCompletedOrder> CompletedOrders => _orders;

    public decimal TotalRevenue => _orders.Sum(o => o.Order.Total);
    public decimal TotalTax => _orders.Sum(o => o.Order.Tax);
    public decimal CashRevenue => _orders.Where(o => o.Order.Method == PaymentMethod.Cash).Sum(o => o.Order.Total);
    public decimal QrRevenue => _orders.Where(o => o.Order.Method == PaymentMethod.QrTransfer).Sum(o => o.Order.Total);

    public string NextOrderCode()
    {
        var code = $"DEMO-{_orderSeq:000}";
        _orderSeq++;
        return code;
    }

    public DemoOpenBill SaveCurrentCartAsBill()
    {
        if (Cart.IsEmpty) throw new InvalidOperationException("Giỏ hàng đang trống.");
        var billId = !string.IsNullOrWhiteSpace(Cart.OpenBillId) ? Cart.OpenBillId! : "bill-" + Guid.NewGuid().ToString("N")[..8];
        if (string.IsNullOrWhiteSpace(Cart.OrderCode))
        {
            Cart.AssignOrderCode(NextOrderCode());
        }
        var openBill = OpenBill.Capture(billId, Cart, Cart.OpenBillRevision);
        var summary = $"{Cart.ItemCount} món · {string.Join(", ", Cart.Lines.Select(l => $"{l.Quantity}× {l.Product.Name}").Take(2))}";
        var record = new DemoOpenBill(
            openBill.Id,
            openBill.OrderCode,
            ServiceModes.Label(Cart),
            summary,
            Money.Format(Cart.Total),
            DateTimeOffset.Now,
            openBill);
        _openBills.RemoveAll(b => b.Id == openBill.Id);
        _openBills.Insert(0, record);
        Cart.Clear();
        return record;
    }

    public void LoadBillIntoCart(DemoOpenBill bill)
    {
        Cart.LoadBill(bill.Snapshot);
    }

    public DemoCompletedOrder CompleteOrder(PaymentMethod method, decimal tendered)
    {
        if (Cart.IsEmpty) throw new InvalidOperationException("Giỏ hàng đang trống.");
        if (method == PaymentMethod.Cash && tendered < Cart.Total)
            throw new InvalidOperationException("Số tiền khách đưa chưa đủ thanh toán.");

        var code = !string.IsNullOrWhiteSpace(Cart.OrderCode) ? Cart.OrderCode! : NextOrderCode();
        var now = DateTimeOffset.Now;
        var effectiveTendered = method == PaymentMethod.Cash ? tendered : Cart.Total;
        var order = Order.From(Cart, code, now, method, effectiveTendered, customer: "Khách Demo");
        var receipt = Receipt.Render(order, ShopName, Receipt.Width80);

        if (!string.IsNullOrWhiteSpace(Cart.OpenBillId))
            _openBills.RemoveAll(b => b.Id == Cart.OpenBillId);

        var entry = new DemoCompletedOrder(
            order,
            method == PaymentMethod.Cash ? "Tiền mặt" : "Chuyển khoản QR",
            Money.Format(order.Total),
            now.ToLocalTime().ToString("HH:mm:ss"),
            $"{order.Items.Sum(i => i.Quantity)} món · {ServiceModes.Label(order)}",
            receipt);

        _orders.Insert(0, entry);
        Cart.Clear();
        return entry;
    }

    private void SeedInitialDemoActivity()
    {
        var sampleCart = new Cart();
        sampleCart.SetVatPolicy(new VatPolicy(0.08m, VatPricingMode.TaxInclusive, 1));
        sampleCart.ApplyServiceMode(SalesChannel.DineIn, Tables[0]);

        var sizeL = OptionGroups[0].Values[1];
        var pearl = OptionGroups[2].Values[0];
        sampleCart.AddConfigured(
            Catalog[0].Product,
            [
                new CartSelectedOption(OptionGroups[0].Id, OptionGroups[0].Label, sizeL.Id, sizeL.Label, sizeL.PriceAdjustment),
                new CartSelectedOption(OptionGroups[2].Id, OptionGroups[2].Label, pearl.Id, pearl.Label, pearl.PriceAdjustment),
            ],
            "Ít ngọt");
        sampleCart.AddConfigured(Catalog[3].Product, [], "");
        var code = NextOrderCode();
        var now = DateTimeOffset.Now.AddMinutes(-12);
        var order = Order.From(sampleCart, code, now, PaymentMethod.QrTransfer, sampleCart.Total, customer: "Bàn 1");
        _orders.Add(new DemoCompletedOrder(
            order,
            "Chuyển khoản QR",
            Money.Format(order.Total),
            now.ToLocalTime().ToString("HH:mm:ss"),
            $"{order.Items.Sum(i => i.Quantity)} món · {ServiceModes.Label(order)}",
            Receipt.Render(order, ShopName, Receipt.Width80)));
    }

    private static IReadOnlyList<MenuOptionGroup> CreateOptionGroups()
    {
        var sizeGroup = new MenuOptionGroup(
            "grp-size",
            "Kích cỡ ly",
            OptionSelectionMode.Single,
            MinSelections: 1,
            MaxSelections: 1,
            SortOrder: 1,
            Values:
            [
                new("sz-m", "Size M (Tiêu chuẩn)", 0m, 1, IsDefault: true),
                new("sz-l", "Size L (Lớn)", 7_000m, 2),
            ]);

        var iceGroup = new MenuOptionGroup(
            "grp-ice",
            "Lượng đá",
            OptionSelectionMode.Single,
            MinSelections: 1,
            MaxSelections: 1,
            SortOrder: 2,
            Values:
            [
                new("ice-100", "Đá bình thường", 0m, 1, IsDefault: true),
                new("ice-50", "Ít đá", 0m, 2),
                new("ice-0", "Không đá", 0m, 3),
            ]);

        var toppingGroup = new MenuOptionGroup(
            "grp-topping",
            "Topping thêm",
            OptionSelectionMode.Multiple,
            MinSelections: 0,
            MaxSelections: 3,
            SortOrder: 3,
            Values:
            [
                new("tp-pearl", "Trân châu đen", 7_000m, 1),
                new("tp-konjac", "Thạch konjac", 8_000m, 2),
                new("tp-cheese", "Kem cheese", 10_000m, 3),
            ]);

        return [sizeGroup, iceGroup, toppingGroup];
    }

    private static IReadOnlyList<DemoCatalogEntry> CreateCatalog(IReadOnlyList<MenuOptionGroup> groups)
    {
        Product[] products =
        [
            new("pl-milk-tea", "Trà Sữa Phúc Long (L)", 60_000m, "Trà sữa", "phuc-long-milk-tea.jpg"),
            new("pl-oolong-milk-tea", "Trà Ô Long Sữa (L)", 60_000m, "Trà sữa", "oolong-milk-tea.jpg"),
            new("pl-chocolate-milk-tea", "Trà Sữa Socola (M)", 60_000m, "Trà sữa", "chocolate-milk-tea.jpg"),
            new("pl-black-milk-tea", "Hồng Trà Sữa (L)", 60_000m, "Trà sữa", "black-milk-tea.jpg"),
            new("pl-matcha-milk-tea", "Trà Sữa Matcha (L)", 69_000m, "Đặc biệt", "matcha-milk-tea.jpg"),
            new("pl-jasmine-milk-tea", "Trà Sữa Lài (M)", 55_000m, "Trà lài", "jasmine-milk-tea.jpg"),
            new("pl-longan-lotus-milk-tea", "Trà Sữa Nhãn Sen (M)", 60_000m, "Đặc biệt", "longan-lotus-milk-tea.jpg"),
            new("pl-oolong-jasmine-konjac", "Trà Ô Long Lài Konjac (L)", 69_000m, "Trà trái cây / thạch", "oolong-jasmine-konjac-milk-tea.jpg"),
        ];
        return products.Select(p => new DemoCatalogEntry(p, groups)).ToList();
    }
}
