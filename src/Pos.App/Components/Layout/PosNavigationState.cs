using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Pos.Core;

namespace Pos.App.Components.Layout;

/// <summary>
/// The one loaded view of "what may this user see in navigation". The desktop sidebar, the mobile
/// bottom bar and the function launcher all read it, so they cannot disagree about permission,
/// signed licence or optional-feature toggles. Server and LAN Client use the same visibility.
/// Visibility here is a hint only; <c>AppRouteView</c> still authorises every direct URL.
/// </summary>
internal sealed class PosNavigationState : IDisposable
{
    private readonly IPosSession _auth;
    private readonly ISettingsStore _settings;
    private readonly IServiceProvider _services;
    private readonly NavigationManager _navigation;
    private readonly ILicenseStatusSource? _licenseSource;
    private readonly Lock _gate = new();
    private int _generation;
    private bool _disposed;
    private Task? _pendingLoad;
    private string? _identity;

    // Snapshot is replaced atomically; readers never see a half-loaded mix.
    private Snapshot _snapshot = Snapshot.Unloaded;

    public PosNavigationState(IPosSession auth, ISettingsStore settings, IServiceProvider services, NavigationManager navigation)
    {
        _auth = auth;
        _settings = settings;
        _services = services;
        _navigation = navigation;
        _licenseSource = services.GetService(typeof(ILicenseStatusSource)) as ILicenseStatusSource;
        _identity = IdentityKey();
        _navigation.LocationChanged += OnLocationChanged;
        _auth.Changed += OnAuthChanged;
        _licenseSource?.LicenseChanged += OnLicenseChanged;
    }

    /// <summary>Raised after the snapshot changes. May fire on any thread; UI code must marshal.</summary>
    public event Action? Changed;

    public bool IsLoaded => Volatile.Read(ref _snapshot).Loaded;

    private PosAppRole Role => (_services.GetService(typeof(IPosAppRuntime)) as IPosAppRuntime)?.Role ?? PosAppRole.Local;

