using System.IO;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Logging;

public sealed class FileLogService : IDisposable
{
    private readonly ILogger<FileLogService> _logger;
    private readonly object _lock = new();
    private StreamWriter? _writer;

    private static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCReady", "logs");

    public string CurrentLogFile { get; private set; } = "";

    public FileLogService(ILogger<FileLogService> logger)
    {
        _logger = logger;
    }

    public void Initialize()
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            CurrentLogFile = Path.Combine(LogDirectory, $"install_{timestamp}.log");
            _writer = new StreamWriter(CurrentLogFile, append: true) { AutoFlush = true };
            _logger.LogInformation("Logging to {Path}", CurrentLogFile);
            // rotation: keep last 10 files or 30 days
            try
            {
                var files = Directory.GetFiles(LogDirectory, "install_*.log").OrderByDescending(f=>f).ToList();
                foreach (var old in files.Skip(10))
                {
                    try { File.Delete(old); } catch{}
                }
                // also delete >30 days
                var cutoff = DateTime.Now.AddDays(-30);
                foreach (var f in files)
                {
                    try { if (File.GetLastWriteTime(f) < cutoff) File.Delete(f); } catch{}
                }
            } catch {}
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to initialize file logging");
        }
    }

    public void Log(string level, string category, string message)
    {
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        var line = $"[{timestamp}] [{level,-8}] [{category}] {message}";

        lock (_lock)
        {
            try
            {
                _writer?.WriteLine(line);
                _writer?.Flush();
            }
            catch { }
        }
    }

    public void LogInstall(string appId, string appName, bool success, string? error = null)
    {
        Log(success ? "SUCCESS" : "ERROR", "Install",
            $"{appName} ({appId}) - {(success ? "OK" : $"Failed: {error}")}");
    }

    public List<LogEntry> GetRecentEntries(int count = 200)
    {
        var entries = new List<LogEntry>();
        try
        {
            if (!Directory.Exists(LogDirectory)) return entries;

            var latestLog = Directory.GetFiles(LogDirectory, "install_*.log")
                .OrderByDescending(f => f)
                .FirstOrDefault();

            if (latestLog is null) return entries;

            var lines = File.ReadLines(latestLog).Reverse().Take(count);
            foreach (var line in lines)
            {
                if (TryParseLogLine(line, out var entry))
                    entries.Add(entry);
            }
        }
        catch { }

        return entries;
    }

    public List<string> GetLogFiles()
    {
        try
        {
            if (!Directory.Exists(LogDirectory)) return [];
            return Directory.GetFiles(LogDirectory, "install_*.log")
                .OrderByDescending(f => f)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static bool TryParseLogLine(string line, out LogEntry entry)
    {
        entry = new LogEntry();
        if (string.IsNullOrWhiteSpace(line)) return false;

        try
        {
            var firstBracket = line.IndexOf(']');
            if (firstBracket < 0) return false;

            var timestampStr = line[1..firstBracket];
            if (DateTime.TryParse(timestampStr, out var timestamp))
                entry.Timestamp = timestamp;

            var rest = line[(firstBracket + 2)..];
            var secondBracket = rest.IndexOf(']');
            if (secondBracket > 0)
            {
                entry.Level = rest[1..secondBracket].Trim();
                rest = rest[(secondBracket + 2)..];
            }

            var thirdBracket = rest.IndexOf(']');
            if (thirdBracket > 0)
            {
                entry.Category = rest[1..thirdBracket].Trim();
                entry.Message = rest[(thirdBracket + 2)..];
            }
            else
            {
                entry.Message = rest;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}

public sealed class LogEntry
{
    public DateTime Timestamp { get; set; }
    public string Level { get; set; } = "";
    public string Category { get; set; } = "";
    public string Message { get; set; } = "";
}
