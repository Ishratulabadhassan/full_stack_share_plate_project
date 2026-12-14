using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SharePlate.Application.Contracts;
using SharePlate.Domain;
using SharePlate.Infrastructure.Persistence;

namespace SharePlate.Tests.Api;

/// <summary>Starts the real API in memory, with an in-memory database instead of Supabase.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = "shareplate-tests-" + Guid.NewGuid();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-key-test-key-test-key-test-key-123456",
            ["Seed:AdminEmail"] = "admin@test.pk",
            ["Seed:AdminPassword"] = "Admin@12345",
            ["Seed:DemoData"] = "false",
            ["Ai:ApiKey"] = "" // AI off → rule ranker, so tests never call an external service
        }));
        builder.ConfigureTestServices(services =>
        {
            var options = services.Single(d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
            services.Remove(options);
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(_dbName));
        });
    }
}

public class ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = JsonDefaults.Options;

    private async Task<HttpClient> ClientAsAsync(RegisterRequest? register = null, LoginRequest? login = null)
    {
        var client = factory.CreateClient();
        HttpResponseMessage response = register is not null
            ? await client.PostAsJsonAsync("api/auth/register", register, Json)
            : await client.PostAsJsonAsync("api/auth/login", login, Json);
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    private static RegisterRequest Donor(string email) =>
        new("Test Restaurant", email, "Password1!", Role.Donor, "Islamabad", 33.71, 73.05, null);

    private static RegisterRequest Ngo(string email) =>
        new("Ngo Contact", email, "Password1!", Role.Ngo, "Islamabad", 33.70, 73.06, null,
            "NGO " + email, 100, [FoodType.CookedMeal], 0, 24);

    private static CreateDonationRequest Food(string title) =>
        new(title, "Fresh", FoodType.CookedMeal, 20, 60, DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddHours(5),
            "Blue Area", "Islamabad", 33.71, 73.05);

    [Fact]
    public async Task Protected_endpoint_without_token_returns_401()
    {
        var response = await factory.CreateClient().GetAsync("api/donations/mine");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_returns_400()
    {
        await ClientAsAsync(Donor("pw@test.pk"));
        var response = await factory.CreateClient().PostAsJsonAsync("api/auth/login", new LoginRequest("pw@test.pk", "nope-nope"), Json);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Ngo_cannot_create_donation_403()
    {
        var ngo = await ClientAsAsync(Ngo("ngo-403@test.pk"));
        var response = await ngo.PostAsJsonAsync("api/donations", Food("Not allowed"), Json);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Full_flow_donate_verify_request_accept_pickup_deliver()
    {
        var donor = await ClientAsAsync(Donor("flow-donor@test.pk"));
        var ngo = await ClientAsAsync(Ngo("flow-ngo@test.pk"));
        var admin = await ClientAsAsync(login: new LoginRequest("admin@test.pk", "Admin@12345"));

        // Admin verifies the NGO
        var orgs = await admin.GetFromJsonAsync<List<OrganizationDto>>("api/organizations", Json);
        var org = orgs!.Single(o => o.Name == "NGO flow-ngo@test.pk");
        (await admin.PostAsync($"api/organizations/{org.Id}/verify", null)).EnsureSuccessStatusCode();

        // Donor lists food
        var created = await (await donor.PostAsJsonAsync("api/donations", Food("Flow biryani"), Json))
            .Content.ReadFromJsonAsync<DonationDto>(Json);
        Assert.Equal(DonationStatus.Available, created!.Status);

        // NGO sees it and requests it
        var available = await ngo.GetFromJsonAsync<List<DonationDto>>("api/donations/available", Json);
        Assert.Contains(available!, d => d.Id == created.Id);
        (await ngo.PostAsJsonAsync($"api/donations/{created.Id}/requests", new CreateDonationRequestBody("We can come in 30 min"), Json))
            .EnsureSuccessStatusCode();

        // Donor accepts → pickup scheduled
        var requests = await donor.GetFromJsonAsync<List<DonationRequestDto>>($"api/donations/{created.Id}/requests", Json);
        var pickup = await (await donor.PostAsync($"api/requests/{requests!.Single().Id}/accept", null))
            .Content.ReadFromJsonAsync<PickupDto>(Json);
        Assert.Equal(PickupStatus.Scheduled, pickup!.Status);

        // NGO picks up and delivers
        (await ngo.PostAsync($"api/pickups/{pickup.Id}/picked-up", null)).EnsureSuccessStatusCode();
        (await ngo.PostAsJsonAsync($"api/pickups/{pickup.Id}/delivered", new DeliverPickupBody(55), Json)).EnsureSuccessStatusCode();

        var final = await donor.GetFromJsonAsync<DonationDto>($"api/donations/{created.Id}", Json);
        Assert.Equal(DonationStatus.Delivered, final!.Status);

        // Dashboard reflects it
        var summary = await admin.GetFromJsonAsync<DashboardSummaryDto>("api/reports/summary", Json);
        Assert.True(summary!.Delivered >= 1);
    }

    [Fact]
    public async Task Background_ai_agent_creates_match_suggestions()
    {
        var donor = await ClientAsAsync(Donor("match-donor@test.pk"));
        await ClientAsAsync(Ngo("match-ngo@test.pk"));
        var admin = await ClientAsAsync(login: new LoginRequest("admin@test.pk", "Admin@12345"));

        var orgs = await admin.GetFromJsonAsync<List<OrganizationDto>>("api/organizations", Json);
        foreach (var o in orgs!.Where(o => !o.IsVerified))
            await admin.PostAsync($"api/organizations/{o.Id}/verify", null);

        var created = await (await donor.PostAsJsonAsync("api/donations", Food("Match me"), Json)).Content.ReadFromJsonAsync<DonationDto>(Json);

        // The queue worker runs asynchronously: poll for up to ~5 seconds.
        List<MatchDto>? matches = null;
        for (int i = 0; i < 25 && (matches is null || matches.Count == 0); i++)
        {
            await Task.Delay(200);
            matches = await donor.GetFromJsonAsync<List<MatchDto>>($"api/donations/{created!.Id}/matches", Json);
        }

        Assert.NotEmpty(matches!);
        Assert.Equal("Rules", matches![0].Source);
    }
}
