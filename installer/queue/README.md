# Windows installer for Subtitle Edit MKV Queue

[Download the Windows x64 setup program](https://github.com/vjekoslavdiklic/subtitleedit/releases/download/queue-v1.1.0/SubtitleEdit-MKV-Queue-v1.1.0-win-x64-Setup.exe) · [Release and checksums](https://github.com/vjekoslavdiklic/subtitleedit/releases/tag/queue-v1.1.0)

This per-user installer sets up the local Whisper and Qwen workflows on Windows 10 22H2 or newer. It installs in `%LOCALAPPDATA%\Programs\Subtitle Edit MKV Queue` by default, creates a Start menu entry and offers a desktop shortcut. The original Subtitle Edit installation can stay in place. Choose a separate folder for this fork.

## Before installing

Setup is an unsigned online installer. Download it from the fork’s GitHub release. Compare the output of the following command with the matching `.exe.sha256` file before launching it.

```powershell
Get-FileHash .\SubtitleEdit-MKV-Queue-v1.1.0-win-x64-Setup.exe -Algorithm SHA256
```

The **Ready to Install** page shows which dependencies were detected. For a fresh installation, budget about 11 GB of downloads and 20 GB of free space. Model sizes can change. If you prefer a different translation provider and want to skip the local model entirely, choose the [portable ZIP](https://github.com/vjekoslavdiklic/subtitleedit/releases/download/queue-v1.1.0/SubtitleEdit-MKV-Queue-v1.1.0-win-x64.zip).

## What setup checks

| Component | Detection and installation |
| --- | --- |
| Subtitle Edit MKV Queue 1.1.0 | Installs the same Windows x64 files as the portable ZIP, including .NET and the player. |
| [Whisper.cpp](https://github.com/ggml-org/whisper.cpp/releases/tag/b5907) | Refreshes the CPU and [Vulkan](https://github.com/SubtitleEdit/support-files/releases/tag/whispercpp-197) engines and Silero VAD in `SpeechToText\Cpp` and `SpeechToText\CppVulkan`. Setup checks both command-line programs. GPU acceleration needs a compatible Vulkan driver. CPU works without a GPU. |
| [Whisper Large v3 Turbo](https://huggingface.co/ggerganov/whisper.cpp/tree/5359861c739e955e79d9a303bcbc70fb988958b1) | Checks the SHA-256 of `SpeechToText\Cpp\Models\large-v3-turbo.bin` under the selected folder. Downloads the multilingual 1.62 GB model if missing or damaged. Both engines use this file. |
| [Microsoft Visual C++ x64](https://aka.ms/vc14/vc_redist.x64.exe) | Checks for the runtime DLLs including OpenMP. If needed, runs Microsoft's redistributable installer. Windows may prompt for administrator approval or a restart. |
| [MKVToolNix 104.0](https://mkvtoolnix.download/windows/releases/104.0/) | Checks for `mkvmerge.exe`. When missing, extracts the portable distribution to `tools\mkvtoolnix` under the app folder. |
| [FFmpeg 9.1](https://github.com/GyanD/codexffmpeg/releases/tag/9.1) | Checks for `ffmpeg.exe`. When missing, installs FFmpeg from the Windows essentials build in `tools` with its license. |
| [Ollama for Windows](https://github.com/ollama/ollama/releases/tag/v0.40.26) | Checks the local API, per-user registration, default directories and PATH. If missing, runs the upstream per-user installer silently. Starts local Ollama if needed. |
| [Qwen 3.5](https://ollama.com/library/qwen3.5) | Checks the [model list](https://docs.ollama.com/api/tags) on `127.0.0.1:11434`. Requests [a streamed pull](https://docs.ollama.com/api/pull) only if the `qwen3.5:latest` tag is missing. Checks the list again after the pull. Other Qwen tags stay in place. |

## Using Whisper

Close any running copy before upgrading. Keep the existing per-user install location. From **Translate → Transcribe or translate MKV and audio**, add recordings or a folder and select **Transcribe only** or **Transcribe + translate**. Match the source language to the audio. Choose **Whisper · CPU** or **Whisper · Vulkan**, then **large-v3-turbo** and **Start queue**. No Python or CUDA toolkit is required. Additional models, cuBLAS and Parakeet are optional downloads from the app. See the [queue guide](../../docs/features/translate-mkv-folders.md).

## Component checks

The media tool search covers the app folder, its `tools` and `tools\mkvtoolnix` subfolders, the standard 64-bit MKVToolNix installation and absolute drive paths on PATH. If you installed tools in a custom folder, add that folder to PATH before starting Setup to reuse them. Setup verifies that both commands run. Private media tools are available to the queue without changing the system PATH.

The app and dependency packages have fixed SHA-256 hashes in [QueueSetup.iss](QueueSetup.iss). Setup checks them before extraction or execution. Ollama handles model verification and storage. Setup reuses an existing Ollama installation and Qwen model. If your Ollama version cannot run Qwen 3.5, update Ollama and rerun Setup.

## Retry or uninstall

- A failed download or model check stops setup with an error. Check disk space, connectivity and local port 11434, then retry. If installation was interrupted, an installed copy of Ollama may already be available.
- Setup accepts **matching** packages next to the installer. Supported filenames are `SubtitleEdit-MKV-Queue-v1.1.0-win-x64.zip`, `mkvtoolnix-64-bit-104.0.7z`, `ffmpeg-9.1-essentials_build.zip`, `OllamaSetup.exe`, `VC_redist.x64.exe`, `whisper-blas-bin-x64.zip`, `whisper-vulkan-x64.zip`, `ggml-silero-v6.2.0.zip` and `ggml-large-v3-turbo.bin`. Files must match the pinned hashes. Missing Qwen weights still require a network connection.
- Uninstall **Subtitle Edit MKV Queue** through Windows Settings. The uninstaller removes the app, shortcuts and its private media tools, including Whisper files it installed. Shared Visual C++ runtimes, Ollama, Qwen models, existing external tools and media are left in place.

## Build and test

Install Inno Setup 6.7.4 on Windows x64. The build uses the Windows .NET Framework compiler. Run from the repository root.

```powershell
.\installer\queue\Build-Installer.ps1
python .\installer\queue\test_model.py -v
```

Pass `-Iscc` for a custom compiler path or `-OutputDirectory` for a different staging folder. The default `installer\queue\bin` output contains the setup program, its checksum and a build-time helper. Distribute the setup program, portable ZIP and both checksums together on the GitHub release. The Python tests compile a temporary helper that talks to an isolated loopback server and exercise the missing, installed, interrupted and failed model cases.

The installer references the existing portable release. For another version, update the release URL, filenames and hashes and test the installer against those exact packages. The ZIP must keep its top-level directory.
