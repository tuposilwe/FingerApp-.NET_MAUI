using MauiApp3.Services;

namespace MauiApp3.Controls
{
    public enum ScanPhase { Idle, Waiting, Good, Bad }

    /// <summary>Shows the live fingerprint inside a ring that fills with its quality.</summary>
    public partial class ScanView : ContentView
    {
        private readonly RingDrawable ring = new();
        private readonly IDispatcherTimer spinner;

        public ScanView()
        {
            InitializeComponent();
            Ring.Drawable = ring;

            spinner = Dispatcher.CreateTimer();
            spinner.Interval = TimeSpan.FromMilliseconds(33);
            spinner.Tick += (_, _) =>
            {
                ring.Angle = (ring.Angle + 6) % 360;
                Ring.Invalidate();
            };

            Application.Current!.RequestedThemeChanged += (_, _) => Ring.Invalidate();
        }

        public void Show(ScanPhase phase, string title, string detail = "")
        {
            Title.Text = title;
            Detail.Text = detail;
            ring.Phase = phase;

            if (phase == ScanPhase.Waiting)
            {
                ring.Quality = 0;
                SetPreview(null);
                spinner.Start();
            }
            else
            {
                spinner.Stop();
            }

            Ring.Invalidate();
        }

        public void Clear(string title, string detail = "")
        {
            SetPreview(null);
            Show(ScanPhase.Idle, title, detail);
        }

        /// <summary>Scans once, showing live progress. The caller shows the outcome.</summary>
        public async Task<FingerCapture> ScanAsync(IFingerprintScanner scanner, string title, CancellationToken token)
        {
            const string hint = "Press down flat and keep still";
            bool active = true;

            void OnPreview(PreviewFrame frame) => MainThread.BeginInvokeOnMainThread(() =>
            {
                if (!active || App.IsClosing) return; // A frame that was still queued when the scan ended
                SetPreview(frame.Image);
                ring.Quality = frame.Quality;
                Detail.Text = frame.Quality == 0 ? hint : $"Quality {frame.Quality} of {IFingerprintScanner.RequiredQuality} needed";
            });

            Show(ScanPhase.Waiting, title, hint);
            scanner.PreviewReceived += OnPreview;
            try
            {
                var capture = await scanner.CaptureAsync(token);
                active = false;
                SetPreview(capture.Image);
                ring.Quality = capture.Quality;
                return capture;
            }
            finally
            {
                active = false;
                scanner.PreviewReceived -= OnPreview;
                spinner.Stop();
            }
        }

        private void SetPreview(byte[]? image)
        {
            Preview.Source = image == null ? null : ImageSource.FromStream(() => new MemoryStream(image));
            Placeholder.IsVisible = image == null;
        }

        private class RingDrawable : IDrawable
        {
            public ScanPhase Phase { get; set; }
            public int Quality { get; set; }
            public int Angle { get; set; }

            public void Draw(ICanvas canvas, RectF bounds)
            {
                bool dark = Application.Current!.RequestedTheme == AppTheme.Dark;
                var r = bounds.Inflate(-6, -6);
                canvas.StrokeSize = 8;
                canvas.StrokeLineCap = LineCap.Round;
                canvas.StrokeColor = Ui.Color(dark ? "LineDark" : "LineLight");
                canvas.DrawEllipse(r);

                if (Phase is ScanPhase.Good or ScanPhase.Bad)
                {
                    canvas.StrokeColor = Ui.Color(Phase == ScanPhase.Good ? "Good" : "Bad");
                    canvas.DrawEllipse(r);
                }
                else if (Phase == ScanPhase.Waiting && Quality == 0)
                {
                    canvas.StrokeColor = Ui.Color(dark ? "PrimaryDark" : "Primary");
                    canvas.DrawArc(r, 90 - Angle, 30 - Angle, true, false);
                }
                else if (Phase == ScanPhase.Waiting)
                {
                    canvas.StrokeColor = Ui.Color(Quality >= IFingerprintScanner.RequiredQuality ? "Good" : "Warn");
                    float sweep = Math.Min(359, Quality * 360f / IFingerprintScanner.RequiredQuality);
                    canvas.DrawArc(r, 90, 90 - sweep, true, false);
                }
            }
        }
    }
}
