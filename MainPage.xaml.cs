using MANTRA;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Maui.Controls;
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using SDImageFormat = System.Drawing.Imaging.ImageFormat;

namespace MauiApp3
{

    public partial class MainPage : ContentPage
    {
        private MFS100 mfs100;
        private bool isInitialized = false;
        private string savePath = Path.Combine(FileSystem.AppDataDirectory, "Fingerprints");

        public MainPage()
        {
            InitializeComponent();

            if (!Directory.Exists(savePath))
                Directory.CreateDirectory(savePath);

            mfs100 = new MFS100("");

            // Attach event listeners
            mfs100.OnMFS100Attached += OnAttached;
            mfs100.OnMFS100Detached += OnDetached;
            mfs100.OnPreview += OnPreview;
            mfs100.OnCaptureCompleted += OnCaptureCompleted;

            LblStatus.Text = "Waiting for device...";
        }

        // Device Plugged In
        private void OnAttached()
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                LblStatus.Text = "Device Attached!";
            });
        }

        // Device Unplugged
        private void OnDetached()
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                LblStatus.Text = "Device Disconnected!";
                isInitialized = false;
                BtnStart.IsEnabled = false;
                BtnStop.IsEnabled = false;
                BtnUninit.IsEnabled = false;
            });
        }

        // Initialize Button
        private void Init_Clicked(object sender, EventArgs e)
        {
            int ret = mfs100.Init();

            if (ret != 0)
            {
                LblStatus.Text = "Init Error: " + mfs100.GetErrorMsg(ret);
                return;
            }

            isInitialized = true;
            BtnStart.IsEnabled = true;
            BtnStop.IsEnabled = true;
            BtnUninit.IsEnabled = true;

            var info = mfs100.GetDeviceInfo();
            LblStatus.Text = $"Initialized (Serial: {info.SerialNo})";
        }

        // Start Capture Button
        private void Start_Clicked(object sender, EventArgs e)
        {
            if (!isInitialized)
            {
                LblStatus.Text = "Not initialized.";
                return;
            }

            int ret = mfs100.StartCapture(60, 15000, true);
            if (ret != 0)
                LblStatus.Text = "Start Error: " + mfs100.GetErrorMsg(ret);
            else
                LblStatus.Text = "Place finger on scanner...";
        }

        // Stop Capture Button
        private void Stop_Clicked(object sender, EventArgs e)
        {
            int ret = mfs100.StopCapture();
            LblStatus.Text = ret == 0 ? "Capture Stopped" : "Stop Error: " + mfs100.GetErrorMsg(ret);
        }

        // Uninitialize
        private void Uninit_Clicked(object sender, EventArgs e)
        {
            mfs100.Uninit();
            isInitialized = false;

            BtnStart.IsEnabled = false;
            BtnStop.IsEnabled = false;
            BtnUninit.IsEnabled = false;

            LblStatus.Text = "Device Uninitialized";
        }

        // LIVE PREVIEW — MAUI IMAGE
        private void OnPreview(FingerData data)
        {
            if (data?.FingerImage == null)
                return;

            try
            {
                using var ms = new MemoryStream();
                data.FingerImage.Save(ms, SDImageFormat.Bmp);
                ms.Position = 0;

                MainThread.BeginInvokeOnMainThread(() =>
                {
                    LblQuality.Text = $"Quality: {data.Quality}";
                    ImgPreview.Source = ImageSource.FromStream(() => new MemoryStream(ms.ToArray()));
                });
            }
            catch { }
        }

        // Capture Completed
        private void OnCaptureCompleted(bool status, int err, string msg, FingerData data)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (!status)
                {
                    LblStatus.Text = $"Capture Failed: {msg}";
                    return;
                }

                LblStatus.Text = "Fingerprint Captured!";
            });

            // Save files
            try
            {
                string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");

                File.WriteAllBytes(Path.Combine(savePath, $"ISO_{ts}.iso"), data.ISOTemplate);
                File.WriteAllBytes(Path.Combine(savePath, $"ANSI_{ts}.ansi"), data.ANSITemplate);
                File.WriteAllBytes(Path.Combine(savePath, $"WSQ_{ts}.wsq"), data.WSQImage);

                string imgPath = Path.Combine(savePath, $"IMG_{ts}.bmp");
                data.FingerImage.Save(imgPath, SDImageFormat.Bmp);
            }
            catch (Exception ex)
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    LblStatus.Text = "Save Error: " + ex.Message;
                });
            }
        }
    }
}