    public bool CanSee(PosNavigationItem item)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        // Licence no longer hides anything, so until the first settings read completes optional toggle-dependent
        // modules are evaluated as OFF: a disabled module never flashes in the sidebar/bottom bar/launcher.
        return PosNavigationCatalog.CanSee(item, _auth.HasPermission, snapshot.Loaded ? snapshot.Features : OptionalModulesOff,
            snapshot.License);
    }

    private static readonly FeatureToggleSettings OptionalModulesOff = new(
        InventoryEnabled: false, RecipeEnabled: false, PurchasingEnabled: false, StockAlertsEnabled: false,
        HardBlockOutOfStock: false, AllowNegativeStock: false, CustomersEnabled: false, ReservationsEnabled: false,
        SelfOrderEnabled: false, OnlineOrdersEnabled: false, ReportsEnabled: false, CashLedgerEnabled: false,
        ShiftsEnabled: false, WorkforceEnabled: false, FinancialCorrectionsEnabled: false, PaymentReconciliationEnabled: false,
        EInvoicesEnabled: false, PromotionsEnabled: false, PricingEnabled: false, DiningEnabled: false,
        BranchReportsEnabled: false, HardwareSupportEnabled: false, DataProtectionEnabled: false,
        DataOnboardingEnabled: false, SupportEnabled: false);

    public IReadOnlyList<PosNavigationItem> VisibleItems() => [.. PosNavigationCatalog.Items.Where(CanSee)];

    public IReadOnlyList<PosNavigationItem> FrequentItems() => PosNavigationCatalog.FrequentItems(VisibleItems());

    public string HomeHref
    {
        get
        {
            var visible = VisibleItems();
            return visible.FirstOrDefault(item => item.Href == _auth.HomePath)?.Href ?? visible.FirstOrDefault()?.Href ?? "/access-denied";
        }
    }

    public bool IsActive(PosNavigationItem item) => IsActive(item.Route, item.Exact);

    public bool IsActive(string route, bool exact)
    {
        var current = _navigation.ToBaseRelativePath(_navigation.Uri).Split('?', '#')[0].Trim('/');
        return exact ? string.Equals(current, route, StringComparison.OrdinalIgnoreCase)
            : string.Equals(current, route, StringComparison.OrdinalIgnoreCase)
              || current.StartsWith($"{route}/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when the current page is not one of the given items (so the launcher tab owns it).</summary>
    public bool IsOutside(IEnumerable<PosNavigationItem> items) => !items.Any(IsActive);

    /// <summary>Loads once; later changes arrive through identity/licence events or explicit settings invalidation.</summary>
    public Task EnsureLoadedAsync()
    {
        lock (_gate)
        {
            if (_disposed) return Task.CompletedTask;
            if (_pendingLoad is { IsCompleted: false }) return _pendingLoad;
            return IsLoaded ? Task.CompletedTask : ReloadAsync(failClosed: true);
        }
    }

    /// <summary>Refreshes navigation after a successful feature-toggle save, which does not change the actor identity.</summary>
    public Task RefreshFeatureVisibilityAsync() => ReloadAsync(failClosed: true);

    private Task ReloadAsync(bool failClosed)
    {
        int generation;
        lock (_gate)
        {
            if (_disposed) return Task.CompletedTask;
            generation = ++_generation;
            // Do not briefly show paid features while the signed entitlement is re-read.
            if (failClosed) Volatile.Write(ref _snapshot, Volatile.Read(ref _snapshot) with { License = null, Loaded = false });
            // Sidebar, bottom bar and launcher join the latest load; auth/licence events still
            // supersede older generations and may not reuse an obsolete entitlement request.
            return _pendingLoad = LoadAsync(generation);
        }
    }

    private async Task LoadAsync(int generation)
    {
        LicenseStatus? license = null;
        try
        {
            if (_licenseSource is not null) license = await _licenseSource.GetLicenseStatusAsync().ConfigureAwait(false);
        }
        catch (Exception) { /* Fail closed for paid links; recovery pages remain visible. */ }

        var features = new FeatureToggleSettings();
        try
        {
            features = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        }
        catch (Exception error) when (error is UnauthorizedAccessException ||
            (error is InvalidOperationException or IOException or NotSupportedException && Role == PosAppRole.LanClient))
        {
            // Unauthorized settings or an unavailable remote projection keep shell defaults (fail closed
            // for optional modules); the operational routes still enforce their own server checks.
        }

        lock (_gate)
        {
            // A newer reload supersedes this one; never publish stale entitlement.
            if (_disposed || generation != _generation) return;
            Volatile.Write(ref _snapshot, new Snapshot(features, license, true));
        }
        Changed?.Invoke();
    }

    // Navigation does not change entitlement, and the active route is computed from the navigation
    // manager itself. Re-reading the signed licence and settings on every route change would contend
    // with the route admission that is reading the same storage: the new URL would be in the address
    // bar while AppRouteView still held the previous page through its render gate. Only the
    // active-route view is refreshed here; entitlement changes arrive through auth and licence events.
    private void OnLocationChanged(object? sender, LocationChangedEventArgs args) => Changed?.Invoke();

    private void OnAuthChanged()
    {
        // AppRouteView refreshes the session on every route admission. An unchanged notification must not
        // reload SQLite entitlements or rerender the 29-tile launcher; feature-toggle saves explicitly call
        // RefreshFeatureVisibilityAsync because identity is unchanged.
        var identity = IdentityKey();
        if (string.Equals(identity, _identity, StringComparison.Ordinal)) return;
        _identity = identity;
        _ = ReloadAsync(failClosed: true);
        Changed?.Invoke();
    }

    private string IdentityKey() => string.Join('\u001f',
        _auth.IsAuthenticated, _auth.HasOpenShift, _auth.User?.Id, _auth.User?.Username,
        _auth.User?.DisplayName, _auth.User?.RoleId, _auth.User?.RoleName, _auth.User?.IsActive,
        _auth.User?.RoleIsActive, _auth.User?.UpdatedAt.Ticks, _auth.WorkSession?.Id, _auth.WorkSession?.Status,
        string.Join(',', PermissionClaimCatalog.EveryPermission.Where(_auth.HasPermission).Order()));

    private void OnLicenseChanged()
    {
        // ReloadAsync(failClosed) hides paid links synchronously; tell the shell now rather than after IO.
        _ = ReloadAsync(failClosed: true);
        Changed?.Invoke();
    }

    public void Dispose()
    {
        lock (_gate) _disposed = true;
        _navigation.LocationChanged -= OnLocationChanged;
        _auth.Changed -= OnAuthChanged;
        _licenseSource?.LicenseChanged -= OnLicenseChanged;
    }

    private sealed record Snapshot(FeatureToggleSettings Features, LicenseStatus? License, bool Loaded)
    {
        public static readonly Snapshot Unloaded = new(new FeatureToggleSettings(), null, false);
    }
}
