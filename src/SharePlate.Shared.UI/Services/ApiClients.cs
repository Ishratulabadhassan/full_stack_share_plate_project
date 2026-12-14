using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SharePlate.Application.Contracts;
using SharePlate.Domain;

namespace SharePlate.Shared.UI.Services;

/// <summary>Error from the API, carrying its human-readable message.</summary>
public sealed class ApiException(HttpStatusCode status, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>
/// Base for typed HttpClient services: attaches the JWT and turns error responses into ApiException.
/// Each feature area gets its own small client (Interface Segregation on the client side).
/// </summary>
public abstract class ApiClientBase(HttpClient http, AuthSession session)
{
    protected async Task<T> SendAsync<T>(HttpMethod method, string url, object? body = null)
    {
        using var response = await SendRawAsync(method, url, body);
        return (await response.Content.ReadFromJsonAsync<T>(JsonDefaults.Options))!;
    }

    protected async Task SendAsync(HttpMethod method, string url, object? body = null)
    {
        using var _ = await SendRawAsync(method, url, body);
    }

    private async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string url, object? body)
    {
        var request = new HttpRequestMessage(method, url);
        if (session.Token is { } token) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body, options: JsonDefaults.Options);

        var response = await http.SendAsync(request);
        if (response.IsSuccessStatusCode) return response;

        string message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Your session has expired. Please sign in again.",
            HttpStatusCode.Forbidden when response.Content.Headers.ContentLength is 0 or null => "You are not allowed to do this.",
            _ => await ReadProblemAsync(response)
        };
        response.Dispose();
        throw new ApiException(response.StatusCode, message);
    }

    private static async Task<string> ReadProblemAsync(HttpResponseMessage response)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemBody>(JsonDefaults.Options);
            return problem?.Detail ?? problem?.Title ?? $"Request failed ({(int)response.StatusCode}).";
        }
        catch
        {
            return $"Request failed ({(int)response.StatusCode}).";
        }
    }

    private sealed record ProblemBody(string? Title, string? Detail);

    protected static string Query(params (string Key, object? Value)[] items)
    {
        var parts = items.Where(i => i.Value is not null && i.Value.ToString() != "")
            .Select(i => $"{i.Key}={Uri.EscapeDataString(i.Value is DateTime dt ? dt.ToUniversalTime().ToString("o") : i.Value!.ToString()!)}");
        var q = string.Join('&', parts);
        return q.Length == 0 ? "" : "?" + q;
    }
}

public sealed class AuthApi(HttpClient http, AuthSession session) : ApiClientBase(http, session)
{
    public Task<AuthResponse> LoginAsync(LoginRequest r) => SendAsync<AuthResponse>(HttpMethod.Post, "api/auth/login", r);
    public Task<AuthResponse> RegisterAsync(RegisterRequest r) => SendAsync<AuthResponse>(HttpMethod.Post, "api/auth/register", r);
}

public sealed class DonorApi(HttpClient http, AuthSession session) : ApiClientBase(http, session)
{
    public Task<List<DonationDto>> GetMineAsync() => SendAsync<List<DonationDto>>(HttpMethod.Get, "api/donations/mine");
    public Task<DonationDto> CreateAsync(CreateDonationRequest r) => SendAsync<DonationDto>(HttpMethod.Post, "api/donations", r);
    public Task<DonationDto> CancelAsync(Guid id) => SendAsync<DonationDto>(HttpMethod.Post, $"api/donations/{id}/cancel");
    public Task<List<DonationRequestDto>> GetRequestsAsync(Guid donationId) => SendAsync<List<DonationRequestDto>>(HttpMethod.Get, $"api/donations/{donationId}/requests");
    public Task<List<MatchDto>> GetMatchesAsync(Guid donationId) => SendAsync<List<MatchDto>>(HttpMethod.Get, $"api/donations/{donationId}/matches");
    public Task<PickupDto> AcceptRequestAsync(Guid requestId) => SendAsync<PickupDto>(HttpMethod.Post, $"api/requests/{requestId}/accept");
}

public sealed class NgoApi(HttpClient http, AuthSession session) : ApiClientBase(http, session)
{
    public Task<List<DonationDto>> GetAvailableAsync(FoodType? foodType, string? city) =>
        SendAsync<List<DonationDto>>(HttpMethod.Get, "api/donations/available" + Query(("foodType", foodType), ("city", city)));
    public Task<DonationRequestDto> RequestAsync(Guid donationId, string? note) =>
        SendAsync<DonationRequestDto>(HttpMethod.Post, $"api/donations/{donationId}/requests", new CreateDonationRequestBody(note));
    public Task<List<MatchDto>> GetMatchesAsync() => SendAsync<List<MatchDto>>(HttpMethod.Get, "api/matches/mine");
    public Task<List<PickupDto>> GetPickupsAsync() => SendAsync<List<PickupDto>>(HttpMethod.Get, "api/pickups/mine");
    public Task<PickupDto> MarkPickedUpAsync(Guid id) => SendAsync<PickupDto>(HttpMethod.Post, $"api/pickups/{id}/picked-up");
    public Task<PickupDto> MarkDeliveredAsync(Guid id, int beneficiaries) =>
        SendAsync<PickupDto>(HttpMethod.Post, $"api/pickups/{id}/delivered", new DeliverPickupBody(beneficiaries));
    public Task<OrganizationDto> GetMyOrganizationAsync() => SendAsync<OrganizationDto>(HttpMethod.Get, "api/organizations/mine");
}

public sealed class AdminApi(HttpClient http, AuthSession session) : ApiClientBase(http, session)
{
    public Task<DashboardSummaryDto> GetSummaryAsync() => SendAsync<DashboardSummaryDto>(HttpMethod.Get, "api/reports/summary");
    public Task<List<DailyPointDto>> GetDailyAsync(int days) => SendAsync<List<DailyPointDto>>(HttpMethod.Get, $"api/reports/daily?days={days}");
    public Task<List<DonationDto>> GetDonationsAsync(DonationFilter f) =>
        SendAsync<List<DonationDto>>(HttpMethod.Get, "api/reports/donations" +
            Query(("status", f.Status), ("foodType", f.FoodType), ("city", f.City), ("search", f.Search), ("from", f.From), ("to", f.To)));
    public Task<List<OrganizationDto>> GetOrganizationsAsync() => SendAsync<List<OrganizationDto>>(HttpMethod.Get, "api/organizations");
    public Task<OrganizationDto> VerifyAsync(Guid id) => SendAsync<OrganizationDto>(HttpMethod.Post, $"api/organizations/{id}/verify");
    public Task<List<MatchDto>> GetMatchesAsync(Guid donationId) => SendAsync<List<MatchDto>>(HttpMethod.Get, $"api/donations/{donationId}/matches");
    public Task RematchAsync(Guid donationId) => SendAsync(HttpMethod.Post, $"api/donations/{donationId}/rematch");
}

public sealed class NotificationApi(HttpClient http, AuthSession session) : ApiClientBase(http, session)
{
    public Task<List<NotificationDto>> GetMineAsync() => SendAsync<List<NotificationDto>>(HttpMethod.Get, "api/notifications/mine");
}
