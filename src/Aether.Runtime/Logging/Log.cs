using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Aether.Runtime.Logging
{
    public enum LogLevel { Debug, Info, Warn, Error }

    public interface ILogSink
    {
        void Write(LogLevel level, string source, string message, Exception? ex);
    }

    /// <summary>Process-wide log fan-out. Hosts add sinks (file, BepInEx console, launcher UI).</summary>
    public static class Log
    {
        private static readonly object Gate = new object();
        private static ILogSink[] _sinks = Array.Empty<ILogSink>();

        public static void AddSink(ILogSink sink)
        {
            lock (Gate) { var list = new List<ILogSink>(_sinks) { sink }; _sinks = list.ToArray(); }
        }

        public static void RemoveSink(ILogSink sink)
        {
            lock (Gate) { var list = new List<ILogSink>(_sinks); list.Remove(sink); _sinks = list.ToArray(); }
        }

        public static void Debug(string source, string message) => Write(LogLevel.Debug, source, message, null);
        public static void Info(string source, string message) => Write(LogLevel.Info, source, message, null);
        public static void Warn(string source, string message, Exception? ex = null) => Write(LogLevel.Warn, source, message, ex);
        public static void Error(string source, string message, Exception? ex = null) => Write(LogLevel.Error, source, message, ex);

        public static void Write(LogLevel level, string source, string message, Exception? ex)
        {
            foreach (var sink in _sinks)
            {
                try { sink.Write(level, source, message, ex); }
                catch (Exception sinkFailure)
                {
                    // A broken sink must not take the caller down; stderr is the last resort.
                    Console.Error.WriteLine($"[Aether] log sink {sink.GetType().Name} failed: {sinkFailure}");
                }
            }
        }
    }

    /// <summary>Appends timestamped lines to a file, creating the directory if needed.</summary>
    public sealed class FileLogSink : ILogSink, IDisposable
    {
        private readonly object _gate = new object();
        private readonly StreamWriter _writer;

        public FileLogSink(string path)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            _writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false)) { AutoFlush = true };
        }

        public void Write(LogLevel level, string source, string message, Exception? ex)
        {
            lock (_gate)
            {
                _writer.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] [{source}] {message}");
                if (ex != null) _writer.WriteLine(ex.ToString());
            }
        }

        public void Dispose() { lock (_gate) _writer.Dispose(); }
    }
}
