using SharePlate.Application.Contracts;
using SharePlate.Domain;
using SharePlate.Domain.Entities;

namespace SharePlate.Application.Abstractions;

// Interface Segregation: one small repository interface per aggregate, holding only
// the queries the use cases actually need. Infrastructure implements them with EF Core.

public interface IUserRepository
{
    Task<AppUser?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<AppUser?> GetByEmailAsync(string email, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(string email, CancellationToken ct = default);
    Task AddAsync(AppUser user, CancellationToken ct = default);
}

public interface IOrganizationRepository
{
    Task<Organization?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Organization?> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<Organization>> GetVerifiedAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Organization>> GetAllAsync(CancellationToken ct = default);
    Task AddAsync(Organization organization, CancellationToken ct = default);
}

public interface IDonationRepository
{
    Task<Donation?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Donation>> GetAvailableAsync(DateTime nowUtc, FoodType? foodType, string? city, CancellationToken ct = default);
    Task<IReadOnlyList<Donation>> GetByDonorAsync(Guid donorId, CancellationToken ct = default);
    Task<IReadOnlyList<Donation>> GetOpenExpiredAsync(DateTime nowUtc, CancellationToken ct = default);
    Task AddAsync(Donation donation, CancellationToken ct = default);
}

public interface IDonationRequestRepository
{
    Task<DonationRequest?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<DonationRequest>> GetByDonationAsync(Guid donationId, CancellationToken ct = default);
    Task<bool> ExistsAsync(Guid donationId, Guid organizationId, CancellationToken ct = default);
    Task AddAsync(DonationRequest request, CancellationToken ct = default);
}

public interface IPickupRepository
{
    Task<Pickup?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Pickup>> GetByOrganizationAsync(Guid organizationId, CancellationToken ct = default);
    Task AddAsync(Pickup pickup, CancellationToken ct = default);
}

public interface IMatchSuggestionRepository
{
    Task ReplaceForDonationAsync(Guid donationId, IEnumerable<MatchSuggestion> suggestions, CancellationToken ct = default);
    Task<IReadOnlyList<MatchSuggestion>> GetForDonationAsync(Guid donationId, CancellationToken ct = default);
    Task<IReadOnlyList<MatchSuggestion>> GetOpenForOrganizationAsync(Guid organizationId, CancellationToken ct = default);
}

public interface INotificationRepository
{
    Task AddAsync(Notification notification, CancellationToken ct = default);
    Task<IReadOnlyList<Notification>> GetForUserAsync(Guid userId, int take, CancellationToken ct = default);
}

public interface IKnowledgeRepository
{
    Task<KnowledgeChunk?> GetBySourceAsync(string sourceType, Guid sourceId, CancellationToken ct = default);
    Task<IReadOnlyList<KnowledgeChunk>> GetForOrganizationsAsync(IEnumerable<Guid> organizationIds, CancellationToken ct = default);
    Task AddAsync(KnowledgeChunk chunk, CancellationToken ct = default);
}

/// <summary>Read-only reporting queries for the admin dashboard (kept apart from the write repositories).</summary>
public interface IReportQueries
{
    Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct = default);
    Task<IReadOnlyList<DonationDto>> GetDonationsAsync(DonationFilter filter, CancellationToken ct = default);
    Task<IReadOnlyList<DailyPointDto>> GetDailyAsync(DateTime fromUtc, CancellationToken ct = default);
}

/// <summary>Commits everything the repositories changed, as one transaction.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
