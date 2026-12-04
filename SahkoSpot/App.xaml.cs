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

            MainPage = new MainPage();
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
