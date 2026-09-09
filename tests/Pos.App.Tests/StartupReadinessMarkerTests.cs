using System.Text.Json;
using Pos.App;
using Pos.Data;

namespace Pos.App.Tests;

public sealed class StartupReadinessMarkerTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "pos-startup-ready-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Marker_is_written_after_startup_once_with_version_build_and_schema()
    {
        Directory.CreateDirectory(_directory);
        var marker = new StartupReadinessMarker(_directory, "2.4.6", 8);

        marker.MarkReady();

        var path = Path.Combine(_directory, StartupReadinessMarker.FileName);
        using var payload = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(1, payload.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("2.4.6", payload.RootElement.GetProperty("applicationVersion").GetString());
        Assert.Equal(8, payload.RootElement.GetProperty("build").GetInt32());
        Assert.Equal(LocalDataProtectionService.CurrentSchemaVersion,
            payload.RootElement.GetProperty("databaseSchemaVersion").GetInt32());
        Assert.True(DateTimeOffset.TryParse(payload.RootElement.GetProperty("readyAt").GetString(), out _));

        var first = File.ReadAllText(path);
        marker.MarkReady();
        Assert.Equal(first, File.ReadAllText(path));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
