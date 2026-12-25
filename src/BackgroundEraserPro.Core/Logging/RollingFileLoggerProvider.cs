using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace BackgroundEraserPro.Core.Logging;

/// <summary>
/// Lightweight local-only rolling file logger. Never transmits logs over the network.
/// </summary>
public sealed class RollingFileLoggerProvider : ILoggerProvider
{
    private readonly string _logDirectory;
    private readonly object _writeLock = new();
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();

    public RollingFileLoggerProvider(string? logDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(logDirectory))
        {
            _logDirectory = logDirectory;
        }
        else
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _logDirectory = Path.Combine(local, "NitaiStudio", "BackgroundEraserPro", "Logs");
        }
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new FileLogger(name, this));

    internal void WriteLine(string line)
    {
        try
        {
            lock (_writeLock)
            {
                Directory.CreateDirectory(_logDirectory);
                var file = Path.Combine(_logDirectory, $"bep_{DateTime.UtcNow:yyyy-MM-dd}.log");
                File.AppendAllText(file, line + Environment.NewLine);
            }
        }
        catch
        {
            // Logging must never crash image editing operations
        }
    }

    public void Dispose() => _loggers.Clear();

    private sealed class FileLogger(string category, RollingFileLoggerProvider provider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var msg = formatter(state, exception);
            var line = $"{DateTimeOffset.UtcNow:O} [{logLevel}] {category}: {msg}";
            if (exception is not null)
                line += Environment.NewLine + exception;
            provider.WriteLine(line);
        }
    }
}
