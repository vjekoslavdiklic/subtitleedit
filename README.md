# Subtitle Edit · Audio and MKV transcription and translation

**Version 1.1.0** · [Download the Windows x64 installer](https://github.com/vjekoslavdiklic/subtitleedit/releases/download/queue-v1.1.0/SubtitleEdit-MKV-Queue-v1.1.0-win-x64-Setup.exe) to set up Whisper Large v3 Turbo and Local Qwen. Open **Translate → Transcribe or translate MKV and audio** to process recordings and videos together.

| Task | Audio file | MKV without subtitles | MKV with subtitles |
| --- | --- | --- | --- |
| Translate subtitles | Skip | Skip | Translate an eligible text track |
| Transcribe only | Save SRT and TXT | Generate a timed SRT in the spoken language | Skip |
| Transcribe + translate | Save SRT and TXT in both languages | Generate the source SRT, then translate it | Translate an eligible text track |

**MP3 and M4A** · Choose **Add audio files** or **Add folder**, select the spoken language and click **Start queue**. The first audio-only selection opens **Transcribe only**. A recording called `Interview.m4a` with spoken English produces `English/Subtitles/Interview.m4a.en.srt` and `English/Subtitles/Interview.m4a.en.txt`. [Audio guide and supported formats](docs/features/translate-mkv-folders.md#transcribe-audio-files)

![Whisper queue with two M4A recordings and one MP3 ready for transcription](docs/screenshots/mkv-queue/audio-files.png)

Select **Add folder**, choose a **Task** and confirm the **Source language** spoken in the video. Pick **Whisper** or **Parakeet** and a model. **Download & start** retrieves missing speech components. FFmpeg extracts audio locally. For transcription alone you can leave Ollama closed. For translations, choose a target language and any supported translation engine, including Local Qwen.

[Audio selection, model setup and output examples](docs/features/translate-mkv-folders.md#transcribe-mkvs-without-subtitles)

## Windows release · MKV and audio queue 1.1.0

Translate the embedded subtitles in a folder of MKV files from one window. Pick a source language found in the files, choose a target language and save either SRT files or new MKV copies with a selectable subtitle track. **The original videos stay in place.**

[**Windows x64 installer**](https://github.com/vjekoslavdiklic/subtitleedit/releases/download/queue-v1.1.0/SubtitleEdit-MKV-Queue-v1.1.0-win-x64-Setup.exe) · [Portable ZIP](https://github.com/vjekoslavdiklic/subtitleedit/releases/download/queue-v1.1.0/SubtitleEdit-MKV-Queue-v1.1.0-win-x64.zip) · [Release notes and SHA-256](https://github.com/vjekoslavdiklic/subtitleedit/releases/tag/queue-v1.1.0) · [Queue guide](docs/features/translate-mkv-folders.md)

This is an independent fork of [Subtitle Edit](https://github.com/SubtitleEdit/subtitleedit). **1.1.0** is the version of this fork’s queue release. The standard Subtitle Edit downloads follow the upstream project’s release schedule. Use the build linked above to get **Translate → Transcribe or translate MKV and audio**.

![The MKV queue with six example files, per-file languages, Local Qwen and English to Croatian selected](docs/screenshots/mkv-queue/queue-languages.png)

*The queue found English dialogue in five of six example files. Each row shows all subtitle languages already present. Hover over the language list to see track numbers, names and types.*

## Get started on Windows

1. Download **Windows x64 installer** and run `SubtitleEdit-MKV-Queue-v1.1.0-win-x64-Setup.exe` on Windows 10 22H2 or newer. The installer is unsigned. Compare its SHA-256 with the checksum on the release page before running it.
2. Review the dependency list and click **Install**. Setup installs Whisper for CPU and Vulkan with the multilingual **large-v3-turbo** model. It checks the Visual C++ runtime, MKVToolNix, FFmpeg and Ollama, installs missing components and pulls `qwen3.5:latest` if it is absent. A fresh setup can download about **11 GB**. Allow **20 GB free** and additional space for video copies. [How setup detects tools and handles removal](installer/queue/README.md)
3. Open **Subtitle Edit MKV Queue** from the Start menu and choose **Translate → Transcribe or translate MKV and audio**. You can start with an empty editor.
4. Enable **Include subfolders** if needed, then select **Add folder**. Repeat to combine folders. Use **Remove** or **Clear** to change the queue.
5. Select **Task** and **Source language**. For transcription, choose **Whisper · CPU** or **Whisper · Vulkan** with **large-v3-turbo**. For translation, choose **Engine** and **Target language**. Review the file counts and click **Start queue**.

### Portable ZIP and manual setup

If you prefer to manage dependencies yourself, extract the portable ZIP and keep the DLLs beside `SubtitleEdit.exe`. Both versions include the .NET runtime and the video player library. The following table applies to the portable ZIP.

| What you want to do | What you need |
| --- | --- |
| Transcribe locally | Install FFmpeg. Use **Download & start** to fetch your selected speech engine and model. |
| Translate locally with **Local Qwen** | Install [Ollama](https://ollama.com/download/windows), start it and run `ollama pull qwen3.5:latest` once. The model download is separate. |
| Use a different provider | Select it in **Engine** and configure its model, URL or credentials under **Engine options**. |
| Save SRT files only | Turn off **Create MKV copies**. A configured translation engine is sufficient. |
| Add a track to a new MKV | Install [MKVToolNix](https://mkvtoolnix.download/downloads.html) for `mkvmerge.exe`. Allow enough free space for the new videos. |
| Compare the original streams | Install [FFmpeg](https://ffmpeg.org/download.html) for `ffmpeg.exe`. **Verify streams with FFmpeg** is on by default. You can disable this extra check. |

The queue checks Subtitle Edit’s configured FFmpeg location, the app directory, `tools`, `tools/mkvtoolnix`, the standard Windows MKVToolNix installation and the executable search path. For a portable setup, create a `tools` folder next to `SubtitleEdit.exe` and put the tools and any required runtime files there.

## What changed from upstream

The fork starts at [Subtitle Edit commit 3f855fb](https://github.com/SubtitleEdit/subtitleedit/tree/3f855fbd88ce2777c33a599286e32da5d80cb5c6). It retains the subtitle editor, existing Auto-translate dialog and Batch Convert. The changes add a dedicated workflow for transcribing audio, subtitling videos and translating embedded MKV tracks across multiple files.

| Area | Changes in this fork |
| --- | --- |
| Main window | **Transcribe or translate MKV and audio** opens a separate queue without replacing the subtitle being edited. The command appears in the desktop Translate menu and native macOS menu. |
| Speech recognition | Use Whisper or Parakeet on local audio files and MKVs without subtitles. Optionally translate the transcript. Audio files produce timed SRT and plain TXT. |
| Folder scanning | Add multiple directories, optionally recurse and deduplicate paths. The scanner skips partial MKVs, hidden and system entries, reparse points and nested folders named for the current output language. |
| Track inventory | Read the MKV headers before translation. Show each file’s languages, including untagged, forced, commentary and image tracks. Read Matroska IETF language tags as well as older three-letter codes to distinguish regional and script variants. |
| Language selection | The source dropdown counts files containing each eligible language, once per file even if there are multiple tracks. The target dropdown follows the active engine. A missing source is visible before starting. |
| Translation | One engine dropdown includes **Local Qwen** and the existing Auto-translate providers. The queue reuses their settings, batching, retries, formatting and optional dictionary replacements. A batch that returns no progress stops with an error. |
| Local inference | A native Ollama streaming client supports structured JSON responses, a bounded context and configurable thinking. Local Qwen uses its own local endpoint and preserves the separate Ollama advanced URL and key. |
| Recovery | Process one file at a time with cue progress, pause, checkpoints, retry messages and separate completed, skipped and failed counts. A failed file does not prevent later files from running. |
| Output | Write UTF-8 SRT files. Optionally add a non-default, non-forced subtitle track to a temporary MKV, verify it, then move it to the final name. Keep the original file and its existing tracks. |

[Compare the source changes](https://github.com/vjekoslavdiklic/subtitleedit/compare/3f855fbd88ce2777c33a599286e32da5d80cb5c6...queue-v1.1.0) · [Original README](https://github.com/SubtitleEdit/subtitleedit/blob/3f855fbd88ce2777c33a599286e32da5d80cb5c6/README.md)

## Choose an engine and language pair

**Local Qwen** is selected when the queue opens. The source and target can be any distinct languages that the engine supports and the queue can map to language tags. English to Croatian is one example. You can also use engines such as ChatGPT, OpenAI-compatible servers, Gemini, Anthropic, DeepSeek, Groq, OpenRouter, LM Studio, llama.cpp, DeepL or the other providers available in [Auto-translate](docs/features/auto-translate.md).

![Expanded engine options showing the Qwen model, advanced settings, dictionary switch, track override and Croatian instructions](docs/screenshots/mkv-queue/queue-options.png)

**Engine options** opens when you switch engines and can be collapsed again. The controls depend on the provider. Advanced engines support batch size, context, glossary, prompt and sampling settings. Extra instructions are kept separately by target language while the queue is open.

- **Local Qwen** starts with `qwen3.5:latest` on `http://localhost:11434/api/chat`. The defaults are a 4,096-token context and thinking off. To change them, use the advanced request JSON field, for example `{"options":{"num_ctx":8192},"think":false}`.
- **Ollama advanced** is the choice for a custom server, URL or API key. Other engines retain their own configuration.
- **Croatian** loads an editable prompt on advanced engines that asks for standard Croatian, Latin script, ijekavian forms and natural dialogue. Switching targets removes those instructions from the active prompt. Review the translation for names, tone and terminology.

### How the queue picks a track

Automatic selection considers tagged SubRip, ASS, SSA and WebVTT text tracks. It filters out forced, signs-only and commentary tracks, drops very short candidates and prefers dialogue over SDH or closed captions when possible. Original styled tracks remain in the MKV. The added translation uses SRT formatting.

For missing or incorrect tags, enter the **Matroska track number** under **Engine options → Override track number**, then select the actual source language. Use the number shown in the row tooltip. The override applies to every file, so group files with matching track layouts together. Clear the number to restore automatic detection. Image subtitles such as PGS and VobSub need OCR first.

## Results and verification

![Results after processing six sample files, with four completed and two skipped for different reasons](docs/screenshots/mkv-queue/queue-results.png)

*The sample run translated four MKVs. The fourth file had no matching English dialogue track. The fifth already had a Croatian subtitle track. Both were skipped.*

Select a file and click **Open output folder**. Each source directory gets its own destination named after the target language. For example, translating the first sample to Croatian produces the following layout.

```text
Field Notes/
├── 01 - The Station.mkv
└── Croatian/
    ├── 01 - The Station.mkv
    └── Subtitles/
        └── 01 - The Station.hr.srt
```

The new MKV contains a selectable **Hrvatski** track. For German, the folder is `German`, the track is **Deutsch** and the SRT ends in `.de.srt`.

Before publishing an MKV, the queue checks the original tracks’ order, codecs, language, names and default/forced flags. It then verifies the added track’s metadata, cue count, timestamps and text. With FFmpeg enabled, it also compares SHA-256 digests of the original stream data before and after remuxing. The container itself changes when a track is added. These checks cover file integrity. Translation quality still needs human review.

### Pause, skip and recover

| What you see | What to do |
| --- | --- |
| **Paused** | Leave **Resume from checkpoints** on and select **Start queue** again. After reopening the app, add the same folders and restore the same language pair, model, options and instructions. |
| **Source missing** | Inspect the language column and track details. Choose a different source or group files with matching tracks. |
| **Skipped · target track exists** | The input already contains a subtitle track tagged with the target language. No new track is added. |
| **Skipped · output exists** | The destination MKV or SRT-only output already exists. Move it elsewhere if you intend to regenerate it. |
| **A different SRT exists** | Move the existing sidecar somewhere safe before retrying. The queue protects manual edits. |
| **Failed** | Hover over the row to read the error. Check disk space, tool locations and provider settings. Correct the problem and start again. |

Checkpoints store completed translations in `Subtitles/*.progress.json` until a file succeeds. They are keyed to the source file, selected track, cue contents and translation configuration. Turning off resume ignores a previous checkpoint. A failed remux can leave a completed SRT beside the checkpoint.

**Privacy**

Local Qwen sends requests to Ollama on this computer. Remote engines receive subtitle text and any context or prompts supplied to them, and may bill for requests. Keep settings, SRTs and checkpoint files private. The screenshots use generated demonstration files.

## Build and test

Use the .NET 10 SDK from the repository root.

```sh
dotnet build src/ui/UI.csproj -c Release
dotnet run --project src/ui/UI.csproj -c Release
dotnet test tests/UI/UITests.csproj -c Release --filter "FullyQualifiedName~MkvFolder|FullyQualifiedName~AutoTranslate"
```

The published package targets Windows x64. The queue uses the cross-platform Avalonia desktop UI. Other platforms have not been validated for this release.

| Implementation | Responsibility |
| --- | --- |
| [Queue window](src/ui/Features/Translate/MkvFolderWindow.cs) | Folder selection, language counts, settings, per-file status and pause controls |
| [Translation integration](src/ui/Features/Translate/AutoTranslateViewModel.Folders.cs) | Engine selection, validation, dictionary and shared translation loop |
| [MKV job](src/ui/Features/Translate/MkvFolderJob.cs) | Scanning, track choice, extraction, checkpoints, output and verification |
| [Matroska reader](src/libse/ContainerFormats/Matroska/MatroskaFile.cs) | IETF language metadata |
| [Advanced translation client](src/libuilogic/Translate/LlamaCppAdvanced/LlamaCppAdvancedClient.cs) | Native Ollama requests, streaming replies and structured output |
| [Regression tests](tests/UI/Features/Translate/MkvFolderTests.cs) | Language mapping, dropdowns, track selection, resume, overwrite protection and FFmpeg formats |

## Credits and license

Based on [Subtitle Edit](https://github.com/SubtitleEdit/subtitleedit) by Nikolaj Olsson and contributors. The [MIT license](LICENSE) is preserved. Third-party components retain their own licenses.

[Upstream documentation and FAQ](https://subtitleedit.github.io/subtitleedit/) · [Support the original project](https://github.com/sponsors/niksedk)
