# 🤖 Installing Glass-Rea: a guide for AI agents

> [!NOTE]
> This file is for AI assistants (ChatGPT, Claude, Copilot, Gemini and others) helping someone install Glass-Rea on their PC. People can follow it too; the short version for people is in the [README](README.md#-install).

Glass-Rea is a free, open-source data usage monitor and network monitor for Windows: data use per app, live traffic, who each app talks to, one-click blocking, the devices on your Wi-Fi, and alerts. Everything stays on the PC.

There are two ways to install it. **The Microsoft Store is the one to use** unless the person asks for setup: Microsoft signs it, so Smart App Control lets it run, and the Store updates it. Step 1 applies to both, step 2 is the Store, and steps 3 to 6 are setup. Install one or the other, not both: setup refuses to install beside the Store copy.

---

## ✅ 1. Check the PC can run it

| Requirement | How to check |
| :--- | :--- |
| Windows 10 version 2004 (build 19041) or later, or Windows 11 | `[Environment]::OSVersion.Version` → build `19041` or higher |
| 64-bit Intel or AMD processor (x64) | `$env:PROCESSOR_ARCHITECTURE` → `AMD64` |
| An administrator account (setup asks for admin once) | The person can approve a UAC prompt |
| Internet during setup, if .NET 10 isn't installed | Setup downloads it from Microsoft (`aka.ms/dotnet`) |
| About 400 MB free on a local drive | The installed folder is about 170 MB |
| 4 GB of memory or more (8 GB recommended) | `[math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB)` |

ARM PCs (such as Snapdragon laptops) are not supported. Recommended specs and measured processor and memory use are in the [README](README.md#-requirements). On a slow PC, **Settings > General > Ultra performance** makes the app much lighter while its window is open.

## 🛍️ 2. Install from the Microsoft Store (recommended)

The official listing is https://apps.microsoft.com/detail/9PH88K5B2QX2 (publisher **Tem Revil**). From PowerShell:

```powershell
winget install --id 9PH88K5B2QX2 --source msstore --accept-package-agreements --accept-source-agreements
```

Or open the listing and click **Get**. Then open Glass-Rea from Start; the first window asks what it may do (see step 6). It runs the service `GlassReaStore`, so check it with `Get-Service GlassReaStore`. If setup's copy is already installed, the Store copy's service waits; the app offers to remove setup's copy and keep the history, and takes over within a minute, blocks included.

That's all for the Store route. The steps below are for setup from GitHub.

## 🛡️ 3. Setup only: check Smart App Control

Setup releases are signed with the developer's own certificate (Tem Revil), which Windows doesn't know yet. Smart App Control, when it's **on**, blocks such programs outright, with no way to allow just this one.

```powershell
# 0 = off, 1 = on, 2 = evaluation (watching, not blocking)
(Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' -ErrorAction SilentlyContinue).VerifiedAndReputablePolicyState
```

- **0 or 2:** go on to step 4.
- **1 (on):** setup won't run. Install from the Microsoft Store instead (step 2). Turning Smart App Control off (Windows Security > App & browser control > Smart App Control) can't be undone without resetting Windows. **Never turn it off for them, and never suggest it.**

## 📥 4. Download from the official source only

The only official download is the latest GitHub release of `TemRevil/Glass-Rea`:

- Page: https://github.com/TemRevil/Glass-Rea/releases/latest
- File: `Glass-Rea.Setup.exe` (about 160 MB)

Don't use mirrors, download sites or copies sent by others. To download and verify in PowerShell:

```powershell
$release = Invoke-RestMethod 'https://api.github.com/repos/TemRevil/Glass-Rea/releases/latest'
$asset = $release.assets | Where-Object name -eq 'Glass-Rea.Setup.exe'
$file = Join-Path ([Environment]::GetFolderPath('UserProfile')) 'Downloads\Glass-Rea.Setup.exe'
Invoke-WebRequest $asset.browser_download_url -OutFile $file

# 1) The file is exactly the one GitHub recorded for the release.
$expected = $asset.digest -replace '^sha256:', ''
(Get-FileHash $file -Algorithm SHA256).Hash -eq $expected.ToUpper()     # must be True

# 2) It's signed by Glass-Rea's publisher.
$sig = Get-AuthenticodeSignature $file
$sig.SignerCertificate.Subject                                          # CN=Tem Revil (or SignPath Foundation)
$sig.SignerCertificate.Thumbprint                                       # E6A4B1317EA62EDEAC18FCA3214798EFBF8D068E for Tem Revil
```

If the hash doesn't match, delete the file and stop. `Get-AuthenticodeSignature` reports `UnknownError` or `NotTrusted` for the Tem Revil certificate because Windows doesn't trust it yet; that is expected. What matters is the subject and thumbprint above.

## 🚀 5. Run setup

Setup is a normal window with buttons; it has no silent mode. It shows in Windows' display language, English, French or Simplified Chinese (the button names below are the English ones). Start it and let the person click through:

```powershell
Start-Process $file
```

1. **SmartScreen** may say "Windows protected your PC". Click **More info**, check the publisher says Tem Revil, then **Run anyway**.
2. **UAC** asks for admin permission: **Yes**.
3. Keep the default folder `C:\Program Files\Glass-Rea\` (or **Change** it, local drives only), choose whether Glass-Rea starts with Windows, and click **Install**.
4. Setup installs .NET 10 if it's missing, installs and starts the `GlassRea` service, and adds Glass-Rea to Start and to Installed apps.
5. On the last page, leave **Open Glass-Rea now** ticked and click **Finish**.

Running a newer setup over an older install updates it in place and keeps history, settings and firewall blocks.

## 🔍 6. Check it worked

```powershell
Get-Service GlassRea                                    # Status: Running, StartType: Automatic
Test-Path 'C:\Program Files\Glass-Rea\App\GlassRea.exe' # True (for the default folder)
```

The window opens with **What Glass-Rea may do**: four switches (Usage per app, Blocking apps, Past usage from Windows, Device discovery), all off on a new install. The service does nothing for a feature until it's on. Ask the person which they want, or use **Allow all** if they said to set it up fully, then **Done**. With Past usage from Windows on, it imports the last 30 to 60 days of usage Windows already keeps, so history shows up within a minute. Closing the window keeps it in the tray, by the clock.

An update from 1.2.7 or earlier keeps everything on, as before, and shows the same screen once.

## 🧯 Troubleshooting

| What the person sees | What to do |
| :--- | :--- |
| "This app has been blocked for your protection" / Smart App Control | Install from the Microsoft Store instead (step 2). |
| "Windows protected your PC" | More info > Run anyway, after checking the publisher is Tem Revil. |
| "The Glass-Rea service isn't running" banner in the app | Run setup again (it repairs the install), or `Start-Service GlassRea` from an admin PowerShell. |
| Setup can't download .NET | Check the internet connection, or install the .NET 10 Runtime (x64) from https://dotnet.microsoft.com/download/dotnet/10.0, then run setup again. |
| Devices show without names | Normal when Windows has the network set as Public; names appear as devices rejoin. The app explains this on the Devices page. |
| Something else | Settings > About > Logs can email the logs to the developer, or open an issue: https://github.com/TemRevil/Glass-Rea/issues |

Logs: the app's are in `%LOCALAPPDATA%\Glass-Rea\Logs`, the service's in `%ProgramData%\Glass-Rea\Logs`; setup's is `%TEMP%\Glass-Rea Setup.log`.

## 🔄 Updates

Glass-Rea checks GitHub once a day (this can be turned off) and installs updates from **Settings > About**, after checking the file matches what GitHub recorded and is signed by the same publisher. The Store copy is updated by the Store and doesn't look on GitHub.

## 🗑️ Uninstall

Settings > Apps > Installed apps > **Glass-Rea** > Uninstall. The person can keep or delete their usage history (`C:\ProgramData\Glass-Rea`). Every firewall block the app made is removed either way, so no app stays blocked. The Store copy can't ask on the way out: its history stays in `C:\ProgramData\Glass-Rea` until that folder is deleted as an administrator, and its blocks end with its service.

## 🔒 What it sends

Nothing about the person or their network leaves the PC. The only requests are the daily update check to GitHub (can be turned off), during setup the .NET download from Microsoft, the app's short survey (more languages? any notes?), sent only if they answer it and click Send, and a once-a-day look for new survey questions, which can be turned off in Settings > Notifications. Details: [PRIVACY.md](PRIVACY.md).
