using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using System.Diagnostics;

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
            UpdateConnectionStatus();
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
                    await Task.Delay(2000); // Check every 2 seconds

                    try
                    {
                        string status = await SendCommand("GET_DEVICE_CONNECTION_STATUS");
                        bool wasConnected = isDeviceConnected;
                        bool wasInitialized = isDeviceInitialized;

                        // Update states based on server response
                        switch (status)
                        {
                            case "CONNECTED_AND_INITIALIZED":
                                isDeviceConnected = true;
                                isDeviceInitialized = true;
                                break;

                            case "CONNECTED_NOT_INITIALIZED":
                                isDeviceConnected = true;
                                isDeviceInitialized = false;
                                break;

                            case "DISCONNECTED":
                                isDeviceConnected = false;
                                isDeviceInitialized = false;
                                break;
                        }

                        // Update UI if state changed
                        if (wasConnected != isDeviceConnected || wasInitialized != isDeviceInitialized)
                        {
                            MainThread.BeginInvokeOnMainThread(() =>
                            {
                                UpdateConnectionStatus();
                                UpdateButtonStates();

                                // If device disconnected, stop preview
                                if (!isDeviceConnected)
                                {
                                    StopPollingPreview();
                                    ImgPreview.Source = null;
                                    LblQuality.Text = "Quality: N/A, NFIQ: N/A";
                                    QualityProgress.Progress = 0;
                                    LblStatus.Text = "Device disconnected";
                                }
                            });
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Device monitoring error: {ex.Message}");

                        if (isDeviceConnected || isDeviceInitialized)
                        {
                            isDeviceConnected = false;
                            isDeviceInitialized = false;

                            MainThread.BeginInvokeOnMainThread(() =>
                            {
                                UpdateConnectionStatus();
                                UpdateButtonStates();
                                StopPollingPreview();
                                ImgPreview.Source = null;
                                LblQuality.Text = "Quality: N/A, NFIQ: N/A";
                                QualityProgress.Progress = 0;
                                LblStatus.Text = "Connection error";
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
                    LblStatus.Text = "✓ Device Connected & Initialized";
                    LblStatus.TextColor = Colors.Green;
                    LblStatus.FontAttributes = FontAttributes.Bold;
                }
                else
                {
                    LblStatus.Text = "✓ Device Connected - Ready to Initialize";
                    LblStatus.TextColor = Colors.Blue;
                    LblStatus.FontAttributes = FontAttributes.Bold;
                }
            }
            else
            {
                LblStatus.Text = "✗ Device Disconnected - Connect MFS100";
                LblStatus.TextColor = Colors.Red;
                LblStatus.FontAttributes = FontAttributes.Bold;
                ImgPreview.Source = null;
                LblQuality.Text = "Quality: N/A, NFIQ: N/A";
                QualityProgress.Progress = 0;
            }
        }

        private void UpdateButtonStates()
        {
            BtnInit.IsEnabled = isDeviceConnected && !isDeviceInitialized;
            BtnStart.IsEnabled = isDeviceInitialized;
            BtnStop.IsEnabled = isDeviceInitialized && isPollingPreview;
            BtnUninit.IsEnabled = isDeviceInitialized;
            BtnCheckStatus.IsEnabled = isDeviceConnected;
            BtnGetCapture.IsEnabled = isDeviceInitialized;
            BtnAutoCapture.IsEnabled = isDeviceInitialized;
            BtnEnroll.IsEnabled = isDeviceInitialized;
            BtnVerify.IsEnabled = isDeviceInitialized;
            BtnIdentify.IsEnabled = isDeviceInitialized;
            BtnListUsers.IsEnabled = true;
            BtnDeleteUser.IsEnabled = true;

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

            // Update Start/Stop button appearance
            if (isPollingPreview)
            {
                BtnStart.IsEnabled = false;
                BtnStop.IsEnabled = true;
                BtnStart.BackgroundColor = Colors.LightGray;
                BtnStop.BackgroundColor = Colors.LightCoral;
            }
            else
            {
                BtnStart.IsEnabled = isDeviceInitialized;
                BtnStop.IsEnabled = false;
                BtnStart.BackgroundColor = Colors.LightGreen;
                BtnStop.BackgroundColor = Colors.LightGray;
            }
        }
        #endregion

        #region Named Pipe Communication
        private async Task<string> SendCommand(string cmd)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", "MFS100Pipe", PipeDirection.InOut, PipeOptions.Asynchronous);

                // Set connection timeout to 3 seconds
                var connectTask = client.ConnectAsync(3000);
                var timeoutTask = Task.Delay(3000);

                if (await Task.WhenAny(connectTask, timeoutTask) == timeoutTask)
                {
                    return "ERROR: Connection timeout";
                }

                await connectTask;

                using var reader = new StreamReader(client);
                using var writer = new StreamWriter(client) { AutoFlush = true };

                await writer.WriteLineAsync(cmd);

                // Set read timeout
                var readTask = reader.ReadToEndAsync();
                var readTimeoutTask = Task.Delay(5000);

                if (await Task.WhenAny(readTask, readTimeoutTask) == readTimeoutTask)
                {
                    return "ERROR: Read timeout";
                }

                string response = await readTask;
                return response ?? "";
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"SendCommand error: {ex.Message}");
                return "ERROR:" + ex.Message;
            }
        }
        #endregion

        #region Device Control Buttons
        private async void Init_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceConnected)
            {
                await DisplayAlert("Error", "Device not connected", "OK");
                return;
            }

            LblStatus.Text = "Initializing device...";
            string response = await SendCommand("INIT");

            if (response == "OK")
            {
                isDeviceInitialized = true;
                LblStatus.Text = "Device initialized successfully";
                UpdateConnectionStatus();
                UpdateButtonStates();
                await DisplayAlert("Success", "Device initialized successfully", "OK");
            }
            else
            {
                LblStatus.Text = response;
                await DisplayAlert("Error", response, "OK");
            }
        }

        private async void Uninit_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceInitialized) return;

            StopPollingPreview();
            StopAutoCapture();

            ImgPreview.Source = null;
            LblQuality.Text = "Quality: N/A, NFIQ: N/A";
            QualityProgress.Progress = 0;

            LblStatus.Text = "Uninitializing device...";
            string response = await SendCommand("UNINIT");

            if (response == "OK")
            {
                isDeviceInitialized = false;
                LblStatus.Text = "Device uninitialized";
                UpdateConnectionStatus();
                UpdateButtonStates();
            }
            else
            {
                LblStatus.Text = response;
            }
        }

        private async void Start_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceInitialized)
            {
                await DisplayAlert("Error", "Device not initialized", "OK");
                return;
            }

            LblStatus.Text = "Starting capture...";
            string response = await SendCommand("START");

            if (response == "OK")
            {
                LblStatus.Text = "Capture started";
                StartPollingPreview();
                UpdateButtonStates();
            }
            else
            {
                LblStatus.Text = response;
                await DisplayAlert("Error", response, "OK");
            }
        }

        private async void Stop_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceInitialized) return;

            StopPollingPreview();
            LblStatus.Text = "Stopping capture...";
            string response = await SendCommand("STOP");

            if (response == "OK")
            {
                LblStatus.Text = "Capture stopped";
                UpdateButtonStates();
            }
            else
            {
                LblStatus.Text = response;
            }
        }

        private async void CheckDeviceStatus_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceConnected)
            {
                await DisplayAlert("Device Status", "Device not connected", "OK");
                return;
            }

            LblStatus.Text = "Checking device status...";
            string status = await SendCommand("GET_STATUS");

            await DisplayAlert("Device Status",
                status.Replace("|", "\n").Replace("_", " "),
                "OK");

            LblStatus.Text = "Status checked";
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
                    if (!isDeviceInitialized || !isDeviceConnected)
                    {
                        StopPollingPreview();
                        break;
                    }

                    try
                    {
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
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Preview polling error: {ex.Message}");
                    }

                    await Task.Delay(200); // Poll every 200ms
                }

                isPollingPreview = false;
            });
        }

        private void StopPollingPreview()
        {
            isPollingPreview = false;
            pollingCancellationTokenSource?.Cancel();
            pollingCancellationTokenSource = null;
            UpdateButtonStates();
        }

        private void StopAutoCapture()
        {
            isWaitingForQuality = false;
            autoCaptureCancellationTokenSource?.Cancel();
            autoCaptureCancellationTokenSource = null;
            UpdateButtonStates();
        }

        private void UpdatePreview(string base64Image, string qualityStr, string nfiqStr)
        {
            try
            {
                if (!string.IsNullOrEmpty(base64Image) && base64Image.Length > 100)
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
                    else if (quality >= 40 && quality < 60)
                    {
                        LblQuality.TextColor = Colors.Orange;
                        QualityProgress.ProgressColor = Colors.Orange;
                    }
                    else
                    {
                        LblQuality.TextColor = Colors.Red;
                        QualityProgress.ProgressColor = Colors.Red;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Update preview error: {ex.Message}");
            }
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

            // First check current quality
            var qualityResponse = await SendCommand("GET_PREVIEW");
            if (qualityResponse.StartsWith("ERROR"))
            {
                await DisplayAlert("Error", "No preview available", "OK");
                return;
            }

            var parts = qualityResponse.Split('|');
            if (parts.Length >= 3 &&
                int.TryParse(parts[1], out int quality) &&
                int.TryParse(parts[2], out int nfiq))
            {
                if (quality >= 60 && nfiq <= 2)
                {
                    LblStatus.Text = "Capturing...";
                    string paths = await SendCommand("GET_CAPTURE");

                    if (!paths.StartsWith("ERROR"))
                    {
                        var pathParts = paths.Split('|');
                        if (pathParts.Length >= 6)
                        {
                            await DisplayAlert("Success",
                                $"Files saved successfully!\n\n" +
                                $"Quality: {pathParts[4].Replace("Quality:", "")}\n" +
                                $"NFIQ: {pathParts[5].Replace("NFIQ:", "")}",
                                "OK");
                            LblStatus.Text = "Capture successful";
                        }
                    }
                    else
                    {
                        await DisplayAlert("Error", paths, "OK");
                        LblStatus.Text = paths;
                    }
                }
                else
                {
                    await DisplayAlert("Quality Low",
                        $"Quality too low for capture\n\n" +
                        $"Current: Quality={quality}, NFIQ={nfiq}\n" +
                        $"Required: Quality≥60, NFIQ≤2",
                        "OK");
                }
            }
        }

        private async void CaptureWithQualityCheck_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceInitialized)
            {
                await DisplayAlert("Error", "Device not initialized", "OK");
                return;
            }

            if (isWaitingForQuality)
            {
                StopAutoCapture();
                LblStatus.Text = "Auto capture cancelled";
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
                int bestQuality = 0;
                int bestNFIQ = 0;

                while (isWaitingForQuality &&
                       attempts < maxAttempts &&
                       !autoCaptureCancellationTokenSource.Token.IsCancellationRequested)
                {
                    attempts++;

                    if (!isDeviceInitialized || !isDeviceConnected)
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            isWaitingForQuality = false;
                            UpdateButtonStates();
                            LblStatus.Text = "Device not available";
                        });
                        break;
                    }

                    try
                    {
                        string previewResponse = await SendCommand("GET_PREVIEW");

                        if (!previewResponse.StartsWith("ERROR"))
                        {
                            var parts = previewResponse.Split('|');
                            if (parts.Length >= 3 &&
                                int.TryParse(parts[1], out int quality) &&
                                int.TryParse(parts[2], out int nfiq))
                            {
                                // Track best quality seen
                                if (quality > bestQuality)
                                {
                                    bestQuality = quality;
                                    bestNFIQ = nfiq;
                                }

                                MainThread.BeginInvokeOnMainThread(() =>
                                {
                                    LblStatus.Text = $"Checking quality... ({attempts}/{maxAttempts})";
                                    LblStatus.Text += $"\nBest: Q={bestQuality}, NFIQ={bestNFIQ}";
                                    UpdatePreview(parts[0], parts[1], parts[2]);
                                });

                                // Check if quality meets requirements
                                if (quality >= 60 && nfiq <= 2)
                                {
                                    MainThread.BeginInvokeOnMainThread(async () =>
                                    {
                                        StopAutoCapture();

                                        LblStatus.Text = "Good quality detected! Capturing...";
                                        string paths = await SendCommand("GET_CAPTURE");

                                        if (!paths.StartsWith("ERROR"))
                                        {
                                            await DisplayAlert("Auto-Capture Success",
                                                $"Quality: {quality}, NFIQ: {nfiq}\n\n" +
                                                $"Fingerprint captured successfully!",
                                                "OK");
                                            LblStatus.Text = "Auto-capture successful";
                                        }
                                        else
                                        {
                                            await DisplayAlert("Auto-Capture Error", paths, "OK");
                                            LblStatus.Text = "Auto-capture failed";
                                        }
                                    });
                                    break;
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Auto-capture error: {ex.Message}");
                    }

                    await Task.Delay(300); // Check every 300ms
                }

                if (isWaitingForQuality)
                {
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        isWaitingForQuality = false;
                        UpdateButtonStates();
                        LblStatus.Text = attempts >= maxAttempts ?
                            $"Timeout - Best quality: Q={bestQuality}, NFIQ={bestNFIQ}" :
                            "Auto capture stopped";
                    });
                }
            });
        }
        #endregion

        #region Fingerprint Matching Functions
        private async void Enroll_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceInitialized)
            {
                await DisplayAlert("Error", "Device not initialized", "OK");
                return;
            }

            // Get user ID
            string userId = await DisplayPromptAsync("Enrollment",
                "Enter User ID:",
                "Enroll",
                "Cancel",
                "User001",
                maxLength: 50);

            if (string.IsNullOrWhiteSpace(userId))
                return;

            // Optional: Get additional info
            bool addInfo = await DisplayAlert("Additional Info",
                "Do you want to add additional information?",
                "Yes", "No");

            string fullName = "";
            string department = "";

            if (addInfo)
            {
                fullName = await DisplayPromptAsync("Full Name",
                    "Enter full name:",
                    "Next",
                    "Skip",
                    "",
                    maxLength: 100);

                if (fullName == null) return; // User cancelled

                if (fullName != "Skip")
                {
                    department = await DisplayPromptAsync("Department",
                        "Enter department:",
                        "Enroll",
                        "Skip",
                        "",
                        maxLength: 100);

                    if (department == null) return; // User cancelled
                }
            }

            // Check if we have a good quality fingerprint
            LblStatus.Text = "Checking fingerprint quality...";
            var previewResponse = await SendCommand("GET_PREVIEW");
            if (previewResponse.StartsWith("ERROR"))
            {
                await DisplayAlert("Error", "No fingerprint preview available", "OK");
                LblStatus.Text = "No fingerprint available";
                return;
            }

            var parts = previewResponse.Split('|');
            if (parts.Length >= 3 &&
                int.TryParse(parts[1], out int quality) &&
                int.TryParse(parts[2], out int nfiq))
            {
                if (quality < 60 || nfiq > 2)
                {
                    await DisplayAlert("Quality Check",
                        $"Quality too low for enrollment\n\n" +
                        $"Current: Quality={quality}, NFIQ={nfiq}\n" +
                        $"Required: Quality≥60, NFIQ≤2\n\n" +
                        $"Please place finger properly and try again.",
                        "OK");
                    LblStatus.Text = $"Quality too low (Q:{quality}, NFIQ:{nfiq})";
                    return;
                }
            }

            // Perform enrollment
            LblStatus.Text = "Enrolling fingerprint...";
            string result;

            if (addInfo && fullName != "Skip" && department != "Skip")
            {
                result = await SendCommand($"ENROLL_WITH_INFO|{userId}|{fullName}|{department}");
            }
            else
            {
                result = await SendCommand($"ENROLL|{userId}");
            }

            if (result.StartsWith("OK"))
            {
                await DisplayAlert("Success", result, "OK");
                LblStatus.Text = $"Enrolled: {userId}";
            }
            else
            {
                await DisplayAlert("Error", result, "OK");
                LblStatus.Text = result;
            }
        }

        private async void Verify_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceInitialized)
            {
                await DisplayAlert("Error", "Device not initialized", "OK");
                return;
            }

            // Get user ID to verify
            string userId = await DisplayPromptAsync("Verification",
                "Enter User ID to verify:",
                "Verify",
                "Cancel",
                "",
                maxLength: 50);

            if (string.IsNullOrWhiteSpace(userId))
                return;

            // Get database info first
            string dbInfo = await SendCommand("GET_DATABASE_INFO");
            string[] dbLines = dbInfo.Split('\n');
            string userCount = "Unknown";

            foreach (var line in dbLines)
            {
                if (line.Contains("Total Users:"))
                {
                    userCount = line.Replace("Total Users:", "").Trim();
                    break;
                }
            }

            // Perform verification
            LblStatus.Text = "Verifying fingerprint...";
            string result = await SendCommand($"VERIFY|{userId}");

            string message = $"Database: {userCount} users enrolled\n\n";

            if (result.StartsWith("MATCH:"))
            {
                message += $"✅ VERIFIED\n{result}";
                LblStatus.Text = $"Verified: {userId}";
            }
            else if (result.StartsWith("NO_MATCH:"))
            {
                message += $"❌ NOT VERIFIED\n{result}";
                LblStatus.Text = $"Not verified: {userId}";
            }
            else
            {
                message += $"❌ ERROR\n{result}";
                LblStatus.Text = result;
            }

            await DisplayAlert("Verification Result", message, "OK");
        }

        private async void Identify_Clicked(object sender, EventArgs e)
        {
            if (!isDeviceInitialized)
            {
                await DisplayAlert("Error", "Device not initialized", "OK");
                return;
            }

            // Get database info first
            string dbInfo = await SendCommand("GET_DATABASE_INFO");
            string[] dbLines = dbInfo.Split('\n');
            string userCount = "Unknown";

            foreach (var line in dbLines)
            {
                if (line.Contains("Total Users:"))
                {
                    userCount = line.Replace("Total Users:", "").Trim();
                    break;
                }
            }

            if (userCount == "0")
            {
                await DisplayAlert("Error", "Database is empty. Please enroll users first.", "OK");
                return;
            }

            // Perform identification
            LblStatus.Text = "Identifying fingerprint...";
            string result = await SendCommand("IDENTIFY");

            string message = $"Database: {userCount} users enrolled\n\n";

            if (result.StartsWith("IDENTIFIED:"))
            {
                message += $"✅ IDENTIFIED\n{result}";
                LblStatus.Text = "Identification successful";
            }
            else if (result.StartsWith("NO_MATCH:"))
            {
                message += $"❌ NOT IDENTIFIED\n{result}";
                LblStatus.Text = "No match found";
            }
            else
            {
                message += $"❌ ERROR\n{result}";
                LblStatus.Text = result;
            }

            await DisplayAlert("Identification Result", message, "OK");
        }

        private async void ListUsers_Clicked(object sender, EventArgs e)
        {
            LblStatus.Text = "Loading users...";
            string users = await SendCommand("LIST_USERS");

            Debug.WriteLine(users);

            await Navigation.PushAsync(new ContentPage
            {
                Title = "Enrolled Users",
                Content = new ScrollView
                {
                    Content = new Label
                    {
                        Text = users,
                        FontSize = 16,
                        Margin = 20
                    }
                }
            });

            LblStatus.Text = "Users loaded";
        }

        private async void DeleteUser_Clicked(object sender, EventArgs e)
        {
            string userId = await DisplayPromptAsync("Delete User",
                "Enter User ID to delete:",
                "Delete",
                "Cancel",
                "",
                maxLength: 50);

            if (string.IsNullOrWhiteSpace(userId))
                return;

            bool confirm = await DisplayAlert("Confirm Deletion",
                $"Are you sure you want to delete user '{userId}'?\n\nThis action cannot be undone.",
                "Delete",
                "Cancel");

            if (confirm)
            {
                LblStatus.Text = $"Deleting user {userId}...";
                string result = await SendCommand($"DELETE_USER|{userId}");

                if (result.StartsWith("OK:"))
                {
                    await DisplayAlert("Success", result, "OK");
                    LblStatus.Text = $"Deleted: {userId}";
                }
                else
                {
                    await DisplayAlert("Error", result, "OK");
                    LblStatus.Text = result;
                }
            }
        }

        private async void MatchTemplates_Clicked(object sender, EventArgs e)
        {
            // Get template 1
            string template1 = await DisplayPromptAsync("Template 1",
                "Enter first template (Base64) or leave empty for current:",
                "Next",
                "Cancel",
                "",
                maxLength: -1);

            if (template1 == null) // User cancelled
                return;

            if (string.IsNullOrEmpty(template1))
            {
                // Get current template
                template1 = await SendCommand("GET_LAST_TEMPLATE");
                if (template1.StartsWith("ERROR"))
                {
                    await DisplayAlert("Error", template1, "OK");
                    return;
                }
            }

            // Get template 2
            string template2 = await DisplayPromptAsync("Template 2",
                "Enter second template (Base64):",
                "Match",
                "Cancel",
                "",
                maxLength: -1);

            if (string.IsNullOrWhiteSpace(template2))
                return;

            // Perform matching
            LblStatus.Text = "Matching templates...";
            string result = await SendCommand($"MATCH_TEMPLATES|{template1}|{template2}");

            await DisplayAlert("Matching Result", result, "OK");
            LblStatus.Text = "Template matching completed";
        }

        private async void GetDatabaseInfo_Clicked(object sender, EventArgs e)
        {
            string info = await SendCommand("GET_DATABASE_INFO");
            await DisplayAlert("Database Information", info, "OK");
        }
        #endregion

        #region Cleanup
        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            StopPollingPreview();
            StopAutoCapture();
            deviceMonitorCancellationTokenSource?.Cancel();
        }

        protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
        {
            base.OnNavigatedFrom(args);
            StopPollingPreview();
            StopAutoCapture();
            deviceMonitorCancellationTokenSource?.Cancel();
        }
        #endregion
    }
}