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
        private bool isDeviceConnected = false;
        private bool isDeviceInitialized = false;
        private CancellationTokenSource? pollingCancellationTokenSource;
        private CancellationTokenSource? autoCaptureCancellationTokenSource;
        private CancellationTokenSource? deviceMonitorCancellationTokenSource;

        public MainPage()
        {
            InitializeComponent();
            UpdateButtonStates();
            StartDeviceMonitoring();
        }

        #region Device Connection Monitoring
        private void StartDeviceMonitoring()
        {
            deviceMonitorCancellationTokenSource?.Cancel();
            deviceMonitorCancellationTokenSource = new CancellationTokenSource();

            _ = Task.Run(async () =>
            {
                while (!deviceMonitorCancellationTokenSource.Token.IsCancellationRequested)
                {
                    await Task.Delay(2000);

                    try
                    {
                        string status = await SendCommand("GET_STATUS");
                        bool wasConnected = isDeviceConnected;
                        bool wasInitialized = isDeviceInitialized;

                        if (status.StartsWith("CONNECTED") ||
                            status.StartsWith("NOT_INITIALIZED") ||
                            (status.Contains("SerialNo") && !status.StartsWith("ERROR")))
                        {
                            isDeviceConnected = true;
                            isDeviceInitialized = !status.StartsWith("NOT_INITIALIZED");
                        }
                        else
                        {
                            isDeviceConnected = false;
                            isDeviceInitialized = false;
                        }

                        if (wasConnected != isDeviceConnected || wasInitialized != isDeviceInitialized)
                        {
                            MainThread.BeginInvokeOnMainThread(() =>
                            {
                                UpdateConnectionStatus();
                                UpdateButtonStates();
                            });
                        }
                    }
                    catch
                    {
                        if (isDeviceConnected || isDeviceInitialized)
                        {
                            isDeviceConnected = false;
                            isDeviceInitialized = false;

                            MainThread.BeginInvokeOnMainThread(() =>
                            {
                                UpdateConnectionStatus();
                                UpdateButtonStates();
                                StopPollingPreview();
                            });
                        }
                    }
                }
            }, deviceMonitorCancellationTokenSource.Token);
        }

        private void UpdateConnectionStatus()
        {
            if (isDeviceConnected)
            {
                if (isDeviceInitialized)
                {
                    LblStatus.Text = "Device Connected & Initialized";
                    LblStatus.TextColor = Colors.Green;
                }
                else
                {
                    LblStatus.Text = "Device Connected - Ready to Initialize";
                    LblStatus.TextColor = Colors.Blue;
                }
            }
            else
            {
                LblStatus.Text = "Device Disconnected";
                LblStatus.TextColor = Colors.Red;
                ImgPreview.Source = null;
                LblQuality.Text = "Quality: N/A, NFIQ: N/A";
                QualityProgress.Progress = 0;
            }
        }

        private void UpdateButtonStates()
        {
            BtnInit.IsEnabled = isDeviceConnected && !isDeviceInitialized;
            BtnStart.IsEnabled = isDeviceInitialized;
            BtnStop.IsEnabled = isDeviceInitialized;
            BtnUninit.IsEnabled = isDeviceInitialized;
            BtnCheckStatus.IsEnabled = isDeviceConnected;
            BtnGetCapture.IsEnabled = isDeviceInitialized;
            BtnAutoCapture.IsEnabled = isDeviceInitialized;

            // Update Auto Capture button appearance
            if (isWaitingForQuality)
            {
                BtnAutoCapture.Text = "Cancel Auto";
                BtnAutoCapture.BackgroundColor = Colors.LightCoral;
            }
            else
            {
                BtnAutoCapture.Text = "Auto Capture";
                BtnAutoCapture.BackgroundColor = Colors.LightGreen;
            }
        }
        #endregion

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
            if (!isDeviceConnected) return;

            LblStatus.Text = await SendCommand("INIT");

            if (LblStatus.Text == "OK")
            {
                isDeviceInitialized = true;
                UpdateConnectionStatus();
                UpdateButtonStates();
            }
        }

        private async void Uninit_Clicked(object sender, EventArgs e)
        {
            StopPollingPreview();
            LblStatus.Text = await SendCommand("UNINIT");

            if (LblStatus.Text == "OK")
            {
                isDeviceInitialized = false;
                UpdateConnectionStatus();
                UpdateButtonStates();
            }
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
            string status = await SendCommand("GET_STATUS");
            await DisplayAlert("Device Status", status, "OK");
        }
        #endregion

        #region Preview Polling
        private void StartPollingPreview()
        {
            if (isPollingPreview || !isDeviceInitialized) return;

            isPollingPreview = true;
            pollingCancellationTokenSource?.Cancel();
            pollingCancellationTokenSource = new CancellationTokenSource();

            _ = Task.Run(async () =>
            {
                while (isPollingPreview && !pollingCancellationTokenSource.Token.IsCancellationRequested)
                {
                    if (!isDeviceInitialized)
                    {
                        StopPollingPreview();
                        break;
                    }

                    string previewResponse = await SendCommand("GET_PREVIEW");
                    if (!previewResponse.StartsWith("ERROR"))
                    {
                        var parts = previewResponse.Split('|');
                        if (parts.Length >= 3)
                        {
                            MainThread.BeginInvokeOnMainThread(() =>
                            {
                                UpdatePreview(parts[0], parts[1], parts[2]);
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
                    QualityProgress.Progress = Math.Min(quality / 100.0, 1.0);

                    if (quality >= 60 && nfiq <= 2)
                    {
                        LblQuality.TextColor = Colors.Green;
                        QualityProgress.ProgressColor = Colors.Green;
                    }
                    else
                    {
                        LblQuality.TextColor = Colors.Red;
                        QualityProgress.ProgressColor = Colors.Red;
                    }
                }
            }
            catch { }
        }
        #endregion

        #region Capture Buttons
        private async void GetCapture_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceInitialized)
            {
                await DisplayAlert("Error", "Device not initialized", "OK");
                return;
            }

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
                        await DisplayAlert("Success", $"Quality: {quality}, NFIQ: {nfiq}", "OK");
                        return;
                    }

                    await DisplayAlert("Quality Low", $"Quality: {quality}, NFIQ: {nfiq}", "OK");
                }
            }
        }

        private void CaptureWithQualityCheck_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceInitialized) return;

            if (isWaitingForQuality)
            {
                isWaitingForQuality = false;
                autoCaptureCancellationTokenSource?.Cancel();
                LblStatus.Text = "Auto capture cancelled";
                UpdateButtonStates();
                return;
            }

            isWaitingForQuality = true;
            UpdateButtonStates();
            LblStatus.Text = "Waiting for quality fingerprint...";

            autoCaptureCancellationTokenSource?.Cancel();
            autoCaptureCancellationTokenSource = new CancellationTokenSource();

            _ = Task.Run(async () =>
            {
                int attempts = 0;
                const int maxAttempts = 100;

                while (isWaitingForQuality && attempts < maxAttempts &&
                       !autoCaptureCancellationTokenSource.Token.IsCancellationRequested)
                {
                    attempts++;

                    if (!isDeviceInitialized)
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            isWaitingForQuality = false;
                            UpdateButtonStates();
                            LblStatus.Text = "Device not initialized";
                        });
                        break;
                    }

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
                                LblStatus.Text = $"Quality: {quality}, NFIQ: {nfiq} ({attempts}/{maxAttempts})";
                                UpdatePreview(parts[0], parts[1], parts[2]);
                            });

                            if (quality >= 60 && nfiq <= 2)
                            {
                                MainThread.BeginInvokeOnMainThread(async () =>
                                {
                                    isWaitingForQuality = false;
                                    UpdateButtonStates();
                                    autoCaptureCancellationTokenSource?.Cancel();

                                    string paths = await SendCommand("GET_CAPTURE");
                                    LblStatus.Text = paths;
                                    await DisplayAlert("Auto-Capture", $"Quality: {quality}, NFIQ: {nfiq}", "OK");
                                });
                                break;
                            }
                        }
                    }

                    await Task.Delay(300);
                }

                if (isWaitingForQuality)
                {
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        isWaitingForQuality = false;
                        UpdateButtonStates();
                        LblStatus.Text = attempts >= maxAttempts ?
                            "Timeout - no good quality" : "Auto capture stopped";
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

            deviceMonitorCancellationTokenSource?.Cancel();
            UpdateButtonStates();
        }
        #endregion
    }
}