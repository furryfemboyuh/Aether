using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assembly = System.Reflection.Assembly;
using ReflectionTypeLoadException = System.Reflection.ReflectionTypeLoadException;
using Aether.Client.Configuration;
using Aether.Client.Game;
using Aether.Runtime;
using Aether.Runtime.Logging;
using Aether.Runtime.Modules;
using Aether.Shared;
using Aether.Shared.Profiles;
using UnityEngine;

namespace Aether.Client
{
    /// <summary>The single entry point a loader calls. Everything AETHER does in the game starts here.</summary>
    public static class ClientBootstrap
    {
        private static bool _started;

        /// <param name="pluginDir">Folder the client was installed into (holds version.txt and home.txt).</param>
        /// <param name="hostSink">Optional extra log sink, e.g. the loader's console.</param>
        public static void Start(string pluginDir, ILogSink? hostSink = null)
        {
            if (_started) return;
            _started = true;

            if (hostSink != null) Log.AddSink(hostSink);
            ConfigureHome(pluginDir);
            try
            {
                var logFile = Path.Combine(PlatformPaths.LogsDir, "client.log");
                RotateLog(logFile);
                Log.AddSink(new FileLogSink(logFile));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error("Bootstrap", $"Could not open the log file under {PlatformPaths.LogsDir}; logging to the loader console only.", ex);
            }

            var version = ReadVersion(pluginDir);
            AetherClient.Version = version;
            AetherClient.Game = GorillaAdapter.Create();

            var runtime = new AetherRuntime(version, Application.version);
            AetherClient.Runtime = runtime;
            foreach (var module in DiscoverModules(typeof(ClientBootstrap).Assembly))
            {
                try { runtime.Modules.Register(module); }
                catch (InvalidOperationException ex) { Log.Error("Bootstrap", $"Module '{module.Name}' was not registered.", ex); }
            }
            runtime.Start();

            var store = new ProfileStore(PlatformPaths.ProfilesDir, PlatformPaths.BackupsDir);
            AetherClient.Profiles = new ProfileService(runtime, store);
            AetherClient.Profiles.LoadActive(m => m.EnabledByDefault);

            var host = new GameObject("AETHER");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.hideFlags = HideFlags.HideAndDontSave;
            host.AddComponent<AetherHost>();
            Log.Info("Bootstrap", $"AETHER {version} loaded. Data folder: {PlatformPaths.ConfigRoot}");
        }

        /// <summary>Creates one instance of every concrete module type in an assembly. A type that fails to construct is logged and skipped.</summary>
        public static List<Module> DiscoverModules(Assembly assembly)
        {
            var modules = new List<Module>();
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex)
            {
                Log.Error("Bootstrap", "Some types in the client could not be loaded; modules depending on them are skipped.", ex);
                types = ex.Types.Where(t => t != null).ToArray()!;
            }
            foreach (var type in types.Where(t => typeof(Module).IsAssignableFrom(t) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null).OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                try { modules.Add((Module)Activator.CreateInstance(type)!); }
                catch (Exception ex) { Log.Error("Bootstrap", $"Module type {type.Name} could not be created.", ex.InnerException ?? ex); }
            }
            return modules;
        }

        /// <summary>The launcher records where the shared data folder is, as the game sees it. Without it, the platform default is used.</summary>
        private static void ConfigureHome(string pluginDir)
        {
            var pointer = Path.Combine(pluginDir, "home.txt");
            try
            {
                if (!File.Exists(pointer)) return;
                var home = File.ReadAllText(pointer).Trim();
                if (home.Length == 0) return;
                Directory.CreateDirectory(home);
                Environment.SetEnvironmentVariable(PlatformPaths.HomeOverrideVariable, home);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Log.Error("Bootstrap", $"The data folder named in {pointer} cannot be used; falling back to {PlatformPaths.ConfigRoot}.", ex);
            }
        }

        private static string ReadVersion(string pluginDir)
        {
            var file = Path.Combine(pluginDir, "version.txt");
            try
            {
                if (File.Exists(file)) return File.ReadAllText(file).Trim();
            }
            catch (IOException ex) { Log.Warn("Bootstrap", $"Could not read {file}.", ex); }
            return typeof(ClientBootstrap).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        }

        private static void RotateLog(string file)
        {
            if (!File.Exists(file) || new FileInfo(file).Length < 1024 * 1024) return;
            var previous = file + ".1";
            if (File.Exists(previous)) File.Delete(previous);
            File.Move(file, previous);
        }
    }
}
