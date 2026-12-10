using System;
// Stage 2 (Xamarin.Forms -> .NET MAUI): the two Xamarin.Forms usings are gone. The MAUI
// replacements arrive as implicit global usings from the SDK (Microsoft.Maui.Controls,
// Microsoft.Maui.Controls.Xaml, Microsoft.Maui.Graphics, Microsoft.Maui.Storage, ...
// see Microsoft.Maui.Controls.Globs.props), so the code below needs no new using at all.
// Xamarin.Forms.Xaml used to carry [XamlCompilation(XamlCompilationOptions.Compile)]:
// compiled XAML is the only mode in MAUI, so that attribute has no equivalent and the
// legacy AssemblyInfo.cs that held it is not migrated (IMPLEMENTATION.md Stage 2).

namespace Sahkonhinta_App
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

        // The Application.MainPage setter is [Obsolete] at MAUI 9 (CS0618) and its
        // message points here: override CreateWindow instead - the pattern the
        // maui-mobile template generates at both 9.0.111 and 10.0.130, with the
        // Android boot path verified against the 9.0.111 sources (IMPLEMENTATION.md
        // H24). The window is created at startup with the same MainPage instance the
        // old setter assigned, so nothing observable changes; Application.MainPage
        // (the getter) still resolves to it via Windows[0].Page, and the three former
        // Application.Current.MainPage readers in MainPage.xaml.cs now use this /
        // this.Width for the same reason (H20/H24). IActivationState needs no using:
        // it is Microsoft.Maui.IActivationState (9.0.111 assembly metadata), and
        // Microsoft.Maui is in the SDK's implicit global-usings set
        // (Microsoft.Maui.Controls.Globs.props - the same mechanism the block above
        // describes). The parameter deliberately carries no '?': the project compiles
        // with Nullable disable, where the annotation would itself warn CS8632 (H24).
        protected override Window CreateWindow(IActivationState activationState)
        {
            return new Window(new MainPage());
        }

        protected override void OnStart()
        {
        }

        protected override void OnSleep()
        {
        }

        protected override void OnResume()
        {
        }
    }
}
