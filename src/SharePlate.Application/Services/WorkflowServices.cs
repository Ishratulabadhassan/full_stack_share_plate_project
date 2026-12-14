using SharePlate.Application.Abstractions;
using SharePlate.Application.Common;
using SharePlate.Application.Contracts;
using SharePlate.Application.Matching;
using SharePlate.Domain.Entities;

namespace SharePlate.Application.Services;

/// <summary>NGO requests a donation; the donor accepts one request, which schedules a pickup.</summary>
public sealed class RequestService(
    IDonationRepository donations,
    IDonationRequestRepository requests,
    IOrganizationRepository organizations,
    IPickupRepository pickups,
    INotificationRepository notifications,
    IUnitOfWork unitOfWork,
    ICacheService cache,
    IRealtimeNotifier notifier,
    IClock clock)
{
    public async Task<DonationRequestDto> CreateAsync(Guid ngoUserId, Guid donationId, string? note, CancellationToken ct = default)
    {
        var org = await organizations.GetByUserIdAsync(ngoUserId, ct) ?? throw new ForbiddenException("NGO profile not found.");
        if (!org.IsVerified) throw new ForbiddenException("Your NGO must be verified by an admin before requesting food.");

        var donation = await donations.GetByIdAsync(donationId, ct) ?? throw new NotFoundException("Donation not found.");
        if (await requests.ExistsAsync(donationId, org.Id, ct)) throw new ConflictException("You already requested this donation.");

        donation.MarkRequested(clock.UtcNow);
        var request = DonationRequest.Create(donationId, org.Id, note, clock.UtcNow);
        await requests.AddAsync(request, ct);
        await notifications.AddAsync(Notification.Create(donation.DonorId, "New request",
            $"{org.Name} requested \"{donation.Title}\".", clock.UtcNow), ct);
        await unitOfWork.SaveChangesAsync(ct);

        cache.RemoveByPrefix(CacheKeys.AvailableDonationsPrefix);
        await notifier.DonationStatusChangedAsync(donation.DonorId, donation.ToDto());
        return new DonationRequestDto(request.Id, donationId, org.Id, org.Name, request.Note, request.Status, request.CreatedAt);
    }

    public async Task<IReadOnlyList<DonationRequestDto>> GetForDonationAsync(Guid donorId, Guid donationId, CancellationToken ct = default)
    {
        var donation = await donations.GetByIdAsync(donationId, ct) ?? throw new NotFoundException("Donation not found.");
        if (donation.DonorId != donorId) throw new ForbiddenException("Not your donation.");
        return (await requests.GetByDonationAsync(donationId, ct)).Select(r => r.ToDto()).ToList();
    }

    public async Task<PickupDto> AcceptAsync(Guid donorId, Guid requestId, CancellationToken ct = default)
    {
        var request = await requests.GetByIdAsync(requestId, ct) ?? throw new NotFoundException("Request not found.");
        var donation = await donations.GetByIdAsync(request.DonationId, ct) ?? throw new NotFoundException("Donation not found.");
        if (donation.DonorId != donorId) throw new ForbiddenException("Not your donation.");

        request.Accept();
        donation.AssignTo(request.OrganizationId, clock.UtcNow);
        foreach (var other in (await requests.GetByDonationAsync(donation.Id, ct)).Where(x => x.Id != request.Id))
            other.Reject();

        var pickup = Pickup.Schedule(donation.Id, request.OrganizationId, clock.UtcNow);
        await pickups.AddAsync(pickup, ct);

        var org = await organizations.GetByIdAsync(request.OrganizationId, ct);
        if (org is not null)
            await notifications.AddAsync(Notification.Create(org.UserId, "Request accepted",
                $"Collect \"{donation.Title}\" from {donation.PickupAddress}.", clock.UtcNow), ct);

        await unitOfWork.SaveChangesAsync(ct);
        cache.RemoveByPrefix(CacheKeys.AvailableDonationsPrefix);
        cache.Remove(CacheKeys.DashboardSummary);

        await notifier.DonationStatusChangedAsync(donorId, donation.ToDto());
        await notifier.StatsChangedAsync();

        return new PickupDto(pickup.Id, donation.Id, donation.Title, donation.PickupAddress, donation.QuantityKg,
            pickup.OrganizationId, pickup.Status, pickup.ScheduledAt, null, null, null);
    }
}

