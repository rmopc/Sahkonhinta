using Microsoft.Maui.Storage;

namespace Sahkonhinta_App.Services
{
    /// <summary>
    /// Single reader/writer for the two user settings that must survive the migration:
    /// "TaxPercentage" and "SpotProvision" (IMPLEMENTATION.md D10 / F8).
    ///
    /// MAUI's default Preferences container is the same SharedPreferences file
    /// Xamarin.Essentials 1.7 used — both call AndroidX PreferenceManager.GetDefaultSharedPreferences
    /// and both store a double with PutFloat/GetFloat — so the legacy-container lookup below
    /// is normally a no-op. It exists so that a build which used a *named* Essentials container
    /// can never lose the values, and so that every settings access in the app goes through one
    /// place we can verify with one adb command (Part F).
    /// </summary>
    public static class SettingsStore
    {
        public const string TaxKey = "TaxPercentage";
        public const string ProvisionKey = "SpotProvision";

        // Xamarin.Essentials named containers were stored in "<package>.xamarinessentials".
        // Verified against the shipped assemblies (9.0.111 / Essentials 1.7.0): both implementations
        // pass the container name straight to Context.GetSharedPreferences(name), so the container
        // name IS the .xml file name - which is why asking MAUI for this exact string reads the
        // Essentials file. MAUI's default container is AndroidX
        // PreferenceManager.GetDefaultSharedPreferences() (the "<package>_preferences" file), and
        // its Android Preferences implementation writes numbers with PutFloat/GetFloat - the same
        // native type Essentials 1.7 used for a double, so the values round-trip unchanged.
        static string LegacyContainer => $"{AppInfo.Current.PackageName}.xamarinessentials";

        /// <summary>
        /// True when the key exists in either container. MainPage.xaml.cs keeps the legacy
        /// "if (ContainsKey) … else <hard-coded default>" shape — the else branch uses 1.0,
        /// not the 1.10 default of the Get call — so the existence check has to be part of
        /// the wrapper rather than folded into Get.
        /// </summary>
        public static bool ContainsKey(string key) =>
            Preferences.ContainsKey(key) || Preferences.ContainsKey(key, LegacyContainer);

        public static double Get(string key, double defaultValue)
        {
            if (Preferences.ContainsKey(key))
                return Preferences.Get(key, defaultValue);

            if (Preferences.ContainsKey(key, LegacyContainer))
            {
                var migrated = Preferences.Get(key, defaultValue, LegacyContainer);
                Preferences.Set(key, migrated);      // copy forward once
                return migrated;
            }
            return defaultValue;
        }

        public static void Set(string key, double value) => Preferences.Set(key, value);
    }
}
