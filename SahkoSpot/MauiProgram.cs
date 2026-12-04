using Microsoft.Extensions.Logging;

namespace Sahkonhinta_App;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				// Stage 1: still the template fonts, because Resources/Styles/Styles.xaml
				// references them. Stage 2 swaps these for the six aliases that the legacy
				// AssemblyInfo.cs ExportFont attributes declared:
				//   SpaceGrotesk-Medium.ttf    -> SpaceGrotesk
				//   SpaceGrotesk-SemiBold.ttf  -> SpaceGroteskSemiBold
				//   SpaceGrotesk-Bold.ttf      -> SpaceGroteskBold
				//   Inter-Regular.ttf          -> Inter
				//   Inter-SemiBold.ttf         -> InterSemiBold
				//   Inter-Bold.ttf             -> InterBold
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

#if DEBUG
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
