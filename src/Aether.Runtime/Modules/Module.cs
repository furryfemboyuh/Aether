using System.Collections.Generic;

namespace Aether.Runtime.Modules
{
    public enum Category { Player, Movement, Visuals, Cosmetics, World, Utility, Interface, Performance, Fun }

    /// <summary>
    /// Base class for every AETHER feature. Subclass it, give it a name, description and
    /// category, register settings in the constructor, and override the callbacks you need.
    /// The registry calls every callback inside a guard, so a module that throws cannot
    /// take the client down. See Documentation/AddingAModule.md.
    /// </summary>
    public abstract class Module
    {
        private readonly List<Setting> _settings = new List<Setting>();
        private string? _keybind;

        public abstract string Name { get; }
        public abstract string Description { get; }
        public abstract Category Category { get; }

        /// <summary>Key name used when the profile has none, e.g. "F3". Empty for unbound.</summary>
        public virtual string DefaultKeybind => "";

        /// <summary>Whether a brand-new profile starts with this module on.</summary>
        public virtual bool EnabledByDefault => false;

        /// <summary>Modules that are part of the interface itself can hide from the list.</summary>
        public virtual bool Hidden => false;

        public bool Enabled { get; internal set; }
        public bool Favorite { get; set; }
        public string Keybind { get => _keybind ?? DefaultKeybind; set => _keybind = value; }
        public IReadOnlyList<Setting> Settings => _settings;

        /// <summary>Set by the runtime before <see cref="OnInit"/>; null only in bare registry tests.</summary>
        public AetherRuntime? Runtime { get; internal set; }

        protected T Register<T>(T setting) where T : Setting
        {
            _settings.Add(setting);
            return setting;
        }

        /// <summary>Called once when the module is registered.</summary>
        public virtual void OnInit() { }
        public virtual void OnEnable() { }
        public virtual void OnDisable() { }
        /// <summary>Called every frame while enabled.</summary>
        public virtual void OnUpdate(float dt) { }
        /// <summary>Called once at shutdown, after <see cref="OnDisable"/>.</summary>
        public virtual void OnCleanup() { }
    }
}
