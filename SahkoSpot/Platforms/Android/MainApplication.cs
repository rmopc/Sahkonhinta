using Android.App;
using Android.Runtime;

namespace Sahkonhinta_App;

// Stage 1: template application class. Stage 4 adds the culture initialisation here (D2),
// which is the MAUI equivalent of the legacy MainActivity.SetLocale() call.
[Application]
public class MainApplication : MauiApplication
{
	public MainApplication(IntPtr handle, JniHandleOwnership ownership)
		: base(handle, ownership)
	{
	}

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
