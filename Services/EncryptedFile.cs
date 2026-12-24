using System.Security.Cryptography;
using System.Text.Json;

namespace MauiApp3.Services
{
    /// <summary>
    /// A list kept in one file that only the current Windows account can decrypt.
    /// Not thread-safe; use it from the UI thread.
    /// </summary>
    public class EncryptedFile<T>(string path)
    {
        private List<T>? items;

        // Throws if the file cannot be read, so a damaged file is never silently replaced
        public List<T> Load()
        {
            if (items != null) return items;
            if (!File.Exists(path)) return items = [];

            byte[] json = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            return items = JsonSerializer.Deserialize<List<T>>(json) ?? [];
        }

        public void Save(List<T> updated)
        {
            byte[] data = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(updated), null, DataProtectionScope.CurrentUser);

            // Write beside the old file and swap, so a crash cannot leave a half-written one
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, data);
            File.Move(temp, path, overwrite: true);
            items = updated;
        }
    }
}
