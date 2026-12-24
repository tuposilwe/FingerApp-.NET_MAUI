using MauiApp3.Services;

namespace MauiApp3
{
    public static class Ui
    {
        public static Color Color(string key) => (Color)Application.Current!.Resources[key];

        public static Style Style(string key) => (Style)Application.Current!.Resources[key];

        public static string Initials(string name)
        {
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return words.Length switch
            {
                0 => "?",
                1 => words[0][..Math.Min(2, words[0].Length)].ToUpper(),
                _ => $"{words[0][0]}{words[^1][0]}".ToUpper()
            };
        }

        /// <summary>Match scores run from 0 to 10000.</summary>
        public static string Strength(int score) => $"Match strength {score / 100}%";
    }

    /// <summary>One line of the activity lists.</summary>
    public record ActivityRow(string Glyph, Color Color, string Title, string Detail, string Time)
    {
        public static ActivityRow From(ActivityEntry e)
        {
            string name = e.Name != "" ? e.Name : e.UserId;
            var (glyph, color, title) = e.Kind switch
            {
                LogKind.Identified => ("\uE73E", "Good", name),
                LogKind.Verified => ("\uE73E", "Good", name),
                LogKind.NotRecognized => ("\uE711", "Bad", "Unknown finger"),
                LogKind.NotVerified => ("\uE711", "Bad", name),
                LogKind.Enrolled => ("\uE8FA", "Info", name),
                _ => ("\uE74D", "Warn", name)
            };
            string action = e.Kind switch
            {
                LogKind.NotRecognized => "Not recognized",
                LogKind.NotVerified => "Not verified",
                _ => e.Kind.ToString()
            };
            string time = e.Time.Date == DateTime.Today ? $"{e.Time:t}" : $"{e.Time:d} {e.Time:t}";
            return new(glyph, Ui.Color(color), title, e.Name != "" ? $"{action} · {e.UserId}" : action, time);
        }
    }
}
