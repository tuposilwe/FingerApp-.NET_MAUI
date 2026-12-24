# Fingerprint Scanner

A Windows desktop app for the **Mantra MFS100** fingerprint scanner, built with .NET 10 MAUI. Enroll people, then identify or verify them by their fingerprint. It talks to the scanner directly and works offline, with no server needed.

![Identify page](docs/identify.png)

| Users (dark theme) | History |
|---|---|
| ![Users page in the dark theme](docs/users-dark.png) | ![History page](docs/history.png) |

*Screenshots use a simulated scanner and sample people.*

## Features

- **Identify** whose finger was scanned, or **verify** that it belongs to a chosen person
- **Hands-free mode** that keeps scanning, one person after another
- **Guided enrollment** with three scans of the same finger; a finger that is already enrolled is refused
- **Live preview** with a ring that fills as the scan quality improves
- **User list** with search by name, ID or department
- **History** of the last 2,000 events, with filters and CSV export
- **Settings** for light or dark theme, match strictness and sounds
- Connects by itself when the scanner is plugged in

## Requirements

- 64-bit Windows 10 (version 1809 or later) or Windows 11
- A Mantra MFS100 scanner with Mantra's driver installed
- To build: the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) with the MAUI Windows workload

The Mantra SDK files the app needs are in [`Sdk/`](Sdk).

## Install a release

1. Install Mantra's MFS100 driver and plug in the scanner.
2. Get `FingerprintScanner-<version>-win-x64.zip` from the [Releases page](https://github.com/tuposilwe/FingerApp-.NET_MAUI/releases). If none is listed yet, [make one yourself](#make-a-release).
3. Extract the whole zip to a folder. Don't run the app from inside the zip.
4. Run `MauiApp3.exe`.

.NET is included, so there is nothing else to install. The app isn't code-signed, so Windows may show "Windows protected your PC". If you got the zip from a source you trust, choose **More info**, then **Run anyway**.

To update, close the app, delete the old folder and extract the new zip. Enrolled people, history and settings are stored separately and are kept.

## Build and run

```powershell
dotnet workload install maui-windows
git clone https://github.com/tuposilwe/FingerApp-.NET_MAUI.git
cd FingerApp-.NET_MAUI
dotnet build MauiApp3.csproj
.\bin\Debug\net10.0-windows10.0.19041.0\win-x64\MauiApp3.exe
```

You can also open `MauiApp3.slnx` in a version of Visual Studio that supports .NET 10, with the .NET MAUI workload installed.

## Make a release

1. Raise `ApplicationDisplayVersion` (such as `1.1`) and `ApplicationVersion` (a whole number) in `MauiApp3.csproj`, then commit the change.

2. In PowerShell, from the project folder, build a self-contained copy and zip it:

   ```powershell
   $version = "1.0"   # same as ApplicationDisplayVersion
   $out = "bin\Release\FingerprintScanner"

   if (Test-Path $out) { Remove-Item $out -Recurse }
   dotnet publish MauiApp3.csproj -f net10.0-windows10.0.19041.0 -c Release --self-contained -p:WindowsAppSDKSelfContained=true -o $out
   Remove-Item "$out\*.pdb"
   Compress-Archive $out "bin\Release\FingerprintScanner-$version-win-x64.zip" -Force
   ```

3. Test the zip: extract it to another folder, run `MauiApp3.exe`, and check that it says **Scanner ready** and can enroll and identify a finger.

4. On GitHub, open **Releases → Draft a new release**, create a tag such as `v1.0`, attach the zip and publish. `bin/` is ignored by Git, so the zip is not part of the repository.

The zip contains Mantra's SDK files. Check that their license lets you distribute them before you publish it.

## Using the app

1. Plug in the scanner and wait for **Scanner ready** at the bottom left.
2. Open **Enroll**, enter a user ID, and choose **Start scanning**. Scan the same finger three times, lifting it in between.
3. Open **Identify** and choose **Scan finger**. To check one specific person instead, choose **Check a person** first.

## Data and privacy

Everything stays on the computer, in the app's data folder under `%LOCALAPPDATA%`.

| Data | Protection |
|---|---|
| Enrolled people and their fingerprint templates (`users.dat`) | Encrypted for the current Windows account |
| History (`history.dat`) | Encrypted for the current Windows account |
| Files from **Scan and save image files** (`Fingerprints` folder) | **Not encrypted** |
| Exported CSV files (Documents folder) | **Not encrypted** |

The encrypted files can't be opened from another Windows account or computer, so copying them is not a usable backup. Delete saved fingerprint files from **Settings**.

## Match strictness

The scanner SDK scores each comparison from 0 to 10,000. A scan counts as a match at or above the chosen level:

| Level | Minimum score |
|---|---|
| Standard | 1,400 |
| High | 3,000 |
| Very high | 5,000 |

These levels have not been measured against a large group of people. Test them with your own users before relying on the app for access control or other security decisions.

## Troubleshooting

| Problem | What to try |
|---|---|
| **Scanner disconnected** | Check the USB cable, and that Mantra's driver is installed |
| **Scanner not working** | Read the reason shown below it, close other programs that use the scanner, then plug it in again |
| **Unable to load DLL 'MFS100Dll.dll'** | Reinstall Mantra's driver package, or install the 64-bit Microsoft Visual C++ 2008 runtime. Keep the DLLs from `Sdk/`: the 32-bit ones that come with the driver don't work here |
| **Not clear enough** while enrolling | Clean the finger and the scanner glass, then press flat and keep still |

## Project structure

| Path | Contents |
|---|---|
| `Pages/` | Identify, Enroll, Users, History and Settings |
| `Controls/ScanView` | Live preview and quality ring |
| `Services/Mfs100Scanner.cs` | Scanner connection, capture and matching through the Mantra SDK |
| `Services/IFingerprintScanner.cs` | Interface to implement to support another scanner or a simulated one |
| `Services/` (other files) | Encrypted storage, history, settings and matching rules |
| `Resources/Styles/Theme.xaml` | Colors and styles |
| `Sdk/` | Mantra MFS100 SDK 9.0.2.5, 64-bit |

## Third-party software

The files in `Sdk/` belong to Mantra Softech and are covered by Mantra's own license terms.
