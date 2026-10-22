using Microsoft.Extensions.DependencyInjection;

namespace Pos.App;

/// <summary>
/// Fail-closed registration check for the future LAN client composition. This does not
/// turn the local build into a client; invoke it after client registrations are complete.
/// Factory-produced services with a POS authority contract must be registered through
/// an explicit adapter type so that they can be inspected.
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
        "Pos.App.ILanClientEnrollment",
        "Pos.Core.ILanUnauthorizedNotifier",
        "Pos.Core.ILanServiceInvoker"
    };

    internal static void Validate(IServiceCollection services)
    {
        foreach (var registration in services)
        {
            // A shared-service proxy owns no data: every call is executed and authorized by the Server.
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
        // A client adapter must live outside Pos.Data. Reject every concrete Pos.Data
        // registration, including future stores not named Sqlite*, before it reaches DI.
        return (type.Namespace == "Pos.Data" && type.IsClass) ||
               name is "Pos.App.SelfOrderLanHost" or "Pos.App.BackupScheduler" ||
               AuthorityContracts.Contains(name) ||
               (type.BaseType is { } parent && parent != typeof(object) && IsAuthorityType(parent)) ||
               type.GetInterfaces().Any(contract => AuthorityContracts.Contains(contract.FullName ?? ""));
    }
}
