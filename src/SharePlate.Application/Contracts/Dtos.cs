using System.Text.Json;
using System.Text.Json.Serialization;
using SharePlate.Domain;

namespace SharePlate.Application.Contracts;

// Data Transfer Objects: the shapes that travel over REST/SignalR.
// The API, the MAUI app and the PWA all use these same records, so a field is defined once.

public record RegisterRequest(
    string FullName, string Email, string Password, Role Role,
    string City, double Latitude, double Longitude, string? Phone,
    // NGO-only fields (ignored for donors)
    string? OrganizationName = null, double? CapacityKgPerDay = null,
    List<FoodType>? AcceptedFoodTypes = null, int? PickupStartHour = null, int? PickupEndHour = null,
    string? OrganizationDescription = null);

public record LoginRequest(string Email, string Password);

public record AuthResponse(string Token, DateTime ExpiresAt, Guid UserId, string FullName, string Email, Role Role);

public record CreateDonationRequest(
    string Title, string? Description, FoodType FoodType, double QuantityKg, int Servings,
    DateTime PreparedAt, DateTime ExpiresAt, string PickupAddress, string City, double Latitude, double Longitude);

public record DonationDto(
    Guid Id, Guid DonorId, string Title, string? Description, FoodType FoodType, double QuantityKg, int Servings,
    DateTime PreparedAt, DateTime ExpiresAt, string PickupAddress, string City, double Latitude, double Longitude,
    DonationStatus Status, DateTime CreatedAt, Guid? AssignedOrganizationId);

public record CreateDonationRequestBody(string? Note);

public record DonationRequestDto(Guid Id, Guid DonationId, Guid OrganizationId, string OrganizationName,
    string? Note, RequestStatus Status, DateTime CreatedAt);

public record PickupDto(Guid Id, Guid DonationId, string DonationTitle, string PickupAddress, double QuantityKg,
    Guid OrganizationId, PickupStatus Status, DateTime ScheduledAt, DateTime? PickedUpAt, DateTime? DeliveredAt,
    int? BeneficiariesServed);

public record DeliverPickupBody(int BeneficiariesServed);

public record MatchDto(Guid DonationId, string DonationTitle, Guid OrganizationId, string OrganizationName,
    double Score, string Reason, string Source, DateTime CreatedAt);

public record OrganizationDto(Guid Id, Guid UserId, string Name, string City, double CapacityKgPerDay,
    List<FoodType> AcceptedFoodTypes, int PickupStartHour, int PickupEndHour, bool IsVerified);

public record NotificationDto(Guid Id, string Title, string Message, bool IsRead, DateTime CreatedAt);

public record DashboardSummaryDto(int TotalDonations, int AvailableNow, int InProgress, int Delivered,
    double KgRescued, int MealsServed, int VerifiedNgos);

public record DailyPointDto(DateTime Day, int Donations, double Kg);

public record DonationFilter(DonationStatus? Status = null, FoodType? FoodType = null, string? City = null,
    string? Search = null, DateTime? From = null, DateTime? To = null);

/// <summary>Shared JSON settings so enums travel as readable strings ("CookedMeal") everywhere.</summary>
public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = Create();

    public static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }
}

/// <summary>SignalR event names used by the API hub and the clients.</summary>
public static class LiveEvents
{
    public const string HubPath = "/hubs/live";
    public const string DonationCreated = "DonationCreated";
    public const string DonationStatusChanged = "DonationStatusChanged";
    public const string MatchSuggested = "MatchSuggested";
    public const string StatsChanged = "StatsChanged";
}
