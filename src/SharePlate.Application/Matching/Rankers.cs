namespace SharePlate.Application.Matching;

/// <summary>
/// Orders shortlisted NGOs. Liskov Substitution: the AI ranker (Infrastructure, Semantic Kernel)
/// and the rule ranker below are interchangeable; MatchingService works with either.
/// </summary>
public interface IMatchRanker
{
    string Name { get; }
    Task<IReadOnlyList<RankedMatch>> RankAsync(MatchContext context, CancellationToken ct = default);
}

/// <summary>Deterministic ranking from rule scores. Used when no AI key is configured, or as a fallback if the AI call fails.</summary>
public sealed class RuleBasedMatchRanker : IMatchRanker
{
    public string Name => "Rules";

    public Task<IReadOnlyList<RankedMatch>> RankAsync(MatchContext context, CancellationToken ct = default)
    {
        IReadOnlyList<RankedMatch> ranked = context.Candidates
            .OrderByDescending(c => c.RuleScore)
            .Select(c => new RankedMatch(c.Organization.Id, c.RuleScore, Capitalise(c.Summary)))
            .ToList();
        return Task.FromResult(ranked);
    }

    private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
