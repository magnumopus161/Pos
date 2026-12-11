using Pos.Core;

namespace Pos.Uno.Services;

public sealed class BackupScheduler : IDisposable
{
    private readonly IDataProtectionService _service;
    private readonly Timer _timer;
    private int _running;

    public BackupScheduler(IDataProtectionService service)
    {
        _service = service;
        _timer = new Timer(Run, null, TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(15));
    }

    private async void Run(object? state)
    {
        if (Interlocked.Exchange(ref _running, 1) != 0) return;
        try { await _service.RunScheduledBackupIfDueAsync().ConfigureAwait(false); }
        catch { /* service persists a safe actionable error for the UI */ }
        finally { Volatile.Write(ref _running, 0); }
    }

    public void Dispose() => _timer.Dispose();
}
