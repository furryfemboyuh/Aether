using System;
using System.Collections.Generic;
using Aether.Runtime.Logging;

namespace Aether.Runtime.Events
{
    /// <summary>Typed publish/subscribe. A throwing subscriber is logged and does not affect the others.</summary>
    public sealed class EventBus
    {
        private readonly Dictionary<Type, List<Delegate>> _handlers = new Dictionary<Type, List<Delegate>>();

        public IDisposable Subscribe<T>(Action<T> handler)
        {
            if (!_handlers.TryGetValue(typeof(T), out var list)) _handlers[typeof(T)] = list = new List<Delegate>();
            list.Add(handler);
            return new Subscription(() => list.Remove(handler));
        }

        public void Publish<T>(T evt)
        {
            if (!_handlers.TryGetValue(typeof(T), out var list)) return;
            foreach (var handler in list.ToArray())
            {
                try { ((Action<T>)handler)(evt); }
                catch (Exception ex) { Log.Error("EventBus", $"Subscriber for {typeof(T).Name} threw.", ex); }
            }
        }

        private sealed class Subscription : IDisposable
        {
            private Action? _dispose;
            public Subscription(Action dispose) => _dispose = dispose;
            public void Dispose() { _dispose?.Invoke(); _dispose = null; }
        }
    }

    /// <summary>Published when a module is switched on or off.</summary>
    public sealed class ModuleToggled
    {
        public Modules.Module Module { get; }
        public ModuleToggled(Modules.Module module) => Module = module;
    }

    /// <summary>Published when a module was disabled because it kept failing.</summary>
    public sealed class ModuleFaultedEvent
    {
        public Modules.Module Module { get; }
        public Exception Error { get; }
        public ModuleFaultedEvent(Modules.Module module, Exception error) { Module = module; Error = error; }
    }

    /// <summary>Published after a profile has been applied.</summary>
    public sealed class ProfileApplied
    {
        public string Name { get; }
        public ProfileApplied(string name) => Name = name;
    }
}
