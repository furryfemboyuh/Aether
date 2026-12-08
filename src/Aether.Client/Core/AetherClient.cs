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
            Hud?.Toast(title, body);
        }
    }
}
