using System.Text;
using MauiApp3.Services;

namespace MauiApp3.Pages
{
    public partial class HistoryPage : ContentPage
    {
        private readonly ActivityLog log;
        private Button filter;
        private List<ActivityEntry> shown = [];

        public HistoryPage(ActivityLog log)
        {
            InitializeComponent();
            this.log = log;
            filter = BtnAll;
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            Refresh();
        }

        private void Refresh()
        {
            foreach (var button in new[] { BtnAll, BtnMatched, BtnRejected })
                button.Style = Ui.Style(button == filter ? "SoftButton" : "PlainButton");

            try
            {
                shown = log.Entries.Where(IsShown).ToList();
                EntryList.ItemsSource = shown.Select(ActivityRow.From).ToList();
                LblCount.Text = shown.Count == 1 ? "1 event" : $"{shown.Count} events";
                BtnExport.IsEnabled = shown.Count > 0;
                BtnClear.IsEnabled = log.Entries.Count > 0;
            }
            catch (Exception ex)
            {
                LblCount.Text = $"History could not be read: {ex.Message}";
                BtnExport.IsEnabled = BtnClear.IsEnabled = false;
            }
        }

        private bool IsShown(ActivityEntry e) =>
            filter == BtnMatched ? e.Kind is LogKind.Identified or LogKind.Verified
            : filter == BtnRejected ? e.Kind is LogKind.NotRecognized or LogKind.NotVerified
            : true;

        private void Filter_Clicked(object? sender, EventArgs e)
        {
            filter = (Button)sender!;
            Refresh();
        }

        private async void Export_Clicked(object? sender, EventArgs e)
        {
            try
            {
                string path = Path.Combine(AppPaths.Exports, $"fingerprint-history-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
                await File.WriteAllTextAsync(path, ActivityLog.ToCsv(shown), new UTF8Encoding(true)); // Excel needs the BOM
                LblCount.Text = $"Exported to {path}";
                AppPaths.Reveal(path);
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Could not export", ex.Message, "OK");
            }
        }

        private async void Clear_Clicked(object? sender, EventArgs e)
        {
            if (!await DisplayAlertAsync("Clear all history?", "Enrolled people are kept. This cannot be undone.", "Clear history", "Cancel"))
                return;

            try
            {
                log.Clear();
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Could not clear history", ex.Message, "OK");
            }
            Refresh();
        }
    }
}
