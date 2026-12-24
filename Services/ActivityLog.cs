using System.Text;

namespace MauiApp3.Services
{
    public enum LogKind { Enrolled, Identified, NotRecognized, Verified, NotVerified, Deleted }

    public record ActivityEntry(DateTime Time, LogKind Kind, string UserId, string Name, int Score);

    public class ActivityLog(string path)
    {
        private const int MaxEntries = 2000;
        private readonly EncryptedFile<ActivityEntry> file = new(path);

        /// <summary>Newest first.</summary>
        public IReadOnlyList<ActivityEntry> Entries => file.Load();

        public void Add(LogKind kind, EnrolledUser? user, int score = 0) =>
            file.Save(file.Load()
                .Prepend(new ActivityEntry(DateTime.Now, kind, user?.Id ?? "", user?.FullName ?? "", score))
                .Take(MaxEntries)
                .ToList());

        public void Clear() => file.Save([]);

        public static string ToCsv(IEnumerable<ActivityEntry> entries)
        {
            var csv = new StringBuilder("Time,Event,User ID,Name,Score\r\n");
            foreach (var e in entries)
                csv.Append($"{e.Time:yyyy-MM-dd HH:mm:ss},{e.Kind},{Quote(e.UserId)},{Quote(e.Name)},{e.Score}\r\n");
            return csv.ToString();
        }

        // A leading apostrophe stops spreadsheets from running a name such as "=cmd()" as a formula
        private static string Quote(string value)
        {
            if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
    }
}
