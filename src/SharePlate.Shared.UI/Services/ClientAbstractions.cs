using System.Text.Json;
using Microsoft.JSInterop;
using SharePlate.Application.Contracts;

namespace SharePlate.Shared.UI.Services;

/// <summary>Where the API lives. Each host (MAUI / PWA) sets it from its own configuration.</summary>
public sealed class ApiSettings
{
    public string BaseUrl { get; set; } = "http://localhost:5080/";
}

/// <summary>Persists the login token. MAUI uses SecureStorage; the PWA uses localStorage.</summary>
public interface ITokenStore
{
    Task SaveAsync(AuthResponse? auth);
    Task<AuthResponse?> LoadAsync();
}

/// <summary>Offline copy of key data. MAUI implements it with SQLite; the PWA with localStorage.</summary>
public interface IOfflineStore
{
    Task SaveAsync<T>(string key, T value);
    Task<(T? Value, DateTime? SavedAt)> GetAsync<T>(string key);
}

/// <summary>Browser implementation (used by the PWA) of both stores, via localStorage.</summary>
public sealed class BrowserStorage(IJSRuntime js) : ITokenStore, IOfflineStore
{
    private const string TokenKey = "shareplate.auth";

    public async Task SaveAsync(AuthResponse? auth)
    {
        if (auth is null) await js.InvokeVoidAsync("localStorage.removeItem", TokenKey);
        else await js.InvokeVoidAsync("localStorage.setItem", TokenKey, JsonSerializer.Serialize(auth, JsonDefaults.Options));
    }

    public async Task<AuthResponse?> LoadAsync()
    {
        var json = await js.InvokeAsync<string?>("localStorage.getItem", TokenKey);
        return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<AuthResponse>(json, JsonDefaults.Options);
    }

    public async Task SaveAsync<T>(string key, T value)
    {
        var envelope = new Envelope<T>(value, DateTime.UtcNow);
        await js.InvokeVoidAsync("localStorage.setItem", "shareplate.cache." + key, JsonSerializer.Serialize(envelope, JsonDefaults.Options));
    }

    public async Task<(T? Value, DateTime? SavedAt)> GetAsync<T>(string key)
    {
        var json = await js.InvokeAsync<string?>("localStorage.getItem", "shareplate.cache." + key);
        if (string.IsNullOrEmpty(json)) return (default, null);
        var e = JsonSerializer.Deserialize<Envelope<T>>(json, JsonDefaults.Options);
        return e is null ? (default, null) : (e.Value, e.SavedAt);
    }

    private sealed record Envelope<T>(T Value, DateTime SavedAt);
}
