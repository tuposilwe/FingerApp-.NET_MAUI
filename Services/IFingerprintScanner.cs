namespace MauiApp3.Services
{
    public enum ScannerState { Disconnected, Connected, Ready }

    public record PreviewFrame(byte[] Image, int Quality);

    public record FingerCapture(byte[] Image, byte[] IsoTemplate, byte[] AnsiTemplate, byte[] Wsq, int Quality, int Nfiq);

    public class ScannerException(string message) : Exception(message);

    public class ScanTimeoutException() : ScannerException("No finger was detected. Try again.");

    /// <summary>Events are raised on background threads.</summary>
    public interface IFingerprintScanner : IDisposable
    {
        /// <summary>Quality (0-100) the scanner waits for before it completes a capture.</summary>
        const int RequiredQuality = 60;

        ScannerState State { get; }

        /// <summary>Model and serial number when ready, or the reason initialization failed.</summary>
        string Details { get; }

        event Action? StateChanged;
        event Action<PreviewFrame>? PreviewReceived;

        /// <summary>Starts watching for the device and initializes it whenever it is plugged in.</summary>
        void Start();

        /// <summary>Waits for a finger and returns the first capture of sufficient quality.</summary>
        /// <exception cref="ScannerException">The scan timed out or the device failed.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        Task<FingerCapture> CaptureAsync(CancellationToken token);

        /// <summary>Compares two ISO templates and returns their score.</summary>
        int Match(byte[] isoTemplate1, byte[] isoTemplate2);
    }
}
