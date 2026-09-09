using System.Text.Json;
using Pos.Data;

namespace Pos.App;

/// <summary>
/// Candidate-bound startup evidence written only after routing has successfully opened the authentication database.
/// It contains no shop data or credentials.
/// </summary>
public sealed class StartupReadinessMarker(string dataDirectory, string version, int build)
{
    public const string FileName = "runtime-ready.json";
    private readonly string _path = Path.Combine(dataDirectory, FileName);
    private int _written;

    public void MarkReady()
    {
        if (Interlocked.Exchange(ref _written, 1) != 0) return;
        try
        {
            var payload = JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                applicationVersion = version,
                build,
                databaseSchemaVersion = LocalDataProtectionService.CurrentSchemaVersion,
                readyAt = DateTimeOffset.UtcNow.ToString("O")
            });
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, payload);
            File.Move(temporary, _path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Interlocked.Exchange(ref _written, 0);
        }
    }
}
