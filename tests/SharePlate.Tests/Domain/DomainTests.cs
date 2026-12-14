using SharePlate.Domain;
using SharePlate.Domain.Common;
using SharePlate.Domain.Entities;

namespace SharePlate.Tests.Domain;

public class DonationTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc);

    public static Donation NewDonation(double kg = 20, double hoursToExpire = 4, FoodType type = FoodType.CookedMeal) =>
        Donation.Create(Guid.NewGuid(), "Biryani", null, type, kg, 60, Now.AddHours(-1), Now.AddHours(hoursToExpire),
            "Blue Area", "Islamabad", 33.71, 73.05, Now);

    [Fact]
    public void New_donation_is_available()
    {
        Assert.Equal(DonationStatus.Available, NewDonation().Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Quantity_must_be_positive(double kg)
    {
        Assert.Throws<DomainException>(() => NewDonation(kg: kg));
    }

    [Fact]
    public void Expiry_must_be_in_the_future()
    {
        Assert.Throws<DomainException>(() => NewDonation(hoursToExpire: -1));
    }

    [Fact]
    public void Full_lifecycle_request_assign_pickup_deliver()
    {
        var d = NewDonation();
        var ngo = Guid.NewGuid();

        d.MarkRequested(Now);
        d.AssignTo(ngo, Now);
        d.MarkPickedUp();
        d.MarkDelivered();

        Assert.Equal(DonationStatus.Delivered, d.Status);
        Assert.Equal(ngo, d.AssignedOrganizationId);
    }

    [Fact]
    public void Cannot_deliver_before_pickup()
    {
        var d = NewDonation();
        d.AssignTo(Guid.NewGuid(), Now);
        Assert.Throws<DomainException>(d.MarkDelivered);
    }

    [Fact]
    public void Cannot_request_expired_food()
    {
        var d = NewDonation(hoursToExpire: 1);
        Assert.Throws<DomainException>(() => d.MarkRequested(Now.AddHours(2)));
    }

    [Fact]
    public void ExpireIfDue_only_changes_open_expired_donations()
    {
        var d = NewDonation(hoursToExpire: 1);
        Assert.False(d.ExpireIfDue(Now));
        Assert.True(d.ExpireIfDue(Now.AddHours(2)));
        Assert.Equal(DonationStatus.Expired, d.Status);
    }

    [Fact]
    public void Cancelled_donation_cannot_be_assigned()
    {
        var d = NewDonation();
        d.Cancel();
        Assert.Throws<DomainException>(() => d.AssignTo(Guid.NewGuid(), Now));
    }
}

public class OrganizationAndGeoTests
{
    [Fact]
    public void Organization_accepts_only_its_food_types()
    {
        var org = Organization.Create(Guid.NewGuid(), "Hope Table", "Islamabad", 33.69, 73.06, 100,
            [FoodType.CookedMeal, FoodType.Bakery], 9, 21);

        Assert.True(org.Accepts(FoodType.Bakery));
        Assert.False(org.Accepts(FoodType.Dairy));
        Assert.Equal(2, org.FoodTypes().Count);
    }

    [Fact]
    public void Invalid_pickup_window_is_rejected()
    {
        Assert.Throws<DomainException>(() =>
            Organization.Create(Guid.NewGuid(), "X", "Lahore", 0, 0, 10, [FoodType.Produce], 20, 10));
    }

    [Fact]
    public void Distance_Islamabad_to_Rawalpindi_is_about_13_km()
    {
        var isb = new GeoPoint(33.6844, 73.0479);
        var rwp = new GeoPoint(33.5651, 73.0169);
        Assert.InRange(isb.DistanceKmTo(rwp), 12, 15);
    }

    [Fact]
    public void Pickup_must_be_picked_up_before_delivered()
    {
        var p = Pickup.Schedule(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow);
        Assert.Throws<DomainException>(() => p.MarkDelivered(10, DateTime.UtcNow));
        p.MarkPickedUp(DateTime.UtcNow);
        p.MarkDelivered(10, DateTime.UtcNow);
        Assert.Equal(PickupStatus.Delivered, p.Status);
    }
}
