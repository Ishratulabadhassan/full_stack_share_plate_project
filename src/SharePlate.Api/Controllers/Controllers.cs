using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharePlate.Api.Common;
using SharePlate.Application.Contracts;
using SharePlate.Application.Services;
using SharePlate.Domain;

namespace SharePlate.Api.Controllers;

// Controllers are thin: read the user from the JWT, call one use case, return the result.
// No business rules live here.

[ApiController]
[Route("api/auth")]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct) =>
        Ok(await auth.RegisterAsync(request, ct));

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct) =>
        Ok(await auth.LoginAsync(request, ct));
}

[ApiController]
[Authorize]
[Route("api/donations")]
public sealed class DonationsController(DonationService donations, RequestService requests, MatchQueryService matches) : ControllerBase
{
    /// <summary>Open, unexpired donations (NGOs browse these). Cached.</summary>
    [HttpGet("available")]
    [Authorize(Roles = $"{Roles.Ngo},{Roles.Admin}")]
    public async Task<IReadOnlyList<DonationDto>> Available([FromQuery] FoodType? foodType, [FromQuery] string? city, CancellationToken ct) =>
        await donations.GetAvailableAsync(foodType, city, ct);

    [HttpGet("mine")]
    [Authorize(Roles = Roles.Donor)]
    public async Task<IReadOnlyList<DonationDto>> Mine(CancellationToken ct) =>
        await donations.GetMineAsync(User.GetUserId(), ct);

    [HttpGet("{id:guid}")]
    public async Task<DonationDto> Get(Guid id, CancellationToken ct) => await donations.GetAsync(id, ct);

    [HttpPost]
    [Authorize(Roles = Roles.Donor)]
    public async Task<ActionResult<DonationDto>> Create(CreateDonationRequest request, CancellationToken ct)
    {
        var created = await donations.CreateAsync(User.GetUserId(), request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Roles = Roles.Donor)]
    public async Task<DonationDto> Cancel(Guid id, CancellationToken ct) => await donations.CancelAsync(User.GetUserId(), id, ct);

    /// <summary>NGO requests this donation.</summary>
    [HttpPost("{id:guid}/requests")]
    [Authorize(Roles = Roles.Ngo)]
    public async Task<DonationRequestDto> RequestDonation(Guid id, CreateDonationRequestBody body, CancellationToken ct) =>
        await requests.CreateAsync(User.GetUserId(), id, body.Note, ct);

    /// <summary>Donor sees who requested their donation.</summary>
    [HttpGet("{id:guid}/requests")]
    [Authorize(Roles = Roles.Donor)]
    public async Task<IReadOnlyList<DonationRequestDto>> Requests(Guid id, CancellationToken ct) =>
        await requests.GetForDonationAsync(User.GetUserId(), id, ct);

    /// <summary>AI match suggestions for one donation.</summary>
    [HttpGet("{id:guid}/matches")]
    [Authorize(Roles = $"{Roles.Donor},{Roles.Admin}")]
    public async Task<IReadOnlyList<MatchDto>> Matches(Guid id, CancellationToken ct) => await matches.GetForDonationAsync(id, ct);

    /// <summary>Admin re-runs the AI matcher (goes through the queue).</summary>
    [HttpPost("{id:guid}/rematch")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Rematch(Guid id, CancellationToken ct)
    {
        await matches.RequeueAsync(id, ct);
        return Accepted();
    }
}

[ApiController]
[Authorize(Roles = Roles.Donor)]
[Route("api/requests")]
public sealed class RequestsController(RequestService requests) : ControllerBase
{
    /// <summary>Donor accepts one NGO's request → donation assigned, pickup scheduled.</summary>
    [HttpPost("{id:guid}/accept")]
    public async Task<PickupDto> Accept(Guid id, CancellationToken ct) => await requests.AcceptAsync(User.GetUserId(), id, ct);
}

[ApiController]
[Authorize(Roles = Roles.Ngo)]
[Route("api/pickups")]
public sealed class PickupsController(PickupService pickups) : ControllerBase
{
    [HttpGet("mine")]
    public async Task<IReadOnlyList<PickupDto>> Mine(CancellationToken ct) => await pickups.GetMineAsync(User.GetUserId(), ct);

    [HttpPost("{id:guid}/picked-up")]
    public async Task<PickupDto> PickedUp(Guid id, CancellationToken ct) => await pickups.MarkPickedUpAsync(User.GetUserId(), id, ct);

    [HttpPost("{id:guid}/delivered")]
    public async Task<PickupDto> Delivered(Guid id, DeliverPickupBody body, CancellationToken ct) =>
        await pickups.MarkDeliveredAsync(User.GetUserId(), id, body.BeneficiariesServed, ct);
}

[ApiController]
[Authorize]
[Route("api/organizations")]
public sealed class OrganizationsController(OrganizationService organizations) : ControllerBase
{
    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IReadOnlyList<OrganizationDto>> All(CancellationToken ct) => await organizations.GetAllAsync(ct);

    [HttpGet("mine")]
    [Authorize(Roles = Roles.Ngo)]
    public async Task<OrganizationDto> Mine(CancellationToken ct) => await organizations.GetMineAsync(User.GetUserId(), ct);

    [HttpPost("{id:guid}/verify")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<OrganizationDto> Verify(Guid id, CancellationToken ct) => await organizations.VerifyAsync(id, ct);
}

[ApiController]
[Authorize(Roles = Roles.Ngo)]
[Route("api/matches")]
public sealed class MatchesController(MatchQueryService matches) : ControllerBase
{
    /// <summary>AI suggestions for the signed-in NGO.</summary>
    [HttpGet("mine")]
    public async Task<IReadOnlyList<MatchDto>> Mine(CancellationToken ct) => await matches.GetForNgoUserAsync(User.GetUserId(), ct);
}

[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/reports")]
public sealed class ReportsController(ReportService reports) : ControllerBase
{
    [HttpGet("summary")]
    public async Task<DashboardSummaryDto> Summary(CancellationToken ct) => await reports.GetSummaryAsync(ct);

    [HttpGet("donations")]
    public async Task<IReadOnlyList<DonationDto>> Donations([FromQuery] DonationFilter filter, CancellationToken ct) =>
        await reports.GetDonationsAsync(filter, ct);

    [HttpGet("daily")]
    public async Task<IReadOnlyList<DailyPointDto>> Daily([FromQuery] int days = 7, CancellationToken ct = default) =>
        await reports.GetDailyAsync(days, ct);
}

[ApiController]
[Authorize]
[Route("api/notifications")]
public sealed class NotificationsController(NotificationService notifications) : ControllerBase
{
    [HttpGet("mine")]
    public async Task<IReadOnlyList<NotificationDto>> Mine(CancellationToken ct) => await notifications.GetMineAsync(User.GetUserId(), ct);
}
