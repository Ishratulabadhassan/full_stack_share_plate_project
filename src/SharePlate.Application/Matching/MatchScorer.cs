using SharePlate.Domain.Entities;

namespace SharePlate.Application.Matching;

/// <summary>A candidate NGO with its rule-based score (0..100).</summary>
public sealed record CandidateScore(Organization Organization, double RuleScore, double DistanceKm, string Summary);

/// <summary>Final ranking result from a ranker (AI or rules).</summary>
public sealed record RankedMatch(Guid OrganizationId, double Score, string Reason);

/// <summary>Everything a ranker needs: the donation, the shortlisted NGOs and the retrieved RAG context.</summary>
public sealed record MatchContext(Donation Donation, IReadOnlyList<CandidateScore> Candidates, IReadOnlyList<string> RetrievedContext, DateTime NowUtc);

/// <summary>Runs every registered IMatchRule and combines them into one weighted score.</summary>
public sealed class MatchScorer(IEnumerable<IMatchRule> rules)
{
    private readonly IReadOnlyList<IMatchRule> _rules = rules.ToList();

    public IReadOnlyList<CandidateScore> ScoreAll(Donation donation, IEnumerable<Organization> organizations, DateTime nowUtc)
    {
        double totalWeight = _rules.Sum(r => r.Weight);
        var results = new List<CandidateScore>();

        foreach (var org in organizations)
        {
            var evaluated = _rules.Select(r => (Rule: r, Result: r.Evaluate(donation, org, nowUtc))).ToList();
            if (evaluated.Any(e => e.Rule.IsHardRequirement && e.Result.Score <= 0)) continue;

            double score = evaluated.Sum(e => e.Rule.Weight * e.Result.Score) / totalWeight * 100;
            string summary = string.Join(", ", evaluated.Select(e => e.Result.Note));
            double km = donation.Location.DistanceKmTo(org.Location);
            results.Add(new CandidateScore(org, Math.Round(score, 1), km, summary));
        }

        return results.OrderByDescending(c => c.RuleScore).ToList();
    }
}
