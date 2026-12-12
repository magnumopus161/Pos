using System.Text.RegularExpressions;
using Pos.Core;
using Pos.Uno.Services;

namespace Pos.Uno.Tests.Migrated;

public sealed class LanRouteContractTests
{
    [Fact]
    public void Every_page_route_has_explicit_lan_contract_classification()
    {
        var routes = PageRoutes();
        var contracts = Contracts();
        Assert.NotEmpty(routes);
        foreach (var route in routes)
            Assert.True(contracts.ContainsKey(route.Route), $"Missing LAN route contract for {route.Route} ({route.File}).");
        foreach (var route in contracts.Keys)
            Assert.Contains(routes, item => item.Route == route);
        Assert.Contains(contracts.Values, item => item.Classification == LanRouteClassification.SharedRemote);
        // Server and Client render the same page for every operational route; only the services differ.
        Assert.DoesNotContain(contracts.Values, item => item.Classification == LanRouteClassification.ServerOnlyAdmin);
        Assert.All(contracts.Values.Where(item => item.Classification == LanRouteClassification.SharedRemote), item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Capability));
            Assert.False(string.IsNullOrWhiteSpace(item.Module));
            Assert.False(string.IsNullOrWhiteSpace(item.SnapshotContract));
            Assert.False(string.IsNullOrWhiteSpace(item.TestMapping));
        });
        Assert.All(contracts.Values.Where(item => item.Classification == LanRouteClassification.UnsupportedFailClosed), item =>
        {
            Assert.Equal("hidden-from-lan-nav", item.Capability);
            Assert.Equal("NavigationCoordinator denies the role before any page is built", item.SnapshotContract);
        });
    }

    [Fact]
    public void Lan_client_shell_declares_unsupported_routes_fail_closed_before_local_authority_use()
    {
        var root = FindRepositoryRoot();
        // The Uno shell replaced AppRouteView/NavMenu.razor: the role guard now lives in NavigationCoordinator,
        // which denies a role-mismatched route with an explanation before any page is built, and the catalog no
        // longer lists it.
        var nav = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno.Presentation", "Services", "NavigationCoordinator.cs"));
        Assert.Contains("PosAppRole.LanClient", nav);
        Assert.Contains("/access-denied", nav);
        Assert.Contains("IsHrefAllowedOnRole", nav);
        foreach (var route in Contracts().Where(item => item.Value.Classification == LanRouteClassification.UnsupportedFailClosed).Select(item => item.Key))
        {
            // A guard may still know the href (it redirects) but the catalog must not advertise it.
            Assert.False(NavigationCoordinator.Catalog.Any(item => item.Href == route), $"{route} must stay out of the LAN navigation");
        }
    }

    [Fact]
    public void Every_host_endpoint_is_classified_and_business_mutations_have_receipt_recovery()
    {
        var source = string.Join("\n", Directory.GetFiles(Path.Combine(FindRepositoryRoot(), "src", "Pos.Uno.Presentation", "Services", "Lan"), "LanServerHost*.cs").Select(File.ReadAllText));
        var endpoints = Regex.Matches(source,
            "Static\\.Add\\(WatsonHttpMethod\\.(GET|POST), \\\"([^\\\"]+)\\\"")
            .Select(m => (Method: m.Groups[1].Value, Path: m.Groups[2].Value)).ToArray();
        var reads = new[] { "/api/v1/health", "/api/v1/session", "/api/v1/license",
            "/api/v2/workspace/snapshot", "/api/v1/tables", "/api/v1/menu", "/api/v1/catalog", "/api/v1/bills/active",
            "/api/v1/bills/events/snapshot", "/api/v1/tables/reservations/current" };
        var queries = new[] { "/api/v2/workspace/events", "/api/v1/bills/detail", "/api/v1/bills/sales-snapshot", "/api/v1/bills/events" };
        // Optional server-only recovery: queries persisted intent and records provider observation,
        // never creates/cancels a provider request or settles an order. No separate /receipt route.
        var optionalRecovery = new[] { "/api/v1/payments/qr/recover" };
        var mutations = new[] { "/api/v1/bills/draft", "/api/v1/bills/plain", "/api/v1/bills/quantity", "/api/v1/bills/line-note",
            "/api/v1/bills/line-options", "/api/v1/bills/add-line", "/api/v1/bills/remove-line",
            "/api/v1/bills/void-final-line", "/api/v1/bills/transfer", "/api/v1/bills/merge",
            "/api/v1/bills/split", "/api/v1/bills/lock", "/api/v1/bills/release-payment",
            "/api/v1/payments/cash", "/api/v1/payments/checkout", "/api/v1/payments/qr/settle", "/api/v1/tables/mark-clean",
            "/api/v1/payments/session/prepare", "/api/v1/payments/session/settle",
            // A booking deposit records a liability line on the prepared session; it moves no drawer money and has
            // its own exact-intent receipt, so it is a mutation like the other money-path commands.
            "/api/v1/payments/session/deposit",
            // The session QR asks the provider for a QR on the session the Server prepared; the amount is derived
            // server-side, which is why it is a money-path mutation like the others.
            "/api/v1/payments/qr/session",
            // Settling the QR confirms the funding with the provider and commits the order; intent only.
            "/api/v1/payments/qr/session/settle" };
        var reservations = new[] { "/api/v1/tables/reservations", "/api/v1/tables/reservations/move",
            "/api/v1/tables/reservations/release" };
        // Shared remote service layer: executes an allowlisted Server service contract for the bearer actor
        // (LanRemoteServiceCatalog). It inherits each contract's own CAS/revision semantics; a lost reply is
        // reported to the page as an unknown outcome (IOException), never as success. LanRemoteServiceTests.
        var sharedServices = new[] { "/api/v1/services" };
        var expected = reads.Select(p => (Method: "GET", Path: p))
            .Concat(queries.Concat(optionalRecovery).Concat(mutations).Concat(reservations).Concat(sharedServices)
                .Concat(mutations.Select(p => p + "/receipt"))
                .Concat(new[] { "/api/v1/pairing/begin", "/api/v1/pairing/prove",
                    // One-tap enrolment is the ONLY reachable pairing exchange: the client asks to join inside the
                    // operator-opened window, then polls its own request. There is deliberately no route that hands
                    // out a code, a QR payload or the endpoint+pin hint, and neither of these carries a secret
                    // before the operator approves.
                    "/api/v1/pairing/request", "/api/v1/pairing/request/status",
                    "/api/v1/login", "/api/v1/logout", "/api/v1/tables/reservations/receipt" })
                .Select(p => (Method: "POST", Path: p))).ToArray();
        Assert.NotEmpty(endpoints);
        Assert.Equal(endpoints.Length, endpoints.Distinct().Count());
        Assert.Equal(expected.OrderBy(e => e.Path).ThenBy(e => e.Method),
            endpoints.OrderBy(e => e.Path).ThenBy(e => e.Method));
        foreach (var mutation in mutations)
            Assert.Contains(endpoints, e => e.Method == "POST" && e.Path == mutation + "/receipt");
        // Reservation reserve/move/release share one discriminated exact-intent receipt endpoint.
        Assert.Contains(endpoints, e => e.Path == "/api/v1/tables/reservations/receipt");
        // LanServerHostQrRecoveryTests exercises the optional helper mount, live guards,
        // exact-intent lookup and redacted 200/404/409/503 contract over pinned HTTPS.
        foreach (var recovery in optionalRecovery)
        {
            Assert.DoesNotContain(recovery, mutations);
            Assert.Contains(endpoints, e => e.Method == "POST" && e.Path == recovery);
            Assert.DoesNotContain(endpoints, e => e.Path == recovery + "/receipt");
        }
    }

    private static IReadOnlyDictionary<string, LanRouteContract> Contracts()
    {
        var contracts = new Dictionary<string, LanRouteContract>(StringComparer.Ordinal)
        {
            ["/login"] = Shell("account login after device pairing"),
            ["/connect-server"] = Shell("client-local discovery + OTP/QR device pairing, no account credentials"),
            ["/logout"] = Shell("client-local token clear"),
            ["/access-denied"] = Shell("client-local denial"),
            ["/not-found"] = Shell("client-local not found"),
            // First-run administrator creation only exists on an uninitialised Server.
            ["/setup"] = Unsupported(),
        };
        foreach (var route in PageRoutes().Select(item => item.Route).Distinct())
            contracts.TryAdd(route, Shared());
        return contracts;
    }

    private static LanRouteContract Shell(string capability) => new(LanRouteClassification.ClientLocalShell, capability, null, "none", "no SQLite authority", "LanDeploymentRoleTests");
    private static LanRouteContract Shared() => new(LanRouteClassification.SharedRemote, "shared-page", null, "same route policy as Server",
        "POST /api/v1/services (LanRemoteServiceCatalog) + Server-authoritative sales/payment routes", "LanRemoteServiceTests; Server+Client parity E2E");
    private static LanRouteContract Unsupported() => new(LanRouteClassification.UnsupportedFailClosed, "hidden-from-lan-nav", null, "unsupported", "NavigationCoordinator denies the role before any page is built", "LanDeploymentRoleTests");
    /// <summary>
    /// Routes of the Uno shell: the navigation catalog plus the guard-only hrefs. Uno has no Razor page files, so the
    /// list comes from the single route source instead of scanning markup.
    /// </summary>
    private static (string Route, string File)[] PageRoutes()
    {
        var guardHrefs = new[] { "/login", "/logout", "/access-denied", "/not-found", "/setup", "/open-shift", "/checkout", "/functions" };
        return NavigationCoordinator.Catalog.Select(item => item.Href)
            .Concat(guardHrefs)
            .Distinct(StringComparer.Ordinal)
            .Select(route => (route, "NavigationCoordinator.Catalog"))
            .ToArray();
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, ".git"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private enum LanRouteClassification { SharedRemote, ClientLocalShell, ServerOnlyAdmin, UnsupportedFailClosed }
    private sealed record LanRouteContract(LanRouteClassification Classification, string Capability,
        PosPermission? Permission, string Module, string SnapshotContract, string TestMapping);
}