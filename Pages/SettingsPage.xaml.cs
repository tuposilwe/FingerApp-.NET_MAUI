using MauiApp3.Services;

namespace MauiApp3.Pages
{
    public partial class SettingsPage : ContentPage
    {
        private static readonly (string Name, AppTheme Value)[] themes =
            [("Same as Windows", AppTheme.Unspecified), ("Light", AppTheme.Light), ("Dark", AppTheme.Dark)];

        private static readonly (string Name, int Value)[] strictness =
            [("Standard", AppSettings.StandardThreshold), ("High", 3000), ("Very high", 5000)];

        private readonly AppSettings settings;

        public SettingsPage(AppSettings settings)
        {
            InitializeComponent();
            this.settings = settings;

            PickTheme.ItemsSource = themes.Select(t => t.Name).ToList();
            PickTheme.SelectedIndex = Array.FindIndex(themes, t => t.Value == settings.Theme);
            PickStrictness.ItemsSource = strictness.Select(s => s.Name).ToList();
            PickStrictness.SelectedIndex = Array.FindIndex(strictness, s => s.Value == settings.MatchThreshold);
            SwSounds.IsToggled = settings.Sounds;
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            RefreshCaptures();
        }

        private void Theme_Changed(object? sender, EventArgs e)
        {
            if (PickTheme.SelectedIndex < 0) return;
            settings.Theme = themes[PickTheme.SelectedIndex].Value;
            Application.Current!.UserAppTheme = settings.Theme;
        }

        private void Strictness_Changed(object? sender, EventArgs e)
        {
            if (PickStrictness.SelectedIndex >= 0)
                settings.MatchThreshold = strictness[PickStrictness.SelectedIndex].Value;
        }

        private void Sounds_Toggled(object? sender, ToggledEventArgs e) => settings.Sounds = e.Value;

        // Only the file types this app writes
        private static string[] GetCaptureFiles() => !Directory.Exists(AppPaths.Captures) ? []
            : Directory.GetFiles(AppPaths.Captures)
                .Where(f => Path.GetExtension(f) is ".bmp" or ".iso" or ".ansi" or ".wsq")
                .ToArray();

        private void RefreshCaptures()
        {
            int scans = GetCaptureFiles().Select(Path.GetFileNameWithoutExtension).Distinct().Count();
            LblCaptures.Text = scans == 0 ? "None saved" : $"{scans} saved, not encrypted";
            BtnDeleteCaptures.IsEnabled = BtnOpenCaptures.IsEnabled = scans > 0;
        }

        private void OpenCaptures_Clicked(object? sender, EventArgs e) => AppPaths.Reveal(AppPaths.Captures);

        private async void DeleteCaptures_Clicked(object? sender, EventArgs e)
        {
            if (!await DisplayAlertAsync("Delete all saved fingerprint files?", "Enrolled people are kept. This cannot be undone.", "Delete files", "Cancel"))
                return;

            try
            {
                foreach (string file in GetCaptureFiles()) File.Delete(file);
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Could not delete every file", ex.Message, "OK");
            }
            RefreshCaptures();
        }
    }
}
