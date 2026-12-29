# Translate MKV folders

Open **Translate → Translate MKV folders** in this fork. You can start with an empty editor. The queue reads embedded text subtitles and processes files one at a time. Your open subtitle and original MKV files stay in place.

## Choose a translation engine

Use the engine, **From** and **To** selectors from [Auto-translate](auto-translate.md). Choose a specific source language so the queue can find the right track. Each engine supplies its own language list and settings. The gear opens translation settings. Engines that support advanced batch translation also offer **Advanced** and a field for extra instructions for the current target language.

- **Local Qwen 3.5** keeps your language pair when the model supports it. Start Ollama and install the model with `ollama pull qwen3.5:latest` before using this shortcut.
- **Qwen · English → Croatian** also selects English and Croatian and fills in an editable standard Croatian prompt. Switching targets switches the extra instructions, too.
- To use a different model or service, choose it in the engine toolbar and check the URL, model and credentials. A remote provider receives the subtitle text and may charge for requests.

The two local presets use Ollama on localhost, port 11434. With the preset model, default endpoint and no API key, the queue sends requests to `/api/chat` with a 4096-token context and thinking off. Advanced request JSON can override these defaults with `{"options":{"num_ctx":8192},"think":false}`. Changing the endpoint, model or key uses the regular Ollama advanced endpoint.

## Add files and start

1. Choose **Include subfolders** if needed, then **Add folder**. Repeat to combine folders in one queue. Remove any files you want to exclude.
2. Leave **Source track** blank for automatic selection. It looks for a full dialogue track, preferring regular subtitles over SDH. It ignores forced tracks, commentary and signs-only labels. For a missing or incorrect language tag, enter the Matroska track number. This overrides automatic selection for every file in the queue. Use the track number, which starts at 1 in most files, rather than the zero-based mkvmerge ID.
3. Choose **Create MKV copies** to add the translation as a selectable, non-default UTF-8 subtitle track. This requires MKVToolNix. Leave it off to save SRT files alone. Allow enough space for a second copy of each video.
4. **Verify streams with FFmpeg** compares SHA-256 hashes of the original stream data. Turn it off if FFmpeg is unavailable. The queue always checks original track metadata and the new track's language, title, text and cue times before publishing the MKV.
5. Click **Start queue**. Select a row and click **Open output folder** to view the results. Hover over a truncated status for the complete message.

For a file named `Episode.mkv` translated to German, the outputs beside the source are `German/Episode.mkv` and `German/Subtitles/Episode.de.srt`. For Croatian they are `Croatian/Episode.mkv` and `Croatian/Subtitles/Episode.hr.srt`. The added Croatian track is named **Hrvatski**.

## Pause, retry and review

**Pause** cancels the current request or tool. Leave **Resume from checkpoints** on and start the queue again. After restarting the app, reselect the same settings, instructions and folders. Completed batches are stored in `Subtitles/*.progress.json` until the file succeeds. These files contain translated text. Keep them private.

The queue skips existing outputs and existing target tracks. A different SRT at the expected output path blocks MKV creation to protect edits. Move it aside before restarting. A failed file leaves the original intact and the queue continues with the next file. Output checks validate the files, not translation quality. Review a sample of each translation before relying on it.

Supported text tracks include SubRip, ASS, SSA and WebVTT. The translated copy uses SRT formatting. Original styled tracks remain embedded. Image-based PGS and VobSub tracks need OCR first.

## Build and tools

Build the desktop app from the repository root with the .NET 10 SDK using `dotnet build src/ui/UI.csproj -c Release`. Run with `dotnet run --project src/ui/UI.csproj -c Release`. The standard upstream binaries do not include this fork's queue.

Install a recent MKVToolNix and FFmpeg on the executable search path, or put `mkvmerge` and `ffmpeg` in the application's `tools` directory. The queue also checks `tools/mkvtoolnix`, the standard Windows MKVToolNix installation and Subtitle Edit's configured FFmpeg location. On Windows the executables end in `.exe`. No additional tools are required for SRT-only output when using a configured translation service.
