using System.Globalization;
using System.Text;

namespace XivBackup.Core;

public sealed class RunLog
{
    public string Path { get; }
    public List<string> Warnings { get; } = [];
    public List<string> Errors { get; } = [];
    readonly Action<string>? callback;
    readonly object gate = new();
    public RunLog(string directory, Action<string>? callback = null)
    {
        Directory.CreateDirectory(directory);
        var created = DateTime.Now;
        Path = System.IO.Path.Combine(directory,
            $"xivbackup-{created.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture)}-{Guid.NewGuid():N}.log");
        this.callback = callback;
        File.WriteAllText(Path, "", new UTF8Encoding(false));
    }
    public void Write(string level, string message)
    {
        lock (gate)
        {
            if (level == "WARN") Warnings.Add(message);
            if (level == "ERROR") Errors.Add(message);
            var line = $"[{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}] [{level}] {message}";
            File.AppendAllText(Path, line + Environment.NewLine, new UTF8Encoding(false));
            callback?.Invoke(line);
        }
    }
}
