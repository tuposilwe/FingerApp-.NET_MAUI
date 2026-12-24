using MauiApp3.Services;

namespace MauiApp3
{
    public partial class App : Application
    {
        private readonly IServiceProvider services;

        public App(IServiceProvider services, AppSettings settings)
        {
            InitializeComponent();
            this.services = services;
            UserAppTheme = settings.Theme;
            RequestedThemeChanged += (_, _) => ApplyWindowTheme();
        }

        /// <summary>True once the window is closing and its controls should be left alone.</summary>
        public static bool IsClosing { get; private set; }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var scanner = services.GetRequiredService<IFingerprintScanner>();
            var window = new Window(services.GetRequiredService<AppShell>())
            {
                Title = "Fingerprint Scanner",
                Width = 1160,
                Height = 780,
                MinimumWidth = 720,
                MinimumHeight = 560
            };
            var titleBar = new TitleBar { Title = window.Title, Icon = "logo.png", HeightRequest = 36 };
            titleBar.SetAppThemeColor(TitleBar.BackgroundColorProperty, Ui.Color("SurfaceLight"), Ui.Color("SurfaceDark"));
            titleBar.SetAppThemeColor(TitleBar.ForegroundColorProperty, Ui.Color("InkLight"), Ui.Color("InkDark"));
            window.TitleBar = titleBar;

            window.HandlerChanged += (_, _) =>
            {
                if (window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window native) return;
                native.AppWindow.Closing += (sender, e) =>
                {
                    e.Cancel = true;
                    if (!IsClosing) _ = CloseAsync(native, scanner);
                };
                ApplyWindowTheme();
            };
            scanner.Start();
            return window;
        }

        // Preview images that arrive while the window is torn down crash the app,
        // so release the scanner and let queued work finish before really closing
        private static async Task CloseAsync(Microsoft.UI.Xaml.Window window, IFingerprintScanner scanner)
        {
            IsClosing = true;
            window.AppWindow.Hide();
            try
            {
                await Task.Run(scanner.Dispose);
                await Task.Delay(200);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Scanner release error: {ex}");
            }

            window.Close(); // Does not raise AppWindow.Closing

            // The scanner SDK's own threads can otherwise keep the hidden app running
            Environment.Exit(0);
        }

        // MAUI recolors its own controls, but leaves the title bar and native parts such as drop-downs
        private void ApplyWindowTheme()
        {
            if (IsClosing || Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.UI.Xaml.Window window) return;

            bool dark = RequestedTheme == AppTheme.Dark;
            if (Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported())
            {
                var caption = window.AppWindow.TitleBar;
                caption.PreferredTheme = dark
                    ? Microsoft.UI.Windowing.TitleBarTheme.Dark
                    : Microsoft.UI.Windowing.TitleBarTheme.Light;
                caption.ButtonForegroundColor = Microsoft.Maui.Platform.ColorExtensions.ToWindowsColor(Ui.Color(dark ? "InkDark" : "InkLight"));
                caption.ButtonInactiveForegroundColor = Microsoft.Maui.Platform.ColorExtensions.ToWindowsColor(Ui.Color(dark ? "MutedDark" : "MutedLight"));
            }

            if (window.Content is Microsoft.UI.Xaml.Controls.Panel root)
            {
                root.RequestedTheme = dark ? Microsoft.UI.Xaml.ElementTheme.Dark : Microsoft.UI.Xaml.ElementTheme.Light;
                root.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(
                    Microsoft.Maui.Platform.ColorExtensions.ToWindowsColor(Ui.Color(dark ? "SurfaceDark" : "SurfaceLight")));
            }
        }
    }
}
