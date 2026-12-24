using MauiApp3.Services;

namespace MauiApp3.Pages
{
    public record UserRow(EnrolledUser User, string Initials, string Name, string Detail);

    public partial class UsersPage : ContentPage
    {
        private readonly UserStore store;
        private readonly ActivityLog log;

        public UsersPage(UserStore store, ActivityLog log)
        {
            InitializeComponent();
            this.store = store;
            this.log = log;
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            Refresh();
        }

        private void Refresh()
        {
            try
            {
                string search = (TxtSearch.Text ?? "").Trim();
                var rows = store.Users
                    .Where(u => new[] { u.Id, u.FullName, u.Department }.Any(s => s.Contains(search, StringComparison.CurrentCultureIgnoreCase)))
                    .OrderBy(u => u.GetDisplayName(), StringComparer.CurrentCultureIgnoreCase)
                    .Select(ToRow)
                    .ToList();

                LblCount.Text = store.Users.Count == 1 ? "1 person enrolled" : $"{store.Users.Count} people enrolled";
                LblEmpty.Text = store.Users.Count == 0 ? "No one is enrolled yet." : $"No one matches \"{search}\".";
                LblEmpty.IsVisible = rows.Count == 0;
                UserList.ItemsSource = rows;
            }
            catch (Exception ex)
            {
                LblCount.Text = $"Users could not be read: {ex.Message}";
            }
        }

        private static UserRow ToRow(EnrolledUser user) => new(user, Ui.Initials(user.GetDisplayName()), user.GetDisplayName(),
            string.Join(" · ", new[] { user.FullName == "" ? "" : user.Id, user.Department, $"Enrolled {user.EnrolledAt:d}" }
                .Where(s => s != "")));

        private void Search_Changed(object? sender, TextChangedEventArgs e) => Refresh();

        private async void Enroll_Clicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("//enroll");

        private async void Delete_Clicked(object? sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: UserRow { User: var user } }) return;

            bool confirmed = await DisplayAlertAsync($"Delete {user.GetDisplayName()}?",
                "Their fingerprint is removed from this computer. This cannot be undone.", "Delete person", "Cancel");
            if (!confirmed) return;

            try
            {
                store.Remove(user.Id);
                log.Add(LogKind.Deleted, user);
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Could not delete", ex.Message, "OK");
            }
            Refresh();
        }
    }
}
