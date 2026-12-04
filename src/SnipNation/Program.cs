using SnipNation.Mcp;
using SnipNation.Windows;
using Velopack;
using Velopack.Locators;

namespace SnipNation;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--mcp"])
            return McpHost.Run();

        using var instance = new Mutex(false, @"Local\SnipNation", out var primary);
        var locator = VelopackLocator.CreateDefaultForPlatform();
        UpdateService? updates = null;
        if (primary && args.Length == 0)
        {
            var preferences = UserSettings.LoadPreferences();
            updates = new UpdateService(locator, preferences.UpdateChannel, preferences.AutomaticUpdates);
            if (updates.ApplyPreparedUpdateOnLaunch())
                return 0;
        }

        VelopackApp.Build()
            .SetLocator(locator)
            .SetAutoApplyOnStartup(false)
            .OnAfterInstallFastCallback(_ =>
            {
                UserSettings.SetLogonStartup(true);
                UserSettings.SaveShortcut(CaptureShortcut.Print);
                UserSettings.TakePrintScreen();
            })
            .OnAfterUpdateFastCallback(_ => UserSettings.RecordInstalledUpdate())
            .OnBeforeUninstallFastCallback(_ =>
            {
                UserSettings.SetLogonStartup(false);
                UserSettings.RestorePrintScreen();
            })
            .Run();

        if (!primary)
            return 0;

        NativeMethods.SetCurrentProcessExplicitAppUserModelID("SnipNation");
        var app = new App { StartupUpdates = updates };
        app.InitializeComponent();
        return app.Run();
    }
}
