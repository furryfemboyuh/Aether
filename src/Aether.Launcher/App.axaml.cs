using System.Linq;
using Aether.Launcher.Core;
using Aether.Launcher.Core.Steam;
using Aether.Launcher.Core.Updates;
using Aether.Launcher.ViewModels;
using Aether.Launcher.Views;
using Aether.Shared;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Aether.Launcher;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var log = new LauncherLog(Path.Combine(PlatformPaths.LogsDir, "launcher.log"));
            var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
            log.Info($"AETHER Launcher {version} starting on {Environment.OSVersion}.");

            var exe = Environment.ProcessPath;
            if (exe != null) SelfUpdater.CleanupOld(exe, log.Info);

            var settings = LauncherSettings.Load(log: log.Info);
            var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("AetherLauncher/" + version);
            var bundledFeed = Path.Combine(AppContext.BaseDirectory, "feed", "manifest.json");
            var updateRepo = typeof(App).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
                .Cast<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "UpdateRepo")?.Value;
            var defaultFeed = GitHubFeed.UrlFor(updateRepo);
            log.Info(defaultFeed != null ? $"Updates come from {defaultFeed}." : "No GitHub repository is set for updates; using the feed shipped with this launcher.");
            var workflow = new LauncherWorkflow(new RealPlatform(), settings, log, http, version, bundledFeed, defaultFeed: defaultFeed);

            var viewModel = new MainViewModel(workflow, log);
            var window = new MainWindow { DataContext = viewModel };
            viewModel.Attach(window);
            desktop.MainWindow = window;

            var shots = Array.IndexOf(desktop.Args ?? Array.Empty<string>(), "--shots");
            if (shots >= 0 && shots + 1 < desktop.Args!.Length) _ = RenderPagesAsync(window, viewModel, desktop.Args[shots + 1], desktop);

            // Anything that escapes a command handler is logged and shown rather than lost.
            AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Error("Unhandled exception.", e.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, e) => { log.Error("Unobserved task exception.", e.Exception); e.SetObserved(); };
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Developer aid (<c>--shots DIR</c>): renders every page to a PNG and exits, so the UI can be reviewed without a screen grab.</summary>
    private static async Task RenderPagesAsync(Window window, MainViewModel viewModel, string dir, IClassicDesktopStyleApplicationLifetime desktop)
    {
        Directory.CreateDirectory(dir);
        await Task.Delay(2500);
        // A window the compositor is not drawing gets no animation frames, so fades would never finish.
        foreach (var control in window.GetVisualDescendants().OfType<Control>()) control.Transitions = null;
        foreach (var page in new[] { "Home", "Changelog", "Profiles", "Settings", "Logs" })
        {
            viewModel.NavigateCommand.Execute(page);
            await Task.Delay(400);
            var size = new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height);
            using var bitmap = new RenderTargetBitmap(size);
            bitmap.Render(window);
            bitmap.Save(Path.Combine(dir, page.ToLowerInvariant() + ".png"));
        }
        desktop.Shutdown();
    }
}
