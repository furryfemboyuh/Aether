using Aether.Launcher.Core.Installation;
using Aether.Launcher.Core.Steam;
using Aether.Launcher.Core.Updates;
using Aether.Shared;
using Aether.Shared.Models;
using Aether.Shared.Profiles;

namespace Aether.Launcher.Core;

/// <summary>Everything the launcher knows after looking at the disk and the feed.</summary>
public sealed record Snapshot(
    GameInstall? Install,
    string GameMessage,
    UpdateManifest? Manifest,
    UpdateStatus? Status,
    string? FeedError,
    RepairReport? Report,
    bool ProtonConfigured,
    HomeAction Action,
    bool BepInExCurrent = true,
    bool GameRunning = false);

/// <summary>
/// The launcher's behaviour with no UI attached: find the game, read the feed, decide what
/// to do, and carry it out. The Avalonia front end only calls into this.
/// </summary>
public sealed class LauncherWorkflow
{
    private readonly IPlatform _platform;
    private readonly LauncherLog _log;
    private readonly string _launcherVersion;
    private readonly string _bundledFeed;
    private readonly string? _defaultFeed;
    private readonly string _cacheDir;
    private readonly string? _settingsPath;
    private readonly SteamLocator _locator;
    private readonly FeedClient _feed;
    private readonly Downloader _downloader;
    private readonly BepInExInstaller _bepInEx;
    private readonly ClientInstaller _client;
    private readonly GameLauncher _launcher = new();

    public LauncherSettings Settings { get; }
    public ProtonSetup Proton { get; }
    public string LauncherVersion => _launcherVersion;

    public LauncherWorkflow(IPlatform platform, LauncherSettings settings, LauncherLog log, HttpClient http, string launcherVersion,
        string bundledFeed, string? cacheDir = null, ReleaseFile? bepInExSource = null, string? settingsPath = null, ProtonSetup? proton = null, Func<bool>? gameRunning = null, string? defaultFeed = null)
    {
        _defaultFeed = string.IsNullOrWhiteSpace(defaultFeed) ? null : defaultFeed.Trim();
        _platform = platform;
        Settings = settings;
        _log = log;
        _launcherVersion = launcherVersion;
        _bundledFeed = bundledFeed;
        _cacheDir = cacheDir ?? PlatformPaths.CacheDir;
        _settingsPath = settingsPath;
        _locator = new SteamLocator(platform, log.Info);
        _feed = new FeedClient(http);
        _downloader = new Downloader(http);
        _bepInEx = new BepInExInstaller(_downloader, _cacheDir, bepInExSource);
        _client = new ClientInstaller(_downloader, _cacheDir);
        Proton = proton ?? new ProtonSetup();
        _gameRunning = gameRunning ?? (() => GameProcess.IsRunning(platform.IsWindows));
    }

    private readonly Func<bool> _gameRunning;

    /// <summary>
    /// Records the user's word that the launch option is set. Needed when the launcher cannot see
    /// it: Steam is running and has not written its config yet, or the game sits outside a Steam library.
    /// </summary>
    public void ConfirmLaunchOption()
    {
        Settings.LaunchOptionConfirmed = true;
        TrySaveSettings();
        _log.Info("Launch option marked as set by the user.");
    }

    private void EnsureGameClosed()
    {
        if (_gameRunning()) throw new GameRunningException();
    }

    /// <summary>
    /// The feed asked first: the one from settings, else the online default this build was
    /// made with, else the one shipped beside the launcher.
    /// </summary>
    public string EffectiveFeed => !string.IsNullOrWhiteSpace(Settings.FeedUrl) ? Settings.FeedUrl.Trim() : _defaultFeed ?? _bundledFeed;

