using Microsoft.Extensions.DependencyInjection;

namespace Pos.Uno.Services;

/// <summary>
/// Fail-closed registration check for the LAN client composition. Rejects any local SQLite or
/// local authority registration so a LAN Client terminal never quietly serves stale local state.
/// </summary>
internal static class LanClientServiceBoundary
{
    private static readonly HashSet<string> AuthorityContracts = new(StringComparer.Ordinal)
    {
        "Pos.Core.IDataProtectionService",
        "Pos.Core.IDataOnboardingService",
        "Pos.Core.IProtectedCredentialStore",
        "Pos.Core.IDistributionService"
    };

    private static readonly HashSet<string> ConfiguredLanClientAliasContracts = new(StringComparer.Ordinal)
    {
        "Pos.Core.ILanSessionClient",
        "Pos.Core.ILanSessionReadClient",
        "Pos.Core.ILanLicenseClient",
        "Pos.Core.ILanBusinessClient",
        "Pos.Core.ILanQrPaymentIntentStore",
        "Pos.Core.ILanCashPaymentIntentStore",
        "Pos.Core.ILanCheckoutPaymentIntentStore",
        "Pos.Core.ILanReleasePaymentIntentStore",
        "Pos.Core.ILanBillEditIntentStore",
        "Pos.Core.ILanDraftBillIntentStore",
        "Pos.Core.ILanCheckoutPreparationIntentStore",
        "Pos.Core.ILanPreparedSettlementIntentStore",
        "Pos.Core.ILanPreparedDepositIntentStore",
        "Pos.Core.ILanSessionQrIntentStore",
        "Pos.Core.ILanSessionQrSettlementIntentStore",
        "Pos.Uno.Services.IUnoLanClientEnrollment",
        "Pos.Core.ILanUnauthorizedNotifier",
        "Pos.Core.ILanServiceInvoker"
    };

    internal static void Validate(IServiceCollection services)
    {
        foreach (var registration in services)
        {
            if (LanRemoteServiceRegistration.IsRemoteProxy(registration)) continue;
            if (ContainsAuthorityType(registration.ServiceType) ||
                (registration.ImplementationType is not null && ContainsAuthorityType(registration.ImplementationType)) ||
                (registration.ImplementationInstance is not null && ContainsAuthorityType(registration.ImplementationInstance.GetType())))
                throw new InvalidOperationException($"LAN Client cannot register local POS authority: {registration.ServiceType.FullName}.");
            if (registration.ImplementationFactory is not null &&
                ContainsPosCoreInterface(registration.ServiceType) && !IsConfiguredLanClientAlias(registration))
                throw new InvalidOperationException($"LAN Client cannot hide a POS authority behind a factory: {registration.ServiceType.FullName}.");
        }
    }

    private static bool IsConfiguredLanClientAlias(ServiceDescriptor registration) =>
        registration.Lifetime == ServiceLifetime.Singleton &&
        ConfiguredLanClientAliasContracts.Contains(registration.ServiceType.FullName ?? "");

    private static bool ContainsPosCoreInterface(Type type) =>
        (type.Namespace == "Pos.Core" && type.IsInterface) ||
        (type.HasElementType && type.GetElementType() is { } element && ContainsPosCoreInterface(element)) ||
        (type.IsGenericType && type.GetGenericArguments().Any(ContainsPosCoreInterface));

    private static bool ContainsAuthorityType(Type type) =>
        IsAuthorityType(type) ||
        (type.HasElementType && type.GetElementType() is { } element && ContainsAuthorityType(element)) ||
        (type.IsGenericType && type.GetGenericArguments().Any(ContainsAuthorityType));

    private static bool IsAuthorityType(Type type)
    {
        var name = type.FullName ?? "";
        return (type.Namespace == "Pos.Data" && type.IsClass) ||
               name is "Pos.Uno.Services.UnoSelfOrderLanHost" or "Pos.Uno.Services.BackupScheduler" or "Pos.Uno.Services.LanServerHost" ||
               AuthorityContracts.Contains(name) ||
               (type.BaseType is { } parent && parent != typeof(object) && IsAuthorityType(parent)) ||
               type.GetInterfaces().Any(contract => AuthorityContracts.Contains(contract.FullName ?? ""));
    }
}
