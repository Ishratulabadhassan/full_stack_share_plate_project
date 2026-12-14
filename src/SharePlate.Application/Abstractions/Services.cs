using SharePlate.Application.Contracts;
using SharePlate.Domain.Entities;

namespace SharePlate.Application.Abstractions;

// Dependency Inversion: the Application layer declares WHAT it needs;
// Infrastructure (or the API for SignalR) decides HOW.

public interface IClock { DateTime UtcNow { get; } }

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public interface ITokenService
{
    (string Token, DateTime ExpiresAt) CreateToken(AppUser user);
}

/// <summary>Cache for frequent reads. Implemented with IMemoryCache.</summary>
public interface ICacheService
{
    Task<T> GetOrCreateAsync<T>(string key, TimeSpan ttl, Func<Task<T>> factory);
    void Remove(string key);
    /// <summary>Invalidation rule: drop every cached entry whose key starts with the prefix.</summary>
    void RemoveByPrefix(string prefix);
}

public static class CacheKeys
{
    public const string AvailableDonationsPrefix = "donations:available:";
    public const string DashboardSummary = "dashboard:summary";
    public static string AvailableDonations(string? foodType, string? city) => $"{AvailableDonationsPrefix}{foodType}:{city?.ToLowerInvariant()}";
}

/// <summary>Producer side of the background queue (used by use cases).</summary>
public interface IMatchingQueue
{
    ValueTask EnqueueAsync(Guid donationId, CancellationToken ct = default);
}

/// <summary>Consumer side of the background queue (used only by the worker).</summary>
public interface IMatchingQueueReader
{
    IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct);
}

/// <summary>Pushes live updates to connected clients. Implemented with SignalR in the API project.</summary>
public interface IRealtimeNotifier
{
    Task DonationCreatedAsync(DonationDto donation);
    Task DonationStatusChangedAsync(Guid donorUserId, DonationDto donation);
    Task MatchSuggestedAsync(Guid ngoUserId, MatchDto match);
    Task StatsChangedAsync();
}

/// <summary>Turns text into a vector for similarity search (the "R" in RAG).</summary>
public interface IEmbeddingService
{
    Task<float[]> EmbedAsync(string text, CancellationToken ct = default);
}
