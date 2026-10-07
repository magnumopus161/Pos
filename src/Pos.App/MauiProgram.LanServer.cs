using Pos.Core;
using Pos.Data;

namespace Pos.App;

public static partial class MauiProgram
{
    private static void RegisterLanServer(MauiAppBuilder builder)
    {
        var dataDirectory = ResolveDataDirectory();
        var databasePath = Path.Combine(dataDirectory, "pos.db3");
        builder.Services.AddSingleton<ILanTableCommandStore>(_ => new SqliteLanTableCommandStore(databasePath));
        builder.Services.AddSingleton<ILanTableReservationStore>(_ => new SqliteLanTableReservationStore(databasePath));
        builder.Services.AddSingleton<ILanBillEventJournal>(_ => new SqliteLanBillEventJournal(databasePath));
        builder.Services.AddSingleton<SqliteLanWorkspaceStore>(_ => new SqliteLanWorkspaceStore(databasePath));
        builder.Services.AddSingleton<ILanWorkspaceSnapshotStore>(sp => sp.GetRequiredService<SqliteLanWorkspaceStore>());
        builder.Services.AddSingleton<ILanWorkspaceEventJournal>(sp => sp.GetRequiredService<SqliteLanWorkspaceStore>());
        builder.Services.AddSingleton<LanSessionRegistry>(sp => new LanSessionRegistry(
            sp.GetRequiredService<IUserStore>(),
            sp.GetRequiredService<IWorkSessionStore>(),
            sp.GetRequiredService<IPasswordHasher>()));
        // HTTP handlers authorize the remote actor on each request; never bind their reads
        // to Authorized* wrappers that consult the Server UI's process-local AuthSession.
        builder.Services.AddSingleton<ILanSalesCatalogReader>(sp => new SqliteLanSalesCatalogReader(
            databasePath, sp.GetRequiredService<SqliteProductStore>(),
            sp.GetRequiredService<SqliteCategoryStore>(),
            sp.GetRequiredService<SqliteOptionGroupStore>(),
            sp.GetRequiredService<SqliteProductOptionAssignmentStore>(),
            sp.GetRequiredService<SqliteComboStore>(),
            sp.GetRequiredService<SqliteSettingsStore>()));
        builder.Services.AddSingleton(sp => new LanServerHost(
            sp.GetRequiredService<LanSessionRegistry>(),
            sp.GetRequiredService<ILicenseStatusSource>(),
            dataDirectory,
            Environment.GetCommandLineArgs(),
            sp.GetRequiredService<SqliteDiningTableStore>(),
            sp.GetRequiredService<SqliteProductStore>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<ILanBillEventJournal>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<SqliteOrderStore>(),
            sp.GetRequiredService<ILanTableCommandStore>(),
            sp.GetRequiredService<ILanWorkspaceSnapshotStore>(),
            sp.GetRequiredService<ILanWorkspaceEventJournal>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<ILanTableReservationStore>(),
            salesCatalog: sp.GetRequiredService<ILanSalesCatalogReader>(),
            draftBills: sp.GetRequiredService<SqliteOpenBillStore>(),
            checkoutPreparation: sp.GetRequiredService<SqliteOpenBillStore>(),
            preparedSettlement: sp.GetRequiredService<SqliteOrderStore>(),
            preparedDeposit: sp.GetRequiredService<SqliteOrderStore>(),
            // Production QR: the Server mounts the session-QR routes only when its own settings resolve a provider, so a
            // shop without PayOS credentials simply has no QR route instead of a fake one. The provider is resolved once
            // at startup from the persisted settings, so changing QR/PayOS settings requires a Server restart.
            sessionQr: LanServerPosAppRuntime.SessionQr(sp),
            sessionQrSettlement: LanServerPosAppRuntime.SessionQrSettlement(sp)
#if DEBUG
            , qrPayments: E2eLanQrSettlement.IsEnabled(Environment.GetCommandLineArgs())
                ? sp.GetRequiredService<SqliteOrderStore>() : null
#endif
            ).WithSharedServices(sp.GetRequiredService<LanRemoteServiceDispatcher>()));
        // Shared remote service layer: Client pages call the same contracts; the Server runs its own
        // registered services (with their Authorized* wrappers) for the bearer's actor on every call.
        builder.Services.AddSingleton<ILanRemoteSessionService>(sp => new LanRemoteSessionService(sp.GetRequiredService<AuthSession>()));
        builder.Services.AddSingleton(sp => new LanRemoteServiceDispatcher(sp.GetService));
#if ANDROID
        builder.Services.AddSingleton(sp => new LanServerStartupState(sp.GetRequiredService<LanServerHost>, async () =>
        {
            var session = sp.GetRequiredService<IPosSession>();
            await session.RefreshAsync().ConfigureAwait(false);
            return session.IsAuthenticated && session.HasPermission(PosPermission.SettingsManage);
        }));
        builder.Services.AddSingleton<ILanServerInfo>(sp => sp.GetRequiredService<LanServerStartupState>());
        builder.Services.AddSingleton<IPosAppRuntime>(sp => new AndroidLanServerPosAppRuntime(
            sp.GetRequiredService<BackupScheduler>(),
            sp.GetRequiredService<SelfOrderLanHost>(),
            sp.GetRequiredService<CloudSyncCoordinator>(),
            sp.GetRequiredService<LanServerStartupState>()));
#else
        builder.Services.AddSingleton<ILanServerInfo>(sp => sp.GetRequiredService<LanServerHost>());
        builder.Services.AddSingleton<IPosAppRuntime>(sp => new LanServerPosAppRuntime(
            sp.GetRequiredService<BackupScheduler>(),
            sp.GetRequiredService<SelfOrderLanHost>(),
            sp.GetRequiredService<CloudSyncCoordinator>(),
            sp.GetRequiredService<LanServerHost>()));
#endif
    }
}

