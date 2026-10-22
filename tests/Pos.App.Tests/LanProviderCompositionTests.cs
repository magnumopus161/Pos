using Microsoft.Extensions.DependencyInjection;
using Pos.App;
using Pos.Core;
using Pos.Data;

namespace Pos.App.Tests;

public sealed class LanProviderCompositionTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Composition_mounts_each_configured_adapter_without_borrowing_the_other(bool qr, bool edc)
    {
        var registry = new Registry(qr, edc);
        var services = new ServiceCollection()
            .AddSingleton<ISettingsStore>(new SqliteSettingsStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db3")))
            .AddSingleton<IPaymentProviderRegistry>(registry)
            .AddSingleton(new SqliteOrderStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db3")))
            .BuildServiceProvider();
        using (services)
        {
            var creation = LanServerPosAppRuntime.SessionQr(services);
            var settlement = LanServerPosAppRuntime.SessionQrSettlement(services);
            Assert.Equal(qr || edc, creation is not null);
            Assert.Equal(qr || edc, settlement is not null);
            if (creation is not null)
            {
                Assert.Equal(qr, creation.CanCreateQr);
                Assert.Equal(edc, creation.CanAdvanceEdc);
            }
        }
    }

    [Fact]
    public async Task Synthetic_provider_preserves_each_amount_and_refuses_unknown_references()
    {
        var provider = E2eLanSyntheticProviders.Qr();
        var first = await provider.CreateAsync(Request(10_000m));
        var second = await provider.CreateAsync(Request(20_000m));
        Assert.NotEqual(first.ProviderReference, second.ProviderReference);
        Assert.Equal(10_000m, (await provider.GetStatusAsync(first.ProviderReference!)).Amount);
        Assert.Equal(20_000m, (await provider.GetStatusAsync(second.ProviderReference!)).Amount);
        Assert.NotEqual(PaymentAttemptStatus.Succeeded, (await provider.GetStatusAsync("unknown")).Status);
    }

    private static PaymentProviderRequest Request(decimal amount) => new("E2E", amount, "VND", Guid.NewGuid().ToString("N"));

    private sealed class Registry(bool qr, bool edc) : IPaymentProviderRegistry
    {
        public IPaymentProvider? ResolveQr(PaymentSettings settings) => qr ? E2eLanSyntheticProviders.Qr() : null;
        public IPaymentProvider? ResolveEdc(PaymentSettings settings) => edc ? E2eLanSyntheticProviders.Edc() : null;
    }
}
