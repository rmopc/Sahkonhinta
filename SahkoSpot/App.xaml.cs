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

        // The legacy XF form set the `Application.MainPage` property in the App
        // ctor. In MAUI that property is read-only and assigning it logs a
        // CS0618 obsolescence warning, so the page is instead handed to the
        // window by the framework's extension point. This is the same wiring
        // the base `CreateWindow` performs internally (it wraps the current
        // page in a `new Window(page)`), so nothing else changes. Stage 5b
        // (MAUI 10 / API 36) keeps using this form.
        // NOTE: window creation now happens here instead of in the ctor — the
        // Part F launch-parity check is the place to confirm nothing regressed.
        // No `?` on the parameter: the project compiles with <Nullable>disable</Nullable>,
        // where annotations are erased and a `?` would itself warn (CS8632).
        protected override Window CreateWindow(IActivationState activationState)
            => new Window(new MainPage());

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
