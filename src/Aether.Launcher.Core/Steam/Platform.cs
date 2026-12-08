using System.Runtime.Versioning;

namespace Aether.Launcher.Core.Steam;

/// <summary>Everything OS-specific the launcher core needs, so both layouts can be tested anywhere.</summary>
public interface IPlatform
{
    bool IsWindows { get; }
    string Home { get; }
    string? Env(string name);
    /// <summary>Reads a registry string. Always null off Windows.</summary>
    string? RegistryString(string key, string value);
    /// <summary>Default Steam install locations to try after the registry.</summary>
    IEnumerable<string> WellKnownSteamRoots();
}

public sealed class RealPlatform : IPlatform
{
    public bool IsWindows => OperatingSystem.IsWindows();
    public string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public string? Env(string name) => Environment.GetEnvironmentVariable(name);

    public string? RegistryString(string key, string value)
        => OperatingSystem.IsWindows() ? ReadRegistry(key, value) : null;

    [SupportedOSPlatform("windows")]
    private static string? ReadRegistry(string key, string value)
        => Microsoft.Win32.Registry.GetValue(key, value, null) as string;

    public IEnumerable<string> WellKnownSteamRoots()
        => IsWindows ? WindowsRoots(Env) : LinuxRoots(Home);

    public static IEnumerable<string> WindowsRoots(Func<string, string?> env)
    {
        var pf86 = env("ProgramFiles(x86)");
        if (!string.IsNullOrEmpty(pf86)) yield return Path.Combine(pf86, "Steam");
        var pf = env("ProgramFiles");
        if (!string.IsNullOrEmpty(pf)) yield return Path.Combine(pf, "Steam");
        yield return @"C:\Program Files (x86)\Steam";
    }

    public static IEnumerable<string> LinuxRoots(string home)
    {
        yield return Path.Combine(home, ".steam", "steam");
        yield return Path.Combine(home, ".steam", "root");
        yield return Path.Combine(home, ".local", "share", "Steam");
        yield return Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam");
        yield return Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", "data", "Steam");
        yield return Path.Combine(home, "snap", "steam", "common", ".local", "share", "Steam");
    }
}
