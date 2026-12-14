using Microsoft.Extensions.Logging;
using SharePlate.Mobile.Services;
using SharePlate.Shared.UI.Services;

namespace SharePlate.Mobile;

public static class MauiProgram
{
    /// <summary>
    /// After you deploy the API, paste its public HTTPS URL here (e.g. "https://shareplate-api.onrender.com/").
    /// While empty, the app talks to the API running on your PC.
    /// </summary>
    public const string DeployedApiUrl = "";

    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.Services.AddMauiBlazorWebView();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        // Device-specific implementations of the shared UI's abstractions
        builder.Services.AddSingleton<ITokenStore, SecureTokenStore>();      // Keychain/Keystore
        builder.Services.AddSingleton<IOfflineStore, SqliteOfflineStore>();  // local SQLite

        builder.Services.AddSharePlateUi(ResolveApiUrl());
        return builder.Build();
    }

    private static string ResolveApiUrl()
    {
        if (!string.IsNullOrWhiteSpace(DeployedApiUrl)) return DeployedApiUrl;
        // The Android emulator reaches your PC's localhost through 10.0.2.2.
        return DeviceInfo.Platform == DevicePlatform.Android ? "http://10.0.2.2:5080/" : "http://localhost:5080/";
    }
}
