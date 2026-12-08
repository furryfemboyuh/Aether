using Aether.Launcher.Core.Steam;

namespace Aether.Tests.Launcher;

/// <summary>Builds a fake Steam tree on disk and a matching fake platform.</summary>
public sealed class SteamFixture : IDisposable
{
    public readonly TempDir Temp = new();
    public readonly FakePlatform Platform = new();

    public void Dispose() => Temp.Dispose();

    /// <summary>Creates steamapps/libraryfolders.vdf under <paramref name="root"/> listing itself and extra libraries.</summary>
    public void WriteLibraryFolders(string root, params string[] extraLibraries)
    {
        Directory.CreateDirectory(Path.Combine(root, "steamapps"));
        var libs = new[] { root }.Concat(extraLibraries).ToArray();
        var body = string.Join("\n", libs.Select((l, i) => $"\t\"{i}\"\n\t{{\n\t\t\"path\"\t\t\"{l.Replace("\\", "\\\\")}\"\n\t\t\"apps\"\n\t\t{{\n\t\t\t\"730\"\t\t\"1\"\n\t\t}}\n\t}}"));
        File.WriteAllText(Path.Combine(root, "steamapps", "libraryfolders.vdf"), "\"libraryfolders\"\n{\n" + body + "\n}\n");
    }

    /// <summary>Creates the Gorilla Tag manifest and (optionally) the game folder in a library.</summary>
    public string AddGame(string library, string stateFlags = "4", string buildId = "26956765", bool withExe = true)
    {
        var apps = Path.Combine(library, "steamapps");
        Directory.CreateDirectory(apps);
        File.WriteAllText(Path.Combine(apps, "appmanifest_1533390.acf"),
            $"\"AppState\"\n{{\n\t\"appid\"\t\t\"1533390\"\n\t\"name\"\t\t\"Gorilla Tag\"\n\t\"StateFlags\"\t\t\"{stateFlags}\"\n\t\"installdir\"\t\t\"Gorilla Tag\"\n\t\"buildid\"\t\t\"{buildId}\"\n}}\n");
        var game = Path.Combine(apps, "common", "Gorilla Tag");
        Directory.CreateDirectory(game);
        if (withExe) File.WriteAllText(Path.Combine(game, "Gorilla Tag.exe"), "MZ");
        return game;
    }
}

public sealed class FakePlatform : IPlatform
{
    public bool IsWindows { get; set; }
    public string Home { get; set; } = "/nonexistent-home";
    public Dictionary<string, string> Environment = new();
    public Dictionary<string, string> Registry = new();
    public List<string> DefaultRoots = new();
    public string? Env(string name) => Environment.TryGetValue(name, out var v) ? v : null;
    public string? RegistryString(string key, string value) => Registry.TryGetValue(key + "|" + value, out var v) ? v : null;
    public IEnumerable<string> WellKnownSteamRoots() => DefaultRoots;
}
