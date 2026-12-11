using Pos.Core;

namespace Pos.Uno.Presentation;

internal static class PosExportHelper
{
    public static async Task<string> SaveCsvAsync(IPosAppEnvironment environment, string fileName, string content)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var exportsDir = Path.Combine(environment.AppDataDirectory, "exports");
        Directory.CreateDirectory(exportsDir);
        var path = Path.Combine(exportsDir, fileName);
        await File.WriteAllTextAsync(path, content, System.Text.Encoding.UTF8);
        return path;
    }
}
