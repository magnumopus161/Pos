using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;
using System.Text.RegularExpressions;

namespace Pos.App.Tests;

public sealed class LanDeploymentRoleTests
{
    [Theory]
    [InlineData("Local", true)]
    [InlineData("LanServer", false)]
    [InlineData("LanClient", false)]
    [InlineData("Unknown", false)]
    public async Task Build_role_gate_fails_closed_until_composition_exists(string role, bool allowed)
    {
        var root = FindRepositoryRoot();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                ArgumentList =
                {
                    "msbuild", "src/Pos.App/Pos.App.csproj", "-t:ValidatePosDeploymentRole",
                    "-p:TargetFramework=net10.0-windows10.0.19041.0", $"-p:PosDeploymentRole={role}", "-v:q"
                }
            }
        };
        process.Start();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"MSBuild role check timed out for {role}.");
        }
        var diagnostic = await output + await error;
        Assert.Equal(allowed, process.ExitCode == 0);
        if (!allowed) Assert.Contains(role == "Unknown" ? "Invalid PosDeploymentRole" : "LAN Server/Client composition is not implemented", diagnostic);
    }

    [Fact]
    public void Maui_bootstrap_keeps_authority_registration_in_a_separate_local_composition()
    {
        var root = Path.Combine(FindRepositoryRoot(), "src", "Pos.App");
        var bootstrap = File.ReadAllText(Path.Combine(root, "MauiProgram.cs"));
        var local = File.ReadAllText(Path.Combine(root, "MauiProgram.LocalAuthority.cs"));
        Assert.Contains("var authorityLease = RegisterLocalAuthority(builder);", bootstrap);
        Assert.Contains("authorityLease.Dispose();", bootstrap);
        Assert.DoesNotContain("LocalDatabaseAuthorityLease.Acquire", bootstrap);
        Assert.DoesNotContain("ApplyPendingRestore", bootstrap);
        Assert.DoesNotContain("new Sqlite", bootstrap);
        Assert.Contains("LocalDatabaseAuthorityLease.Acquire", local);
        Assert.Contains("catch", local);
        Assert.Contains("authorityLease.Dispose();", local);
        Assert.Contains("ApplyPendingRestore", local);
        Assert.Contains("SqliteOrderStore", local);
        Assert.Contains("WindowsProtectedCredentialStore", local);
    }

    [Fact]
    public void Router_and_navigation_depend_only_on_read_only_license_contract()
    {
        var app = Path.Combine(FindRepositoryRoot(), "src", "Pos.App");
        foreach (var relative in new[] { "Components/AppRouteView.razor", "Components/Layout/NavMenu.razor" })
        {
            var source = File.ReadAllText(Path.Combine(app, relative));
            Assert.DoesNotContain("LocalDistributionService", source);
            Assert.Contains("ILicenseStatusSource", source);
            Assert.Contains("GetLicenseStatusAsync", source);
        }
        var contract = typeof(ILicenseStatusSource);
        Assert.DoesNotContain(contract.GetMethods(), method => method.Name.Contains("Import") || method.Name.Contains("Settings"));
        Assert.Contains("AddSingleton<ILicenseStatusSource>", File.ReadAllText(Path.Combine(app, "MauiProgram.LocalAuthority.cs")));
    }

    [Fact]
    public void Lan_work_tracker_classifies_every_pos_page_route()
    {
        var root = FindRepositoryRoot();
        var tracker = File.ReadAllText(Path.Combine(root, "_bmad-output", "specs", "spec-pos-lan-multidevice", "WORK-TRACKER.md"));
        var pages = Path.Combine(root, "src", "Pos.App", "Components", "Pages");
        var routes = Directory.GetFiles(pages, "*.razor", SearchOption.AllDirectories)
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), "(?m)^@page\\s+\"([^\"]+)\"")
                .Select(match => (Route: match.Groups[1].Value, File: path)))
            .ToArray();
        Assert.NotEmpty(routes);
        foreach (var (route, file) in routes)
            Assert.True(tracker.Contains('`' + route + '`', StringComparison.Ordinal),
                $"LAN inventory is missing {route} ({file})");
    }

    [Fact]
    public void Lan_inventory_requires_an_explicit_permission_on_each_operational_page()
    {
        var pages = Path.Combine(FindRepositoryRoot(), "src", "Pos.App", "Components", "Pages");
        // Authentication and recovery shell routes intentionally use AppRouteView's special checks.
        var shell = new HashSet<string>(StringComparer.Ordinal)
        {
            "/setup", "/login", "/logout", "/open-shift", "/access-denied", "/not-found"
        };
        foreach (var file in Directory.GetFiles(pages, "*.razor", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);
            foreach (Match route in Regex.Matches(source, "(?m)^@page\\s+\"([^\"]+)\""))
            {
                if (shell.Contains(route.Groups[1].Value)) continue;
                Assert.True(source.Contains("@attribute [RequirePermission(", StringComparison.Ordinal) ||
                    source.Contains("@attribute [RequireAnyPermission(", StringComparison.Ordinal),
                    $"Operational LAN inventory route {route.Groups[1].Value} lacks an explicit permission ({file}).");
            }
        }
    }

    [Fact]
    public void Lan_inventory_navigation_links_have_declared_page_routes()
    {
        var app = Path.Combine(FindRepositoryRoot(), "src", "Pos.App", "Components");
        var pages = Path.Combine(app, "Pages");
        var declaredRoutes = Directory.GetFiles(pages, "*.razor", SearchOption.AllDirectories)
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), "(?m)^@page\\s+\"([^\"]+)\"")
                .Select(match => match.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);
        var navigation = File.ReadAllText(Path.Combine(app, "Layout", "NavMenu.razor"));
        var links = Regex.Matches(navigation, "(?m)^\\s*new\\(\"[^\"]+\",\\s*\"[^\"]+\",\\s*\"([^\"]+)\"")
            .Select(match => match.Groups[1].Value).ToArray();
        Assert.NotEmpty(links);
        foreach (var link in links)
            Assert.Contains(link, declaredRoutes);
    }

    [Fact]
    public void Lan_inventory_navigation_permissions_match_page_requirements()
    {
        var app = Path.Combine(FindRepositoryRoot(), "src", "Pos.App", "Components");
        var pages = Directory.GetFiles(Path.Combine(app, "Pages"), "*.razor", SearchOption.AllDirectories)
            .Select(path => File.ReadAllText(path))
            .SelectMany(source => Regex.Matches(source, "(?m)^@page\\s+\"([^\"]+)\"")
                .Select(match => (Route: match.Groups[1].Value, Source: source)))
            .ToDictionary(entry => entry.Route, entry => entry.Source, StringComparer.Ordinal);
        var navigation = File.ReadAllText(Path.Combine(app, "Layout", "NavMenu.razor"));
        var items = Regex.Matches(navigation,
            "(?m)^\\s*new\\(\"[^\"]+\",\\s*\"[^\"]+\",\\s*\"([^\"]+)\",[^\\r\\n]*?PosPermission\\.(\\w+)\\)");
        Assert.NotEmpty(items);
        foreach (Match item in items)
        {
            var route = item.Groups[1].Value;
            var permission = item.Groups[2].Value;
            Assert.True(pages[route].Contains($"PosPermission.{permission}", StringComparison.Ordinal),
                $"Navigation grants {permission} for {route}, but the page does not declare it; review route and menu together.");
        }
    }

    [Fact]
    public void Lan_route_inventory_classifies_every_paid_module_or_baseline_exception()
    {
        var root = FindRepositoryRoot();
        var pages = Path.Combine(root, "src", "Pos.App", "Components", "Pages");
        // Recovery/financial safety are not upsold modules; server/client availability and
        // permission are separate from this paid-module classification.
        var baseline = new HashSet<string>(StringComparer.Ordinal)
        {
            "/access-denied", "/cash-ledger", "/checkout", "/close-shift",
            "/data-onboarding", "/store-setup", "/data-protection", "/einvoices",
            "/financial-corrections", "/hardware-support", "/login", "/logout",
            "/not-found", "/open-shift", "/payment-reconciliation", "/settings", "/setup",
            "/support", "/users"
        };
        var routes = Directory.GetFiles(pages, "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), "(?m)^@page\\s+\"([^\"]+)\"")
                .Select(match => match.Groups[1].Value)).ToArray();
        Assert.NotEmpty(routes);
        foreach (var route in routes)
            Assert.True(SubscriptionAccess.RequiredModuleForPath(route) is not null || baseline.Contains(route),
                $"LAN route {route} has neither a paid-module mapping nor a reviewed baseline exception.");
        foreach (var route in baseline)
        {
            Assert.Contains(route, routes);
            Assert.Null(SubscriptionAccess.RequiredModuleForPath(route));
        }
    }

    [Fact]
    public void Lan_authority_adr_inventories_every_authorized_core_wrapper()
    {
        var root = FindRepositoryRoot();
        var core = Path.Combine(root, "src", "Pos.Core");
        var adr = File.ReadAllText(Path.Combine(root, "_bmad-output", "specs", "spec-pos-lan-multidevice", "ADR-001-AUTHORITY-AND-CONTRACT.md"));
        var wrappers = Directory.GetFiles(core, "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"\bpublic\s+sealed\s+class\s+(Authorized\w+)")
                .Select(match => match.Groups[1].Value))
            .Distinct(StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(wrappers);
        foreach (var wrapper in wrappers)
            Assert.Contains('`' + wrapper + '`', adr);
    }

    [Fact]
    public void Client_registration_boundary_rejects_local_sqlite_and_hidden_store_factories()
    {
        var registrations = new ServiceCollection();
        registrations.AddSingleton<IOrderStore, SqliteOrderStore>();
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<LocalDataProtectionService>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<IOrderStore>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<ISettingsStore>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<LocalDatabaseAuthorityLease>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<IEnumerable<SqliteOrderStore>>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<IEnumerable<IDataProtectionService>>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<Func<IOrderStore>>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<Cart>();
        LanClientServiceBoundary.Validate(registrations);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "Pos.App", "Pos.App.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("POS repository root not found.");
    }
}
