using SharePlate.Domain.Common;

namespace SharePlate.Domain.Entities;

/// <summary>An NGO asking a donor for a specific donation.</summary>
public class DonationRequest : Entity
{
    public Guid DonationId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string? Note { get; private set; }
    public RequestStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public Donation? Donation { get; private set; }
    public Organization? Organization { get; private set; }

    private DonationRequest() { }

    public static DonationRequest Create(Guid donationId, Guid organizationId, string? note, DateTime nowUtc) => new()
    {
        DonationId = donationId,
        OrganizationId = organizationId,
        Note = note?.Trim(),
        Status = RequestStatus.Pending,
        CreatedAt = nowUtc
    };

    public void Accept()
    {
        if (Status != RequestStatus.Pending) throw new DomainException("Only pending requests can be accepted.");
        Status = RequestStatus.Accepted;
    }

    public void Reject()
    {
        if (Status == RequestStatus.Pending) Status = RequestStatus.Rejected;
    }
}

/// <summary>Tracks collection and delivery of an assigned donation.</summary>
public class Pickup : Entity
{
    public Guid DonationId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public PickupStatus Status { get; private set; }
    public DateTime ScheduledAt { get; private set; }
    public DateTime? PickedUpAt { get; private set; }
    public DateTime? DeliveredAt { get; private set; }
    public int? BeneficiariesServed { get; private set; }

    public Donation? Donation { get; private set; }
    public Organization? Organization { get; private set; }

    private Pickup() { }

    public static Pickup Schedule(Guid donationId, Guid organizationId, DateTime nowUtc) => new()
    {
        DonationId = donationId,
        OrganizationId = organizationId,
        Status = PickupStatus.Scheduled,
        ScheduledAt = nowUtc
    };

    public void MarkPickedUp(DateTime nowUtc)
    {
        if (Status != PickupStatus.Scheduled) throw new DomainException("Pickup is not in the scheduled state.");
        Status = PickupStatus.PickedUp;
        PickedUpAt = nowUtc;
    }

    public void MarkDelivered(int beneficiariesServed, DateTime nowUtc)
    {
        if (Status != PickupStatus.PickedUp) throw new DomainException("Food must be picked up before it is delivered.");
        if (beneficiariesServed < 0) throw new DomainException("Beneficiaries cannot be negative.");
        Status = PickupStatus.Delivered;
        DeliveredAt = nowUtc;
        BeneficiariesServed = beneficiariesServed;
    }
}

/// <summary>AI/rule output: how well an NGO fits a donation, with a human-readable reason.</summary>
public class MatchSuggestion : Entity
{
    public Guid DonationId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public double Score { get; private set; }
    public string Reason { get; private set; } = "";
    public string Source { get; private set; } = "";
    public DateTime CreatedAt { get; private set; }

    public Donation? Donation { get; private set; }
    public Organization? Organization { get; private set; }

    private MatchSuggestion() { }

    public static MatchSuggestion Create(Guid donationId, Guid organizationId, double score, string reason, string source, DateTime nowUtc) => new()
    {
        DonationId = donationId,
        OrganizationId = organizationId,
        Score = Math.Clamp(Math.Round(score, 1), 0, 100),
        Reason = reason,
        Source = source,
        CreatedAt = nowUtc
    };
}

public class Notification : Entity
{
    public Guid UserId { get; private set; }
    public string Title { get; private set; } = "";
    public string Message { get; private set; } = "";
    public bool IsRead { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Notification() { }

    public static Notification Create(Guid userId, string title, string message, DateTime nowUtc) => new()
    {
        UserId = userId, Title = title, Message = message, CreatedAt = nowUtc
    };

    public void MarkRead() => IsRead = true;
}

/// <summary>
/// One piece of text the AI can retrieve (RAG): an NGO profile or a past delivery.
/// Embedding is the vector used for similarity search.
/// </summary>
public class KnowledgeChunk : Entity
{
    public string SourceType { get; private set; } = "";
    public Guid SourceId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Text { get; private set; } = "";
    public float[] Embedding { get; private set; } = [];
    public DateTime UpdatedAt { get; private set; }

    private KnowledgeChunk() { }

    public static KnowledgeChunk Create(string sourceType, Guid sourceId, Guid organizationId, string text, float[] embedding, DateTime nowUtc) => new()
    {
        SourceType = sourceType, SourceId = sourceId, OrganizationId = organizationId,
        Text = text, Embedding = embedding, UpdatedAt = nowUtc
    };

    public void Update(string text, float[] embedding, DateTime nowUtc)
    {
        Text = text;
        Embedding = embedding;
        UpdatedAt = nowUtc;
    }
}
