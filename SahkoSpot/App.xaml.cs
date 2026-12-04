namespace Sahkonhinta_App;

public partial class App : Application
{
	// Stage 1 placeholder (template wiring). Stage 2 replaces this with the legacy
	// App.xaml.cs (MainPage = new MainPage();) ported to MAUI.
	public App()
	{
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState activationState)
	{
		return new Window(new AppShell());
	}
}
