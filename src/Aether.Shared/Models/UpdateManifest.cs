using System.Collections.Generic;

namespace Aether.Shared.Models
{
    /// <summary>The update feed document. See Documentation/UpdateFeed.md.</summary>
    public sealed class UpdateManifest
    {
        public ComponentRelease Launcher { get; set; } = new ComponentRelease();
        public ComponentRelease Client { get; set; } = new ComponentRelease();
    }

    public sealed class ComponentRelease
    {
        public string Version { get; set; } = "0.0.0";
        /// <summary>Lowest Steam build id of the game this release supports. Empty means any.</summary>
        public string MinGameBuild { get; set; } = "";
        public string Changelog { get; set; } = "";
        public List<ReleaseFile> Files { get; set; } = new List<ReleaseFile>();
    }

    public sealed class ReleaseFile
    {
        /// <summary>Path relative to the component's install directory, forward slashes.</summary>
        public string Path { get; set; } = "";
        public string Url { get; set; } = "";
        public string Sha256 { get; set; } = "";
        public long Size { get; set; }
    }
}
