using SharePlate.Application.Abstractions;
using SharePlate.Domain.Entities;

namespace SharePlate.Application.Matching;

/// <summary>
/// RAG knowledge base over our OWN app data: NGO profiles and past deliveries are turned into
/// text, embedded into vectors and stored. At match time we retrieve the most relevant chunks
/// and give them to the AI as context.
/// </summary>
public sealed class KnowledgeService(IKnowledgeRepository repository, IEmbeddingService embeddings, IClock clock)
{
    public const string OrganizationSource = "Organization";
    public const string DeliverySource = "Delivery";

    public async Task IndexOrganizationAsync(Organization o, CancellationToken ct = default)
    {
        string text = $"NGO {o.Name} in {o.City}. Accepts {string.Join(", ", o.FoodTypes())}. " +
                      $"Capacity {o.CapacityKgPerDay:0} kg per day. Collects food between {o.PickupStartHour}:00 and {o.PickupEndHour}:00. " +
                      $"{o.Description}";
        await UpsertAsync(OrganizationSource, o.Id, o.Id, text, ct);
    }

    public async Task IndexDeliveryAsync(Pickup p, Donation d, Organization o, CancellationToken ct = default)
    {
        double minutes = p.PickedUpAt.HasValue ? (p.PickedUpAt.Value - p.ScheduledAt).TotalMinutes : 0;
        string text = $"{o.Name} collected {d.QuantityKg:0.#} kg of {d.FoodType} (\"{d.Title}\") in {d.City} on {p.DeliveredAt:yyyy-MM-dd}. " +
                      $"Picked up {minutes:0} minutes after assignment and served {p.BeneficiariesServed ?? 0} people.";
        await UpsertAsync(DeliverySource, p.Id, o.Id, text, ct);
    }

    /// <summary>Returns the top-k chunk texts most similar to the query, limited to the given NGOs.</summary>
    public async Task<IReadOnlyList<string>> SearchAsync(string query, IEnumerable<Guid> organizationIds, int topK, CancellationToken ct = default)
    {
        var queryVector = await embeddings.EmbedAsync(query, ct);
        var chunks = await repository.GetForOrganizationsAsync(organizationIds, ct);

        return chunks
            .Select(c => (c.Text, Score: CosineSimilarity(queryVector, c.Embedding)))
            .OrderByDescending(x => x.Score)
            .Take(topK)
            .Select(x => x.Text)
            .ToList();
    }

    public static double CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length == 0 || a.Length != b.Length) return 0;
        double dot = 0, na = 0, nb = 0;
        for (int i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            na += a[i] * a[i];
            nb += b[i] * b[i];
        }
        return na == 0 || nb == 0 ? 0 : dot / (Math.Sqrt(na) * Math.Sqrt(nb));
    }

    private async Task UpsertAsync(string sourceType, Guid sourceId, Guid organizationId, string text, CancellationToken ct)
    {
        var vector = await embeddings.EmbedAsync(text, ct);
        var existing = await repository.GetBySourceAsync(sourceType, sourceId, ct);
        if (existing is null)
            await repository.AddAsync(KnowledgeChunk.Create(sourceType, sourceId, organizationId, text, vector, clock.UtcNow), ct);
        else
            existing.Update(text, vector, clock.UtcNow);
    }
}
