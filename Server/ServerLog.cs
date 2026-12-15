namespace Lab06.Server;

public static class ServerLog
{
    private static readonly Lock ConsoleLock = new();

    public static void Info(string message) => Write("INFO ", message, ConsoleColor.Gray);

    public static void Warn(string message) => Write("WARN ", message, ConsoleColor.Yellow);

    public static void Conflict(string message) => Write("CONFLICT", message, ConsoleColor.Magenta);

    private static void Write(string level, string message, ConsoleColor color)
    {
        lock (ConsoleLock)
        {
            Console.ForegroundColor = color;
            Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{level}] {message}");
            Console.ResetColor();
        }
    }
}
