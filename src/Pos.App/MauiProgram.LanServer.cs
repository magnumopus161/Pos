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
            preparedDeposit: sp.GetRequiredService<SqliteOrderStore>()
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
    public PosAppRole Role => PosAppRole.LanServer;

    public void Start()
    {
        _ = selfOrderLanHost.StartAsync();
        cloudSync.Start();
        GC.KeepAlive(backupScheduler);
        server.StartAsync().GetAwaiter().GetResult();
    }
}
