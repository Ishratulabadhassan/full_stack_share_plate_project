using SharePlate.Application.Abstractions;
using SharePlate.Application.Common;
using SharePlate.Application.Contracts;
using SharePlate.Domain;
using SharePlate.Domain.Entities;

namespace SharePlate.Application.Services;

/// <summary>Donor-side use cases: list surplus food, see own donations, cancel. NGOs browse available food.</summary>
public sealed class DonationService(
    IDonationRepository donations,
    IUnitOfWork unitOfWork,
    ICacheService cache,
    IMatchingQueue matchingQueue,
    IRealtimeNotifier notifier,
    IClock clock)
{
    /// <summary>Available list is read constantly by NGOs → cached for 2 minutes, cleared on any change.</summary>
    public static readonly TimeSpan AvailableCacheTtl = TimeSpan.FromMinutes(2);

    public async Task<DonationDto> CreateAsync(Guid donorId, CreateDonationRequest r, CancellationToken ct = default)
    {
        var donation = Donation.Create(donorId, r.Title, r.Description, r.FoodType, r.QuantityKg, r.Servings,
            r.PreparedAt.ToUniversalTime(), r.ExpiresAt.ToUniversalTime(), r.PickupAddress, r.City, r.Latitude, r.Longitude, clock.UtcNow);

        await donations.AddAsync(donation, ct);
        await unitOfWork.SaveChangesAsync(ct);

        InvalidateCaches();
        var dto = donation.ToDto();

        // Slow AI work goes to the background queue so the donor gets an instant response.
        await matchingQueue.EnqueueAsync(donation.Id, ct);
        await notifier.DonationCreatedAsync(dto);
        await notifier.StatsChangedAsync();
        return dto;
    }

    public Task<IReadOnlyList<DonationDto>> GetAvailableAsync(FoodType? foodType, string? city, CancellationToken ct = default) =>
        cache.GetOrCreateAsync(CacheKeys.AvailableDonations(foodType?.ToString(), city), AvailableCacheTtl, async () =>
        {
            var list = await donations.GetAvailableAsync(clock.UtcNow, foodType, city, ct);
            return (IReadOnlyList<DonationDto>)list.Select(d => d.ToDto()).ToList();
        });

    public async Task<IReadOnlyList<DonationDto>> GetMineAsync(Guid donorId, CancellationToken ct = default) =>
        (await donations.GetByDonorAsync(donorId, ct)).Select(d => d.ToDto()).ToList();

    public async Task<DonationDto> GetAsync(Guid id, CancellationToken ct = default) =>
        (await donations.GetByIdAsync(id, ct) ?? throw new NotFoundException("Donation not found.")).ToDto();

    public async Task<DonationDto> CancelAsync(Guid donorId, Guid donationId, CancellationToken ct = default)
    {
        var donation = await donations.GetByIdAsync(donationId, ct) ?? throw new NotFoundException("Donation not found.");
        if (donation.DonorId != donorId) throw new ForbiddenException("You can only cancel your own donations.");

        donation.Cancel();
        await unitOfWork.SaveChangesAsync(ct);
        InvalidateCaches();

        var dto = donation.ToDto();
        await notifier.DonationStatusChangedAsync(donorId, dto);
        await notifier.StatsChangedAsync();
        return dto;
    }

    /// <summary>Called periodically by a background worker: open donations past expiry become Expired.</summary>
    public async Task<int> ExpireDueAsync(CancellationToken ct = default)
    {
        var due = await donations.GetOpenExpiredAsync(clock.UtcNow, ct);
        int changed = due.Count(d => d.ExpireIfDue(clock.UtcNow));
        if (changed > 0)
        {
            await unitOfWork.SaveChangesAsync(ct);
            InvalidateCaches();
            await notifier.StatsChangedAsync();
        }
        return changed;
    }

    private void InvalidateCaches()
    {
        cache.RemoveByPrefix(CacheKeys.AvailableDonationsPrefix);
        cache.Remove(CacheKeys.DashboardSummary);
    }
}
