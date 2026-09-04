namespace Pos.Core;

public sealed record Product
{
    public Product(string name, decimal price, string category, string? image = null)
        : this(Guid.NewGuid().ToString("N"), name, price, category, image, true, false) { }

    public Product(
        string id,
        string name,
        decimal price,
        string category,
        string? image = null,
        bool isAvailable = true,
        bool isArchived = false)
    {
        Id = id;
        Name = name;
        Price = price;
        Category = category;
        Image = image;
        IsAvailable = isAvailable;
        IsArchived = isArchived;
    }

    public string Id { get; init; }
    public string Name { get; init; }
    public decimal Price { get; init; }
    public string Category { get; init; }
    public string? Image { get; init; }
    public bool IsAvailable { get; init; }
    public bool IsArchived { get; init; }
}

public interface IProductStore
{
    Task<IReadOnlyList<Product>> AllAsync();
    Task<IReadOnlyList<Product>> SellableAsync();
    Task SaveAsync(Product product);
    Task ArchiveAsync(string id);
}

public interface ISettingsStore
{
    Task<decimal> GetVatRateAsync();
    Task SetVatRateAsync(decimal rate);
}
