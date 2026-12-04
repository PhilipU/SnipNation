using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using SnipNation.Branding;

namespace SnipNation.Windows;

internal sealed record AppPreferences(string? ScreenshotFolder, UpdateChannel? UpdateChannel, bool AutomaticUpdates = true,
    AppTheme Theme = AppTheme.Light);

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
    private const string LastUpdateName = "LastInstalledUpdate";
    internal const string AutomaticUpdateFailureReported = "AutomaticUpdateFailureReported";
    internal const string EditorSize = "EditorSize";

    private static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnipNationData");

    internal static string DefaultCaptureFolder => Path.Combine(DataDirectory, "Captures");
    internal static string PresetFolder => Path.Combine(DataDirectory, "AnnotationPresets");
    internal static string CaptureFolder => LoadPreferences().ScreenshotFolder ?? DefaultCaptureFolder;

    internal static FileStream OpenUpdateLock(FileShare sharing)
    {
        Directory.CreateDirectory(DataDirectory);
        return new FileStream(Path.Combine(DataDirectory, "Update.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, sharing);
    }

    internal static FileStream? TryLockForUpdate()
    {
        const int sharingViolation = unchecked((int)0x80070020);
        try
        {
            return OpenUpdateLock(FileShare.None);
        }
        catch (IOException error) when (error.HResult == sharingViolation)
        {
            return null;
        }
    }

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
                return preferences with
                {
                    ScreenshotFolder = FullPathOrNull(preferences.ScreenshotFolder) ?? previousFolder,
                    UpdateChannel = preferences.UpdateChannel is { } channel && Enum.IsDefined(channel) ? channel : null,
                    Theme = Enum.IsDefined(preferences.Theme) ? preferences.Theme : AppTheme.Light
                };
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

    internal static void RecordInstalledUpdate() =>
        SaveValue(LastUpdateName, DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));

    internal static DateTimeOffset? LoadLastUpdate()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
            if (key?.GetValue(LastUpdateName) is string saved &&
                DateTimeOffset.TryParseExact(saved, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var updated))
                return updated;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
        {
            Trace.TraceWarning("Read last installed update: {0}", error.Message);
        }
        return null;
    }

    internal static bool RecordFirstAutomaticUpdateFailure()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
            if (key.GetValue(AutomaticUpdateFailureReported) is 1)
                return false;

            key.SetValue(AutomaticUpdateFailureReported, 1);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
        {
            Trace.TraceWarning("Remember automatic update notice: {0}", error.Message);
        }
        return true;
    }

    internal static void RememberWindowSize(Window window, string name, bool constrainToPrimary = true)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
            if (key?.GetValue(name) is string json && JsonSerializer.Deserialize<WindowSize>(json) is { } size &&
                double.IsFinite(size.Width) && double.IsFinite(size.Height) && size.Width > 0 && size.Height > 0)
            {
                var area = constrainToPrimary ? SystemParameters.WorkArea :
                    new Rect(0, 0, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                window.Width = Math.Clamp(size.Width, window.MinWidth, Math.Max(window.MinWidth, area.Width));
                window.Height = Math.Clamp(size.Height, window.MinHeight, Math.Max(window.MinHeight, area.Height));
            }
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException or JsonException)
        {
            Trace.TraceWarning("Read window size {0}: {1}", name, error.Message);
        }

        window.Closing += (_, _) =>
        {
            var bounds = window.RestoreBounds;
            if (!bounds.IsEmpty)
                SaveValue(name, JsonSerializer.Serialize(new WindowSize(bounds.Width, bounds.Height)));
        };
    }

    private sealed record WindowSize(double Width, double Height);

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
