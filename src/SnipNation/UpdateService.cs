using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using SnipNation.Windows;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace SnipNation;

internal enum UpdateChannel
{
    Stable,
    Beta
}

internal enum UpdateState
{
    Unavailable,
    Checking,
    Downloading,
    UpToDate,
    Available,
    Blocked,
    Failed
}

internal sealed class UpdateService(IVelopackLocator locator, UpdateChannel? preferred, bool automaticUpdates = true)
{
    internal const string Repository = "https://github.com/philipthamm/SnipNation";
    internal static string BuildVersion { get; } = typeof(UpdateService).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
    private const string StableFeed = "win";
    private const string BetaFeed = "beta";
    private readonly SemaphoreSlim _checkRequested = new(0, 1);
    private readonly SemaphoreSlim _packageLock = new(1, 1);
    private readonly object _probeLock = new();
    private volatile UpdateChannel _channel = ResolveChannel(locator, preferred);
    private volatile bool _updaterBlocked;
    private bool _updaterVerified;
    private bool _restarting;
    private bool _reportedAutomaticUpdateFailure;

    internal bool IsInstalled => locator.CurrentlyInstalledVersion is not null;
    internal bool IsUpdaterBlocked => _updaterBlocked;
    internal bool CanInstallUpdates => !IsUpdaterBlocked && IsInstalled && HasInstalledUpdater();
    internal string RunningVersion => locator.CurrentlyInstalledVersion?.ToString() ?? BuildVersion;
    internal UpdateChannel Channel => _channel;
    internal bool AutomaticUpdates { get; set; } = automaticUpdates;

    internal bool ShouldNotifyAutomaticUpdateFailure()
    {
        if (_reportedAutomaticUpdateFailure)
            return false;

        _reportedAutomaticUpdateFailure = true;
        return UserSettings.RecordFirstAutomaticUpdateFailure();
    }

    internal bool ApplyPreparedUpdateOnLaunch()
    {
        if (!AutomaticUpdates || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("VELOPACK_RESTART")) ||
            !IsInstalled)
            return false;

