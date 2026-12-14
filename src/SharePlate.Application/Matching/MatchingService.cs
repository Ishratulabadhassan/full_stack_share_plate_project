using Microsoft.Extensions.Logging;
using SharePlate.Application.Abstractions;
using SharePlate.Application.Common;
using SharePlate.Domain.Entities;

namespace SharePlate.Application.Matching;

/// <summary>
/// The AI agent's workflow, run by the background queue worker for each new donation:
/// 1) score every verified NGO with the rules, 2) shortlist the best 5,
/// 3) retrieve RAG context about them, 4) let the ranker (AI) order them and explain why,
/// 5) save suggestions and notify the matched NGOs live.
/// </summary>
public sealed class MatchingService(
    IDonationRepository donations,
    IOrganizationRepository organizations,
    IMatchSuggestionRepository suggestions,
    INotificationRepository notifications,
    IUnitOfWork unitOfWork,
    MatchScorer scorer,
    KnowledgeService knowledge,
    IMatchRanker ranker,
    RuleBasedMatchRanker fallbackRanker,
    IRealtimeNotifier notifier,
    IClock clock,
    ILogger<MatchingService> logger)
{
    public const int ShortlistSize = 5;
    public const int NotifyTop = 3;

    public async Task<int> MatchAsync(Guid donationId, CancellationToken ct = default)
    {
        var donation = await donations.GetByIdAsync(donationId, ct);
        var now = clock.UtcNow;
        if (donation is null || !donation.IsOpen || donation.IsExpired(now)) return 0;

        // 1 + 2: rules
        var orgs = await organizations.GetVerifiedAsync(ct);
        var shortlist = scorer.ScoreAll(donation, orgs, now).Take(ShortlistSize).ToList();
        if (shortlist.Count == 0)
        {
            logger.LogInformation("No suitable NGO for donation {DonationId}", donationId);
            return 0;
        }

        // 3: retrieval (RAG)
        string query = $"{donation.FoodType} {donation.Title} {donation.Description} {donation.City} {donation.QuantityKg} kg";
        var context = await knowledge.SearchAsync(query, shortlist.Select(c => c.Organization.Id), topK: 6, ct);
        var matchContext = new MatchContext(donation, shortlist, context, now);

        // 4: ranking (AI with fallback)
        IReadOnlyList<RankedMatch> ranked;
        string source = ranker.Name;
        try
        {
            ranked = await ranker.RankAsync(matchContext, ct);
            if (ranked.Count == 0) throw new InvalidOperationException("Ranker returned no results.");
        }
        catch (Exception ex) when (ranker is not RuleBasedMatchRanker)
        {
            logger.LogWarning(ex, "AI ranking failed for {DonationId}; falling back to rules", donationId);
            ranked = await fallbackRanker.RankAsync(matchContext, ct);
            source = fallbackRanker.Name;
        }

        // 5: persist + notify
        var entities = ranked
            .Select(r => MatchSuggestion.Create(donation.Id, r.OrganizationId, r.Score, r.Reason, source, now))
            .ToList();
        await suggestions.ReplaceForDonationAsync(donation.Id, entities, ct);

        var byId = shortlist.ToDictionary(c => c.Organization.Id, c => c.Organization);
        var top = ranked.Take(NotifyTop).Where(r => byId.ContainsKey(r.OrganizationId)).ToList();
        foreach (var match in top)
        {
            var org = byId[match.OrganizationId];
            await notifications.AddAsync(Notification.Create(org.UserId, "New food match",
                $"{donation.Title} ({donation.QuantityKg:0.#} kg) matches your NGO: {match.Reason}", now), ct);
        }
        await unitOfWork.SaveChangesAsync(ct);

        foreach (var match in top)
        {
            var org = byId[match.OrganizationId];
            var dto = new Contracts.MatchDto(donation.Id, donation.Title, org.Id, org.Name, match.Score, match.Reason, source, now);
            await notifier.MatchSuggestedAsync(org.UserId, dto);
        }

        logger.LogInformation("Donation {DonationId}: {Count} matches via {Source}", donationId, entities.Count, source);
        return entities.Count;
    }
}