    /// <summary>
    /// Reads the feed. A feed the user typed is used alone, so a typo is reported rather than hidden.
    /// The built-in online feed falls back to the copy shipped with the launcher when it cannot be
    /// reached, so a first install still works offline.
    /// </summary>
    private async Task<UpdateManifest> ReadFeedAsync(CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(Settings.FeedUrl) || _defaultFeed == null)
            return await _feed.GetAsync(EffectiveFeed, ct).ConfigureAwait(false);
        try
        {
            return await _feed.GetAsync(_defaultFeed, ct).ConfigureAwait(false);
        }
        catch (FeedUnavailableException ex)
        {
            _log.Warn(ex.Message + " Using the feed shipped with this launcher instead.");
            return await _feed.GetAsync(_bundledFeed, ct).ConfigureAwait(false);
        }
    }

    public void SaveSettings() => Settings.Save(_settingsPath);

    /// <summary>The profile store shared with the in-game client for this install.</summary>
    public ProfileStore Profiles(GameInstall install)
    {
        var home = ClientHome.HostPath(_platform, install);
        return new ProfileStore(Path.Combine(home, "profiles"), Path.Combine(home, "backups"));
    }

    public string DataFolder(GameInstall install) => ClientHome.HostPath(_platform, install);

    public async Task<Snapshot> RefreshAsync(CancellationToken ct)
    {
        var (install, gameMessage, notReady) = Detect();

        UpdateManifest? manifest = null;
        UpdateStatus? status = null;
        string? feedError = null;
        try
        {
            manifest = await ReadFeedAsync(ct).ConfigureAwait(false);
            status = new UpdateChecker().Check(manifest, _launcherVersion, install?.AetherVersion, install?.BuildId ?? "");
            // A newer launcher version is only an update if the feed carries a file for this platform.
            if (status.LauncherUpdate && SelfUpdater.FileFor(manifest.Launcher, _platform.IsWindows) == null)
                status = status with { LauncherUpdate = false };
        }
        catch (FeedUnavailableException ex)
        {
            feedError = ex.Message;
            _log.Warn(ex.Message);
        }

        RepairReport? report = null;
        if (install?.AetherVersion != null && manifest != null && manifest.Client.Version == install.AetherVersion)
        {
            try { report = await _client.VerifyAsync(install, manifest.Client).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Error("Could not verify the installed client files.", ex);
            }
        }

        var protonConfigured = install == null || Settings.LaunchOptionConfirmed || Proton.IsConfigured(install);
        var bepInExCurrent = install == null || !install.BepInExInstalled || _bepInEx.IsCurrent(install);
        var action = HomeDecision.Decide(install, notReady, status, report, protonConfigured, bepInExCurrent);
        _log.Info($"State: {action}. Game: {install?.GameDir ?? "not found"}; build {install?.BuildId ?? "-"}; BepInEx {(install?.BepInExInstalled == true ? "yes" : "no")}; client {install?.AetherVersion ?? "none"}; feed {manifest?.Client.Version ?? "unavailable"}.");
        return new Snapshot(install, gameMessage, manifest, status, feedError, report, protonConfigured, action, bepInExCurrent, install != null && _gameRunning());
    }

    private (GameInstall? install, string message, bool notReady) Detect()
    {
        if (!string.IsNullOrWhiteSpace(Settings.GameDir))
        {
            var remembered = _locator.Inspect(Settings.GameDir);
            if (remembered != null) return (remembered, "", false);
            _log.Warn($"The saved game folder '{Settings.GameDir}' no longer contains Gorilla Tag; searching again.");
        }
        try
        {
            var found = _locator.FindGorillaTag();
            if (found == null) return (null, "Gorilla Tag was not found in any Steam library.", false);
            if (Settings.GameDir != found.GameDir)
            {
                Settings.GameDir = found.GameDir;
                TrySaveSettings();
            }
            return (found, "", false);
        }
        catch (GameNotReadyException ex)
        {
            return (null, ex.Message, true);
        }
    }

    /// <summary>Points the launcher at a folder the user chose. Returns false if it is not a Gorilla Tag folder.</summary>
    public bool SetGameFolder(string folder)
    {
        if (_locator.Inspect(folder) == null) return false;
        Settings.GameDir = folder;
        TrySaveSettings();
        return true;
    }

    /// <summary>Installs BepInEx if needed, then installs or updates the client, then sets the Proton launch option if it can.</summary>
    public async Task InstallOrUpdateAsync(Snapshot snapshot, IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        var install = snapshot.Install ?? throw new InvalidOperationException("Gorilla Tag has not been located.");
        var manifest = snapshot.Manifest ?? throw new InvalidOperationException("The update feed is unavailable, so there is nothing to install.");
        EnsureGameClosed();

        if (!_bepInEx.IsCurrent(install))
        {
            _log.Info($"Installing BepInEx {BepInExInstaller.PinnedVersion} (x64).");
            await _bepInEx.InstallAsync(install, progress, ct).ConfigureAwait(false);
        }

        var home = ClientHome.HostPath(_platform, install);
        Directory.CreateDirectory(home);
        _log.Info($"Installing AETHER client {manifest.Client.Version} into {install.AetherDir}.");
        await _client.InstallAsync(install, manifest.Client, progress, ct, ClientHome.GameSidePath(home, _platform.IsWindows)).ConfigureAwait(false);

        if (install.IsProton && !Proton.IsConfigured(install))
        {
            if (Proton.TryApply(install)) _log.Info("Added the winhttp launch option to Steam for Gorilla Tag.");
            else _log.Warn("The Steam launch option was not set automatically: " + Proton.LastError);
        }
        _log.Info("Install finished.");
    }

    public async Task RepairAsync(Snapshot snapshot, IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        var install = snapshot.Install ?? throw new InvalidOperationException("Gorilla Tag has not been located.");
        var manifest = snapshot.Manifest ?? throw new InvalidOperationException("The update feed is unavailable, so files cannot be repaired.");
        EnsureGameClosed();
        if (!_bepInEx.IsCurrent(install)) await _bepInEx.InstallAsync(install, progress, ct).ConfigureAwait(false);
        if (install.AetherVersion == manifest.Client.Version) await _client.RepairAsync(install, manifest.Client, progress, ct).ConfigureAwait(false);
        else await _client.InstallAsync(install, manifest.Client, progress, ct, ClientHome.GameSidePath(ClientHome.HostPath(_platform, install), _platform.IsWindows)).ConfigureAwait(false);
        _log.Info("Repair finished.");
    }

    public void UninstallClient(GameInstall install)
    {
        EnsureGameClosed();
        _client.Uninstall(install);
        _log.Info($"Removed the AETHER client from {install.AetherDir}. BepInEx and your profiles were left in place.");
    }

    public void Launch(GameInstall install)
    {
        // Steam sometimes starts the game without its launch options; the prefix override still loads BepInEx then.
        if (install.IsProton && !_gameRunning() && !Proton.PrefixConfigured(install))
        {
            if (Proton.TryApplyPrefix(install)) _log.Info("Set the winhttp override in Gorilla Tag's Proton prefix.");
            else _log.Warn("The winhttp override was not set in the Proton prefix: " + Proton.LastError);
        }
        _launcher.Launch(install, _platform.IsWindows);
        _log.Info("Asked Steam to start Gorilla Tag.");
    }

    /// <summary>Downloads the launcher for this platform from the feed and swaps it in. The caller restarts.</summary>
    public async Task UpdateLauncherAsync(Snapshot snapshot, string currentExe, IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        var manifest = snapshot.Manifest ?? throw new InvalidOperationException("The update feed is unavailable.");
        var file = SelfUpdater.FileFor(manifest.Launcher, _platform.IsWindows)
                   ?? throw new InvalidOperationException($"Launcher {manifest.Launcher.Version} has no download for this platform in the feed.");
        var staged = Path.Combine(_cacheDir, "launcher-" + manifest.Launcher.Version, Path.GetFileName(file.Path));
        await _downloader.DownloadAsync(file, staged, BepInExInstaller.Relay(progress, "Downloading launcher", file.Path), ct).ConfigureAwait(false);
        SelfUpdater.Apply(staged, currentExe);
        _log.Info($"Launcher updated to {manifest.Launcher.Version}; restart to use it.");
    }

    private void TrySaveSettings()
    {
        try { SaveSettings(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Could not save launcher settings.", ex);
        }
    }
}
