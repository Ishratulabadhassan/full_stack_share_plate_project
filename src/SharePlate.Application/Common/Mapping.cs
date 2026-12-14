using SharePlate.Application.Contracts;
using SharePlate.Domain.Entities;

namespace SharePlate.Application.Common;

/// <summary>Entity → DTO conversions in one place (Single Responsibility: services don't build DTOs by hand).</summary>
public static class Mapping
{
    public static DonationDto ToDto(this Donation d) => new(
        d.Id, d.DonorId, d.Title, d.Description, d.FoodType, d.QuantityKg, d.Servings,
        d.PreparedAt, d.ExpiresAt, d.PickupAddress, d.City, d.Latitude, d.Longitude,
        d.Status, d.CreatedAt, d.AssignedOrganizationId);

    public static DonationRequestDto ToDto(this DonationRequest r) => new(
        r.Id, r.DonationId, r.OrganizationId, r.Organization?.Name ?? "NGO", r.Note, r.Status, r.CreatedAt);

    public static PickupDto ToDto(this Pickup p) => new(
        p.Id, p.DonationId, p.Donation?.Title ?? "", p.Donation?.PickupAddress ?? "", p.Donation?.QuantityKg ?? 0,
        p.OrganizationId, p.Status, p.ScheduledAt, p.PickedUpAt, p.DeliveredAt, p.BeneficiariesServed);

    public static MatchDto ToDto(this MatchSuggestion m) => new(
        m.DonationId, m.Donation?.Title ?? "", m.OrganizationId, m.Organization?.Name ?? "",
        m.Score, m.Reason, m.Source, m.CreatedAt);

    public static OrganizationDto ToDto(this Organization o) => new(
        o.Id, o.UserId, o.Name, o.City, o.CapacityKgPerDay, o.FoodTypes().ToList(),
        o.PickupStartHour, o.PickupEndHour, o.IsVerified);

    public static NotificationDto ToDto(this Notification n) => new(n.Id, n.Title, n.Message, n.IsRead, n.CreatedAt);
}
