using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class SqliteProductStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pos-products-" + Guid.NewGuid().ToString("N"));

    public SqliteProductStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task First_load_seeds_the_existing_menu_once()
    {
        var path = Path.Combine(_dir, "test.db3");
        var store = new SqliteProductStore(path);

        var first = await store.AllAsync();
        var second = await new SqliteProductStore(path).AllAsync();

        Assert.Equal(8, first.Count);
        Assert.Equal(first.Count, second.Count);
        Assert.Equal(first.Select(x => x.Id), second.Select(x => x.Id));
    }

    [Fact]
    public async Task Save_updates_every_product_field()
    {
        var store = new SqliteProductStore(Path.Combine(_dir, "test.db3"));
        var product = new Product("custom", "Món cũ", 10_000m, "Cũ", null, true, false);
        await store.SaveAsync(product);

        await store.SaveAsync(product with
        {
            Name = "Món mới",
            Price = 22_000m,
            Category = "Mới",
            Image = "new.svg",
            IsAvailable = false,
        });

        var saved = (await store.AllAsync()).Single(x => x.Id == "custom");
        Assert.Equal("Món mới", saved.Name);
        Assert.Equal(22_000m, saved.Price);
        Assert.Equal("Mới", saved.Category);
        Assert.Equal("new.svg", saved.Image);
        Assert.False(saved.IsAvailable);
    }

    [Fact]
    public async Task Archive_hides_a_product_from_sales_without_deleting_it()
    {
        var store = new SqliteProductStore(Path.Combine(_dir, "test.db3"));
        var product = new Product("archive-me", "Món lưu trữ", 20_000m, "Test");
        await store.SaveAsync(product);

        await store.ArchiveAsync(product.Id);

        Assert.DoesNotContain(await store.SellableAsync(), x => x.Id == product.Id);
        Assert.Contains(await store.AllAsync(), x => x.Id == product.Id && x.IsArchived);
    }
}
