using SharePlate.Application.Contracts;
using SharePlate.Domain;

namespace SharePlate.Shared.UI.Services;

/// <summary>Who is signed in. Pages read it; NavMenu re-renders when it changes.</summary>
public sealed class AuthSession(ITokenStore store)
{
    private bool _loaded;

    public AuthResponse? Current { get; private set; }
    public bool IsSignedIn => Current is not null && Current.ExpiresAt > DateTime.UtcNow;
    public Role? Role => IsSignedIn ? Current!.Role : null;
    public string? Token => IsSignedIn ? Current!.Token : null;

    public event Action? Changed;

    public async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        Current = await store.LoadAsync();
        _loaded = true;
        Changed?.Invoke();
    }

    public async Task SignInAsync(AuthResponse auth)
    {
        Current = auth;
        _loaded = true;
        await store.SaveAsync(auth);
        Changed?.Invoke();
    }

    public async Task SignOutAsync()
    {
        Current = null;
        await store.SaveAsync(null);
        Changed?.Invoke();
    }

    public string HomePath => Role switch
    {
        Domain.Role.Donor => "/donor/donations",
        Domain.Role.Ngo => "/ngo/available",
        Domain.Role.Admin => "/admin",
        _ => "/login"
    };
}
