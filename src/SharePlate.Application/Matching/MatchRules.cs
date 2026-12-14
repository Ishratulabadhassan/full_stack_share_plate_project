using SharePlate.Domain.Entities;

namespace SharePlate.Application.Matching;

/// <summary>
/// One scoring rule for "how well does this NGO fit this donation?".
/// Open/Closed: to add a new criterion (e.g. NGO rating) you ADD a class implementing this
/// interface and register it in DI. MatchScorer never changes.
/// </summary>
public interface IMatchRule
{
    string Name { get; }
    /// <summary>Relative importance. Weights of all rules are normalised by the scorer.</summary>
    double Weight { get; }
    /// <summary>If true, a score of 0 removes the NGO from the candidate list.</summary>
    bool IsHardRequirement { get; }
    /// <summary>Returns 0..1 plus a short explanation.</summary>
    RuleResult Evaluate(Donation donation, Organization organization, DateTime nowUtc);
}

public readonly record struct RuleResult(double Score, string Note);

/// <summary>The NGO must accept this kind of food.</summary>
public sealed class FoodTypeRule : IMatchRule
{
    public string Name => "Food type";
    public double Weight => 0.25;
    public bool IsHardRequirement => true;

    public RuleResult Evaluate(Donation d, Organization o, DateTime now) =>
        o.Accepts(d.FoodType) ? new(1, $"accepts {d.FoodType}") : new(0, $"does not accept {d.FoodType}");
}

/// <summary>Prefers NGOs whose daily capacity covers the quantity.</summary>
public sealed class CapacityRule : IMatchRule
{
    public string Name => "Capacity";
    public double Weight => 0.25;
    public bool IsHardRequirement => false;

    public RuleResult Evaluate(Donation d, Organization o, DateTime now)
    {
        double ratio = o.CapacityKgPerDay / d.QuantityKg;
        return ratio >= 1
            ? new(1, $"capacity {o.CapacityKgPerDay:0} kg/day covers {d.QuantityKg:0.#} kg")
            : new(ratio, $"can take about {ratio:P0} of the quantity");
    }
}

/// <summary>Closer is better; beyond 30 km scores 0.</summary>
public sealed class DistanceRule : IMatchRule
{
    public const double MaxKm = 30;
    public string Name => "Distance";
    public double Weight => 0.30;
    public bool IsHardRequirement => false;

    public RuleResult Evaluate(Donation d, Organization o, DateTime now)
    {
        double km = d.Location.DistanceKmTo(o.Location);
        return new(Math.Max(0, 1 - km / MaxKm), $"{km:0.#} km away");
    }
}

/// <summary>Can the NGO collect before the food expires, given its pickup hours?</summary>
public sealed class TimingRule : IMatchRule
{
    public string Name => "Timing";
    public double Weight => 0.20;
    public bool IsHardRequirement => false;

    public RuleResult Evaluate(Donation d, Organization o, DateTime now)
    {
        // Pickup hours are local (Pakistan, UTC+5).
        var local = now.AddHours(5);
        if (o.IsPickupWindowOpen(local.Hour))
            return new(1, "pickup window open now");

        var nextStartLocal = local.Date.AddHours(o.PickupStartHour);
        if (nextStartLocal <= local) nextStartLocal = nextStartLocal.AddDays(1);
        var nextStartUtc = nextStartLocal.AddHours(-5);

        return nextStartUtc < d.ExpiresAt
            ? new(0.6, $"can collect from {o.PickupStartHour}:00, before expiry")
            : new(0.05, "pickup hours start after the food expires");
    }
}
