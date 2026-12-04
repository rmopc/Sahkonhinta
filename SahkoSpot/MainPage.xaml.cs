namespace Sahkonhinta_App;

/// <summary>
/// Stage 1 scaffold page. It exists only so the new project runs on a device and reports the
/// identity/continuity facts the Stage 1 USER CHECK asks for (IMPLEMENTATION.md Part D + F1/F2).
/// Stage 2 replaces it with the migrated HINNAT/ASETUKSET TabbedPage.
/// </summary>
public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();

		PackageLabel.Text = "package: " + AppInfo.Current.PackageName;
		VersionLabel.Text = $"versionName {AppInfo.Current.VersionString} / versionCode {AppInfo.Current.Build}";
		PlatformLabel.Text = $"{DeviceInfo.Name} / Android {DeviceInfo.VersionString} (API {ApiLevel()})";
		SdkLabel.Text = $"minSdk {MinSdk()} / targetSdk {TargetSdk()}";
		PermissionLabel.Text = "POST_NOTIFICATIONS: " + NotificationGrant();
		TaxLabel.Text = DescribeSetting("TaxPercentage");
		ProvisionLabel.Text = DescribeSetting("SpotProvision");

		// The raw-SharedPreferences half of the page is what makes F1 decidable on screen: it
		// lists the keys of the very same file MAUI's Preferences API reads, and probes which
		// native Android type each value was written as.
		ShowRawPreferences();
	}

	/// <summary>
	/// Reads a legacy Xamarin.Essentials setting through MAUI's Preferences API.
	/// F1: both stacks call PreferenceManager.GetDefaultSharedPreferences(), so an upgrade
	/// install should show the values the Play build saved, unchanged.
	/// </summary>
	static string DescribeSetting(string key)
	{
		if (!Preferences.ContainsKey(key))
			return key + ": not present in the default SharedPreferences file";

		var value = Preferences.Get(key, double.NaN);
		return double.IsNaN(value)
			? key + ": present but not a number"
			: key + ": " + value.ToString();
	}

#if ANDROID
	static string ApiLevel()
	{
		// Fully qualified: Microsoft.Maui.ApplicationModel (a MAUI implicit using) also has a
		// "Build" type, so a bare Build.VERSION would be ambiguous.
		return ((int)Android.OS.Build.VERSION.SdkInt).ToString();
	}

	static string MinSdk() => Android.App.Application.Context.ApplicationInfo.MinSdkVersion;

	static string TargetSdk() => Android.App.Application.Context.ApplicationInfo.TargetSdkVersion.ToString();

	static string NotificationGrant()
	{
		var grant = Android.App.Application.Context.CheckSelfPermission(Android.Manifest.Permission.PostNotifications);
		return grant == Android.Content.PM.Permission.Granted ? "granted" : "not granted (" + grant + ")";
	}

	static void ShowRawPreferences()
	{
		var raw = Android.Content.SharedPreferenceManager.GetDefaultSharedPreferences(Android.App.Application.Context);

		PrefsFileLabel.Text = "prefs file: " + raw.Name;

		var sb = new System.Text.StringBuilder();
		sb.AppendLine("raw keys in that file:");
		foreach (var entry in raw.All)
			sb.AppendLine($"  {entry.Key} = {entry.Value}   {ProbeNativeType(raw, entry.Key)}");

		RawPrefsLabel.Text = sb.ToString();
	}

	/// <summary>
	/// SharedPreferences keeps one untyped slot per key and the type is decided by the getter
	/// that reads it. Xamarin.Essentials 1.7.x stored a double with PutFloat, so GetFloat must
	/// succeed and GetLong/GetString must be the ones that throw. If MAUI 9 writes a different
	/// native type instead, the values the Play build wrote are no longer readable as numbers
	/// and SettingsStore has to migrate them (finding F1).
	/// </summary>
	static string ProbeNativeType(Android.Content.ISharedPreferences prefs, string key)
	{
		var found = new System.Collections.Generic.List<string>();

		try { if (!float.IsNaN(prefs.GetFloat(key, float.NaN))) found.Add("float"); } catch (Java.Lang.ClassCastException) { }
		try { if (prefs.GetLong(key, -1L) >= 0) found.Add("long"); } catch (Java.Lang.ClassCastException) { }
		try { if (prefs.GetInt(key, -1) >= 0) found.Add("int"); } catch (Java.Lang.ClassCastException) { }
		try { if (prefs.GetBoolean(key, false)) found.Add("boolean"); } catch (Java.Lang.ClassCastException) { }
		try { if (prefs.GetString(key, null) != null) found.Add("string"); } catch (Java.Lang.ClassCastException) { }

		return found.Count == 0 ? "(no value readable)" : "[" + string.Join(" ", found) + "]";
	}
#else
	static string ApiLevel() => "?";

	static string MinSdk() => "?";

	static string TargetSdk() => "?";

	static string NotificationGrant() => "Android only";

	static void ShowRawPreferences()
	{
		PrefsFileLabel.Text = "raw SharedPreferences: Android only";
	}
#endif
}
