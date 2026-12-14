using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using SharePlate.Application.Contracts;

namespace SharePlate.Shared.UI.Services;

/// <summary>
/// One SignalR connection per app. Pages subscribe to the events they care about,
/// e.g. the admin dashboard listens to StatsChanged to refresh its chart live.
/// </summary>
public sealed class LiveUpdates(ApiSettings settings, AuthSession session) : IAsyncDisposable
{
    private HubConnection? _connection;

    public event Action<DonationDto>? DonationCreated;
    public event Action<DonationDto>? DonationStatusChanged;
    public event Action<MatchDto>? MatchSuggested;
    public event Action? StatsChanged;

    public bool IsConnected => _connection?.State == HubConnectionState.Connected;

    public async Task EnsureConnectedAsync()
    {
        if (!session.IsSignedIn) return;
        if (_connection is not null && _connection.State != HubConnectionState.Disconnected) return;

        _connection = new HubConnectionBuilder()
            .WithUrl(new Uri(new Uri(settings.BaseUrl), LiveEvents.HubPath.TrimStart('/')),
                o => o.AccessTokenProvider = () => Task.FromResult(session.Token))
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .WithAutomaticReconnect()
            .Build();

        _connection.On<DonationDto>(LiveEvents.DonationCreated, d => DonationCreated?.Invoke(d));
        _connection.On<DonationDto>(LiveEvents.DonationStatusChanged, d => DonationStatusChanged?.Invoke(d));
        _connection.On<MatchDto>(LiveEvents.MatchSuggested, m => MatchSuggested?.Invoke(m));
        _connection.On(LiveEvents.StatsChanged, () => StatsChanged?.Invoke());

        try { await _connection.StartAsync(); }
        catch { /* offline: pages still work from REST/cache; reconnect on next navigation */ }
    }

    public async Task DisconnectAsync()
    {
        if (_connection is null) return;
        await _connection.DisposeAsync();
        _connection = null;
    }

    public ValueTask DisposeAsync() => _connection?.DisposeAsync() ?? ValueTask.CompletedTask;
}

public static class SharedUiServiceCollectionExtensions
{
    /// <summary>Registers the shared UI services. The host must register ITokenStore and IOfflineStore first.</summary>
    public static IServiceCollection AddSharePlateUi(this IServiceCollection services, string apiBaseUrl)
    {
        var settings = new ApiSettings { BaseUrl = apiBaseUrl.EndsWith('/') ? apiBaseUrl : apiBaseUrl + "/" };
        services.AddSingleton(settings);
        services.AddSingleton<AuthSession>();
        services.AddSingleton<LiveUpdates>();

        void Configure(HttpClient c) { c.BaseAddress = new Uri(settings.BaseUrl); c.Timeout = TimeSpan.FromSeconds(30); }
        services.AddHttpClient<AuthApi>(Configure);
        services.AddHttpClient<DonorApi>(Configure);
        services.AddHttpClient<NgoApi>(Configure);
        services.AddHttpClient<AdminApi>(Configure);
        services.AddHttpClient<NotificationApi>(Configure);
        return services;
    }
}
