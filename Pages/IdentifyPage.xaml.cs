using System.Diagnostics;
using MauiApp3.Controls;
using MauiApp3.Services;

namespace MauiApp3.Pages
{
    public partial class IdentifyPage : ContentPage
    {
        private static readonly TimeSpan handsFreePause = TimeSpan.FromSeconds(2.5);

        private readonly IFingerprintScanner scanner;
        private readonly UserStore store;
        private readonly ActivityLog log;
        private readonly FingerprintMatcher matcher;
        private readonly AppSettings settings;
        private CancellationTokenSource? scan;
        private List<EnrolledUser> pickerUsers = [];
        private bool isVerifying;

        public IdentifyPage(IFingerprintScanner scanner, UserStore store, ActivityLog log, FingerprintMatcher matcher, AppSettings settings)
        {
            InitializeComponent();
            this.scanner = scanner;
            this.store = store;
            this.log = log;
            this.matcher = matcher;
            this.settings = settings;

            scanner.StateChanged += () => MainThread.BeginInvokeOnMainThread(() =>
            {
                if (scan == null) ShowReady();
                UpdateButtons();
            });
            ShowReady();
            UpdateButtons();
        }

        #region Page lifecycle and layout
        protected override void OnAppearing()
        {
            base.OnAppearing();
            Refresh();
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            scan?.Cancel();
        }

        protected override void OnSizeAllocated(double width, double height)
        {
            base.OnSizeAllocated(width, height);
            if (width <= 0) return;

            // Side by side when there is room, otherwise stacked
            bool wide = width >= 820;
            if (Columns.ColumnDefinitions.Count == (wide ? 2 : 1)) return;
            Columns.ColumnDefinitions = wide
                ? [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)]
                : [new ColumnDefinition(GridLength.Star)];
            Grid.SetColumn(Side, wide ? 1 : 0);
            Grid.SetRow(Side, wide ? 0 : 1);
        }

        private void Refresh()
        {
            try
            {
                int today = log.Entries.Count(e => e.Time.Date == DateTime.Today &&
                    e.Kind is not (LogKind.Enrolled or LogKind.Deleted));
                LblSummary.Text = $"{store.Users.Count} enrolled · {today} {(today == 1 ? "scan" : "scans")} today";
                BindableLayout.SetItemsSource(RecentList, log.Entries.Take(6).Select(ActivityRow.From).ToList());

                string? selectedId = SelectedUser?.Id;
                pickerUsers = store.Users.OrderBy(u => u.GetDisplayName()).ToList();
                PickUser.ItemsSource = pickerUsers.Select(u => u.FullName == "" ? u.Id : $"{u.FullName} ({u.Id})").ToList();
                PickUser.SelectedIndex = pickerUsers.FindIndex(u => u.Id == selectedId);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                Scan.Clear("Saved data could not be read", ex.Message);
            }
        }

        private EnrolledUser? SelectedUser => pickerUsers.ElementAtOrDefault(PickUser.SelectedIndex);

        private void ShowReady()
        {
            if (scanner.State == ScannerState.Ready)
                Scan.Clear("Ready to scan", isVerifying ? "Choose a person, then scan their finger" : "Find out whose finger this is");
            else
                Scan.Clear("Connect the scanner", "Plug in the MFS100 to begin");
        }

        private void UpdateButtons()
        {
            bool scanning = scan != null;
            BtnScan.Text = scanning ? "Cancel" : "Scan finger";
            BtnScan.Style = Ui.Style(scanning ? "SoftButton" : "PrimaryButton");
            BtnScan.IsEnabled = scanning || scanner.State == ScannerState.Ready;
            BtnSaveFiles.IsEnabled = !scanning && scanner.State == ScannerState.Ready;
            BtnModeIdentify.IsEnabled = BtnModeVerify.IsEnabled = PickUser.IsEnabled = !scanning;
            BtnModeIdentify.Style = Ui.Style(isVerifying ? "PlainButton" : "SoftButton");
            BtnModeVerify.Style = Ui.Style(isVerifying ? "SoftButton" : "PlainButton");
            PickUser.IsVisible = isVerifying;
        }

        private void SetMode(bool verifying)
        {
            isVerifying = verifying;
            ResultCard.IsVisible = false;
            ShowReady();
            UpdateButtons();
        }

        private void ModeIdentify_Clicked(object? sender, EventArgs e) => SetMode(false);

        private void ModeVerify_Clicked(object? sender, EventArgs e) => SetMode(true);
        #endregion

