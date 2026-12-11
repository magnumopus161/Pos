using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Pos.Core;

namespace Pos.Uno.Services;

/// <summary>
/// Registers a pinned-HTTPS proxy for every contract in <see cref="LanRemoteServiceCatalog"/>. The descriptors
/// are tracked so <see cref="LanClientServiceBoundary"/> can tell these (authority-free) proxies apart from
/// an opaque factory that might hide a local store.
/// </summary>
internal static class LanRemoteServiceRegistration
{
    private static readonly ConditionalWeakTable<ServiceDescriptor, object> Registered = new();
    private static readonly object Marker = new();

    internal static void AddRemoteServices(IServiceCollection services)
    {
        foreach (var rule in LanRemoteServiceCatalog.Rules)
        {
            var contract = rule.Contract;
            var descriptor = ServiceDescriptor.Singleton(contract,
                provider => LanRemoteServiceProxy.Create(contract, provider.GetRequiredService<ILanServiceInvoker>()));
            Registered.AddOrUpdate(descriptor, Marker);
            services.Add(descriptor);
        }
    }

    internal static bool IsRemoteProxy(ServiceDescriptor descriptor) =>
        Registered.TryGetValue(descriptor, out _) &&
        LanRemoteServiceCatalog.Rules.Any(rule => rule.Contract == descriptor.ServiceType);
}
