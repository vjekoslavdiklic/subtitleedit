using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Translate;

// FFmpeg indexes audio streams separately, starting at zero. Track is the Matroska track number.
internal sealed record MkvAudio(int Index, int Track, string? Tag, string Name, bool Default)
{
    internal static MkvAudio Standalone { get; } = new(0, 1, null, "", true);

    internal string Label => $"Audio {Index + 1} · #{Track} · {(Tag == null ? "Untagged" : MkvFolderJob.LanguageName(Tag))} {Name}".Trim();

    internal static List<MkvAudio> Read(IEnumerable<MatroskaTrackInfo> tracks) =>
        tracks.Where(t => t.IsAudio).Select((t, i) => new MkvAudio(i, t.TrackNumber,
            MkvFolderJob.Tag(t), t.Name ?? "", t.IsDefault)).ToList();

    internal static MkvAudio? Select(List<MkvAudio> audio, string language, int audioNumber)
    {
        if (audioNumber > 0)
        {
            return audio.ElementAtOrDefault(audioNumber - 1);
        }

        // Do not guess which dub to use when several streams have no language metadata.
        var dialogue = audio.Where(a => !Regex.IsMatch(a.Name, @"\b(commentary|audio description|descriptive audio)\b",
            RegexOptions.IgnoreCase)).ToList();
        return dialogue.Where(a => a.Tag?.Split('-')[0] == language.Split('-')[0])
            .OrderByDescending(a => a.Tag == language).ThenByDescending(a => a.Default).FirstOrDefault()
            ?? (dialogue is [{ Tag: null }] ? dialogue[0] : null);
    }
}

internal sealed record MkvSpeech(string Ffmpeg, string Engine, string Model, bool Parakeet, int AudioNumber)
{
    internal async Task<Subtitle> TranscribeAsync(string path, MkvAudio audio, string source,
        Action<MkvJobProgress> report, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var temp = Directory.CreateTempSubdirectory("se-mkv-");
        try
        {
            var wave = Path.Combine(temp.FullName, "audio.wav");
            report(new($"Extracting audio {audio.Index + 1}"));
            await MkvFolderJob.Execute(Ffmpeg, ["-nostdin", "-v", "error", "-i", path, "-map", $"0:a:{audio.Index}",
                "-af", "aresample=async=1:first_pts=0", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", wave], token);
            if (!File.Exists(wave) || new FileInfo(wave).Length < 100)
            {
                throw new InvalidDataException("FFmpeg produced no audio.");
            }

            var language = source.Split('-')[0];
            string[] args = Parakeet
                ? ["--backend", "parakeet", "-l", language, "-m", Model, "-f", wave, "--output-srt", "--print-progress"]
                : ["--language", language, "--model", Model, "--file", wave, "--output-srt", "--print-progress"];
            report(new("Transcribing"));
            await MkvFolderJob.Execute(Engine, args, token, line =>
            {
                if (SpeechToTextViewModel.TryParseWhisperCppProgress(line, out var pct))
                {
                    report(new("Transcribing", (int)Math.Clamp(pct, 0, 100), 100, audio.Track));
                }
                else if (line.StartsWith("crispasr: progress", StringComparison.OrdinalIgnoreCase) &&
                         int.TryParse(Regex.Match(line, @"\d+(?=%)").Value, out var percent))
                {
                    report(new("Transcribing", Math.Clamp(percent, 0, 100), 100, audio.Track));
                }
            });
            token.ThrowIfCancellationRequested();
            return Read(File.Exists(wave + ".srt") ? wave + ".srt" : Path.ChangeExtension(wave, ".srt"));
        }
        finally
        {
            temp.Delete(true);
        }
    }

    internal static Subtitle Read(string path)
    {
        var sub = new Subtitle();
        if (File.Exists(path))
        {
            var format = new SubRip();
            format.LoadSubtitle(sub, File.ReadAllLines(path).ToList(), path);
            if (format.ErrorCount > 0)
            {
                throw new InvalidDataException("Malformed speech cues. Check the model or retry with Resume off.");
            }
        }
        if (sub.Paragraphs.Count == 0)
        {
            throw new InvalidDataException("No speech cues found. Check the audio track and speech model.");
        }
        double last = 0;
        foreach (var cue in sub.Paragraphs)
        {
            if (cue.StartTime.TotalMilliseconds < last || cue.Duration.TotalMilliseconds <= 0 ||
                string.IsNullOrWhiteSpace(cue.Text) || cue.Text.Contains("-->"))
            {
                throw new InvalidDataException("Invalid speech cues. Check the model or retry with Resume off.");
            }
            last = cue.StartTime.TotalMilliseconds;
            cue.Text = cue.Text.Trim();
        }
        sub.Renumber();
        return sub;
    }
}
