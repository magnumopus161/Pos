using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;

namespace Pos.Uno.Services;

public enum PosAppRole { Local, LanServer, LanClient }

public interface IPosAppRuntime
{
    PosAppRole Role { get; }
    void Start();
}

internal sealed class UnoLocalPosAppRuntime(
    BackupScheduler backupScheduler,
    UnoSelfOrderLanHost selfOrderLanHost,
    CloudSyncCoordinator cloudSync) : IPosAppRuntime
{
    public PosAppRole Role => PosAppRole.Local;

    public void Start()
    {
        _ = selfOrderLanHost.StartAsync();
        cloudSync.Start();
        GC.KeepAlive(backupScheduler);
    }
}

internal sealed class UnoLanServerPosAppRuntime(
    BackupScheduler backupScheduler,
    UnoSelfOrderLanHost selfOrderLanHost,
    CloudSyncCoordinator cloudSync,
    LanServerStartupState startup) : IPosAppRuntime
{
    public PosAppRole Role => PosAppRole.LanServer;

    public void Start()
    {
        _ = selfOrderLanHost.StartAsync();
        cloudSync.Start();
        GC.KeepAlive(backupScheduler);
        _ = startup.StartAsync();
    }

    internal static IPaymentProvider? ResolveQrProvider(IServiceProvider services)
    {
        try
        {
            var settings = services.GetRequiredService<ISettingsStore>().GetPaymentSettingsAsync().GetAwaiter().GetResult();
            return services.GetRequiredService<IPaymentProviderRegistry>().ResolveQr(settings);
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static IPaymentProvider? ResolveEdcProvider(IServiceProvider services)
    {
        try
        {
            var settings = services.GetRequiredService<ISettingsStore>().GetPaymentSettingsAsync().GetAwaiter().GetResult();
            return services.GetRequiredService<IPaymentProviderRegistry>().ResolveEdc(settings);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static T? WithProviders<T>(IServiceProvider services, Func<IPaymentProvider?, IPaymentProvider?, T> build)
        where T : class
    {
        var qr = ResolveQrProvider(services);
        var edc = ResolveEdcProvider(services);
        return qr is null && edc is null ? null : build(qr, edc);
    }

    internal static LanSessionQrCreation? SessionQr(IServiceProvider services) =>
        WithProviders(services, (qr, edc) =>
            new LanSessionQrCreation(services.GetRequiredService<SqliteOrderStore>(), qr, edc));

    internal static LanSessionQrSettlement? SessionQrSettlement(IServiceProvider services) =>
        WithProviders(services, (qr, edc) =>
            new LanSessionQrSettlement(services.GetRequiredService<SqliteOrderStore>(), qr, edc));
}

internal sealed class UnoLanClientPosAppRuntime : IPosAppRuntime
{
    public PosAppRole Role => PosAppRole.LanClient;
    public void Start() { }
}
