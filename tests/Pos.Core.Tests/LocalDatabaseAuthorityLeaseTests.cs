using Pos.Data;

namespace Pos.Core.Tests;

public sealed class LocalDatabaseAuthorityLeaseTests
{
    [Fact]
    public void Same_directory_fails_closed_until_first_holder_releases()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-authority-tests", Guid.NewGuid().ToString("N"));
        var data = Path.Combine(root, "POS");
        try
        {
            using (LocalDatabaseAuthorityLease.Acquire(data))
            {
                Assert.Throws<InvalidOperationException>(() => LocalDatabaseAuthorityLease.Acquire(data));
                Assert.Throws<InvalidOperationException>(() => LocalDatabaseAuthorityLease.Acquire(
                    Path.Combine(root, "subdir", "..", "POS")));
                Assert.True(File.Exists(data + ".authority.lock"));
                Assert.False(Directory.Exists(data)); // acquisition does not create a POS database
            }
            using (LocalDatabaseAuthorityLease.Acquire(data)) { }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void Separate_data_directories_have_independent_local_locks()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-authority-tests", Guid.NewGuid().ToString("N"));
        try
        {
            using (LocalDatabaseAuthorityLease.Acquire(Path.Combine(root, "shop-a")))
            using (LocalDatabaseAuthorityLease.Acquire(Path.Combine(root, "shop-b")))
            {
                Assert.True(File.Exists(Path.Combine(root, "shop-a.authority.lock")));
                Assert.True(File.Exists(Path.Combine(root, "shop-b.authority.lock")));
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