#if ANDROID
internal sealed class AndroidLanServerPosAppRuntime(
    BackupScheduler backupScheduler,
    SelfOrderLanHost selfOrderLanHost,
    CloudSyncCoordinator cloudSync,
    LanServerStartupState startup) : IPosAppRuntime
{
    public PosAppRole Role => PosAppRole.LanServer;

    public void Start()
    {
        _ = selfOrderLanHost.StartAsync();
        cloudSync.Start();
        GC.KeepAlive(backupScheduler);
        _ = startup.StartAsync(); // Observes all failures; no UI-thread blocking or false readiness.
    }
}
#endif

internal sealed class LanServerPosAppRuntime(
    BackupScheduler backupScheduler,
    SelfOrderLanHost selfOrderLanHost,
    CloudSyncCoordinator cloudSync,
    LanServerHost server) : IPosAppRuntime
{
    /// <summary>
    /// The Server's own QR provider, or null when the shop has no usable PayOS configuration. Null is deliberate: the
    /// host then mounts no QR route at all, so the Client is told the capability is absent instead of being handed a
    /// QR that no provider ever created.
    /// </summary>
    internal static IPaymentProvider? ResolveQrProvider(IServiceProvider services)
    {
#if DEBUG
        // The disposable E2E bootstrap mounts a synthetic transfer adapter instead of a real merchant account.
        if (E2eLanSyntheticProviders.IsEnabled(Environment.GetCommandLineArgs())) return E2eLanSyntheticProviders.Qr();
#endif
        try
        {
            var settings = services.GetRequiredService<ISettingsStore>().GetPaymentSettingsAsync().GetAwaiter().GetResult();
            return services.GetRequiredService<IPaymentProviderRegistry>().ResolveQr(settings);
        }
        catch (Exception)
        {
            // Unreadable or invalid settings mean no provider: the capability stays absent and the routes stay unmounted.
            return null;
        }
    }

    /// <summary>The Server's own integrated-terminal adapter, or null when none is configured.</summary>
    internal static IPaymentProvider? ResolveEdcProvider(IServiceProvider services)
    {
#if DEBUG
        if (E2eLanSyntheticProviders.IsEnabled(Environment.GetCommandLineArgs())) return E2eLanSyntheticProviders.Edc();
#endif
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
        // Nothing configured at all: mount no provider route, so the Client is told the capability is absent.
        return qr is null && edc is null ? null : build(qr, edc);
    }
    internal static LanSessionQrCreation? SessionQr(IServiceProvider services) =>
        ResolveQrProvider(services) is { } provider
            ? new LanSessionQrCreation(services.GetRequiredService<SqliteOrderStore>(), provider) : null;

    internal static LanSessionQrSettlement? SessionQrSettlement(IServiceProvider services) =>
        ResolveQrProvider(services) is { } provider
            ? new LanSessionQrSettlement(services.GetRequiredService<SqliteOrderStore>(), provider) : null;

    public PosAppRole Role => PosAppRole.LanServer;

    public void Start()
    {
        _ = selfOrderLanHost.StartAsync();
        cloudSync.Start();
        GC.KeepAlive(backupScheduler);
        server.StartAsync().GetAwaiter().GetResult();
    }
}
