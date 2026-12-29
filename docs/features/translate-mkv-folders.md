# Translate MKV folders

Open **Translate → Translate MKV folders** in this fork. You can start with an empty editor. The queue reads embedded text subtitles and processes files one at a time. Your open subtitle and original MKV files stay in place.

## Add files and choose languages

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
