using SharePlate.Domain;

namespace SharePlate.Shared.UI.Services;

/// <summary>City presets so users don't have to type coordinates. Lat/lng can still be edited on the form.</summary>
public static class Cities
{
    public static readonly IReadOnlyList<(string Name, double Lat, double Lng)> All =
    [
        ("Islamabad", 33.6844, 73.0479),
        ("Rawalpindi", 33.5651, 73.0169),
        ("Lahore", 31.5204, 74.3587),
        ("Karachi", 24.8607, 67.0011),
        ("Peshawar", 34.0151, 71.5249),
        ("Quetta", 30.1798, 66.9750),
        ("Multan", 30.1575, 71.5249),
        ("Faisalabad", 31.4504, 73.1350),
        ("Gilgit", 35.9208, 74.3080),
        ("Skardu", 35.2971, 75.6333)
    ];

    public static (double Lat, double Lng) Coordinates(string city)
    {
        var match = All.FirstOrDefault(c => c.Name.Equals(city, StringComparison.OrdinalIgnoreCase));
        return match.Name is null ? (33.6844, 73.0479) : (match.Lat, match.Lng);
    }
}

public static class Display
{
    public static string Food(FoodType t) => t switch
    {
        FoodType.CookedMeal => "Cooked meal",
        _ => t.ToString()
    };

    public static string Local(DateTime utc) => utc.ToLocalTime().ToString("dd MMM, HH:mm");

    public static string TimeLeft(DateTime expiresUtc)
    {
        var left = expiresUtc - DateTime.UtcNow;
        if (left <= TimeSpan.Zero) return "expired";
        return left.TotalHours >= 1 ? $"{(int)left.TotalHours}h {left.Minutes}m left" : $"{left.Minutes}m left";
    }
}
