using System.Text.Json;
using SharePlate.Application.Contracts;
using SharePlate.Shared.UI.Services;
using SQLite;

namespace SharePlate.Mobile.Services;

/// <summary>
/// Local SQLite cache on the device. Pages save every successful API response here,
/// so the app opens and shows donations, pickups and alerts without a network.
/// </summary>
public sealed class SqliteOfflineStore : IOfflineStore
{
    private readonly SQLiteAsyncConnection _db = new(
        Path.Combine(FileSystem.AppDataDirectory, "shareplate.db3"),
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    private bool _ready;

    private async Task InitAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<CacheEntry>();
        _ready = true;
    }

    public async Task SaveAsync<T>(string key, T value)
    {
        await InitAsync();
        await _db.InsertOrReplaceAsync(new CacheEntry
        {
            Key = key,
            Json = JsonSerializer.Serialize(value, JsonDefaults.Options),
            SavedAtUtc = DateTime.UtcNow
        });
    }

    public async Task<(T? Value, DateTime? SavedAt)> GetAsync<T>(string key)
    {
        await InitAsync();
        var entry = await _db.FindAsync<CacheEntry>(key);
        if (entry is null) return (default, null);
        return (JsonSerializer.Deserialize<T>(entry.Json, JsonDefaults.Options), DateTime.SpecifyKind(entry.SavedAtUtc, DateTimeKind.Utc));
    }
}

/// <summary>SQLite table: one row per cached API response.</summary>
[Table("cache_entries")]
public sealed class CacheEntry
{
    [PrimaryKey] public string Key { get; set; } = "";
    public string Json { get; set; } = "";
    public DateTime SavedAtUtc { get; set; }
}

/// <summary>Keeps the JWT in the OS secure store (Android Keystore / Windows Credential Locker).</summary>
public sealed class SecureTokenStore : ITokenStore
{
    private const string Key = "shareplate.auth";

    public async Task SaveAsync(AuthResponse? auth)
    {
        if (auth is null) SecureStorage.Default.Remove(Key);
        else await SecureStorage.Default.SetAsync(Key, JsonSerializer.Serialize(auth, JsonDefaults.Options));
    }

    public async Task<AuthResponse?> LoadAsync()
    {
        try
        {
            var json = await SecureStorage.Default.GetAsync(Key);
            return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<AuthResponse>(json, JsonDefaults.Options);
        }
        catch
        {
            return null; // secure storage can be reset by the OS; just ask the user to sign in again
        }
    }
}
