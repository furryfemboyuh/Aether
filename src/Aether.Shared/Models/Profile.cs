using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Aether.Shared.Models
{
    /// <summary>A named, complete snapshot of module states and interface preferences.</summary>
    public sealed class Profile
    {
        public string Name { get; set; } = "Default";
        public Dictionary<string, ModuleState> Modules { get; set; } = new Dictionary<string, ModuleState>();
        public UiPreferences Ui { get; set; } = new UiPreferences();
    }

    public sealed class ModuleState
    {
        public bool Enabled { get; set; }
        public bool Favorite { get; set; }
        public string Keybind { get; set; } = "";
        public Dictionary<string, JToken> Settings { get; set; } = new Dictionary<string, JToken>();
    }

    public sealed class UiPreferences
    {
        public string Theme { get; set; } = "Aether";
        public string AccentHex { get; set; } = "#7C6CFF";
        public float Scale { get; set; } = 1f;
        public float Opacity { get; set; } = 0.96f;
        public float Distance { get; set; } = 0.6f;
        /// <summary>LeftHand, RightHand or Floating.</summary>
        public string Attach { get; set; } = "LeftHand";
        public bool Animations { get; set; } = true;
    }
}
