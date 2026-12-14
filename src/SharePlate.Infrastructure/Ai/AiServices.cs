using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using SharePlate.Application.Abstractions;
using SharePlate.Application.Matching;

namespace SharePlate.Infrastructure.Ai;

public sealed class AiOptions
{
    public const string Section = "Ai";
    /// <summary>Google Gemini OpenAI-compatible endpoint.</summary>
    public string Endpoint { get; set; } = "https://generativelanguage.googleapis.com/v1beta/openai/";
    public string Model { get; set; } = "gemini-2.5-flash";
    /// <summary>Set via secrets.json or environment variable Ai__ApiKey. Empty = AI disabled, rule ranker is used.</summary>
    public string ApiKey { get; set; } = "";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}


/// <summary>
/// The AI agent's "brain": a Semantic Kernel prompt that reads the donation, the rule-scored
/// shortlist and the retrieved RAG context, then returns a ranked JSON list with reasons.
/// </summary>
public sealed class SemanticKernelMatchRanker : IMatchRanker
{
    private readonly Kernel _kernel;

    public SemanticKernelMatchRanker(IOptions<AiOptions> options)
    {
        var o = options.Value;
        var builder = Kernel.CreateBuilder();
        builder.AddOpenAIChatCompletion(modelId: o.Model, endpoint: new Uri(o.Endpoint), apiKey: o.ApiKey);
        _kernel = builder.Build();
    }

    public string Name => "AI";

    public async Task<IReadOnlyList<RankedMatch>> RankAsync(MatchContext context, CancellationToken ct = default)
    {
        var settings = new OpenAIPromptExecutionSettings { Temperature = 0.1, MaxTokens = 4000 };
        var result = await _kernel.InvokePromptAsync(BuildPrompt(context), new KernelArguments(settings), cancellationToken: ct);
        return ParseResponse(result.GetValue<string>() ?? "", context);
    }

    public static string BuildPrompt(MatchContext c)
    {
        var d = c.Donation;
        var sb = new StringBuilder();
        sb.AppendLine("You are the matching agent of SharePlate, a food donation platform in Pakistan.");
        sb.AppendLine("Rank the candidate NGOs for this donation. Consider quantity vs capacity, food type, distance, ");
        sb.AppendLine("whether they can collect before expiry, and their past delivery record in the context.");
        sb.AppendLine();
        sb.AppendLine("DONATION:");
        sb.AppendLine($"- {d.Title} ({d.FoodType}), {d.QuantityKg:0.#} kg, {d.Servings} servings, city {d.City}");
        sb.AppendLine($"- Expires in {d.HoursUntilExpiry(c.NowUtc):0.#} hours. Notes: {d.Description}");
        sb.AppendLine();
        sb.AppendLine("CANDIDATES (id | name | rule score | rule notes):");
        foreach (var x in c.Candidates)
            sb.AppendLine($"- {x.Organization.Id} | {x.Organization.Name} | {x.RuleScore:0} | {x.Summary}");
        sb.AppendLine();
        sb.AppendLine("CONTEXT RETRIEVED FROM OUR DATABASE:");
        if (c.RetrievedContext.Count == 0) sb.AppendLine("- (no history yet)");
        foreach (var text in c.RetrievedContext) sb.AppendLine($"- {text}");
        sb.AppendLine();
        sb.AppendLine("Reply with ONLY a JSON array, best first, one item per candidate, like:");
        sb.AppendLine("[ { \"organizationId\": \"<id>\", \"score\": 0-100, \"reason\": \"one short sentence\" } ]");

        // "{{" would be read as a Semantic Kernel template expression; user text must not trigger that.
        return sb.ToString().Replace("{{", "{ {").Replace("}}", "} }");
    }

    public static IReadOnlyList<RankedMatch> ParseResponse(string text, MatchContext context)
    {
        var match = Regex.Match(text, @"\[[\s\S]*\]");
        if (!match.Success) throw new FormatException("AI response did not contain a JSON array.");

        var items = JsonSerializer.Deserialize<List<AiItem>>(match.Value, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        var valid = context.Candidates.ToDictionary(c => c.Organization.Id);

        var ranked = items
            .Where(i => Guid.TryParse(i.OrganizationId, out var id) && valid.ContainsKey(id))
            .GroupBy(i => Guid.Parse(i.OrganizationId!))
            .Select(g => g.First())
            .Select(i => new RankedMatch(Guid.Parse(i.OrganizationId!), Math.Clamp(i.Score, 0, 100),
                string.IsNullOrWhiteSpace(i.Reason) ? valid[Guid.Parse(i.OrganizationId!)].Summary : i.Reason.Trim()))
            .ToList();

        // Any candidate the model skipped is appended with its rule score.
        foreach (var c in context.Candidates.Where(c => ranked.All(r => r.OrganizationId != c.Organization.Id)))
            ranked.Add(new RankedMatch(c.Organization.Id, c.RuleScore, c.Summary));

        return ranked.OrderByDescending(r => r.Score).ToList();
    }

    private sealed class AiItem
    {
        public string? OrganizationId { get; set; }
        public double Score { get; set; }
        public string? Reason { get; set; }
    }
}

/// <summary>
/// Free, offline embedding: hashes words and word-pairs into a 256-dim normalised vector
/// ("feature hashing"). Good enough for similarity over short NGO/delivery texts.
/// Open/Closed: swap in a hosted embedding model by adding another IEmbeddingService class.
/// </summary>
public sealed class HashingEmbeddingService : IEmbeddingService
{
    public const int Dimensions = 256;

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        var vector = new float[Dimensions];
        var words = Regex.Matches(text.ToLowerInvariant(), "[a-z0-9]+").Select(m => m.Value).ToList();

        for (int i = 0; i < words.Count; i++)
        {
            Add(vector, words[i], 1f);
            if (i + 1 < words.Count) Add(vector, words[i] + " " + words[i + 1], 0.5f);
        }

        double norm = Math.Sqrt(vector.Sum(v => v * v));
        if (norm > 0) for (int i = 0; i < vector.Length; i++) vector[i] = (float)(vector[i] / norm);
        return Task.FromResult(vector);
    }

    private static void Add(float[] vector, string token, float weight)
    {
        uint hash = 2166136261; // FNV-1a: stable across runs (string.GetHashCode is not)
        foreach (char ch in token) { hash ^= ch; hash *= 16777619; }
        int index = (int)(hash % Dimensions);
        vector[index] += (hash & 0x80000000) == 0 ? weight : -weight;
    }
}