/// <summary>NGO marks a scheduled pickup as collected, then delivered.</summary>
public sealed class PickupService(
    IPickupRepository pickups,
    IDonationRepository donations,
    IOrganizationRepository organizations,
    KnowledgeService knowledge,
    IUnitOfWork unitOfWork,
    ICacheService cache,
    IRealtimeNotifier notifier,
    IClock clock)
{
    public async Task<IReadOnlyList<PickupDto>> GetMineAsync(Guid ngoUserId, CancellationToken ct = default)
    {
        var org = await organizations.GetByUserIdAsync(ngoUserId, ct) ?? throw new ForbiddenException("NGO profile not found.");
        return (await pickups.GetByOrganizationAsync(org.Id, ct)).Select(p => p.ToDto()).ToList();
    }

    public async Task<PickupDto> MarkPickedUpAsync(Guid ngoUserId, Guid pickupId, CancellationToken ct = default)
    {
        var (pickup, donation, _) = await LoadOwnedAsync(ngoUserId, pickupId, ct);
        pickup.MarkPickedUp(clock.UtcNow);
        donation.MarkPickedUp();
        await unitOfWork.SaveChangesAsync(ct);
        await PublishAsync(donation);
        return pickup.ToDto();
    }

    public async Task<PickupDto> MarkDeliveredAsync(Guid ngoUserId, Guid pickupId, int beneficiaries, CancellationToken ct = default)
    {
        var (pickup, donation, org) = await LoadOwnedAsync(ngoUserId, pickupId, ct);
        pickup.MarkDelivered(beneficiaries, clock.UtcNow);
        donation.MarkDelivered();

        // Every completed delivery becomes new knowledge for future AI matches.
        await knowledge.IndexDeliveryAsync(pickup, donation, org, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await PublishAsync(donation);
        return pickup.ToDto();
    }

    private async Task<(Pickup, Donation, Organization)> LoadOwnedAsync(Guid ngoUserId, Guid pickupId, CancellationToken ct)
    {
        var org = await organizations.GetByUserIdAsync(ngoUserId, ct) ?? throw new ForbiddenException("NGO profile not found.");
        var pickup = await pickups.GetByIdAsync(pickupId, ct) ?? throw new NotFoundException("Pickup not found.");
        if (pickup.OrganizationId != org.Id) throw new ForbiddenException("This pickup belongs to another NGO.");
        var donation = await donations.GetByIdAsync(pickup.DonationId, ct) ?? throw new NotFoundException("Donation not found.");
        return (pickup, donation, org);
    }

    private async Task PublishAsync(Donation donation)
    {
        cache.Remove(CacheKeys.DashboardSummary);
        await notifier.DonationStatusChangedAsync(donation.DonorId, donation.ToDto());
        await notifier.StatsChangedAsync();
    }
}

public sealed class OrganizationService(IOrganizationRepository organizations, KnowledgeService knowledge, IUnitOfWork unitOfWork)
{
    public async Task<IReadOnlyList<OrganizationDto>> GetAllAsync(CancellationToken ct = default) =>
        (await organizations.GetAllAsync(ct)).Select(o => o.ToDto()).ToList();

    public async Task<OrganizationDto> GetMineAsync(Guid ngoUserId, CancellationToken ct = default) =>
        (await organizations.GetByUserIdAsync(ngoUserId, ct) ?? throw new NotFoundException("NGO profile not found.")).ToDto();

    public async Task<OrganizationDto> VerifyAsync(Guid organizationId, CancellationToken ct = default)
    {
        var org = await organizations.GetByIdAsync(organizationId, ct) ?? throw new NotFoundException("NGO not found.");
        org.Verify();
        await knowledge.IndexOrganizationAsync(org, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return org.ToDto();
    }
}

public sealed class MatchQueryService(IMatchSuggestionRepository suggestions, IOrganizationRepository organizations, IMatchingQueue queue)
{
    public async Task<IReadOnlyList<MatchDto>> GetForNgoUserAsync(Guid ngoUserId, CancellationToken ct = default)
    {
        var org = await organizations.GetByUserIdAsync(ngoUserId, ct) ?? throw new ForbiddenException("NGO profile not found.");
        return (await suggestions.GetOpenForOrganizationAsync(org.Id, ct)).Select(m => m.ToDto()).ToList();
    }

    public async Task<IReadOnlyList<MatchDto>> GetForDonationAsync(Guid donationId, CancellationToken ct = default) =>
        (await suggestions.GetForDonationAsync(donationId, ct)).Select(m => m.ToDto()).ToList();

    public ValueTask RequeueAsync(Guid donationId, CancellationToken ct = default) => queue.EnqueueAsync(donationId, ct);
}

public sealed class ReportService(IReportQueries queries, ICacheService cache, IClock clock)
{
    public Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct = default) =>
        cache.GetOrCreateAsync(CacheKeys.DashboardSummary, TimeSpan.FromSeconds(30), () => queries.GetSummaryAsync(ct));

    public Task<IReadOnlyList<DonationDto>> GetDonationsAsync(DonationFilter filter, CancellationToken ct = default) =>
        queries.GetDonationsAsync(filter, ct);

    public Task<IReadOnlyList<DailyPointDto>> GetDailyAsync(int days, CancellationToken ct = default) =>
        queries.GetDailyAsync(clock.UtcNow.Date.AddDays(-Math.Clamp(days, 1, 90) + 1), ct);
}

public sealed class NotificationService(INotificationRepository notifications)
{
    public async Task<IReadOnlyList<NotificationDto>> GetMineAsync(Guid userId, CancellationToken ct = default) =>
        (await notifications.GetForUserAsync(userId, 50, ct)).Select(n => n.ToDto()).ToList();
}
