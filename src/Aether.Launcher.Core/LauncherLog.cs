namespace Aether.Launcher.Core;

/// <summary>The launcher's log: a file under the AETHER logs folder plus a live feed for the Logs page.</summary>
public sealed class LauncherLog
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly List<string> _recent = new();
    private bool _fileBroken;

    public event Action<string>? LineWritten;
    public string Path => _path;

    public LauncherLog(string path) => _path = path;

    public IReadOnlyList<string> Recent { get { lock (_gate) return _recent.ToList(); } }

    public void Info(string message) => Write("INFO", message, null);
    public void Warn(string message, Exception? ex = null) => Write("WARN", message, ex);
    public void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private void Write(string level, string message, Exception? ex)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}" + (ex == null ? "" : Environment.NewLine + ex);
        string? fileProblem = null;
        lock (_gate)
        {
            _recent.Add(line);
            if (_recent.Count > 2000) _recent.RemoveRange(0, 500);
            if (!_fileBroken)
            {
                try
                {
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
                    File.AppendAllText(_path, line + Environment.NewLine);
                }
                catch (Exception io) when (io is IOException or UnauthorizedAccessException)
                {
                    // Say so once in the live log, then keep logging to memory only.
                    _fileBroken = true;
                    fileProblem = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [WARN] Cannot write the log file {_path}: {io.Message}. Logging to this window only.";
                    _recent.Add(fileProblem);
                }
            }
        }
        LineWritten?.Invoke(line);
        if (fileProblem != null) LineWritten?.Invoke(fileProblem);
    }
}
