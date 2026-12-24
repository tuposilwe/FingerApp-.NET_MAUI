using System.Diagnostics;
using MANTRA;

namespace MauiApp3.Services
{
    /// <summary>Drives a Mantra MFS100 through the vendor SDK.</summary>
    public sealed class Mfs100Scanner : IFingerprintScanner
    {
        private const int CaptureTimeoutMs = 15000;
        private const int ErrorStopped = -1319;
        private const int ErrorTimeout = -1140;
        private const int PreviewIntervalMs = 66; // The device sends ~160 frames a second; show ~15

        // Serializes SDK calls. SDK callbacks must never take it: StopCapture waits for them.
        private readonly object sdkLock = new();
        private readonly CancellationTokenSource disposed = new();
        private readonly ManualResetEventSlim captureEnded = new(true); // Set by the SDK's completion event
        private MFS100? sdk;
        private TaskCompletionSource<FingerCapture>? pendingCapture;
        private int isCapturing;
        private long lastPreview;
        private bool isStarted;

        public ScannerState State { get; private set; } = ScannerState.Disconnected;
        public string Details { get; private set; } = "";

        public event Action? StateChanged;
        public event Action<PreviewFrame>? PreviewReceived;

        public void Start()
        {
            if (isStarted) return;
            isStarted = true;
            _ = Task.Run(MonitorAsync);
        }

        private async Task MonitorAsync()
        {
            while (!disposed.IsCancellationRequested)
            {
                try
                {
                    lock (sdkLock) UpdateConnection();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Debug.WriteLine($"Scanner monitoring error: {ex}");
                    SetState(ScannerState.Disconnected, $"Scanner SDK error: {ex.Message.Split('\n')[0].Trim()}");
                }

                try
                {
                    await Task.Delay(1000, disposed.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private void UpdateConnection()
        {
            if (disposed.IsCancellationRequested) return;

            if (sdk == null)
            {
                sdk = new MFS100("");
                sdk.OnPreview += OnPreview;
                sdk.OnCaptureCompleted += OnCaptureCompleted;
            }

            if (!sdk.IsConnected())
            {
                if (State == ScannerState.Ready)
                {
                    captureEnded.Wait(1000);
                    sdk.Uninit();
                }
                pendingCapture?.TrySetException(new ScannerException("Scanner was disconnected."));
                SetState(ScannerState.Disconnected, "");
            }
            else if (State != ScannerState.Ready)
            {
                int result = sdk.Init();
                if (result == 0)
                {
                    var info = sdk.GetDeviceInfo();
                    SetState(ScannerState.Ready, $"{info.Model}, serial {info.SerialNo}");
                }
                else
                {
                    SetState(ScannerState.Connected, sdk.GetErrorMsg(result));
                }
            }
        }

        private void SetState(ScannerState state, string details)
        {
            if (state == State && details == Details) return;
            State = state;
            Details = details;
            StateChanged?.Invoke();
        }

        public async Task<FingerCapture> CaptureAsync(CancellationToken token)
        {
            if (Interlocked.Exchange(ref isCapturing, 1) == 1)
                throw new ScannerException("A scan is already in progress.");

            try
            {
                var completion = new TaskCompletionSource<FingerCapture>(TaskCreationOptions.RunContinuationsAsynchronously);

                await Task.Run(() =>
                {
                    lock (sdkLock)
                    {
                        if (sdk == null || State != ScannerState.Ready)
                            throw new ScannerException("Scanner is not ready.");

                        pendingCapture = completion;
                        captureEnded.Reset();
                        int result = sdk.StartCapture(IFingerprintScanner.RequiredQuality, CaptureTimeoutMs, true);
                        if (result != 0)
                        {
                            captureEnded.Set();
                            throw new ScannerException(sdk.GetErrorMsg(result));
                        }
                    }
                }, token);

                try
                {
                    // The SDK reports its own timeout; the longer one here covers it never answering
                    return await completion.Task.WaitAsync(TimeSpan.FromMilliseconds(CaptureTimeoutMs + 5000), token);
                }
                catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
                {
                    await Task.Run(() =>
                    {
                        lock (sdkLock)
                        {
                            if (!disposed.IsCancellationRequested) StopCapture();
                        }
                    });

                    if (ex is TimeoutException) throw new ScannerException("Scanner did not respond.");
                    throw;
                }
            }
            finally
            {
                pendingCapture = null;
                Interlocked.Exchange(ref isCapturing, 0);
            }
        }

        // Call with sdkLock held. The SDK captures on its own thread and misses a stop that comes
        // while that thread is starting; releasing the device under it then crashes the process.
        private void StopCapture()
        {
            if (sdk == null || captureEnded.IsSet) return;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                sdk.StopCapture();
                if (captureEnded.Wait(400)) break;
            }

            // Stopping raises a second completion event; let it pass before the device is used again
            Thread.Sleep(200);
        }

        public int Match(byte[] isoTemplate1, byte[] isoTemplate2)
        {
            lock (sdkLock)
            {
                if (sdk == null || State != ScannerState.Ready)
                    throw new ScannerException("Scanner is not ready.");

                int score = 0;
                int result = sdk.MatchISO(isoTemplate1, isoTemplate2, ref score);
                if (result != 0) throw new ScannerException($"Matching failed: {sdk.GetErrorMsg(result)}");
                return score;
            }
        }

        private void OnPreview(FingerData data)
        {
            long now = Environment.TickCount64;
            if (data?.FingerImage == null || now - lastPreview < PreviewIntervalMs) return;
            lastPreview = now;

            // An exception here would escape into the SDK's thread and end the process
            try
            {
                PreviewReceived?.Invoke(new PreviewFrame(ToBmp(data.FingerImage), data.Quality));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Preview error: {ex.Message}");
            }
        }

        private void OnCaptureCompleted(bool status, int errorCode, string errorMsg, FingerData data)
        {
            captureEnded.Set();
            var pending = pendingCapture;
            if (pending == null || errorCode == ErrorStopped) return;

            try
            {
                if (status && data != null)
                    pending.TrySetResult(new FingerCapture(ToBmp(data.FingerImage), data.ISOTemplate,
                        data.ANSITemplate, data.WSQImage, data.Quality, data.Nfiq));
                else
                    pending.TrySetException(errorCode == ErrorTimeout
                        ? new ScanTimeoutException()
                        : new ScannerException(errorMsg));
            }
            catch (Exception ex)
            {
                pending.TrySetException(new ScannerException(ex.Message));
            }
        }

        private static byte[] ToBmp(System.Drawing.Bitmap image)
        {
            using var stream = new MemoryStream();
            image.Save(stream, System.Drawing.Imaging.ImageFormat.Bmp);
            return stream.ToArray();
        }

        public void Dispose()
        {
            if (disposed.IsCancellationRequested) return;
            disposed.Cancel();

            // Bounded, so a stuck driver cannot keep the app from closing
            Task.Run(() =>
            {
                lock (sdkLock)
                {
                    StopCapture();
                    if (State == ScannerState.Ready) sdk?.Uninit();
                }
            }).Wait(3000);
            pendingCapture?.TrySetCanceled();
        }
    }
}
