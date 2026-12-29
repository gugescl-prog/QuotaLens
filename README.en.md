# QuotaLens

[简体中文](README.md) · [Download for Windows](https://github.com/gugescl-prog/QuotaLens/releases/latest/download/QuotaLens-Setup.exe) · [Releases and checksums](https://github.com/gugescl-prog/QuotaLens/releases)

See your remaining **five-hour and weekly quotas** and reset times at the top of the ChatGPT desktop window. QuotaLens is an independent open-source utility based on local Codex snapshots. The interface is in Simplified Chinese.

![Collapsed title bar with two quota windows](docs/titlebar.png)

Click the bar to see progress, countdowns and the snapshot time. Click again or press Esc to close. Drag the bar to move the ChatGPT window. The bar stays with ChatGPT when using another app in split screen.

![Expanded quota details with a refresh button](docs/details.png)

Both previews use synthetic data.

## Install and use

1. On Windows 10 version 1809 or later, or Windows 11 x64, run **QuotaLens-Setup.exe**. The app requires .NET Framework 4.8. Start at sign-in is selected by default. The installer is unsigned. Compare the download with `SHA256SUMS.txt` from the same release.
2. Open ChatGPT for Windows. Setup starts the title bar automatically. You can also launch **QuotaLens Title Bar** from Start. It follows the main desktop window of the ChatGPT process and shortens labels on narrow windows.
3. Launch **QuotaLens Meter** from Start for a floating view. Right-click it for seven-day usage, compact mode and exit.

## Data and privacy

Every 15 seconds the app checks local usage events in `%USERPROFILE%\.codex\sessions` or `%CODEX_HOME%\sessions` when configured. **刷新用量** reloads the local snapshot. Data over ten minutes old may be stale. After a reset the app waits for a new record.

- If data is missing, use a local Codex client that records quota events and refresh. Browser-only use may leave no local records.
- Accounts sharing a session directory may appear together. Token counts include cached input. Check the [official usage page](https://chatgpt.com/codex/settings/usage) for your account.
- The desktop app processes records locally. Calling the optional plugin returns usage summaries to the chat client. No passwords, cookies or API keys are required.

## Optional Codex plugin

The desktop bar runs independently. For chat queries and seven-day token trends, install Python 3.10+ on PATH as `python` and use a Codex CLI with local plugin support. After desktop setup run these commands in PowerShell.

```powershell
codex plugin marketplace add "$env:LOCALAPPDATA\Programs\QuotaLens\marketplace"
codex plugin add quota-lens@quotalens-local
```

Restart the client or open a new session. Select QuotaLens and ask “Show my remaining quota and reset times.” Clients supporting local plugin archives can use [quota-lens.zip](https://github.com/gugescl-prog/QuotaLens/releases/latest/download/quota-lens.zip). Desktop launch tools verify the matching EXE files. Keep the plugin and installer from the same build.

## Update or uninstall

Run the new installer to update. If you registered the CLI plugin, first remove it with the commands below and add it again after upgrading. To uninstall the desktop app, select QuotaLens under Apps in Windows Settings.

```powershell
codex plugin remove quota-lens@quotalens-local
codex plugin marketplace remove quotalens-local
```

## Build from source

Use Windows x64 with Python 3.10+, .NET Framework 4.8 and Inno Setup 6. Run `python build.py` in the repository root. For a custom compiler location, set `ISCC` to the full path to `ISCC.exe`. The installer, plugin ZIP and checksums are written to `dist`. A source checkout supports usage queries. The build embeds matching desktop executable hashes into the packaged plugin to enable its launch tools.

[MIT license](LICENSE)
