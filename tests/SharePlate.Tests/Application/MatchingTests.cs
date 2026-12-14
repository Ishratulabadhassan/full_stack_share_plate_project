using SharePlate.Application.Matching;
using SharePlate.Domain;
using SharePlate.Domain.Entities;
using SharePlate.Infrastructure.Ai;
using SharePlate.Tests.Domain;

namespace SharePlate.Tests.Application;

public class MatchingTests
{
    // 09:00 UTC = 14:00 in Pakistan, so a 9–21 pickup window is open.
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc);

    private static readonly MatchScorer Scorer = new(new IMatchRule[]
    {
        new FoodTypeRule(), new CapacityRule(), new DistanceRule(), new TimingRule()
    });

    private static Organization Ngo(string name, double lat, double lng, double capacity, params FoodType[] types)
    {
        var o = Organization.Create(Guid.NewGuid(), name, "Islamabad", lat, lng, capacity, types, 9, 21);
        o.Verify();
        return o;
    }

    [Fact]
    public void Ngo_that_does_not_accept_food_type_is_excluded()
    {
        var donation = DonationTests.NewDonation(type: FoodType.Dairy);
        var result = Scorer.ScoreAll(donation, [Ngo("Bakery only", 33.71, 73.05, 100, FoodType.Bakery)], Now);
        Assert.Empty(result);
    }

    [Fact]
    public void Nearer_ngo_with_enough_capacity_ranks_first()
    {
        var donation = DonationTests.NewDonation(kg: 50);
        var near = Ngo("Near", 33.712, 73.052, 100, FoodType.CookedMeal);
        var far = Ngo("Far", 33.56, 73.01, 100, FoodType.CookedMeal);
        var small = Ngo("Small", 33.712, 73.052, 10, FoodType.CookedMeal);

        var result = Scorer.ScoreAll(donation, [far, small, near], Now);

        Assert.Equal("Near", result[0].Organization.Name);
        Assert.True(result[0].RuleScore > result[1].RuleScore);
        Assert.InRange(result[0].RuleScore, 0, 100);
    }

    [Fact]
    public async Task Rule_ranker_keeps_rule_order_and_explains()
    {
        var donation = DonationTests.NewDonation();
        var candidates = Scorer.ScoreAll(donation,
            [Ngo("A", 33.71, 73.05, 100, FoodType.CookedMeal), Ngo("B", 33.60, 73.02, 100, FoodType.CookedMeal)], Now);

        var ranked = await new RuleBasedMatchRanker().RankAsync(new MatchContext(donation, candidates, [], Now));

        Assert.Equal(candidates[0].Organization.Id, ranked[0].OrganizationId);
        Assert.Contains("km away", ranked[0].Reason);
    }

    [Fact]
    public void Ai_response_parser_keeps_only_known_ngos_and_fills_missing()
    {
        var donation = DonationTests.NewDonation();
        var a = Ngo("A", 33.71, 73.05, 100, FoodType.CookedMeal);
        var b = Ngo("B", 33.60, 73.02, 100, FoodType.CookedMeal);
        var ctx = new MatchContext(donation, Scorer.ScoreAll(donation, [a, b], Now), [], Now);

        string aiText = $"Sure! [{{\"organizationId\":\"{b.Id}\",\"score\":91,\"reason\":\"Big capacity\"}}," +
                        $"{{\"organizationId\":\"{Guid.NewGuid()}\",\"score\":99,\"reason\":\"made up\"}}]";

        var ranked = SemanticKernelMatchRanker.ParseResponse(aiText, ctx);

        Assert.Equal(2, ranked.Count);                // unknown id dropped, A appended
        Assert.Equal(b.Id, ranked[0].OrganizationId); // AI's choice first
        Assert.Equal("Big capacity", ranked[0].Reason);
    }

    [Fact]
    public async Task Embedding_similarity_prefers_related_text()
    {
        var emb = new HashingEmbeddingService();
        var query = await emb.EmbedAsync("cooked meal biryani Islamabad");
        var related = await emb.EmbedAsync("NGO in Islamabad accepts CookedMeal biryani rice");
        var unrelated = await emb.EmbedAsync("dairy milk yogurt Karachi");

        Assert.True(KnowledgeService.CosineSimilarity(query, related) > KnowledgeService.CosineSimilarity(query, unrelated));
    }
}
