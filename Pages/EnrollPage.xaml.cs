using System.Diagnostics;
using MauiApp3.Controls;
using MauiApp3.Services;

namespace MauiApp3.Pages
{
    public partial class EnrollPage : ContentPage
    {
        private const int SampleCount = 3;
        private const int MaxNfiq = 2; // NFIQ runs from 1 (best) to 5 (worst)
        private static readonly TimeSpan pause = TimeSpan.FromSeconds(1.5);

        private readonly IFingerprintScanner scanner;
        private readonly UserStore store;
        private readonly ActivityLog log;
        private readonly FingerprintMatcher matcher;
        private readonly AppSettings settings;
        private CancellationTokenSource? scan;

        public EnrollPage(IFingerprintScanner scanner, UserStore store, ActivityLog log, FingerprintMatcher matcher, AppSettings settings)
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
            ShowSteps(0);
            UpdateButtons();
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

            bool wide = width >= 820;
            if (Columns.ColumnDefinitions.Count == (wide ? 2 : 1)) return;
            Columns.ColumnDefinitions = wide
                ? [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)]
                : [new ColumnDefinition(GridLength.Star)];
            Grid.SetColumn(ScanCard, wide ? 1 : 0);
            Grid.SetRow(ScanCard, wide ? 0 : 1);
        }

        private void ShowReady()
        {
            if (scanner.State == ScannerState.Ready)
                Scan.Clear("Ready to enroll", "Fill in the details, then start");
            else
                Scan.Clear("Connect the scanner", "Plug in the MFS100 to begin");
        }

        private void ShowSteps(int done)
        {
            for (int i = 0; i < Steps.Count; i++)
            {
                var step = (BoxView)Steps[i];
                step.BackgroundColor = Colors.Transparent;
                step.Color = Ui.Color(i < done ? "Good" : "MutedDark").WithAlpha(i < done ? 1f : 0.35f);
            }
            SemanticProperties.SetDescription(Steps, $"{done} of {SampleCount} scans done");
        }

        private void UpdateButtons()
        {
            bool scanning = scan != null;
            BtnEnroll.Text = scanning ? "Cancel" : "Start scanning";
            BtnEnroll.Style = Ui.Style(scanning ? "SoftButton" : "PrimaryButton");
            BtnEnroll.IsEnabled = scanning || scanner.State == ScannerState.Ready;
            TxtId.IsEnabled = TxtName.IsEnabled = TxtDepartment.IsEnabled = !scanning;
        }

        private void ShowError(string message)
        {
            LblError.Text = message;
            LblError.IsVisible = message != "";
        }

        private async void Enroll_Clicked(object? sender, EventArgs e)
        {
            if (scan != null)
            {
                scan.Cancel();
                return;
            }

            using var cancellation = new CancellationTokenSource();
            try
            {
                string id = (TxtId.Text ?? "").Trim();
                ShowError(id == "" ? "Enter a user ID."
                    : store.Find(id) != null ? $"User ID '{id}' is already in use."
                    : "");
                if (LblError.IsVisible) return;

                scan = cancellation;
                UpdateButtons();
                ShowSteps(0);

                var samples = await CollectSamplesAsync(cancellation.Token);
                if (samples == null) return;

                var user = new EnrolledUser(id, (TxtName.Text ?? "").Trim(), (TxtDepartment.Text ?? "").Trim(),
                    DateTime.Now, samples[0], samples.Skip(1).ToList());
                store.Add(user);

                Scan.Show(ScanPhase.Good, $"{user.GetDisplayName()} is enrolled", "They can now be identified");
                TxtId.Text = TxtName.Text = TxtDepartment.Text = "";
                settings.PlayResult(true);
                log.Add(LogKind.Enrolled, user);
            }
            catch (Exception) when (App.IsClosing)
            {
            }
            catch (OperationCanceledException)
            {
                Scan.Clear("Enrollment cancelled", "Nothing was saved");
                ShowSteps(0);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                Scan.Show(ScanPhase.Bad, "Enrollment stopped", ex.Message);
                ShowSteps(0);
            }
            finally
            {
                scan = null;
                if (!App.IsClosing) UpdateButtons();
            }
        }

        // Returns null when the finger belongs to someone who is already enrolled
        private async Task<List<byte[]>?> CollectSamplesAsync(CancellationToken token)
        {
            var samples = new List<byte[]>();

            while (samples.Count < SampleCount)
            {
                string title = samples.Count == 0 ? "Place your finger" : "Place the same finger again";
                var capture = await Scan.ScanAsync(scanner, title, token);

                if (capture.Nfiq > MaxNfiq)
                {
                    Scan.Show(ScanPhase.Bad, "Not clear enough", "Clean the finger and the scanner, then lift and try again");
                    await Task.Delay(pause, token);
                    continue;
                }

                if (samples.Count == 0)
                {
                    var (owner, _) = await matcher.IdentifyAsync(capture.IsoTemplate);
                    if (owner != null)
                    {
                        Scan.Show(ScanPhase.Bad, "Finger already enrolled", $"It belongs to {owner.GetDisplayName()} ({owner.Id})");
                        settings.PlayResult(false);
                        return null;
                    }
                }
                else if (!matcher.IsMatch(await Task.Run(() => scanner.Match(samples[0], capture.IsoTemplate), token)))
                {
                    Scan.Show(ScanPhase.Bad, "That scan doesn't match", "Use the same finger as the first scan");
                    await Task.Delay(pause, token);
                    continue;
                }

                samples.Add(capture.IsoTemplate);
                ShowSteps(samples.Count);

                if (samples.Count < SampleCount)
                {
                    Scan.Show(ScanPhase.Good, $"Scan {samples.Count} of {SampleCount} done", "Lift your finger");
                    await Task.Delay(pause, token);
                }
            }

            return samples;
        }
    }
}
