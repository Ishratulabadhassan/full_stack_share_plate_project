using Microsoft.EntityFrameworkCore;
using SharePlate.Application.Abstractions;
using SharePlate.Application.Common;
using SharePlate.Application.Contracts;
using SharePlate.Domain;

namespace SharePlate.Infrastructure.Persistence;

/// <summary>Read-only queries behind the admin dashboard cards, table and chart.</summary>
public sealed class ReportQueries(AppDbContext db) : IReportQueries
{
    public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var donations = db.Donations.AsNoTracking();

        int total = await donations.CountAsync(ct);
        int available = await donations.CountAsync(d => (d.Status == DonationStatus.Available || d.Status == DonationStatus.Requested) && d.ExpiresAt > now, ct);
        int inProgress = await donations.CountAsync(d => d.Status == DonationStatus.Assigned || d.Status == DonationStatus.PickedUp, ct);
        int delivered = await donations.CountAsync(d => d.Status == DonationStatus.Delivered, ct);
        double kg = await donations.Where(d => d.Status == DonationStatus.Delivered).SumAsync(d => (double?)d.QuantityKg, ct) ?? 0;
        int meals = await db.Pickups.AsNoTracking().SumAsync(p => (int?)p.BeneficiariesServed, ct) ?? 0;
        int ngos = await db.Organizations.CountAsync(o => o.IsVerified, ct);

        return new DashboardSummaryDto(total, available, inProgress, delivered, Math.Round(kg, 1), meals, ngos);
    }

    public async Task<IReadOnlyList<DonationDto>> GetDonationsAsync(DonationFilter f, CancellationToken ct = default)
    {
        var q = db.Donations.AsNoTracking().AsQueryable();
        if (f.Status.HasValue) q = q.Where(d => d.Status == f.Status.Value);
        if (f.FoodType.HasValue) q = q.Where(d => d.FoodType == f.FoodType.Value);
        if (!string.IsNullOrWhiteSpace(f.City)) { var c = f.City.Trim().ToLower(); q = q.Where(d => d.City.ToLower() == c); }
        if (!string.IsNullOrWhiteSpace(f.Search)) { var s = f.Search.Trim().ToLower(); q = q.Where(d => d.Title.ToLower().Contains(s)); }
        if (f.From.HasValue) { var from = f.From.Value.ToUniversalTime(); q = q.Where(d => d.CreatedAt >= from); }
        if (f.To.HasValue) { var to = f.To.Value.ToUniversalTime(); q = q.Where(d => d.CreatedAt <= to); }

        var list = await q.OrderByDescending(d => d.CreatedAt).Take(300).ToListAsync(ct);
        return list.Select(d => d.ToDto()).ToList();
    }

    public async Task<IReadOnlyList<DailyPointDto>> GetDailyAsync(DateTime fromUtc, CancellationToken ct = default)
    {
        var rows = await db.Donations.AsNoTracking()
            .Where(d => d.CreatedAt >= fromUtc)
            .Select(d => new { d.CreatedAt, d.QuantityKg })
            .ToListAsync(ct);

        int days = (int)(DateTime.UtcNow.Date - fromUtc.Date).TotalDays + 1;
        return Enumerable.Range(0, days)
            .Select(i => fromUtc.Date.AddDays(i))
            .Select(day => new DailyPointDto(day,
                rows.Count(r => r.CreatedAt.Date == day),
                Math.Round(rows.Where(r => r.CreatedAt.Date == day).Sum(r => r.QuantityKg), 1)))
            .ToList();
    }
}
