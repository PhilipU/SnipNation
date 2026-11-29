using System.Diagnostics;
using System.Security;
using System.Text.Json;
using Microsoft.Win32;

namespace SnipNation.Windows;

internal sealed record AppPreferences(string? ScreenshotFolder, UpdateChannel? UpdateChannel);

internal static class UserSettings
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string SettingsKey = @"Software\SnipNation";
    private const string Name = "SnipNation";
    private const string ShortcutName = "CaptureShortcut";
    private const string KeyboardKey = @"Control Panel\Keyboard";
    private const string SnippingShortcut = "PrintScreenKeyForSnippingEnabled";
    private const string PreviousPrintScreen = "PreviousPrintScreen";
    private const string ScreenshotFolderName = "ScreenshotFolder";
    private const string PreferencesName = "Preferences";

    private static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnipNationData");

    internal static string DefaultCaptureFolder => Path.Combine(DataDirectory, "Captures");
    internal static string PresetFolder => Path.Combine(DataDirectory, "AnnotationPresets");
    internal static string CaptureFolder => LoadPreferences().ScreenshotFolder ?? DefaultCaptureFolder;

    internal static bool StartsAtLogon()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(Name) is string;
    }

    internal static bool SetLogonStartup(bool enabled)
    {
        try
        {
            if (enabled)
            {
                // Velopack replaces files in the same current directory on update.
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            }
            else
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                key?.DeleteValue(Name, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
        {
            Trace.TraceWarning("Startup: {0}", error.Message);
            return false;
        }
    }

    internal static CaptureShortcut PreferredShortcut()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return key?.GetValue(ShortcutName) is (int)CaptureShortcut.Alternate
            ? CaptureShortcut.Alternate
            : CaptureShortcut.Print;
    }

    internal static bool SaveShortcut(CaptureShortcut shortcut) => SaveValue(ShortcutName, (int)shortcut);

    internal static bool TakePrintScreen()
    {
        try
        {
            using var keyboard = Registry.CurrentUser.CreateSubKey(KeyboardKey);
            using var settings = Registry.CurrentUser.CreateSubKey(SettingsKey);
            if (settings.GetValue(PreviousPrintScreen) is null)
                settings.SetValue(PreviousPrintScreen, keyboard.GetValue(SnippingShortcut) is int previous ? previous : -1);
            keyboard.SetValue(SnippingShortcut, 0);
            return true;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
        {
            Trace.TraceWarning("Register Print Screen: {0}", error.Message);
            return false;
        }
    }

    internal static void RestorePrintScreen()
    {
        try
        {
            using var settings = Registry.CurrentUser.OpenSubKey(SettingsKey, writable: true);
            if (settings?.GetValue(PreviousPrintScreen) is not int previous)
                return;

            using var keyboard = Registry.CurrentUser.OpenSubKey(KeyboardKey, writable: true);
            if (keyboard?.GetValue(SnippingShortcut) is 0)
            {
                if (previous == -1)
                    keyboard.DeleteValue(SnippingShortcut, throwOnMissingValue: false);
                else
                    keyboard.SetValue(SnippingShortcut, previous);
            }
            settings.DeleteValue(PreviousPrintScreen, throwOnMissingValue: false);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
        {
            Trace.TraceWarning("Restore Print Screen: {0}", error.Message);
        }
    }

    internal static AppPreferences LoadPreferences()
    {
        string? previousFolder = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
            previousFolder = FullPathOrNull(key?.GetValue(ScreenshotFolderName) as string);
            if (key?.GetValue(PreferencesName) is string json &&
                JsonSerializer.Deserialize<AppPreferences>(json) is { } preferences)
            {
                return new AppPreferences(FullPathOrNull(preferences.ScreenshotFolder) ?? previousFolder,
                    preferences.UpdateChannel is { } channel && Enum.IsDefined(channel) ? channel : null);
            }
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException or JsonException)
        {
            Trace.TraceWarning("Read preferences: {0}", error.Message);
        }
        return new AppPreferences(previousFolder, null);
    }

    internal static bool SavePreferences(AppPreferences preferences) =>
        SaveValue(PreferencesName, JsonSerializer.Serialize(preferences));

    internal static string PrepareCaptureFolder(string path)
    {
        if (!Path.IsPathFullyQualified(path))
            throw new ArgumentException("Enter a full folder path.");

        var folder = Path.TrimEndingDirectorySeparator(Directory.CreateDirectory(path).FullName);
        var probePath = Path.Combine(folder, Path.GetRandomFileName());
        using var probe = new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            bufferSize: 1, FileOptions.DeleteOnClose);
        return folder;
    }

    private static string? FullPathOrNull(string? path) =>
        path is not null && Path.IsPathFullyQualified(path) ? path : null;

    private static bool SaveValue(string name, object value)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
            key.SetValue(name, value);
            return true;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
        {
            Trace.TraceWarning("Save setting {0}: {1}", name, error.Message);
            return false;
        }
    }
}
