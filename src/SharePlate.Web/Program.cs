using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using SharePlate.Shared.UI;
using SharePlate.Shared.UI.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Browser storage implements both the token store and the offline cache.
builder.Services.AddSingleton<BrowserStorage>();
builder.Services.AddSingleton<ITokenStore>(sp => sp.GetRequiredService<BrowserStorage>());
builder.Services.AddSingleton<IOfflineStore>(sp => sp.GetRequiredService<BrowserStorage>());

// API address comes from wwwroot/appsettings.json (change it after you deploy the API).
builder.Services.AddSharePlateUi(builder.Configuration["ApiBaseUrl"] ?? "http://localhost:5080/");

await builder.Build().RunAsync();
