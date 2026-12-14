using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SharePlate.Application.Abstractions;
using SharePlate.Application.Matching;
using SharePlate.Infrastructure.Ai;
using SharePlate.Infrastructure.Persistence;
using SharePlate.Infrastructure.Security;
using SharePlate.Infrastructure.Services;

namespace SharePlate.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Wires every Application interface to its Infrastructure implementation (Dependency Inversion).</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        // Supabase PostgreSQL (connection string only ever lives in the API's configuration)
        services.AddDbContext<AppDbContext>(o =>
            o.UseNpgsql(config.GetConnectionString("Supabase") ?? ""));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<IDonationRepository, DonationRepository>();
        services.AddScoped<IDonationRequestRepository, DonationRequestRepository>();
        services.AddScoped<IPickupRepository, PickupRepository>();
        services.AddScoped<IMatchSuggestionRepository, MatchSuggestionRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IKnowledgeRepository, KnowledgeRepository>();
        services.AddScoped<IReportQueries, ReportQueries>();

        // Security
        services.Configure<JwtOptions>(config.GetSection(JwtOptions.Section));
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();

        // Cache + queue + clock
        services.AddMemoryCache();
        services.AddSingleton<ICacheService, MemoryCacheService>();
        services.AddSingleton<ChannelMatchingQueue>();
        services.AddSingleton<IMatchingQueue>(sp => sp.GetRequiredService<ChannelMatchingQueue>());
        services.AddSingleton<IMatchingQueueReader>(sp => sp.GetRequiredService<ChannelMatchingQueue>());
        services.AddSingleton<IClock, SystemClock>();

        // AI: Semantic Kernel ranker when an API key is set, otherwise the rule ranker (same interface)
        services.Configure<AiOptions>(config.GetSection(AiOptions.Section));
        services.AddSingleton<IEmbeddingService, HashingEmbeddingService>();
        services.AddSingleton<IMatchRanker>(sp =>
        {
            var ai = sp.GetRequiredService<IOptions<AiOptions>>();
            return ai.Value.IsConfigured
                ? new SemanticKernelMatchRanker(ai)
                : sp.GetRequiredService<RuleBasedMatchRanker>();
        });

        return services;
    }
}
