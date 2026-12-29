namespace DW2Overview;

internal static class Log
{
    private static readonly object gate = new();
    private static StreamWriter writer;

    public static void Start(string path)
    {
        try
        {
            // The session before stays beside it: after a crash the game is often started again before anyone asks for the log.
            if (File.Exists(path))
            {
                File.Move(path, Path.ChangeExtension(path, ".previous.log"), overwrite: true);
            }
        }
        catch
        {
        }
        try
        {
            writer = new StreamWriter(path, append: false) { AutoFlush = true };
        }
        catch
        {
            writer = null;
        }
    }

    public static void Info(string text) => Write("INFO ", text);

    public static void Warn(string text) => Write("WARN ", text);

    public static void Error(string text) => Write("ERROR", text);

    private static void Write(string level, string text)
    {
        lock (gate)
        {
            try
            {
                writer?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {level} {text}");
            }
            catch
            {
                // A full disk must not reach the game.
            }
        }
    }
}
