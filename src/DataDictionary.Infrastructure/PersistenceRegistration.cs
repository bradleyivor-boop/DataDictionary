using DataDictionary.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DataDictionary.Infrastructure;

public static class PersistenceRegistration
{
    public static IServiceCollection AddPersistence(this IServiceCollection services, string connectionString)
    {
        services.AddScoped<AuditStampInterceptor>();
        services.AddScoped<DbGate>();
        services.AddDbContext<DataDictionaryDbContext>((provider, options) => options
            .UseSqlServer(connectionString)
            .AddInterceptors(provider.GetRequiredService<AuditStampInterceptor>()));
        return services;
    }
}
