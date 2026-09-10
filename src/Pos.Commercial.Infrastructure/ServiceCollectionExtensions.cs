using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pos.Commercial.Infrastructure.IdentityAccess;
using Pos.Commercial.Infrastructure.Persistence;
using Pos.Commercial.Modules.IdentityAccess;

namespace Pos.Commercial.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCommercialInfrastructure(
        this IServiceCollection services,
        string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Commercial PostgreSQL connection string is required.");

        services.AddPooledDbContextFactory<CommercialDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(CommercialDbContext).Assembly.FullName)));
        services.AddScoped<IIdentityAccessStore, PostgresIdentityAccessStore>();
        services.AddScoped<RegisterVerifiedIdentityHandler>();
        services.AddSingleton<PostgresTicketStore>();
        services.AddSingleton<PostgresXmlRepository>();
        return services;
    }
}
