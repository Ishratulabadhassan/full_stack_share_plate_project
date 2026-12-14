using SharePlate.Domain.Common;

namespace SharePlate.Domain.Entities;

/// <summary>Anyone who signs in: a restaurant/donor, an NGO account, or an admin.</summary>
public class AppUser : Entity
{
    public string FullName { get; private set; } = "";
    public string Email { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public Role Role { get; private set; }
    public string City { get; private set; } = "";
    public string? Phone { get; private set; }
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public GeoPoint Location => new(Latitude, Longitude);

    private AppUser() { } // for EF Core

    public static AppUser Create(string fullName, string email, Role role, string city,
        double latitude, double longitude, string? phone, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(fullName)) throw new DomainException("Full name is required.");
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) throw new DomainException("A valid email is required.");

        return new AppUser
        {
            FullName = fullName.Trim(),
            Email = email.Trim().ToLowerInvariant(),
            Role = role,
            City = city.Trim(),
            Latitude = latitude,
            Longitude = longitude,
            Phone = phone,
            CreatedAt = nowUtc
        };
    }

    public void SetPasswordHash(string hash) => PasswordHash = hash;
}
