using Pos.Core;

#if DEBUG
namespace Pos.App;

internal sealed class E2eStartupOptions
{
    private bool _applied;

    public bool Enabled { get; }
    public string Mode { get; }
    public string Route { get; }
    public string? Dialog { get; }
    public bool Applied => _applied;

    public E2eStartupOptions()
    {
        var args = Environment.GetCommandLineArgs();
        Enabled = args.Any(argument => argument.Equals("--e2e-bootstrap", StringComparison.OrdinalIgnoreCase));
        Mode = Read(args, "--e2e-mode=") ?? "open-shift";
        Route = Read(args, "--e2e-route=") ?? "/";
        Dialog = Read(args, "--e2e-dialog=");
        if (Enabled)
        {
            try { Microsoft.Maui.Storage.Preferences.Default.Remove("pos.remembered-username"); }
            catch { }
        }
    }

    public async Task ApplyAsync(AuthSession auth)
    {
        if (!Enabled || _applied) return;
        _applied = true;

        if (await auth.NeedsSetupAsync())
        {
            await auth.SetupAdministratorAsync("Quản trị E2E", "admin-e2e", "E2e-secure-123!");
        }

        if (Mode is "authenticated" or "open-shift")
        {
            await auth.LoginAsync("admin-e2e", "E2e-secure-123!");
        }

        if (Mode == "open-shift")
        {
            await auth.OpenShiftAsync(WorkShift.Morning, 1_000_000);
        }
    }

    private static string? Read(string[] args, string prefix)
    {
        var value = args.FirstOrDefault(argument => argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        return value?[prefix.Length..].Trim('"');
    }
}
#else
namespace Pos.App;

internal sealed class E2eStartupOptions
{
    public bool Enabled => false;
    public string Mode => "none";
    public string Route => "/";
    public string? Dialog => null;
    public bool Applied => true;
    public Task ApplyAsync(AuthSession auth) => Task.CompletedTask;
}
#endif
