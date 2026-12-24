namespace MauiApp3.Services
{
    public record EnrolledUser(
        string Id, string FullName, string Department, DateTime EnrolledAt, byte[] Template, List<byte[]>? MoreTemplates = null)
    {
        public IEnumerable<byte[]> GetTemplates() => [Template, .. MoreTemplates ?? []];

        public string GetDisplayName() => FullName == "" ? Id : FullName;
    }

    public class UserStore(string path)
    {
        private readonly EncryptedFile<EnrolledUser> file = new(path);

        public IReadOnlyList<EnrolledUser> Users => file.Load();

        public EnrolledUser? Find(string id) =>
            file.Load().Find(u => u.Id.Equals(id.Trim(), StringComparison.OrdinalIgnoreCase));

        public void Add(EnrolledUser user)
        {
            if (Find(user.Id) != null)
                throw new InvalidOperationException($"User '{user.Id}' is already enrolled.");

            file.Save([.. file.Load(), user]);
        }

        public void Remove(string id) => file.Save(file.Load().Where(u => u.Id != id).ToList());
    }
}
