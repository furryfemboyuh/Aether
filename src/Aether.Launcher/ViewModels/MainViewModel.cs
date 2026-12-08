using System.Collections.ObjectModel;
using System.Diagnostics;
using Aether.Launcher.Core;
using Aether.Launcher.Core.Installation;
using Aether.Launcher.Core.Steam;
using Aether.Launcher.Core.Updates;
using Aether.Shared.Models;
using Aether.Shared.Profiles;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Aether.Launcher.ViewModels;

public sealed partial class ProfileRow : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private string _summary = "";
}

/// <summary>The launcher's single view model. It holds display state and forwards every action to <see cref="LauncherWorkflow"/>.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly LauncherWorkflow _workflow;
    private readonly LauncherLog _log;
    private Window? _window;
    private Snapshot? _snapshot;
    private bool _autoUpdateTried;

    public MainViewModel(LauncherWorkflow workflow, LauncherLog log)
    {
        _workflow = workflow;
        _log = log;
        LauncherVersion = "v" + workflow.LauncherVersion;
        FeedUrl = workflow.Settings.FeedUrl;
        AutoUpdate = workflow.Settings.AutoUpdate;
        CloseOnLaunch = workflow.Settings.CloseOnLaunch;
        ProtonOption = workflow.Proton.LaunchOption;
        foreach (var line in log.Recent) LogLines.Add(line);
        log.LineWritten += line => Dispatcher.UIThread.Post(() =>
        {
            LogLines.Add(line);
            while (LogLines.Count > 1500) LogLines.RemoveAt(0);
        });
    }

    public void Attach(Window window)
    {
        _window = window;
        window.Opened += async (_, _) => await RefreshAsync();
    }

    // ---- navigation ---------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome), nameof(IsChangelog), nameof(IsProfiles), nameof(IsSettings), nameof(IsLogs))]
    private string _page = "Home";

    public bool IsHome => Page == "Home";
    public bool IsChangelog => Page == "Changelog";
    public bool IsProfiles => Page == "Profiles";
    public bool IsSettings => Page == "Settings";
    public bool IsLogs => Page == "Logs";

    [RelayCommand]
    private void Navigate(string page)
    {
        Page = page;
        if (page == "Profiles") LoadProfiles();
    }

    public bool NoProfiles => Profiles.Count == 0;

    // ---- home ---------------------------------------------------------------------------

    [ObservableProperty] private string _launcherVersion = "";
    [ObservableProperty] private string _headline = "Looking for Gorilla Tag";
    [ObservableProperty] private string _statusText = "One moment.";
    [ObservableProperty] private string _actionLabel = "Please wait";
    [ObservableProperty] private string _gamePath = "Not found";
    [ObservableProperty] private string _gameBuild = "-";
    [ObservableProperty] private string _bepInExText = "-";
    [ObservableProperty] private string _clientText = "-";
    [ObservableProperty] private string _latestText = "-";
    [ObservableProperty] private string _platformText = "";
    [ObservableProperty] private bool _hasGame;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrimaryCommand), nameof(RefreshCommand), nameof(BrowseCommand), nameof(RepairCommand), nameof(UninstallCommand), nameof(UpdateLauncherCommand), nameof(ApplyLaunchOptionCommand))]
    private bool _isBusy;

    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _progressIndeterminate;
    [ObservableProperty] private string _progressText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorText;
    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    private string? _noticeText;
    public bool HasNotice => !string.IsNullOrEmpty(NoticeText);

    [ObservableProperty] private string _changelog = "No changelog loaded yet.";
    [ObservableProperty] private string _changelogVersion = "";
    [ObservableProperty] private bool _launcherUpdateAvailable;
    [ObservableProperty] private string _launcherUpdateText = "";

    [ObservableProperty] private bool _showProton;
    [ObservableProperty] private bool _protonConfigured;
    [ObservableProperty] private string _protonOption = "";

    private bool NotBusy => !IsBusy;

    [RelayCommand] private void DismissError() => ErrorText = null;
    [RelayCommand] private void DismissNotice() => NoticeText = null;

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task RefreshAsync()
    {
        await RunAsync("Checking", async () =>
        {
            _snapshot = await Task.Run(() => _workflow.RefreshAsync(CancellationToken.None));
            Show(_snapshot);
        }, refreshAfter: false);

        if (_snapshot != null && !_autoUpdateTried && _workflow.Settings.AutoUpdate && _snapshot.Action == HomeAction.Update && !_snapshot.GameRunning)
        {
            _autoUpdateTried = true;
            await InstallAsync("Updating AETHER");
        }
    }

    private void Show(Snapshot s)
    {
        var install = s.Install;
        HasGame = install != null;
        GamePath = install?.GameDir ?? "Not found";
        GameBuild = install == null ? "-" : string.IsNullOrEmpty(install.BuildId) ? "Unknown" : install.BuildId;
        BepInExText = install == null ? "-" : !install.BepInExInstalled ? "Not installed" : s.BepInExCurrent ? "Installed" : "Needs update";
        ClientText = install?.AetherVersion ?? (install == null ? "-" : "Not installed");
        LatestText = s.Manifest?.Client.Version ?? "Unavailable";
        PlatformText = install == null ? "" : install.IsProton ? (install.IsFlatpak ? "Steam (Flatpak) with Proton" : "Steam with Proton") : "Steam on Windows";

        ActionLabel = HomeDecision.Label(s.Action);
        StatusText = s.Action is HomeAction.WaitForDownload or HomeAction.LocateGame && s.GameMessage.Length > 0 ? s.GameMessage : HomeDecision.Describe(s.Action);
        if (s.Action == HomeAction.Update && !s.BepInExCurrent && s.Status?.ClientUpdate != true)
            StatusText = $"This game needs BepInEx {BepInExInstaller.PinnedVersion}. Update replaces the older one.";
        Headline = s.Action switch
        {
            HomeAction.Launch => "Ready to play",
            HomeAction.Install => "Install AETHER",
            HomeAction.Update => $"Update to {s.Manifest?.Client.Version}",
            HomeAction.Repair => "Repair needed",
            HomeAction.ConfigureProton => "One more step",
            HomeAction.WaitForDownload => "Game still downloading",
            HomeAction.Incompatible => "Game update required",
            HomeAction.FeedUnavailable => "Update feed unavailable",
            _ => "Find Gorilla Tag",
        };
        if (s.Action == HomeAction.FeedUnavailable && s.FeedError != null) StatusText = s.FeedError;
        if (s.Action == HomeAction.Repair && s.Report != null)
            StatusText = $"{s.Report.Missing.Count} missing and {s.Report.Modified.Count} changed file(s). Repair restores them.";

        Changelog = string.IsNullOrWhiteSpace(s.Manifest?.Client.Changelog) ? (s.FeedError ?? "This release has no notes.") : s.Manifest!.Client.Changelog;
        ChangelogVersion = s.Manifest == null ? "" : "Client " + s.Manifest.Client.Version;

        LauncherUpdateAvailable = s.Status?.LauncherUpdate == true;
        LauncherUpdateText = LauncherUpdateAvailable ? $"Launcher {s.Manifest!.Launcher.Version} available" : "";

        ShowProton = install is { IsProton: true } && install.AetherVersion != null;
        ProtonConfigured = s.ProtonConfigured;
        NoticeText = s.FeedError != null && s.Action != HomeAction.FeedUnavailable ? "Update check failed: " + s.FeedError : null;
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task PrimaryAsync()
    {
        var snapshot = _snapshot;
        if (snapshot == null) { await RefreshAsync(); return; }
        switch (snapshot.Action)
        {
            case HomeAction.LocateGame: await BrowseAsync(); break;
            case HomeAction.Install: await InstallAsync("Installing AETHER"); break;
            case HomeAction.Update: await InstallAsync("Updating AETHER"); break;
            case HomeAction.Repair: await RepairAsync(); break;
            case HomeAction.ConfigureProton: await ApplyLaunchOptionAsync(); break;
            case HomeAction.Launch: await LaunchAsync(); break;
            default: await RefreshAsync(); break;
        }
    }

    private Task InstallAsync(string what) => RunAsync(what, async () =>
    {
        var progress = new Progress<InstallProgress>(Report);
        await Task.Run(() => _workflow.InstallOrUpdateAsync(_snapshot!, progress, CancellationToken.None));
    });

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private Task RepairAsync() => RunAsync("Repairing", async () =>
    {
        if (_snapshot?.Install == null) throw new InvalidOperationException("Gorilla Tag has not been located.");
        var progress = new Progress<InstallProgress>(Report);
        await Task.Run(() => _workflow.RepairAsync(_snapshot, progress, CancellationToken.None));
    });

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private Task UninstallAsync() => RunAsync("Removing AETHER", () =>
    {
        if (_snapshot?.Install == null) throw new InvalidOperationException("Gorilla Tag has not been located.");
        _workflow.UninstallClient(_snapshot.Install);
        return Task.CompletedTask;
    });

    private Task LaunchAsync() => RunAsync("Starting Gorilla Tag", async () =>
    {
        _workflow.Launch(_snapshot!.Install!);
        await Task.Delay(1500);
        if (_workflow.Settings.CloseOnLaunch) _window?.Close();
    }, refreshAfter: false);

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task BrowseAsync()
    {
        if (_window == null) return;
        var picked = await _window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the Gorilla Tag folder", AllowMultiple = false });
        var folder = picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
        if (folder == null) return;
        if (!_workflow.SetGameFolder(folder))
        {
            ErrorText = $"'{folder}' does not contain {GameInstall.ExeName}. Choose the folder that holds the game's .exe.";
            return;
        }
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task AutoDetectAsync()
    {
        _workflow.Settings.GameDir = null;
        await RefreshAsync();
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private Task ApplyLaunchOptionAsync() => RunAsync("Updating Steam", () =>
    {
        var install = _snapshot?.Install ?? throw new InvalidOperationException("Gorilla Tag has not been located.");
        if (!_workflow.Proton.TryApply(install))
            throw new InvalidOperationException(_workflow.Proton.LastError + " You can also paste the launch option into Steam yourself: Gorilla Tag > Properties > Launch Options.");
        _log.Info("Added the winhttp launch option to Steam for Gorilla Tag.");
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task ConfirmLaunchOptionAsync() => RunAsync("Saving", () =>
    {
        _workflow.ConfirmLaunchOption();
        return Task.CompletedTask;
    });

    [RelayCommand]
    private async Task CopyLaunchOptionAsync()
    {
        if (_window?.Clipboard == null) return;
        await _window.Clipboard.SetTextAsync(ProtonOption);
        NoticeText = "Launch option copied. In Steam: Gorilla Tag > Properties > Launch Options, then paste.";
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private Task UpdateLauncherAsync() => RunAsync("Updating launcher", async () =>
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot tell where the launcher is running from.");
        var progress = new Progress<InstallProgress>(Report);
        await Task.Run(() => _workflow.UpdateLauncherAsync(_snapshot!, exe, progress, CancellationToken.None));
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
        _window?.Close();
    }, refreshAfter: false);

    [RelayCommand] private void OpenGameFolder() => OpenFolder(_snapshot?.Install?.GameDir);
    [RelayCommand] private void OpenDataFolder() => OpenFolder(_snapshot?.Install == null ? null : _workflow.DataFolder(_snapshot.Install));
    [RelayCommand] private void OpenLogFolder() => OpenFolder(Path.GetDirectoryName(_log.Path));

    private void OpenFolder(string? folder)
    {
        if (string.IsNullOrEmpty(folder)) { ErrorText = "That folder is not available yet."; return; }
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log.Error($"Could not open {folder}.", ex);
            ErrorText = $"Could not open {folder}: {ex.Message}";
        }
    }

    private void Report(InstallProgress p)
    {
        ProgressIndeterminate = p.Total <= 0;
        Progress = p.Total > 0 ? 100.0 * p.Received / p.Total : 0;
        var detail = p.Stage.StartsWith("Downloading", StringComparison.Ordinal) && p.Total > 0
            ? $"{p.Received / 1024.0:0} / {p.Total / 1024.0:0} KB"
            : p.Total > 0 ? $"{p.Received} / {p.Total}" : "";
        ProgressText = $"{p.Stage}  ·  {p.File}  {detail}".TrimEnd();
    }

    /// <summary>Runs one operation with the busy state on. Expected failures become a banner; all failures are logged.</summary>
    private async Task RunAsync(string what, Func<Task> operation, bool refreshAfter = true)
    {
        if (IsBusy) return;
        IsBusy = true;
        ErrorText = null;
        ProgressIndeterminate = true;
        Progress = 0;
        ProgressText = what + "...";
        try
        {
            await operation();
        }
        catch (Exception ex) when (ex is InstallBlockedException or HashMismatchException or DownloadFailedException or FeedUnavailableException
                                       or GameRunningException or InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or ProfileCorruptException)
        {
            _log.Error($"{what} failed.", ex);
            ErrorText = ex.Message;
        }
        catch (Exception ex)
        {
            // Not a failure anyone planned for. It still must not take the window down: the user
            // needs the launcher open to change the setting or read the log that explains it.
            _log.Error($"{what} failed unexpectedly.", ex);
            ErrorText = $"{what} failed unexpectedly: {ex.Message} The log has the details.";
        }
        finally
        {
            IsBusy = false;
            ProgressText = "";
        }
        if (refreshAfter)
        {
            try
            {
                _snapshot = await Task.Run(() => _workflow.RefreshAsync(CancellationToken.None));
                Show(_snapshot);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Error("Refresh failed.", ex);
                ErrorText ??= ex.Message;
            }
        }
    }

    // ---- profiles -----------------------------------------------------------------------

    public ObservableCollection<ProfileRow> Profiles { get; } = new();
    [ObservableProperty] private ProfileRow? _selectedProfile;
    [ObservableProperty] private string _profileNameInput = "";
    [ObservableProperty] private string _profilesHint = "";

    private ProfileStore? Store => _snapshot?.Install == null ? null : _workflow.Profiles(_snapshot.Install);

    private void LoadProfiles()
    {
        Profiles.Clear();
        var store = Store;
        if (store == null) { ProfilesHint = "Profiles appear once Gorilla Tag has been located."; return; }
        try
        {
            var active = store.ActiveName;
            foreach (var name in store.List())
            {
                string summary;
                try
                {
                    var profile = store.Load(name);
                    var on = profile.Modules.Values.Count(m => m.Enabled);
                    summary = profile.Modules.Count == 0 ? "New profile, set up in game" : $"{on} of {profile.Modules.Count} modules on  ·  {profile.Ui.Theme} theme";
                }
                catch (ProfileCorruptException) { summary = "Damaged. Select it and use Restore backup."; }
                Profiles.Add(new ProfileRow { Name = name, IsActive = name == active, Summary = summary });
            }
            ProfilesHint = "Stored in " + _workflow.DataFolder(_snapshot!.Install!);
            OnPropertyChanged(nameof(NoProfiles));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Could not read profiles.", ex);
            ErrorText = "Could not read profiles: " + ex.Message;
        }
    }

    private void ProfileAction(string what, Action<ProfileStore> action)
    {
        var store = Store;
        if (store == null) { ErrorText = "Locate Gorilla Tag first."; return; }
        try { action(store); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ProfileCorruptException or InvalidOperationException)
        {
            _log.Error($"Could not {what}.", ex);
            ErrorText = $"Could not {what}: {ex.Message}";
        }
        LoadProfiles();
    }

    [RelayCommand]
    private void NewProfile() => ProfileAction("create the profile", store =>
    {
        var name = ProfileStore.Sanitize(string.IsNullOrWhiteSpace(ProfileNameInput) ? "New Profile" : ProfileNameInput);
        if (store.Exists(name)) throw new InvalidOperationException($"A profile named '{name}' already exists.");
        store.Save(new Profile { Name = name });
        ProfileNameInput = "";
    });

    [RelayCommand]
    private void DuplicateProfile() => ProfileAction("duplicate the profile", store =>
    {
        if (SelectedProfile == null) throw new InvalidOperationException("Select a profile first.");
        var copy = store.Load(SelectedProfile.Name);
        var baseName = ProfileStore.Sanitize(string.IsNullOrWhiteSpace(ProfileNameInput) ? SelectedProfile.Name + " copy" : ProfileNameInput);
        var name = baseName;
        for (var n = 2; store.Exists(name); n++) name = ProfileStore.Sanitize($"{baseName} {n}");
        copy.Name = name;
        store.Save(copy);
        ProfileNameInput = "";
    });

    [RelayCommand]
    private void RenameProfile() => ProfileAction("rename the profile", store =>
    {
        if (SelectedProfile == null) throw new InvalidOperationException("Select a profile first.");
        if (string.IsNullOrWhiteSpace(ProfileNameInput)) throw new InvalidOperationException("Type the new name first.");
        store.Rename(SelectedProfile.Name, ProfileNameInput);
        ProfileNameInput = "";
    });

    [RelayCommand]
    private void DeleteProfile() => ProfileAction("delete the profile", store =>
    {
        if (SelectedProfile == null) throw new InvalidOperationException("Select a profile first.");
        if (store.List().Count <= 1) throw new InvalidOperationException("The last profile cannot be deleted.");
        store.Delete(SelectedProfile.Name);
        NoticeText = $"Deleted '{SelectedProfile.Name}'. A backup was kept in the backups folder.";
    });

    [RelayCommand]
    private void ActivateProfile() => ProfileAction("set the active profile", store =>
    {
        if (SelectedProfile == null) throw new InvalidOperationException("Select a profile first.");
        store.ActiveName = SelectedProfile.Name;
        NoticeText = $"'{SelectedProfile.Name}' will load the next time the game starts.";
    });

    [RelayCommand]
    private void RestoreProfile() => ProfileAction("restore the backup", store =>
    {
        if (SelectedProfile == null) throw new InvalidOperationException("Select a profile first.");
        if (!store.RestoreLatestBackup(SelectedProfile.Name)) throw new InvalidOperationException($"'{SelectedProfile.Name}' has no backup yet.");
        NoticeText = $"Restored the newest backup of '{SelectedProfile.Name}'.";
    });

    [RelayCommand]
    private async Task ImportProfileAsync()
    {
        if (_window == null) return;
        var files = await _window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import AETHER profile", AllowMultiple = true,
            FileTypeFilter = new[] { new FilePickerFileType("AETHER profile") { Patterns = new[] { "*.json" } } },
        });
        foreach (var file in files)
        {
            var path = file.TryGetLocalPath();
            if (path != null) ProfileAction("import " + Path.GetFileName(path), store => NoticeText = $"Imported as '{store.Import(path)}'.");
        }
    }

    [RelayCommand]
    private async Task ExportProfileAsync()
    {
        if (_window == null) return;
        if (SelectedProfile == null) { ErrorText = "Select a profile first."; return; }
        var name = SelectedProfile.Name;
        var file = await _window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export AETHER profile", SuggestedFileName = name + ".json", DefaultExtension = "json",
        });
        var path = file?.TryGetLocalPath();
        if (path != null) ProfileAction("export the profile", store => { store.Export(name, path); NoticeText = "Exported to " + path; });
    }

    // ---- settings -----------------------------------------------------------------------

    [ObservableProperty] private string _feedUrl = "";
    [ObservableProperty] private bool _autoUpdate;
    [ObservableProperty] private bool _closeOnLaunch;

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        _workflow.Settings.FeedUrl = FeedUrl.Trim();
        _workflow.Settings.AutoUpdate = AutoUpdate;
        _workflow.Settings.CloseOnLaunch = CloseOnLaunch;
        try
        {
            _workflow.SaveSettings();
            NoticeText = "Settings saved.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Could not save settings.", ex);
            ErrorText = "Could not save settings: " + ex.Message;
            return;
        }
        await RefreshAsync();
    }

    // ---- logs ---------------------------------------------------------------------------

    public ObservableCollection<string> LogLines { get; } = new();

    [RelayCommand]
    private async Task CopyLogAsync()
    {
        if (_window?.Clipboard == null) return;
        await _window.Clipboard.SetTextAsync(string.Join(Environment.NewLine, LogLines));
        NoticeText = "Log copied to the clipboard.";
    }
}
