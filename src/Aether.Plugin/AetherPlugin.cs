using System;
using System.IO;
using Aether.Client;
using Aether.Runtime.Logging;
using BepInEx;
using BepInEx.Logging;

namespace Aether.Plugin
{
    /// <summary>
    /// The only BepInEx-aware code in AETHER. It hands control to the client and forwards
    /// AETHER's log to the BepInEx console. Swapping loaders means replacing this one file.
    /// </summary>
    [BepInPlugin(Guid, "AETHER", "0.1.0")]
    public sealed class AetherPlugin : BaseUnityPlugin
    {
        public const string Guid = "gg.aether.client";

        private void Awake()
        {
            try
            {
                var pluginDir = Path.GetDirectoryName(Info.Location) ?? Paths.PluginPath;
                ClientBootstrap.Start(pluginDir, new BepInExSink(Logger));
            }
            catch (Exception ex)
            {
                // Never let a failed start take the game down; say exactly what happened instead.
                Logger.LogError("AETHER failed to start and is inactive for this session: " + ex);
            }
        }

        private sealed class BepInExSink : ILogSink
        {
            private readonly ManualLogSource _logger;
            public BepInExSink(ManualLogSource logger) => _logger = logger;

            public void Write(Aether.Runtime.Logging.LogLevel level, string source, string message, Exception? ex)
            {
                var text = ex == null ? $"[{source}] {message}" : $"[{source}] {message}\n{ex}";
                switch (level)
                {
                    case Aether.Runtime.Logging.LogLevel.Error: _logger.LogError(text); break;
                    case Aether.Runtime.Logging.LogLevel.Warn: _logger.LogWarning(text); break;
                    case Aether.Runtime.Logging.LogLevel.Debug: _logger.LogDebug(text); break;
                    default: _logger.LogInfo(text); break;
                }
            }
        }
    }
}
