using Android.App;
using Android.Runtime;

namespace Sahkonhinta_App;

// Stage 1: template application class, kept as-is on purpose. Decision D2: the fi-FI culture
// stays exactly where the legacy app sets it — MainActivity.SetLocale(), i.e. the UI thread
// only (MainActivity.cs lines 47-56) — so nothing about formatting changes on upgrade. A
// process-wide CultureInfo.DefaultThreadCurrentCulture here would also re-culture the WorkManager
// worker thread, which is a behaviour change we are not taking during the migration.
// See IMPLEMENTATION.md Part B D2 + Part H D2.
[Application]
public class MainApplication : MauiApplication
{
	public MainApplication(IntPtr handle, JniHandleOwnership ownership)
		: base(handle, ownership)
	{
	}

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
