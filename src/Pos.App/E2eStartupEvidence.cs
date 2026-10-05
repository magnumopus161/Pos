#if DEBUG
namespace Pos.App;

/// <summary>Redacted diagnostics for disposable native E2E launches only.</summary>
internal static class E2eStartupEvidence
{
    internal const string FileName = "e2e-startup-failure.txt";

    internal static bool TryRecord(IReadOnlyList<string> arguments, Exception error)
    {
        if (!arguments.Contains("--e2e-bootstrap", StringComparer.OrdinalIgnoreCase)) return false;
        var data = arguments.FirstOrDefault(value => value.StartsWith("--e2e-data=", StringComparison.OrdinalIgnoreCase))?["--e2e-data=".Length..];
        if (string.IsNullOrWhiteSpace(data) || !Path.IsPathFullyQualified(data)) return false;
        try
        {
            var frames = new List<string>
            {
                $"Runtime={Environment.Version}; Crypto={typeof(System.Security.Cryptography.X509Certificates.X509CertificateLoader).Assembly.FullName}"
            };
            for (Exception? current = error; current is not null; current = current.InnerException)
                frames.Add($"{current.GetType().FullName} HResult=0x{current.HResult:X8}\n{new System.Diagnostics.StackTrace(current, fNeedFileInfo: false)}");
            // Never serialize messages, Data, provider payloads, credentials or local variables.
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, FileName), string.Join("\n", frames));
            return true;
        }
        catch
        {
            // Diagnostics cannot swallow, replace or otherwise alter the original native failure.
            return false;
        }
    }
}
#endif