        #region Scanning
        // Runs one operation at a time and shows how it ended
        private async Task RunAsync(Func<CancellationToken, Task> operation)
        {
            if (scan != null) return;
            using var cancellation = new CancellationTokenSource();
            scan = cancellation;
            UpdateButtons();

            try
            {
                await operation(cancellation.Token);
            }
            catch (Exception) when (App.IsClosing)
            {
            }
            catch (OperationCanceledException)
            {
                Scan.Clear("Scan cancelled");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                Scan.Show(ScanPhase.Bad, "Scan failed", ex.Message);
            }
            finally
            {
                scan = null;
                if (!App.IsClosing) UpdateButtons();
            }
        }

        private async void Scan_Clicked(object? sender, EventArgs e)
        {
            if (scan != null)
            {
                scan.Cancel();
                return;
            }

            ResultCard.IsVisible = false;
            if (store.Users.Count == 0)
            {
                Scan.Clear("No one is enrolled yet", "Open Enroll to add the first person");
                return;
            }

            var user = isVerifying ? SelectedUser : null;
            if (isVerifying && user == null)
            {
                Scan.Clear("Choose a person first", "Pick who you want to check from the list");
                return;
            }

            await RunAsync(async token =>
            {
                do
                {
                    try
                    {
                        await ScanAndMatchAsync(user, token);
                    }
                    catch (ScanTimeoutException) when (SwHandsFree.IsToggled)
                    {
                        continue; // Nobody came; keep waiting
                    }

                    if (SwHandsFree.IsToggled) await Task.Delay(handsFreePause, token);
                }
                while (SwHandsFree.IsToggled);
            });
        }

        private async Task ScanAndMatchAsync(EnrolledUser? expected, CancellationToken token)
        {
            var capture = await Scan.ScanAsync(scanner, "Place your finger", token);

            EnrolledUser? user = expected;
            int score;
            bool isMatch;
            if (expected != null)
            {
                score = await matcher.ScoreAsync(capture.IsoTemplate, expected);
                isMatch = matcher.IsMatch(score);
            }
            else
            {
                (user, score) = await matcher.IdentifyAsync(capture.IsoTemplate);
                isMatch = user != null;
            }

            ShowResult(user, isMatch, score);
            settings.PlayResult(isMatch);
            log.Add((expected != null, isMatch) switch
            {
                (true, true) => LogKind.Verified,
                (true, false) => LogKind.NotVerified,
                (false, true) => LogKind.Identified,
                (false, false) => LogKind.NotRecognized
            }, user, score);
            Refresh();
        }

        private void ShowResult(EnrolledUser? user, bool isMatch, int score)
        {
            string outcome = (isVerifying, isMatch) switch
            {
                (true, true) => "Verified",
                (true, false) => "Not a match",
                (false, true) => "Identified",
                _ => "Not recognized"
            };
            Scan.Show(isMatch ? ScanPhase.Good : ScanPhase.Bad, outcome, isMatch ? "" : "Try again, or use another enrolled finger");

            ResultIcon.Text = isMatch ? "\uE73E" : "\uE711";
            ResultIcon.TextColor = Ui.Color(isMatch ? "Good" : "Bad");
            ResultOutcome.Text = outcome;
            ResultName.Text = user?.GetDisplayName() ?? "Unknown finger";
            ResultInitials.Text = user == null ? "?" : Ui.Initials(user.GetDisplayName());
            ResultDetail.Text = string.Join(" · ", new[] { user?.Id, user?.Department, Ui.Strength(score) }
                .Where(s => !string.IsNullOrEmpty(s)));
            ResultCard.IsVisible = true;
        }

        private async void SaveFiles_Clicked(object? sender, EventArgs e) => await RunAsync(async token =>
        {
            var capture = await Scan.ScanAsync(scanner, "Place your finger", token);

            string name = Path.Combine(AppPaths.Captures, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            Directory.CreateDirectory(AppPaths.Captures);
            await File.WriteAllBytesAsync(name + ".bmp", capture.Image);
            await File.WriteAllBytesAsync(name + ".iso", capture.IsoTemplate);
            await File.WriteAllBytesAsync(name + ".ansi", capture.AnsiTemplate);
            await File.WriteAllBytesAsync(name + ".wsq", capture.Wsq);

            Scan.Show(ScanPhase.Good, "Files saved", "Open or delete them from Settings");
        });
        #endregion
    }
}
