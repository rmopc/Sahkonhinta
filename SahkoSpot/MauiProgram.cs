using Microsoft.Extensions.Logging;
using Sahkonhinta_App.Services;

namespace Sahkonhinta_App;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		// F19 / IMPLEMENTATION.md Part F: the released app forces fi-FI in
		// MainActivity.SetLocale(), and every number on screen and in the widget is
		// formatted with it ("3,21 s. / kWh"). On .NET MAUI nothing is forced anywhere,
		// so pin it here. Note the mechanism is NOT what F19 originally said: with a
		// [Application] class, CreateMauiApp() runs from MainApplication.OnCreate at
		// *process start* on the main thread - not inside the activity's base.OnCreate.
		// That means widget-only processes (widget-update broadcast, boot receiver) get
		// the pin too, whereas the legacy app had no [Application] class and those
		// processes kept the device locale; on a non-Finnish device the widget's decimal
		// separator therefore differs from the shipped build (same on a fi-FI device).
		// Deliberately *not* CultureInfo.DefaultThreadCurrentCulture: that would also
		// re-culture the WorkManager worker thread, whose format providers are captured
		// by the widget process at startup (see IMPLEMENTATION.md Part F).
		var fi = new System.Globalization.CultureInfo("fi-FI");
		System.Globalization.CultureInfo.CurrentCulture = fi;
		System.Globalization.CultureInfo.CurrentUICulture = fi;

		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				// The six aliases from the legacy AssemblyInfo.cs [export: file, alias]
				// attributes (Sähköhinta App/Sähköhinta App/AssemblyInfo.cs), reproduced
				// one-for-one. MainPage.xaml refers to these by name - Inter,
				// SpaceGroteskSemiBold, SpaceGroteskBold - so the aliases are load-bearing.
				// The files live in SahkoSpot/Resources/Fonts/ and are picked up by the
				// <MauiFont Include="Resources\Fonts\**" /> item in the csproj.
				fonts.AddFont("SpaceGrotesk-Medium.ttf", "SpaceGrotesk");
				fonts.AddFont("SpaceGrotesk-SemiBold.ttf", "SpaceGroteskSemiBold");
				fonts.AddFont("SpaceGrotesk-Bold.ttf", "SpaceGroteskBold");
				fonts.AddFont("Inter-Regular.ttf", "Inter");
				fonts.AddFont("Inter-SemiBold.ttf", "InterSemiBold");
				fonts.AddFont("Inter-Bold.ttf", "InterBold");
			});

		// The settings wrapper is a static class (see below), so there is nothing to
		// register here; this comment is the pointer for anyone looking for the
		// DI hook the original plan sketched.
		// builder.Services.AddSingleton<SettingsStore>();

#if DEBUG
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
