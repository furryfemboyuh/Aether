using System;
using System.Collections.Generic;
using System.Linq;
using Aether.Runtime.Logging;

namespace Aether.Runtime.Modules
{
    /// <summary>Owns every module, drives its lifecycle and isolates its failures.</summary>
    public sealed class ModuleRegistry
    {
        public const int MaxConsecutiveFailures = 3;
        public const int RecentLimit = 5;

        private readonly List<Module> _modules = new List<Module>();
        private readonly Dictionary<Module, int> _failures = new Dictionary<Module, int>();
        private readonly List<Module> _recent = new List<Module>();
        private readonly AetherRuntime? _runtime;
        private Module[] _tickSnapshot = Array.Empty<Module>();

        public ModuleRegistry(AetherRuntime? runtime = null) => _runtime = runtime;

        public IReadOnlyList<Module> All => _modules;
        public IReadOnlyList<Module> Recent => _recent;

        /// <summary>Raised after a module's enabled state changed.</summary>
        public event Action<Module>? StateChanged;
        /// <summary>Raised when a module threw in OnEnable, or was disabled after repeated OnUpdate failures.</summary>
        public event Action<Module, Exception>? ModuleFaulted;

        public void Register(Module module)
        {
            if (Find(module.Name) != null) throw new InvalidOperationException($"A module named '{module.Name}' is already registered.");
            module.Runtime = _runtime;
            module.Registry = this;
            _modules.Add(module);
            _tickSnapshot = _modules.ToArray();
            Guard(module, "OnInit", module.OnInit);
        }

        public Module? Find(string name)
            => _modules.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Modules whose name or description contains the query. Blank returns everything.</summary>
        public IReadOnlyList<Module> Search(string? query)
        {
            var q = (query ?? "").Trim();
            if (q.Length == 0) return _modules.ToList();
            return _modules.Where(m =>
                m.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.Description.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }

        public void SetEnabled(Module module, bool enabled) => SetEnabled(module, enabled, true);

        internal void SetEnabled(Module module, bool enabled, bool trackRecent)
        {
            if (module.Enabled == enabled) return;
            if (enabled)
            {
                module.FinishPending = false;
                try { module.OnEnable(); }
                catch (Exception ex)
                {
                    Log.Error(module.Name, "OnEnable threw; the module stays disabled.", ex);
                    Guard(module, "OnDisable", module.OnDisable);
                    Events.Handlers.Raise(ModuleFaulted, module, ex, "Registry", "a module fault");
                    return;
                }
                _failures[module] = 0;
                if (module.FinishPending)
                {
                    // An action that did all its work in OnEnable: it ran, and is off again.
                    module.FinishPending = false;
                    Guard(module, "OnDisable", module.OnDisable);
                }
                else module.Enabled = true;
            }
            else
            {
                module.Enabled = false;
                Guard(module, "OnDisable", module.OnDisable);
            }

            if (trackRecent)
            {
                _recent.Remove(module);
                _recent.Insert(0, module);
                if (_recent.Count > RecentLimit) _recent.RemoveRange(RecentLimit, _recent.Count - RecentLimit);
            }
            Events.Handlers.Raise(StateChanged, module, "Registry", "a module state change");
        }

        public void Toggle(Module module) => SetEnabled(module, !module.Enabled);

        /// <summary>What a press does: runs an action module (unless it is still running), toggles any other.</summary>
        public void Activate(Module module)
        {
            if (!module.IsAction) { Toggle(module); return; }
            if (!module.Enabled) SetEnabled(module, true);
        }

        public void Tick(float dt)
        {
            foreach (var module in _tickSnapshot)
            {
                if (!module.Enabled) continue;
                try
                {
                    module.OnUpdate(dt);
                    _failures[module] = 0;
                }
                catch (Exception ex)
                {
                    _failures.TryGetValue(module, out var count);
                    _failures[module] = ++count;
                    Log.Error(module.Name, $"OnUpdate threw ({count}/{MaxConsecutiveFailures}).", ex);
                    if (count < MaxConsecutiveFailures) continue;
                    Log.Error(module.Name, "Disabled after repeated failures.");
                    SetEnabled(module, false, false);
                    Events.Handlers.Raise(ModuleFaulted, module, ex, "Registry", "a module fault");
                }
            }
        }

        internal void CleanupAll()
        {
            foreach (var module in _modules.ToArray())
            {
                if (module.Enabled) SetEnabled(module, false, false);
                Guard(module, "OnCleanup", module.OnCleanup);
            }
        }

        private static void Guard(Module module, string what, Action action)
        {
            try { action(); }
            catch (Exception ex) { Log.Error(module.Name, $"{what} threw.", ex); }
        }
    }
}
