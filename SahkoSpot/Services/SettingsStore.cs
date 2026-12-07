using Microsoft.Maui.Storage;

namespace Sahkonhinta_App.Services
{
    /// <summary>
    /// Single reader/writer for the two user settings that must survive the migration:
    /// "TaxPercentage" and "SpotProvision" (IMPLEMENTATION.md D10 / F8).
    ///
    /// MAUI's default Preferences container is the same SharedPreferences file
    /// Xamarin.Essentials 1.7 used — both call AndroidX PreferenceManager.GetDefaultSharedPreferences,
    /// which is the "&lt;package&gt;_preferences" file — so the legacy-container lookup below
    /// is normally a no-op. It exists so that a build which used a *named* Essentials container
    /// can never lose the values, and so that every settings access in the app goes through one
    /// place we can verify with one adb command (Part F).
    ///
    /// Storage type (verified against the shipped sources of both, see the note below): a `double`
    /// is stored as a **string** written with InvariantCulture, not as a float. The prefs XML
    /// therefore contains a string element named TaxPercentage holding "1.23", not a float element.
    /// </summary>
    public static class SettingsStore
    {
        public const string TaxKey = "TaxPercentage";
        public const string ProvisionKey = "SpotProvision";

        // Xamarin.Essentials named containers were stored in "<package>.xamarinessentials".
        // Verified against the shipped sources (MAUI 9.0.111 Preferences.android.cs, Xamarin.Essentials
        // 1.7.0 Preferences.android.cs): both pass the container name straight to
        // Context.GetSharedPreferences(name), so the container name IS the .xml file name - which is
        // why asking MAUI for this exact string reads the Essentials file. MAUI's default container is
        // AndroidX PreferenceManager.GetDefaultSharedPreferences() (the "<package>_preferences" file),
        // exactly like Essentials 1.7.
        //
        // Both also store a double the same way: editor.PutString(key, Convert.ToString(value,
        // CultureInfo.InvariantCulture)), read back with GetString + double.TryParse(..., InvariantCulture).
        // (Essentials 1.7.0 lines 76-79 / 107-110; MAUI 9.0.111 lines 80-83 / 130-133. There is no
        // PutFloat/GetFloat for a double in either.) So the on-disk representation is identical and,
        // because it is InvariantCulture, the fi-FI locale cannot change how a stored value parses -
        // the settings path is culture-independent even though the UI parsing is not (F19/F27).
        static string LegacyContainer => $"{AppInfo.Current.PackageName}.xamarinessentials";

        /// <summary>
        /// True when the key exists in either container. MainPage.xaml.cs keeps the legacy
        /// "if (ContainsKey) … else fall back to a hard-coded default" shape — the else
        /// branch uses 1.0, not the 1.10 default of the Get call — so the existence check
        /// has to be part of the wrapper rather than folded into Get.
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
