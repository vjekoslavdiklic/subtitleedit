# Transcribe or translate MKV and audio

Open **Translate → Transcribe or translate MKV and audio** in this branch. The queue works with an empty editor and leaves your open subtitle and original media in place. The stable 1.0.0 downloads predate the speech features.

## Transcribe audio files

1. Select **Add audio files** to pick one or more recordings. **Add folder** also finds supported recordings and MKVs, with optional subfolders. Adding the same path twice creates one row.
2. Choose **Transcribe only** for a transcript in the original language, or **Transcribe + translate** to get both languages. The first audio-only batch defaults to transcription. In mixed folders, **Translate subtitles** skips recordings.
3. Choose **Source language** to match the speech and select a local engine and model. Group recordings by spoken language. The queue uses the first audio stream of each recording. The audio track override applies to MKVs only.
4. For translation, select the target language and translation provider. Start with **Start queue** or **Download & start**. Transcription requires FFmpeg and a speech model. Audio-only queues skip MKVToolNix and hide the video output controls.

Supported extensions include MP3, M4A, M4B, WAV, FLAC, AAC, OGG, Opus, WMA, AIF and AIFF. The installed FFmpeg must be able to decode the recording. Use unprotected files.

For `Interview.m4a` in English, transcription writes two UTF-8 files beside the source under `English/Subtitles/`.

- `Interview.m4a.en.srt` contains numbered, timed cues.
- `Interview.m4a.en.txt` contains speech text with one cue per line.

With Croatian translation enabled, `Croatian/Subtitles/` receives both the English pair and a Croatian pair ending in `.hr.srt` and `.hr.txt`. Keeping the audio extension distinguishes `Interview.mp3` from `Interview.m4a` and `Interview.mkv`. An existing target SRT skips that recording. A different TXT at an expected path is protected. Move any existing files you want to keep before regenerating.

## Transcribe MKVs without subtitles

These tasks are available on the `feature/mkv-speech-to-text` branch. The existing 1.0.0 installer and ZIP predate this feature.

1. Open **Translate → Transcribe or translate MKV and audio** and add a folder. A file with zero embedded subtitle tracks shows **No subtitles** and its audio languages. Hover over the row’s language list for audio numbers, track names and tags.
2. Select **Transcribe only** for subtitles in the spoken language. Select **Transcribe + translate** to use an existing translation engine after speech recognition. The combined task can handle a folder containing both subtitled and unsubtitled videos. Files with any subtitle track, including image, forced or commentary tracks, never go through speech recognition. External sidecars and text burnt into the picture are outside this check.
3. Choose **Local speech engine** and **Speech model**. Whisper on the CPU with multilingual **base** is a starting point. Windows also offers Whisper cuBLAS and Vulkan. Models marked **.en** are for English. Parakeet uses the multilingual TDT 0.6B v3 models in CrispASR. These engines have different language lists. **Download & start** uses Subtitle Edit’s download dialogs for missing components. Installed models can be reused. No separate Python installation is needed.
4. Check **Source language** against the spoken audio. The list prioritizes languages found in the files. A language tag can be wrong. This is a fixed language choice for the queue, so group files by spoken language. **Auto · match language** looks for a matching dialogue track and allows a single untagged dialogue track. If the tags are wrong or there are several untagged tracks, select **Audio 1**, **Audio 2** or another position. This overrides tags across the queue. Audio numbers count only audio tracks, starting at one.
5. For **Transcribe + translate**, select the translation engine and a different target language. Speech recognition runs locally. A remote translation provider receives the subtitle text. **Transcribe only** requires no translation account, LLM or Ollama.
6. Install or configure FFmpeg for audio extraction, even if stream verification is off. Leave **Create MKV copies** enabled to add one selectable subtitle track with MKVToolNix, or disable it for SRT files only. Start the queue and review the transcript for names, silence and timing.

![Mixed folder with one file to transcribe using Parakeet and one with existing English subtitles, both going to Croatian through Local Qwen](../screenshots/mkv-queue/transcribe-translate.png)

For `Episode.mkv` with spoken English and no subtitle tracks, **Transcribe only** writes `English/Subtitles/Episode.en.srt` and optionally `English/Episode.mkv`. Choosing **Transcribe + translate** with Croatian writes both `Croatian/Subtitles/Episode.en.srt` and `Croatian/Subtitles/Episode.hr.srt`. The optional MKV copy contains the Croatian track. Original video files stay in place.

