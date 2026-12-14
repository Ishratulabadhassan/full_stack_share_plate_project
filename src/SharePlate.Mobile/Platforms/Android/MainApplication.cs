using Android.App;
using Android.Runtime;

namespace SharePlate.Mobile;

// Fully qualified: "Application" alone would resolve to the SharePlate.Application namespace.
[global::Android.App.Application]
public class MainApplication : MauiApplication
{
    public MainApplication(IntPtr handle, JniHandleOwnership ownership) : base(handle, ownership)
    {
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
