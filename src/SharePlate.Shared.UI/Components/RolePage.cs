using Microsoft.AspNetCore.Components;
using SharePlate.Domain;
using SharePlate.Shared.UI.Services;

namespace SharePlate.Shared.UI.Components;

/// <summary>
/// Base class for protected pages: redirects to /login if signed out or the role is wrong,
/// and gives every page the same Busy / Error / Offline handling.
/// </summary>
public abstract class RolePage : ComponentBase, IDisposable
{
    [Inject] protected AuthSession Session { get; set; } = default!;
    [Inject] protected NavigationManager Nav { get; set; } = default!;
    [Inject] protected LiveUpdates Live { get; set; } = default!;
    [Inject] protected IOfflineStore Offline { get; set; } = default!;

    /// <summary>Null = any signed-in user.</summary>
    protected virtual Role? RequiredRole => null;

    protected bool Busy { get; set; }
    protected string? Error { get; set; }
    protected string? Info { get; set; }
    protected DateTime? OfflineSince { get; set; }
    protected bool Allowed { get; private set; }

    protected sealed override async Task OnInitializedAsync()
    {
        await Session.EnsureLoadedAsync();
        if (!Session.IsSignedIn || (RequiredRole is { } role && Session.Role != role))
        {
            Nav.NavigateTo("/login", replace: true);
            return;
        }

        Allowed = true;
        await Live.EnsureConnectedAsync();
        await OnPageInitializedAsync();
    }

    protected virtual Task OnPageInitializedAsync() => Task.CompletedTask;

    /// <summary>Runs an API call with a spinner and a friendly error message.</summary>
    protected async Task RunAsync(Func<Task> action, string? successMessage = null)
    {
        Busy = true; Error = null; Info = null;
        StateHasChanged();
        try
        {
            await action();
            Info = successMessage;
        }
        catch (ApiException ex) when (ex.Status == System.Net.HttpStatusCode.Unauthorized)
        {
            await Session.SignOutAsync();
            Nav.NavigateTo("/login", replace: true);
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (HttpRequestException) { Error = "Cannot reach the server. Check your internet connection."; }
        catch (TaskCanceledException) { Error = "The server took too long to respond."; }
        finally { Busy = false; StateHasChanged(); }
    }

    /// <summary>
    /// Offline-first load: fetch from the API and save a copy; if the network fails, show the saved copy.
    /// </summary>
    protected async Task<T?> LoadWithOfflineAsync<T>(string key, Func<Task<T>> fetch)
    {
        Busy = true; Error = null; OfflineSince = null;
        try
        {
            var fresh = await fetch();
            await Offline.SaveAsync(key, fresh);
            return fresh;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            var (saved, at) = await Offline.GetAsync<T>(key);
            if (saved is null) Error = "You are offline and no saved data is available yet.";
            else OfflineSince = at;
            return saved;
        }
        catch (ApiException ex)
        {
            Error = ex.Message;
            return default;
        }
        finally { Busy = false; }
    }

    protected void OnUi(Action action) => _ = InvokeAsync(() => { action(); StateHasChanged(); });

    public virtual void Dispose() { }
}
