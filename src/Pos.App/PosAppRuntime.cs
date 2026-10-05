using Pos.Core;

namespace Pos.App;

public enum PosAppRole { Local, LanServer, LanClient }

public interface IPosAppRuntime
{
    PosAppRole Role { get; }
    void Start();
}

internal sealed class LocalPosAppRuntime(
    BackupScheduler backupScheduler,
    SelfOrderLanHost selfOrderLanHost,
    CloudSyncCoordinator cloudSync) : IPosAppRuntime
{
    public PosAppRole Role => PosAppRole.Local;

    public void Start()
    {
        _ = selfOrderLanHost.StartAsync();
        cloudSync.Start();
        GC.KeepAlive(backupScheduler); // Scheduler lifetime is owned by DI.
    }
}

internal sealed class LanClientPosAppRuntime : IPosAppRuntime
{
    public PosAppRole Role => PosAppRole.LanClient;
    public void Start() { }
}