        var channel = Channel;
        var package = locator.GetLocalPackages()
            .Where(asset => IsEligible(asset, channel))
            .MaxBy(asset => asset.Version);
        try
        {
            if (package is null || !CanInstallUpdates)
                return false;
            using var updateLock = UserSettings.TryLockForUpdate();
            return updateLock is not null && StartUpdater(package);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            Trace.TraceWarning("Apply startup update: {0}", error.Message);
            return false;
        }
    }

    private static UpdateChannel ResolveChannel(IVelopackLocator locator, UpdateChannel? preferred) =>
        preferred ?? (locator.Channel == BetaFeed ? UpdateChannel.Beta : UpdateChannel.Stable);

    internal void SelectChannel(UpdateChannel channel)
    {
        _channel = channel;
        RequestCheck();
    }

    internal void RequestCheck()
    {
        if (_checkRequested.CurrentCount == 0)
            _checkRequested.Release();
    }

    internal async Task<(UpdateManager Manager, UpdateInfo? Update)> FindUpdateAsync(UpdateChannel channel, IUpdateSource? source = null)
    {
        var releases = source ?? new GithubReleaseLookup(channel == UpdateChannel.Beta);
        var stable = CheckFeedAsync(UpdateChannel.Stable);
        if (channel == UpdateChannel.Stable)
            return await stable;

        var candidates = await Task.WhenAll(stable, CheckFeedAsync(UpdateChannel.Beta));
        return candidates.MaxBy(candidate => candidate.Update?.TargetFullRelease.Version);

        async Task<(UpdateManager Manager, UpdateInfo? Update)> CheckFeedAsync(UpdateChannel feed)
        {
            var manager = new UpdateManager(releases, new UpdateOptions
            {
                ExplicitChannel = feed == UpdateChannel.Beta ? BetaFeed : StableFeed,
                AllowVersionDowngrade = CanDowngrade(channel)
            }, locator);
            var update = await manager.CheckForUpdatesAsync();
            return (manager, update is not null && IsForFeed(update.TargetFullRelease, feed) &&
                IsEligible(update.TargetFullRelease, channel) ? update : null);
        }
    }

    internal async Task RunAsync(Action<UpdateChannel, UpdateState, VelopackAsset?> report, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await CheckAsync(Channel, report, cancellationToken);
                if (IsUpdaterBlocked)
                    return;
                await _checkRequested.WaitAsync(TimeSpan.FromMinutes(5), cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task CheckAsync(UpdateChannel channel, Action<UpdateChannel, UpdateState, VelopackAsset?> report,
        CancellationToken cancellationToken)
    {
        VelopackAsset? target = null;
        try
        {
            if (!VerifyUpdater())
            {
                report(channel, IsUpdaterBlocked ? UpdateState.Blocked : UpdateState.Unavailable, null);
                return;
            }
            report(channel, UpdateState.Checking, null);
            var (manager, update) = await FindUpdateAsync(channel);
            if (update is null)
            {
                report(channel, UpdateState.UpToDate, null);
                return;
            }

            await _packageLock.WaitAsync(cancellationToken);
            try
            {
                if (_restarting || channel != Channel)
                    return;
                target = update.TargetFullRelease;
                report(channel, UpdateState.Downloading, target);
                await manager.DownloadUpdatesAsync(update, cancelToken: cancellationToken);
                if (!cancellationToken.IsCancellationRequested && channel == Channel)
                    report(channel, UpdateState.Available, target);
            }
            finally
            {
                _packageLock.Release();
            }
        }
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Trace.TraceWarning("Update check: {0}", error.Message);
            report(channel, UpdateState.Failed, target);
        }
    }

    internal async Task<bool> ScheduleRestartAsync(VelopackAsset package, CancellationToken cancellationToken)
    {
        await _packageLock.WaitAsync(cancellationToken);
        try
        {
            _restarting = StartUpdater(package);
            return _restarting;
        }
        finally
        {
            _packageLock.Release();
        }
    }

    private bool StartUpdater(VelopackAsset package)
    {
        var channel = Channel;
        if (!CanInstallUpdates || !IsEligible(package, channel) || locator.PackagesDir is not { } directory ||
            string.IsNullOrEmpty(package.FileName) || Path.GetFileName(package.FileName) != package.FileName ||
            !File.Exists(Path.Combine(directory, package.FileName)) || !VerifyUpdater())
            return false;

        if (channel == UpdateChannel.Stable)
        {
            // Earlier stable builds might auto-apply a newer beta left in their package cache.
            foreach (var cached in locator.GetLocalPackages().Where(asset => IsForFeed(asset, UpdateChannel.Beta)))
                File.Delete(Path.Combine(directory, cached.FileName));
        }
        else if (locator.Channel == BetaFeed && !package.Version.IsPrerelease)
        {
            // The stable package changes the install channel, so remember an implicit Beta preference.
            var preferences = UserSettings.LoadPreferences();
            if (preferences.UpdateChannel is null && !UserSettings.SavePreferences(preferences with { UpdateChannel = channel }))
                return false;
        }

        try
        {
            new UpdateManager(locator: locator).WaitExitThenApplyUpdates(package, silent: true);
            return true;
        }
        catch (Win32Exception error) when (IsExecutionDenied(error))
        {
            MarkUpdaterBlocked(error);
            return false;
        }
    }

    private bool VerifyUpdater()
    {
        lock (_probeLock)
        {
            if (!CanInstallUpdates || locator.UpdateExePath is not { } updater ||
                Path.GetDirectoryName(updater) is not { } directory)
                return false;
            if (_updaterVerified)
                return true;

            try
            {
                locator.Process.StartProcess(updater, ["--version"], directory, showWindow: false);
                return _updaterVerified = true;
            }
            catch (Win32Exception error) when (IsExecutionDenied(error))
            {
                MarkUpdaterBlocked(error);
                return false;
            }
        }
    }

    private void MarkUpdaterBlocked(Win32Exception error)
    {
        _updaterBlocked = true;
        Trace.TraceWarning("Windows blocked the installed updater: {0}", error.Message);
    }

    private static bool IsExecutionDenied(Win32Exception error) =>
        error.NativeErrorCode is 5 or 577 or 1260; // Access denied, invalid image hash, or execution policy.

    private bool HasInstalledUpdater()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (locator.UpdateExePath is not { } updater || !Path.IsPathFullyQualified(updater) || !File.Exists(updater))
            return false;

        updater = Path.GetFullPath(updater);
        var root = Path.GetDirectoryName(updater);
        if (!string.Equals(Path.GetFileName(updater), "Update.exe", StringComparison.OrdinalIgnoreCase) ||
            (!string.Equals(root, locator.RootAppDir, StringComparison.OrdinalIgnoreCase) &&
                (local.Length == 0 || !string.Equals(root, Path.Combine(local, "SnipNation"), StringComparison.OrdinalIgnoreCase))))
            return false;

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return !IsInDirectory(updater, Path.GetTempPath()) &&
            !IsInDirectory(updater, Environment.GetEnvironmentVariable("TEMP")) &&
            !IsInDirectory(updater, Environment.GetEnvironmentVariable("TMP")) &&
            (local.Length == 0 || !IsInDirectory(updater, Path.Combine(local, "Temp"))) &&
            (windows.Length == 0 || !IsInDirectory(updater, Path.Combine(windows, "Temp")));
    }

    private static bool IsInDirectory(string path, string? directory)
    {
        if (directory is null || !Path.IsPathFullyQualified(directory))
            return false;

        var relative = Path.GetRelativePath(directory, path);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
    }

    private bool CanDowngrade(UpdateChannel channel) => channel == UpdateChannel.Stable && locator.Channel == BetaFeed;

    private bool IsEligible(VelopackAsset package, UpdateChannel channel) =>
        (IsForFeed(package, UpdateChannel.Stable) || (channel == UpdateChannel.Beta && IsForFeed(package, UpdateChannel.Beta))) &&
        locator.CurrentlyInstalledVersion is { } installed && package.Version != installed &&
        (package.Version > installed || CanDowngrade(channel));

    private bool IsForFeed(VelopackAsset package, UpdateChannel feed) =>
        package.PackageId == locator.AppId && package.Type == VelopackAssetType.Full &&
        (feed == UpdateChannel.Beta
            ? package.Version.Release.StartsWith("beta.", StringComparison.Ordinal)
            : !package.Version.IsPrerelease);

    private sealed class GithubReleaseLookup(bool includeBeta) : GithubSource(Repository, accessToken: null, prerelease: includeBeta)
    {
        private Task<GithubRelease[]>? _releases;

        protected override Task<GithubRelease[]> GetReleases(bool includePrereleases) =>
            _releases ??= base.GetReleases(includePrereleases);
    }
}
