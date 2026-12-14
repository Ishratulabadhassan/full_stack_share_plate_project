using SharePlate.Domain.Common;

namespace SharePlate.Domain.Entities;

/// <summary>NGO profile linked to an NGO user. Holds what the AI matcher needs: food types, capacity, pickup hours, location.</summary>
public class Organization : Entity
{
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = "";
    public string City { get; private set; } = "";
    public string? Description { get; private set; }
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public double CapacityKgPerDay { get; private set; }
    /// <summary>Stored as CSV, e.g. "CookedMeal,Bakery". Use <see cref="Accepts"/> and <see cref="FoodTypes"/>.</summary>
    public string AcceptedFoodTypes { get; private set; } = "";
    public int PickupStartHour { get; private set; }
    public int PickupEndHour { get; private set; }
    public bool IsVerified { get; private set; }

    public GeoPoint Location => new(Latitude, Longitude);

    private Organization() { }

    public static Organization Create(Guid userId, string name, string city, double lat, double lng,
        double capacityKgPerDay, IEnumerable<FoodType> foodTypes, int pickupStartHour, int pickupEndHour, string? description = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Organization name is required.");
        if (capacityKgPerDay <= 0) throw new DomainException("Capacity must be greater than zero.");
        if (pickupStartHour is < 0 or > 23 || pickupEndHour is < 1 or > 24 || pickupEndHour <= pickupStartHour)
            throw new DomainException("Pickup hours must be a valid window, e.g. 9 to 21.");

        var types = foodTypes.Distinct().ToList();
        if (types.Count == 0) throw new DomainException("Choose at least one food type the NGO accepts.");

        return new Organization
        {
            UserId = userId,
            Name = name.Trim(),
            City = city.Trim(),
            Latitude = lat,
            Longitude = lng,
            CapacityKgPerDay = capacityKgPerDay,
            AcceptedFoodTypes = string.Join(',', types),
            PickupStartHour = pickupStartHour,
            PickupEndHour = pickupEndHour,
            Description = description
        };
    }

    public IReadOnlyList<FoodType> FoodTypes() =>
        AcceptedFoodTypes.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => Enum.Parse<FoodType>(s))
            .ToList();

    public bool Accepts(FoodType type) => FoodTypes().Contains(type);

    public bool IsPickupWindowOpen(int hour) => hour >= PickupStartHour && hour < PickupEndHour;

    public void Verify() => IsVerified = true;
}
