namespace SharePlate.Domain.Common;

/// <summary>Base class for every table-backed entity: gives it a Guid identity.</summary>
public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.NewGuid();
}

/// <summary>Thrown when a business rule is broken (e.g. delivering a donation that was never picked up).</summary>
public sealed class DomainException(string message) : Exception(message) { }

/// <summary>A latitude/longitude pair with a distance calculation (haversine formula).</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude)
{
    private const double EarthRadiusKm = 6371.0;

    public double DistanceKmTo(GeoPoint other)
    {
        double dLat = ToRad(other.Latitude - Latitude);
        double dLon = ToRad(other.Longitude - Longitude);
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(ToRad(Latitude)) * Math.Cos(ToRad(other.Latitude)) *
                   Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double ToRad(double deg) => deg * Math.PI / 180.0;
}
