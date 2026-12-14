using Microsoft.EntityFrameworkCore;
using SharePlate.Application.Abstractions;
using SharePlate.Domain;
using SharePlate.Domain.Entities;

namespace SharePlate.Infrastructure.Persistence;

// EF Core implementations of the Application's repository interfaces.
// Repositories only add/query; AppDbContext (IUnitOfWork) commits.

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<AppUser?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
    public Task<AppUser?> GetByEmailAsync(string email, CancellationToken ct = default) => db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
    public Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) => db.Users.AnyAsync(u => u.Email == email, ct);
    public async Task AddAsync(AppUser user, CancellationToken ct = default) => await db.Users.AddAsync(user, ct);
}

public sealed class OrganizationRepository(AppDbContext db) : IOrganizationRepository
{
    public Task<Organization?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Organizations.FirstOrDefaultAsync(o => o.Id == id, ct);
    public Task<Organization?> GetByUserIdAsync(Guid userId, CancellationToken ct = default) => db.Organizations.FirstOrDefaultAsync(o => o.UserId == userId, ct);

    public async Task<IReadOnlyList<Organization>> GetVerifiedAsync(CancellationToken ct = default) =>
        await db.Organizations.Where(o => o.IsVerified).ToListAsync(ct);

    public async Task<IReadOnlyList<Organization>> GetAllAsync(CancellationToken ct = default) =>
        await db.Organizations.OrderBy(o => o.IsVerified).ThenBy(o => o.Name).ToListAsync(ct);

    public async Task AddAsync(Organization organization, CancellationToken ct = default) => await db.Organizations.AddAsync(organization, ct);
}

public sealed class DonationRepository(AppDbContext db) : IDonationRepository
{
    public Task<Donation?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.Donations.FirstOrDefaultAsync(d => d.Id == id, ct);

    public async Task<IReadOnlyList<Donation>> GetAvailableAsync(DateTime nowUtc, FoodType? foodType, string? city, CancellationToken ct = default)
    {
        var q = db.Donations.AsNoTracking()
            .Where(d => (d.Status == DonationStatus.Available || d.Status == DonationStatus.Requested) && d.ExpiresAt > nowUtc);
        if (foodType.HasValue) q = q.Where(d => d.FoodType == foodType.Value);
        if (!string.IsNullOrWhiteSpace(city))
        {
            var c = city.Trim().ToLower();
            q = q.Where(d => d.City.ToLower() == c);
        }
        return await q.OrderBy(d => d.ExpiresAt).Take(200).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Donation>> GetByDonorAsync(Guid donorId, CancellationToken ct = default) =>
        await db.Donations.AsNoTracking().Where(d => d.DonorId == donorId).OrderByDescending(d => d.CreatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<Donation>> GetOpenExpiredAsync(DateTime nowUtc, CancellationToken ct = default) =>
        await db.Donations
            .Where(d => (d.Status == DonationStatus.Available || d.Status == DonationStatus.Requested) && d.ExpiresAt <= nowUtc)
            .ToListAsync(ct);

    public async Task AddAsync(Donation donation, CancellationToken ct = default) => await db.Donations.AddAsync(donation, ct);
}

public sealed class DonationRequestRepository(AppDbContext db) : IDonationRequestRepository
{
    public Task<DonationRequest?> GetByIdAsync(Guid id, CancellationToken ct = default) => db.DonationRequests.FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyList<DonationRequest>> GetByDonationAsync(Guid donationId, CancellationToken ct = default) =>
        await db.DonationRequests.Include(r => r.Organization).Where(r => r.DonationId == donationId).OrderBy(r => r.CreatedAt).ToListAsync(ct);

    public Task<bool> ExistsAsync(Guid donationId, Guid organizationId, CancellationToken ct = default) =>
        db.DonationRequests.AnyAsync(r => r.DonationId == donationId && r.OrganizationId == organizationId, ct);

    public async Task AddAsync(DonationRequest request, CancellationToken ct = default) => await db.DonationRequests.AddAsync(request, ct);
}

public sealed class PickupRepository(AppDbContext db) : IPickupRepository
{
    public Task<Pickup?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Pickups.Include(p => p.Donation).FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<Pickup>> GetByOrganizationAsync(Guid organizationId, CancellationToken ct = default) =>
        await db.Pickups.AsNoTracking().Include(p => p.Donation)
            .Where(p => p.OrganizationId == organizationId).OrderByDescending(p => p.ScheduledAt).ToListAsync(ct);

    public async Task AddAsync(Pickup pickup, CancellationToken ct = default) => await db.Pickups.AddAsync(pickup, ct);
}

public sealed class MatchSuggestionRepository(AppDbContext db) : IMatchSuggestionRepository
{
    public async Task ReplaceForDonationAsync(Guid donationId, IEnumerable<MatchSuggestion> suggestions, CancellationToken ct = default)
    {
        var old = await db.MatchSuggestions.Where(m => m.DonationId == donationId).ToListAsync(ct);
        db.MatchSuggestions.RemoveRange(old);
        await db.MatchSuggestions.AddRangeAsync(suggestions, ct);
    }

    public async Task<IReadOnlyList<MatchSuggestion>> GetForDonationAsync(Guid donationId, CancellationToken ct = default) =>
        await db.MatchSuggestions.AsNoTracking().Include(m => m.Donation).Include(m => m.Organization)
            .Where(m => m.DonationId == donationId).OrderByDescending(m => m.Score).ToListAsync(ct);

    public async Task<IReadOnlyList<MatchSuggestion>> GetOpenForOrganizationAsync(Guid organizationId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        return await db.MatchSuggestions.AsNoTracking().Include(m => m.Donation).Include(m => m.Organization)
            .Where(m => m.OrganizationId == organizationId && m.Donation != null && m.Donation.ExpiresAt > now &&
                        (m.Donation.Status == DonationStatus.Available || m.Donation.Status == DonationStatus.Requested))
            .OrderByDescending(m => m.Score).ToListAsync(ct);
    }
}

public sealed class NotificationRepository(AppDbContext db) : INotificationRepository
{
    public async Task AddAsync(Notification notification, CancellationToken ct = default) => await db.Notifications.AddAsync(notification, ct);

    public async Task<IReadOnlyList<Notification>> GetForUserAsync(Guid userId, int take, CancellationToken ct = default) =>
        await db.Notifications.AsNoTracking().Where(n => n.UserId == userId).OrderByDescending(n => n.CreatedAt).Take(take).ToListAsync(ct);
}

public sealed class KnowledgeRepository(AppDbContext db) : IKnowledgeRepository
{
    public async Task<KnowledgeChunk?> GetBySourceAsync(string sourceType, Guid sourceId, CancellationToken ct = default) =>
        db.KnowledgeChunks.Local.FirstOrDefault(k => k.SourceType == sourceType && k.SourceId == sourceId)
        ?? await db.KnowledgeChunks.FirstOrDefaultAsync(k => k.SourceType == sourceType && k.SourceId == sourceId, ct);

    public async Task<IReadOnlyList<KnowledgeChunk>> GetForOrganizationsAsync(IEnumerable<Guid> organizationIds, CancellationToken ct = default)
    {
        var ids = organizationIds.ToList();
        return await db.KnowledgeChunks.AsNoTracking().Where(k => ids.Contains(k.OrganizationId)).ToListAsync(ct);
    }

    public async Task AddAsync(KnowledgeChunk chunk, CancellationToken ct = default) => await db.KnowledgeChunks.AddAsync(chunk, ct);
}
