namespace Pos.Data;

/// <summary>
/// Prevents two local POS processes from opening the same SQLite data directory.
/// This is a same-filesystem guard, NOT a distributed shop/server lease or handover protocol.
/// The lock file is outside the data directory so backups do not capture a live lock.
/// </summary>
public sealed class LocalDatabaseAuthorityLease : IDisposable
{
    private readonly FileStream _stream;
    private bool _disposed;

    private LocalDatabaseAuthorityLease(FileStream stream) => _stream = stream;

    public static LocalDatabaseAuthorityLease Acquire(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("Data directory is required.", nameof(dataDirectory));
        var full = Path.GetFullPath(dataDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parent = Path.GetDirectoryName(full) ?? throw new ArgumentException("Data directory must have a parent.", nameof(dataDirectory));
        Directory.CreateDirectory(parent);
        var lockPath = full + ".authority.lock";
        try
        {
            // Do not delete this file on dispose: unlinking a held lock can allow a third
            // process to create a different inode and acquire an independent lock on Unix.
            return new LocalDatabaseAuthorityLease(new FileStream(lockPath, FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None));
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException("Thư mục dữ liệu POS đang được một tiến trình khác sử dụng; không mở SQLite lần hai.", ex);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stream.Dispose();
    }
}
