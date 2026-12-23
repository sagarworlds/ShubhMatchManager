using Microsoft.Extensions.Logging;

namespace ShubhMatchManager.Services;

/// <summary>Writes entries to Android's system log, readable with "adb logcat -s ShubhMatch".</summary>
public sealed class LogcatLogSink : ILogSink
{
    private const string Tag = "ShubhMatch";

    /// <inheritdoc />
    public void Write(LogLevel level, string entry)
    {
        // One call per line: logcat cuts a single message off at about 4000 characters.
        foreach (var line in entry.Split('\n'))
        {
            if (level >= LogLevel.Error) Android.Util.Log.Error(Tag, line);
            else Android.Util.Log.Warn(Tag, line);
        }
    }
}
