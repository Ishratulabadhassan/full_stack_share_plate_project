using Microsoft.Extensions.DependencyInjection;
using SharePlate.Application.Matching;
using SharePlate.Application.Services;

namespace SharePlate.Application;

public static class DependencyInjection
{
    /// <summary>Registers use cases and matching rules. Infrastructure registers the implementations of our interfaces.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<AuthService>();
        services.AddScoped<DonationService>();
        services.AddScoped<RequestService>();
        services.AddScoped<PickupService>();
        services.AddScoped<OrganizationService>();
        services.AddScoped<MatchQueryService>();
        services.AddScoped<ReportService>();
        services.AddScoped<NotificationService>();

        // Matching: add a new rule here (Open/Closed) without touching MatchScorer.
        services.AddSingleton<IMatchRule, FoodTypeRule>();
        services.AddSingleton<IMatchRule, CapacityRule>();
        services.AddSingleton<IMatchRule, DistanceRule>();
        services.AddSingleton<IMatchRule, TimingRule>();
        services.AddSingleton<MatchScorer>();
        services.AddSingleton<RuleBasedMatchRanker>();
        services.AddScoped<KnowledgeService>();
        services.AddScoped<MatchingService>();
        return services;
    }
}
