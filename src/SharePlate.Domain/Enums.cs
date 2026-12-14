namespace SharePlate.Domain;

public enum Role { Donor = 1, Ngo = 2, Admin = 3 }

public enum FoodType { CookedMeal = 1, Bakery = 2, Produce = 3, Dairy = 4, Packaged = 5, Beverages = 6 }

/// <summary>Lifecycle: Available → Requested → Assigned → PickedUp → Delivered (or Cancelled / Expired).</summary>
public enum DonationStatus { Available = 1, Requested = 2, Assigned = 3, PickedUp = 4, Delivered = 5, Expired = 6, Cancelled = 7 }

public enum RequestStatus { Pending = 1, Accepted = 2, Rejected = 3 }

public enum PickupStatus { Scheduled = 1, PickedUp = 2, Delivered = 3 }
