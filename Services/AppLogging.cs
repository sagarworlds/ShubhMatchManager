using System.Diagnostics;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace ShubhMatchManager.Services;

/// <summary>Stores log entries that <see cref="AppLoggerProvider"/> has already cleared of profile data.</summary>
public interface ILogSink
{
    /// <summary>Stores one entry, which may span several lines.</summary>
    /// <exception cref="IOException">The entry could not be stored.</exception>
    /// <exception cref="UnauthorizedAccessException">The entry could not be stored.</exception>
    void Write(LogLevel level, string entry);
}

/// <summary>
/// Records warnings and errors in every build. The app holds matrimonial profiles, so nothing that can
/// carry profile data is written:
/// an exception is recorded as its type, error codes and managed stack frames, never its message, which
/// can quote input values and file paths; and message text is recorded only for the app's own
/// categories, because libraries embed the values and errors they failed on in theirs.
/// Keeping profile data out of the app's own messages is up to the code that writes them.
/// </summary>
public sealed class AppLoggerProvider(params ILogSink[] sinks) : ILoggerProvider
{
    private const string OwnCategoryPrefix = "ShubhMatchManager.";
    private const int MaxCauseDepth = 5;

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    /// <summary>Does nothing: the sinks hold nothing open.</summary>
    public void Dispose() { }

    private void Write(LogLevel level, string entry)
    {
        foreach (var sink in sinks)
        {
            try
            {
                sink.Write(level, entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Logging must not break the operation it is reporting on. Say so wherever else we can.
                ReportFailure(sink, ex);
            }
        }
    }

    private void ReportFailure(ILogSink failed, Exception failure)
    {
        var note = Format(LogLevel.Error, typeof(AppLoggerProvider).FullName!, default,
            $"A log entry could not be stored by {failed.GetType().Name}.", failure);

        foreach (var sink in sinks)
        {
            if (ReferenceEquals(sink, failed)) continue;
            try
            {
                sink.Write(LogLevel.Error, note);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // This sink is failing too, and reporting that the same way would never end.
            }
        }
    }

    private static string Format(LogLevel level, string category, EventId eventId, string? message, Exception? exception)
    {
        var entry = new StringBuilder()
            .Append(DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z' ", System.Globalization.CultureInfo.InvariantCulture))
            .Append(level).Append(' ').Append(category);

        if (eventId.Id != 0 || eventId.Name is not null)
            entry.Append('[').Append(eventId.Id).Append(' ').Append(eventId.Name).Append(']');
        if (message is not null) entry.Append(": ").Append(message);
        if (exception is not null) AppendException(entry, exception, depth: 0);

        return entry.ToString();
    }

    private static void AppendException(StringBuilder entry, Exception exception, int depth)
    {
        entry.Append('\n').Append(depth == 0 ? "  " : "  caused by ")
            .Append(exception.GetType().FullName)
            .Append(" (HResult 0x").Append(exception.HResult.ToString("X8")).Append(')');
        if (exception is SqliteException sqlite)
            entry.Append(" (SQLite error ").Append(sqlite.SqliteErrorCode).Append('/').Append(sqlite.SqliteExtendedErrorCode).Append(')');

        // Built from the captured frames, not read from exception.StackTrace: on Android that property
        // also prints the Java exception, message included.
        var frames = new StackTrace(exception, fNeedFileInfo: false).ToString().TrimEnd();
        if (frames.Length > 0) entry.Append('\n').Append(frames);

        if (depth >= MaxCauseDepth) return;
        IEnumerable<Exception> causes = exception switch
        {
            AggregateException aggregate => aggregate.InnerExceptions,
            { InnerException: { } inner } => [inner],
            _ => []
        };
        foreach (var cause in causes) AppendException(entry, cause, depth + 1);
    }

    private sealed class Logger(AppLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and not LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            var message = category.StartsWith(OwnCategoryPrefix, StringComparison.Ordinal)
                ? formatter(state, exception)
                : null;
            provider.Write(logLevel, Format(logLevel, category, eventId, message, exception));
        }
    }
}

/// <summary>
/// Appends entries to app.log in a folder. When the file would pass the size cap it becomes
/// app.previous.log, replacing the one before, so the two together stay within twice the cap.
/// </summary>
public sealed class FileLogSink(string folder, int maxBytes = 256 * 1024) : ILogSink
{
    private readonly object _gate = new();

    /// <summary>The file being written.</summary>
    public string CurrentPath { get; } = Path.Combine(folder, "app.log");

    /// <summary>The file that filled up before the current one.</summary>
    public string PreviousPath { get; } = Path.Combine(folder, "app.previous.log");

    /// <inheritdoc />
    public void Write(LogLevel level, string entry)
    {
        var bytes = Encoding.UTF8.GetBytes(entry + "\n");
        // One entry larger than the whole file is cut short, so the cap still holds.
        var length = Math.Min(bytes.Length, maxBytes);

        lock (_gate)
        {
            Directory.CreateDirectory(folder);
            var current = new FileInfo(CurrentPath);
            if (current.Exists && current.Length + length > maxBytes)
                File.Move(CurrentPath, PreviousPath, overwrite: true);

            using var stream = new FileStream(CurrentPath, FileMode.Append, FileAccess.Write, FileShare.Read);
            stream.Write(bytes, 0, length);
        }
    }
}
