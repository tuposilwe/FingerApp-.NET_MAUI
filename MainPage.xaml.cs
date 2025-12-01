using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;

namespace MauiApp3
{
    public partial class MainPage : ContentPage
    {
        private bool isPollingPreview = false;
        private bool isWaitingForQuality = false;
        private CancellationTokenSource? pollingCancellationTokenSource;
        private CancellationTokenSource? autoCaptureCancellationTokenSource;

        public MainPage()
        {
            InitializeComponent();
        }

        #region Named Pipe Communication
        private async Task<string> SendCommand(string cmd)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", "MFS100Pipe", PipeDirection.InOut, PipeOptions.Asynchronous);
                await client.ConnectAsync(5000);

                using var reader = new StreamReader(client);
                using var writer = new StreamWriter(client) { AutoFlush = true };

                await writer.WriteLineAsync(cmd);
                string? response = await reader.ReadLineAsync();
                return response ?? "";
            }
            catch (Exception ex)
            {
                return "ERROR:" + ex.Message;
            }
        }
        #endregion

        #region Device Control Buttons
        private async void Init_Clicked(object sender, EventArgs e)
        {
            LblStatus.Text = await SendCommand("INIT");
            await CheckDeviceStatusAsync();
        }

        private async void Uninit_Clicked(object sender, EventArgs e)
        {
            StopPollingPreview();
            LblStatus.Text = await SendCommand("UNINIT");
        }

        private async void Start_Clicked(object sender, EventArgs e)
        {
            LblStatus.Text = await SendCommand("START");
            StartPollingPreview();
        }

        private async void Stop_Clicked(object sender, EventArgs e)
        {
            StopPollingPreview();
            LblStatus.Text = await SendCommand("STOP");
        }

        private async void CheckDeviceStatus_Clicked(object sender, EventArgs e)
        {
            await CheckDeviceStatusAsync();
        }

        private async Task CheckDeviceStatusAsync()
        {
            string status = await SendCommand("GET_STATUS");
            await DisplayAlert("Device Status", status, "OK");
        }
        #endregion

        #region Preview Polling
        private void StartPollingPreview()
        {
            if (isPollingPreview) return;

            isPollingPreview = true;

            // Cancel any existing cancellation token source
            pollingCancellationTokenSource?.Cancel();
            pollingCancellationTokenSource?.Dispose();

            // Create new cancellation token source
            pollingCancellationTokenSource = new CancellationTokenSource();

            _ = Task.Run(async () =>
            {
                while (isPollingPreview && !pollingCancellationTokenSource.Token.IsCancellationRequested)
                {
                    string previewResponse = await SendCommand("GET_PREVIEW");
                    if (!previewResponse.StartsWith("ERROR"))
                    {
                        var parts = previewResponse.Split('|');
                        if (parts.Length >= 3)
                        {
                            string base64Image = parts[0];
                            string qualityStr = parts[1];
                            string nfiqStr = parts[2];

                            MainThread.BeginInvokeOnMainThread(() =>
                            {
                                UpdatePreview(base64Image, qualityStr, nfiqStr);
                            });
                        }
                    }
                    await Task.Delay(200);
                }
            });
        }

        private void StopPollingPreview()
        {
            isPollingPreview = false;
            pollingCancellationTokenSource?.Cancel();
            pollingCancellationTokenSource?.Dispose();
            pollingCancellationTokenSource = null;
        }

        private void UpdatePreview(string base64Image, string qualityStr, string nfiqStr)
        {
            try
            {
                if (!string.IsNullOrEmpty(base64Image))
                {
                    byte[] bytes = Convert.FromBase64String(base64Image);
                    ImgPreview.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
                }

                LblQuality.Text = $"Quality: {qualityStr}, NFIQ: {nfiqStr}";

                if (int.TryParse(qualityStr, out int quality) && int.TryParse(nfiqStr, out int nfiq))
                {
                    if (quality >= 60 && nfiq <= 2)
                    {
                        LblQuality.TextColor = Colors.Green;
                        QualityProgress.Progress = Math.Min(quality / 100.0, 1.0);
                        QualityProgress.ProgressColor = Colors.Green;
                    }
                    else
                    {
                        LblQuality.TextColor = Colors.Red;
                        QualityProgress.Progress = Math.Min(quality / 100.0, 1.0);
                        QualityProgress.ProgressColor = Colors.Red;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating preview: {ex.Message}");
            }
        }
        #endregion

        #region Capture Buttons
        private async void GetCapture_Clicked(object sender, EventArgs e)
        {
            var qualityResponse = await SendCommand("GET_PREVIEW");
            if (!qualityResponse.StartsWith("ERROR"))
            {
                var parts = qualityResponse.Split('|');
                if (parts.Length >= 3 &&
                    int.TryParse(parts[1], out int quality) &&
                    int.TryParse(parts[2], out int nfiq))
                {
                    if (quality >= 60 && nfiq <= 2)
                    {
                        string paths = await SendCommand("GET_CAPTURE");
                        LblStatus.Text = paths;
                        await DisplayAlert("Success",
                            $"Capture saved successfully!\nQuality: {quality}, NFIQ: {nfiq}", "OK");
                        return;
                    }

                    await DisplayAlert("Quality Check Failed",
                        $"Current quality ({quality}, NFIQ: {nfiq}) doesn't meet requirements (71, 2). Please place finger properly.",
                        "OK");
                    return;
                }
            }
            await DisplayAlert("Error", "Cannot get preview quality", "OK");
        }

        private void CaptureWithQualityCheck_Clicked(object sender, EventArgs e)
        {
            if (isWaitingForQuality)
            {
                // Cancel auto capture
                autoCaptureCancellationTokenSource?.Cancel();
                autoCaptureCancellationTokenSource?.Dispose();
                autoCaptureCancellationTokenSource = null;
                isWaitingForQuality = false;
                LblStatus.Text = "Auto capture cancelled";
                return;
            }

            isWaitingForQuality = true;
            LblStatus.Text = "Waiting for quality fingerprint...";

            // Cancel any existing cancellation token source
            autoCaptureCancellationTokenSource?.Cancel();
            autoCaptureCancellationTokenSource?.Dispose();

            // Create new cancellation token source
            autoCaptureCancellationTokenSource = new CancellationTokenSource();
            CancellationToken token = autoCaptureCancellationTokenSource.Token;

            _ = Task.Run(async () =>
            {
                int attempts = 0;
                const int maxAttempts = 100;

                while (isWaitingForQuality && attempts < maxAttempts && !token.IsCancellationRequested)
                {
                    attempts++;
                    string previewResponse = await SendCommand("GET_PREVIEW");

                    if (!previewResponse.StartsWith("ERROR"))
                    {
                        var parts = previewResponse.Split('|');
                        if (parts.Length >= 3 &&
                            int.TryParse(parts[1], out int quality) &&
                            int.TryParse(parts[2], out int nfiq))
                        {
                            MainThread.BeginInvokeOnMainThread(() =>
                            {
                                LblStatus.Text = $"Checking... Quality: {quality}, NFIQ: {nfiq} (Attempt {attempts}/{maxAttempts})";
                                UpdatePreview(parts[0], parts[1], parts[2]);
                            });

                            if (quality >= 60 && nfiq <= 2)
                            {
                                MainThread.BeginInvokeOnMainThread(async () =>
                                {
                                    isWaitingForQuality = false;

                                    // Clean up cancellation token source
                                    autoCaptureCancellationTokenSource?.Dispose();
                                    autoCaptureCancellationTokenSource = null;

                                    string paths = await SendCommand("GET_CAPTURE");
                                    LblStatus.Text = paths;
                                    await DisplayAlert("Auto-Capture",
                                        $"Captured successfully!\nQuality: {quality}, NFIQ: {nfiq}", "OK");
                                });
                                break;
                            }
                        }
                    }

                    await Task.Delay(300);
                }

                if (isWaitingForQuality && attempts >= maxAttempts)
                {
                    MainThread.BeginInvokeOnMainThread(async () =>
                    {
                        isWaitingForQuality = false;

                        // Clean up cancellation token source
                        autoCaptureCancellationTokenSource?.Dispose();
                        autoCaptureCancellationTokenSource = null;

                        LblStatus.Text = "Auto capture timeout - no good quality found";
                        await DisplayAlert("Timeout", "Could not find fingerprint with required quality within 30 seconds.", "OK");
                    });
                }
            });
        }
        #endregion

        #region Cleanup
        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            StopPollingPreview();

            isWaitingForQuality = false;
            autoCaptureCancellationTokenSource?.Cancel();
            autoCaptureCancellationTokenSource?.Dispose();
            autoCaptureCancellationTokenSource = null;
        }
        #endregion
    }
}