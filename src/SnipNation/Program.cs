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

        VelopackApp.Build()
            .SetLocator(locator)
            .SetAutoApplyOnStartup(primary && UpdateService.CanAutoApply(locator, UserSettings.LoadPreferences().UpdateChannel))
            .OnAfterInstallFastCallback(_ =>
            {
                UserSettings.SetLogonStartup(true);
                UserSettings.SaveShortcut(CaptureShortcut.Print);
                UserSettings.TakePrintScreen();
            })
            .OnBeforeUninstallFastCallback(_ =>
            {
                UserSettings.SetLogonStartup(false);
                UserSettings.RestorePrintScreen();
            })
            .Run();

        if (!primary)
            return 0;

        NativeMethods.SetCurrentProcessExplicitAppUserModelID("SnipNation");
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
