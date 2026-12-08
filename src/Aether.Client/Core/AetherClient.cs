using Aether.Client.Configuration;
using Aether.Client.Game;
using Aether.Client.UI;
using Aether.Runtime;
using Aether.Runtime.Logging;

namespace Aether.Client
{
    /// <summary>The services a module can use. Set once by <see cref="ClientBootstrap"/>.</summary>
    public static class AetherClient
    {
        public static AetherRuntime? Runtime { get; internal set; }
        public static IGameAdapter Game { get; internal set; } = new NullGameAdapter();
        /// <summary>Null until the game's camera exists.</summary>
        public static Hud? Hud { get; internal set; }
        public static MenuController? Menu { get; internal set; }
        public static ProfileService? Profiles { get; internal set; }
        public static string Version { get; internal set; } = "0.0.0";

        /// <summary>Shows a toast (if notifications are on) and always writes it to the log.</summary>
        public static void Notify(string title, string body)
        {
            Log.Info("Notify", $"{title}: {body}");
            if (Hud != null) { Hud.Toast(title, body); return; }
            // The HUD does not exist until the game's camera does; keep early messages for it.
            if (Pending.Count < 8) Pending.Add((title, body));
        }

        private static readonly System.Collections.Generic.List<(string title, string body)> Pending = new System.Collections.Generic.List<(string, string)>();

        /// <summary>Shows messages raised before the HUD existed. Called once the HUD is created.</summary>
        internal static void FlushPendingNotifications()
        {
            if (Hud == null) return;
            foreach (var (title, body) in Pending) Hud.Toast(title, body);
            Pending.Clear();
        }
    }
}
