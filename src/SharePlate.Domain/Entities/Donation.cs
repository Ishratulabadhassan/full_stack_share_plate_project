using SharePlate.Domain.Common;

namespace SharePlate.Domain.Entities;

/// <summary>
/// Surplus food listed by a donor. All status changes go through methods,
/// so an invalid transition (e.g. Available → Delivered) is impossible.
/// </summary>
public class Donation : Entity
{
    public Guid DonorId { get; private set; }
    public string Title { get; private set; } = "";
    public string? Description { get; private set; }
    public FoodType FoodType { get; private set; }
    public double QuantityKg { get; private set; }
    public int Servings { get; private set; }
    public DateTime PreparedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public string PickupAddress { get; private set; } = "";
    public string City { get; private set; } = "";
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public DonationStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public Guid? AssignedOrganizationId { get; private set; }

    public GeoPoint Location => new(Latitude, Longitude);

    private Donation() { }

    public static Donation Create(Guid donorId, string title, string? description, FoodType foodType,
        double quantityKg, int servings, DateTime preparedAt, DateTime expiresAt,
        string pickupAddress, string city, double lat, double lng, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new DomainException("Title is required.");
        if (quantityKg <= 0) throw new DomainException("Quantity must be greater than zero.");
        if (servings < 0) throw new DomainException("Servings cannot be negative.");
        if (expiresAt <= nowUtc) throw new DomainException("Expiry time must be in the future.");
        if (preparedAt > expiresAt) throw new DomainException("Food cannot be prepared after it expires.");
        if (string.IsNullOrWhiteSpace(pickupAddress)) throw new DomainException("Pickup address is required.");

        return new Donation
        {
            DonorId = donorId,
            Title = title.Trim(),
            Description = description?.Trim(),
            FoodType = foodType,
            QuantityKg = quantityKg,
            Servings = servings,
            PreparedAt = preparedAt,
            ExpiresAt = expiresAt,
            PickupAddress = pickupAddress.Trim(),
            City = city.Trim(),
            Latitude = lat,
            Longitude = lng,
            Status = DonationStatus.Available,
            CreatedAt = nowUtc
        };
    }

    public bool IsOpen => Status is DonationStatus.Available or DonationStatus.Requested;
    public bool IsExpired(DateTime nowUtc) => ExpiresAt <= nowUtc;
    public double HoursUntilExpiry(DateTime nowUtc) => (ExpiresAt - nowUtc).TotalHours;

    public void EnsureOpenForRequests(DateTime nowUtc)
    {
        if (IsExpired(nowUtc)) throw new DomainException("This donation has expired.");
        if (!IsOpen) throw new DomainException($"This donation is already {Status}.");
    }

    public void MarkRequested(DateTime nowUtc)
    {
        EnsureOpenForRequests(nowUtc);
        Status = DonationStatus.Requested;
    }

    public void AssignTo(Guid organizationId, DateTime nowUtc)
    {
        EnsureOpenForRequests(nowUtc);
        AssignedOrganizationId = organizationId;
        Status = DonationStatus.Assigned;
    }

    public void MarkPickedUp()
    {
        if (Status != DonationStatus.Assigned) throw new DomainException("Only an assigned donation can be picked up.");
        Status = DonationStatus.PickedUp;
    }

    public void MarkDelivered()
    {
        if (Status != DonationStatus.PickedUp) throw new DomainException("Only a picked-up donation can be delivered.");
        Status = DonationStatus.Delivered;
    }

    public void Cancel()
    {
        if (!IsOpen) throw new DomainException("Only open donations can be cancelled.");
        Status = DonationStatus.Cancelled;
    }

    /// <summary>Marks an open donation as expired. Returns true if the status changed.</summary>
    public bool ExpireIfDue(DateTime nowUtc)
    {
        if (!IsOpen || !IsExpired(nowUtc)) return false;
        Status = DonationStatus.Expired;
        return true;
    }
}
