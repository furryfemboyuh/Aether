namespace Aether.Launcher.Core.Steam;

/// <summary>A located Gorilla Tag installation and what is already installed into it.</summary>
public sealed record GameInstall(
    string GameDir,
    string BuildId,
    string SteamRoot,
    string LibraryDir,
    bool IsProton,
    bool IsFlatpak,
    bool BepInExInstalled,
    string? AetherVersion)
{
    public const string AppId = "1533390";
    public const string ExeName = "Gorilla Tag.exe";

    public string BepInExDir => Path.Combine(GameDir, "BepInEx");
    public string AetherDir => Path.Combine(GameDir, "BepInEx", "plugins", "Aether");
    public string ManagedDir => Path.Combine(GameDir, "Gorilla Tag_Data", "Managed");
    /// <summary>The Proton prefix's Windows drive, where the game sees its AppData. Null on Windows.</summary>
    public string? ProtonPrefix => IsProton ? Path.Combine(LibraryDir, "steamapps", "compatdata", AppId, "pfx") : null;
}

/// <summary>Steam knows about the game but it is not fully on disk yet.</summary>
public sealed class GameNotReadyException : Exception
{
    public GameNotReadyException(string message) : base(message) { }
}
