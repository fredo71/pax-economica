// where the engine says what it answered instead of failing (engineSpec.md §2: where Python would raise, this language
// answers and logs). each notice goes to the console and to a file, so it can be read after the run, by a person, a test
// or later the AI. the lock is there because games tick at the same time on different threads
public static class NoticeLog
{
    // relative to the folder the server or the tests run from
    public const string FilePath = "notices.log";

    static readonly object FileLock = new();

    public static void Write(string notice)
    {
        Console.WriteLine(notice);
        lock (FileLock)
        {
            File.AppendAllText(FilePath, notice + Environment.NewLine);
        }
    }

    // empties the file: the server does it when it starts, so the file holds one run's notices
    public static void StartNew()
    {
        lock (FileLock)
        {
            File.WriteAllText(FilePath, "");
        }
    }

    public static string ReadAll()
    {
        lock (FileLock)
        {
            bool exists = File.Exists(FilePath);
            if (!exists) return "";
            return File.ReadAllText(FilePath);
        }
    }
}
