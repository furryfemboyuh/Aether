using System.Text.RegularExpressions;

namespace Aether.Launcher.Core.Updates;

/// <summary>Where the update feed lives when it is published as assets of a GitHub release.</summary>
public static class GitHubFeed
{
    private static readonly Regex Repo = new(@"^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant);

    /// <summary>
    /// The manifest of the newest release of <paramref name="repository"/> ("owner/name"),
    /// or null when that is empty or not a repository name. GitHub redirects this address to
    /// the latest release, so publishing a release is all it takes to ship an update.
    /// </summary>
    public static string? UrlFor(string? repository)
    {
        var repo = repository?.Trim() ?? "";
        return Repo.IsMatch(repo) ? $"https://github.com/{repo}/releases/latest/download/manifest.json" : null;
    }
}
