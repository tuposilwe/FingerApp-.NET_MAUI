using MauiApp3.Services;

namespace MauiApp3
{
    /// <summary>A sidebar entry with an icon from the Segoe MDL2 Assets font.</summary>
    public class NavItem : FlyoutItem
    {
        public string Glyph { get; set; } = "";
    }

    public partial class AppShell : Shell
    {
        private readonly IFingerprintScanner scanner;

        public AppShell(IFingerprintScanner scanner)
        {
            InitializeComponent();
            this.scanner = scanner;
            scanner.StateChanged += () => MainThread.BeginInvokeOnMainThread(ShowStatus);
            ShowStatus();
        }

        private void ShowStatus()
        {
            (StatusText.Text, StatusDetail.Text, var color) = scanner.State switch
            {
                ScannerState.Ready => ("Scanner ready", scanner.Details, "Good"),
                ScannerState.Connected => ("Scanner not working", scanner.Details, "Warn"),
                _ => ("Scanner disconnected", scanner.Details == "" ? "Connect the MFS100" : scanner.Details, "Bad")
            };
            StatusDot.Fill = new SolidColorBrush(Ui.Color(color));
        }
    }
}
