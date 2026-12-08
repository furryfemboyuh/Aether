using System;
using Aether.Runtime.Logging;

namespace Aether.Runtime.Events
{
    /// <summary>
    /// Raises plain C# events one subscriber at a time, so a subscriber that throws is logged
    /// and the rest still run. A bare <c>Event?.Invoke()</c> stops at the first exception and
    /// throws it into whoever changed the value.
    /// </summary>
    public static class Handlers
    {
        public static void Raise(Action? handlers, string source, string what)
        {
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action)d)(); }
                catch (Exception ex) { Log.Error(source, $"A handler for {what} threw.", ex); }
            }
        }

        public static void Raise<T>(Action<T>? handlers, T arg, string source, string what)
        {
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action<T>)d)(arg); }
                catch (Exception ex) { Log.Error(source, $"A handler for {what} threw.", ex); }
            }
        }

        public static void Raise<T1, T2>(Action<T1, T2>? handlers, T1 a, T2 b, string source, string what)
        {
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action<T1, T2>)d)(a, b); }
                catch (Exception ex) { Log.Error(source, $"A handler for {what} threw.", ex); }
            }
        }
    }
}