Audio extraction creates a temporary mono 16 kHz WAV, about 115 MB per hour. Pausing mid-transcription restarts that audio pass on the next run. Once transcription finishes, a temporary `*.speech.srt` checkpoint lets a later translation or mux retry reuse those cues with the same input, audio position, language, engine and model. Keep checkpoints private. They are removed after success. Turning off **Resume from checkpoints** forces a fresh pass. Existing output and SRT protections still apply.

## Translate existing subtitles

Choose **Translate subtitles**, the default task, to use the original queue.

1. Select **Add folder**. Enable **Include subfolders** first if you want to scan nested folders. You can add multiple folders. The **Subtitle languages** column lists the tracks already in each MKV. Hover over the list for track numbers and names, including SDH, forced, image and untagged tracks.
2. Select **Engine**, **Source language** and **Target language**. The source list comes from the MKV files. For example, **French · 8/10 files** means two files will be skipped. The target list comes from the selected engine. Choosing Croatian automatically fills in editable instructions for standard Croatian on advanced engines.
3. Open **Engine options** for the selected engine’s model, connection settings, prompt and advanced controls. You can leave this section closed with the default **Local Qwen** configuration.

**Local Qwen** uses Ollama on localhost, port 11434. Start Ollama and install the default model with `ollama pull qwen3.5:latest`. The queue uses `/api/chat` with a 4096-token context and thinking off. Advanced request JSON can override these defaults with `{"options":{"num_ctx":8192},"think":false}`. Choose **Ollama advanced** for a custom server. Other [Auto-translate](auto-translate.md) engines are in the same engine list. Remote providers receive subtitle text and may charge for requests.

The queue prefers full dialogue tracks over SDH. It excludes forced tracks, commentary and image subtitles from automatic selection. If tags are missing or incorrect, open **Engine options**, enter the Matroska track number in **Override track number** and choose its language in the source dropdown. The override applies to every file. Clear the track number to return to detected languages.

## Save and start

1. Choose **Create MKV copies** to add the translation as a selectable, non-default UTF-8 subtitle track. This requires MKVToolNix. Leave it off to save SRT files alone. Allow enough space for a second copy of each video.
2. **Verify streams with FFmpeg** compares SHA-256 hashes of the original stream data. Turn it off if FFmpeg is unavailable. The queue always checks original track metadata and the new track's language, title, text and cue times before publishing the MKV.
3. Click **Start queue**. Select a row and click **Open output folder** to view the results. Hover over a truncated status for the complete message.

For a file named `Episode.mkv` translated to German, the outputs beside the source are `German/Episode.mkv` and `German/Subtitles/Episode.de.srt`. For Croatian they are `Croatian/Episode.mkv` and `Croatian/Subtitles/Episode.hr.srt`. The added Croatian track is named **Hrvatski**.

## Pause, retry and review

**Pause** cancels the current request or tool. Leave **Resume from checkpoints** on and start the queue again. After restarting the app, reselect the same settings, instructions and folders. Completed batches are stored in `Subtitles/*.progress.json` until the file succeeds. These files contain translated text. Keep them private.

The queue skips existing outputs and existing target tracks. A different SRT at the expected output path blocks MKV creation to protect edits. Move it aside before restarting. A failed file leaves the original intact and the queue continues with the next file. Output checks validate the files, not translation quality. Review a sample of each translation before relying on it.

Supported text tracks include SubRip, ASS, SSA and WebVTT. The translated copy uses SRT formatting. Original styled tracks remain embedded. Image-based PGS and VobSub tracks need OCR first.

## Build and tools

Build the desktop app from the repository root with the .NET 10 SDK using `dotnet build src/ui/UI.csproj -c Release`. Run with `dotnet run --project src/ui/UI.csproj -c Release`. The standard upstream binaries do not include this fork's queue.

Install a recent MKVToolNix and FFmpeg on the executable search path, or put `mkvmerge` and `ffmpeg` in the application's `tools` directory. The queue also checks `tools/mkvtoolnix`, the standard Windows MKVToolNix installation and Subtitle Edit's configured FFmpeg location. On Windows the executables end in `.exe`. No additional tools are required for SRT-only output when using a configured translation service.
