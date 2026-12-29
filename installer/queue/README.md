# Windows installer for Subtitle Edit MKV Queue

[Download the Windows x64 setup program](https://github.com/vjekoslavdiklic/subtitleedit/releases/download/queue-v1.0.0/SubtitleEdit-MKV-Queue-v1.0.0-win-x64-Setup.exe) · [Release and checksums](https://github.com/vjekoslavdiklic/subtitleedit/releases/tag/queue-v1.0.0)

This per-user installer sets up the local Qwen workflow on Windows 10 22H2 or newer. It installs in `%LOCALAPPDATA%\Programs\Subtitle Edit MKV Queue` by default, creates a Start menu entry and offers a desktop shortcut. The original Subtitle Edit installation can stay in place. Choose a separate folder for this fork.

## Before installing

Setup is an unsigned online installer. Download it from the fork’s GitHub release. Compare the output of the following command with the matching `.exe.sha256` file before launching it.

```powershell
Get-FileHash .\SubtitleEdit-MKV-Queue-v1.0.0-win-x64-Setup.exe -Algorithm SHA256
```

The **Ready to Install** page shows which dependencies were detected. For a fresh installation, budget about 9 GB of downloads and 16 GB of free space. Model sizes can change. If you prefer a different translation provider and want to skip the local model entirely, choose the [portable ZIP](https://github.com/vjekoslavdiklic/subtitleedit/releases/download/queue-v1.0.0/SubtitleEdit-MKV-Queue-v1.0.0-win-x64.zip).

## What setup checks

| Component | Detection and installation |
| --- | --- |
| Subtitle Edit MKV Queue 1.0.0 | Installs the same Windows x64 files as the portable ZIP, including .NET and the player. |
| [MKVToolNix 104.0](https://mkvtoolnix.download/windows/releases/104.0/) | Checks for `mkvmerge.exe`. When missing, extracts the portable distribution to `tools\mkvtoolnix` under the app folder. |
| [FFmpeg 9.1](https://github.com/GyanD/codexffmpeg/releases/tag/9.1) | Checks for `ffmpeg.exe`. When missing, installs FFmpeg from the Windows essentials build in `tools` with its license. |
| [Ollama for Windows](https://github.com/ollama/ollama/releases/tag/v0.40.26) | Checks the local API, per-user registration, default directories and PATH. If missing, runs the upstream per-user installer silently. Starts local Ollama if needed. |
| [Qwen 3.5](https://ollama.com/library/qwen3.5) | Checks the [model list](https://docs.ollama.com/api/tags) on `127.0.0.1:11434`. Requests [a streamed pull](https://docs.ollama.com/api/pull) only if the `qwen3.5:latest` tag is missing. Checks the list again after the pull. Other Qwen tags stay in place. |

The media tool search covers the app folder, its `tools` and `tools\mkvtoolnix` subfolders, the standard 64-bit MKVToolNix installation and absolute drive paths on PATH. If you installed tools in a custom folder, add that folder to PATH before starting Setup to reuse them. Setup verifies that both commands run. Private media tools are available to the queue without changing the system PATH.

The app and dependency packages have fixed SHA-256 hashes in [QueueSetup.iss](QueueSetup.iss). Setup checks them before extraction or execution. Ollama handles model verification and storage. Existing installations and the model are reused without a forced upgrade. If your Ollama version cannot run Qwen 3.5, update Ollama and rerun Setup.

## Retry or uninstall

- A failed download or model check stops setup with an error. Check disk space, connectivity and local port 11434, then retry. If installation was interrupted, an installed copy of Ollama may already be available.
- Setup accepts **matching** packages next to the installer. Supported filenames are `SubtitleEdit-MKV-Queue-v1.0.0-win-x64.zip`, `mkvtoolnix-64-bit-104.0.7z`, `ffmpeg-9.1-essentials_build.zip` and `OllamaSetup.exe`. Files must match the pinned hashes. A missing model still requires a network connection.
- Uninstall **Subtitle Edit MKV Queue** through Windows Settings. The uninstaller removes the app, shortcuts and its private media tools. Shared Ollama, models, existing tools and translated videos are left in place.

## Build and test

Install Inno Setup 6.7.4 on Windows x64. The build uses the Windows .NET Framework compiler. Run from the repository root.

```powershell
.\installer\queue\Build-Installer.ps1
python .\installer\queue\test_model.py -v
```

Pass `-Iscc` for a custom compiler path or `-OutputDirectory` for a different staging folder. The default `installer\queue\bin` output contains the setup program, its checksum and a build-time helper. Only the setup program and checksum need to be distributed. The Python tests compile a temporary helper that talks to an isolated loopback server and exercise the missing, installed, interrupted and failed model cases.

The installer references the existing portable release. For another version, update the release URL, filenames and hashes and test the installer against those exact packages. The ZIP must keep its top-level directory.
