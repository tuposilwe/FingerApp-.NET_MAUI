using System.Diagnostics;

namespace MauiApp3.Services
{
    public static class AppPaths
    {
        public static string Users => Path.Combine(FileSystem.AppDataDirectory, "users.dat");
        public static string History => Path.Combine(FileSystem.AppDataDirectory, "history.dat");
        public static string Captures => Path.Combine(FileSystem.AppDataDirectory, "Fingerprints");
        public static string Exports => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        /// <summary>Opens a folder, or the folder of a file with the file selected.</summary>
        public static void Reveal(string path) =>
            Process.Start("explorer.exe", Directory.Exists(path) ? $"\"{path}\"" : $"/select,\"{path}\"");
    }
}
