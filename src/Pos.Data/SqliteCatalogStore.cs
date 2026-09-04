using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("settings")]
internal sealed class SettingRow
{
    [PrimaryKey] public string Key { get; set; } = "";
    public decimal DecimalValue { get; set; }
}

[Table("products")]
internal sealed class ProductRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    [Indexed] public string Category { get; set; } = "";
    public string? Image { get; set; }
    [Indexed] public bool IsAvailable { get; set; }
    [Indexed] public bool IsArchived { get; set; }
}

public sealed class SqliteSettingsStore(string databasePath) : ISettingsStore
{
    private const string VatKey = "vat-rate";
    private readonly SQLiteAsyncConnection _db = CreateConnection(databasePath);

    public async Task<decimal> GetVatRateAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(VatKey);
        return row?.DecimalValue ?? Vat.DefaultRate;
    }

    public async Task SetVatRateAsync(decimal rate)
    {
        await _db.CreateTableAsync<SettingRow>();
        await _db.InsertOrReplaceAsync(new SettingRow { Key = VatKey, DecimalValue = Vat.ValidateRate(rate) });
    }

    internal static SQLiteAsyncConnection CreateConnection(string databasePath) =>
        new(databasePath, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
}

public sealed class SqliteProductStore(string databasePath) : IProductStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<Product>> AllAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<ProductRow>().OrderBy(x => x.Name).ToListAsync();
        return [.. rows.Select(ToProduct)];
    }

    public async Task<IReadOnlyList<Product>> SellableAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<ProductRow>()
            .Where(x => x.IsAvailable && !x.IsArchived)
            .OrderBy(x => x.Name)
            .ToListAsync();
        return [.. rows.Select(ToProduct)];
    }

    public async Task SaveAsync(Product product)
    {
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(ToRow(product));
    }

    public async Task ArchiveAsync(string id)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<ProductRow>(id);
        if (row is null) return;
        row.IsArchived = true;
        row.IsAvailable = false;
        await _db.UpdateAsync(row);
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<ProductRow>();
        foreach (var product in SeedProducts)
        {
            if (await _db.FindAsync<ProductRow>(product.Id) is null)
                await _db.InsertAsync(ToRow(product));
        }

        foreach (var id in RetiredSeedIds)
        {
            var row = await _db.FindAsync<ProductRow>(id);
            if (row is null || row.IsArchived) continue;
            row.IsArchived = true;
            row.IsAvailable = false;
            await _db.UpdateAsync(row);
        }
        _ready = true;
    }

    private static Product ToProduct(ProductRow row) =>
        new(row.Id, row.Name, row.Price, row.Category, row.Image, row.IsAvailable, row.IsArchived);

    private static ProductRow ToRow(Product product) => new()
    {
        Id = product.Id,
        Name = product.Name,
        Price = product.Price,
        Category = product.Category,
        Image = product.Image,
        IsAvailable = product.IsAvailable,
        IsArchived = product.IsArchived,
    };

    private static readonly Product[] SeedProducts =
    [
        new("pl-milk-tea", "Trà Sữa Phúc Long (L)", 60_000m, "Trà sữa", "phuc-long-milk-tea.jpg"),
        new("pl-oolong-milk-tea", "Trà Ô Long Sữa (L)", 60_000m, "Trà sữa", "oolong-milk-tea.jpg"),
        new("pl-chocolate-milk-tea", "Trà Sữa Socola (M)", 60_000m, "Trà sữa", "chocolate-milk-tea.jpg"),
        new("pl-black-milk-tea", "Hồng Trà Sữa (L)", 60_000m, "Trà sữa", "black-milk-tea.jpg"),
        new("pl-matcha-milk-tea", "Trà Sữa Matcha (L)", 69_000m, "Trà sữa", "matcha-milk-tea.jpg"),
        new("pl-jasmine-milk-tea", "Trà Sữa Lài (M)", 55_000m, "Trà sữa", "jasmine-milk-tea.jpg"),
        new("pl-longan-lotus-milk-tea", "Trà Sữa Nhãn Sen (M)", 60_000m, "Trà sữa", "longan-lotus-milk-tea.jpg"),
        new("pl-oolong-jasmine-konjac", "Trà Sữa Ô Long Lài Thạch Konjac (L)", 69_000m, "Trà sữa", "oolong-jasmine-konjac-milk-tea.jpg"),
    ];

    private static readonly string[] RetiredSeedIds =
    [
        "coffee-milk", "coffee-black", "bac-xiu", "espresso", "americano", "cappuccino",
        "matcha-latte", "peach-tea", "croissant", "brownie", "cream-puff", "tiramisu",
        "fries", "baguette",
    ];
}
