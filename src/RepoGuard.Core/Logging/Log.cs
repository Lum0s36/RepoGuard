using System.Text;

namespace RepoGuard.Core.Logging;

public enum LogLevel
{
    Verbose,
    Info,
    Warning,
    Error
}

public static class Log
{
    private static readonly object Gate = new();
    private static StreamWriter? _file;
    private static volatile bool _verbose = true;

    public static bool VerboseEnabled
    {
        get => _verbose;
        set
        {
            if (_verbose == value)
            {
                return;
            }

            _verbose = value;
            Write(LogLevel.Info, "Log", $"Verbose logging {(value ? "enabled" : "disabled")}.");
        }
    }

    public static string? FilePath { get; private set; }
    public static bool ConsoleEnabled { get; set; } = true;

    public static void Initialize(string logDirectory, bool verbose)
    {
        lock (Gate)
        {
            _verbose = verbose;
            if (_file is not null)
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(logDirectory);
                FilePath = Path.Combine(logDirectory, $"session-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}.log");
                _file = new StreamWriter(new FileStream(FilePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false))
                {
                    AutoFlush = true
                };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                FilePath = null;
            }
        }
    }

    public static void Verbose(string category, string message) => Write(LogLevel.Verbose, category, message);
    public static void Info(string category, string message) => Write(LogLevel.Info, category, message);
    public static void Warning(string category, string message) => Write(LogLevel.Warning, category, message);

    public static void Error(string category, string message, Exception? ex = null) =>
        Write(LogLevel.Error, category, ex is null ? message : $"{message}{Environment.NewLine}{ex}");

    public static void Write(LogLevel level, string category, string message)
    {
        if (level == LogLevel.Verbose && !_verbose)
        {
            return;
        }

        var tag = level switch
        {
            LogLevel.Verbose => "VRB",
            LogLevel.Info => "INF",
            LogLevel.Warning => "WRN",
            _ => "ERR"
        };
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{tag}] [{category}] {message}";

        lock (Gate)
        {
            _file?.WriteLine(line);

            if (ConsoleEnabled)
            {
                try
                {
                    var previous = Console.ForegroundColor;
                    Console.ForegroundColor = level switch
                    {
                        LogLevel.Verbose => ConsoleColor.DarkGray,
                        LogLevel.Warning => ConsoleColor.Yellow,
                        LogLevel.Error => ConsoleColor.Red,
                        _ => previous
                    };
                    Console.Error.WriteLine(line);
                    Console.ForegroundColor = previous;
                }
                catch (IOException)
                {
                }
            }
        }
    }

    public static void Shutdown()
    {
        lock (Gate)
        {
            _file?.Dispose();
            _file = null;
        }
    }
}
