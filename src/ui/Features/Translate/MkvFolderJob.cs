using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Http;
using Nikse.SubtitleEdit.UiLogic.Translate;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Translate;

internal sealed record MkvQueueSettings(string Source, string Target, string Profile, int Track,
    string? MkvMerge, string? Ffmpeg, bool Resume, string? SelectedTag = null, MkvSpeech? Speech = null)
{
    internal bool TranscriptOnly => Speech != null && Source == Target;
    internal string Title => Target == "hr" ? "Hrvatski" : MkvFolderJob.LanguageName(Target, native: true);
    internal string Folder => MkvFolderJob.LanguageName(Target);
}

internal sealed record MkvJobProgress(string Status, int Current = 0, int Total = 0, int Track = 0);

internal sealed record MkvSubtitleInfo(int Number, string? Tag, string Kind, string Name)
{
    internal bool CanSelect => Tag != null && Kind == "Text";
    internal string Language => Tag == null ? "Untagged" : MkvFolderJob.LanguageName(Tag);
    internal string Label => Kind == "Text" ? Language : $"{Language} ({Kind})";
}

internal sealed record MkvInventory(string File, List<MkvSubtitleInfo> Tracks, string? Error = null)
{
    internal bool IsAudioFile => MkvFolderJob.IsAudioFile(File);
    internal List<MkvAudio> Audio { get; init; } = [];
    internal string Languages => Error != null ? "Unreadable" : Tracks.Count == 0 ? "No subtitles" :
        string.Join(", ", Tracks.Select(t => t.Label).Distinct().Order(StringComparer.CurrentCultureIgnoreCase));

    internal string Details => IsAudioFile ? "Uses the first audio stream. Select the spoken language above." :
        Error ?? string.Join(Environment.NewLine, Tracks.Select(t =>
        $"#{t.Number}   {t.Language}   {t.Kind}   {t.Name}".Trim()).Concat(Audio.Select(a => a.Label)));
}

/// <summary>One input at a time. Only publish an MKV once the temporary copy has passed verification.</summary>
internal static class MkvFolderJob
{
    internal delegate Task Translate(ObservableCollection<TranslateRow> rows, int start, Action<int> checkpoint, CancellationToken token);

    // Keep regional and script variants for the output and normalize legacy Matroska codes.
    internal static string? Language(string? code)
    {
        var tag = code?.Trim().Replace('_', '-') ?? "";
        if (!Regex.IsMatch(tag, @"^[A-Za-z]{2,3}(-[a-zA-Z0-9]{2,8})*$"))
        {
            var iso = Iso639Dash2LanguageCode.GetTwoLetterCodeFromEnglishName(tag);
            return string.IsNullOrEmpty(iso) ? null : iso;
        }

        var parts = tag.Split('-');
        var primary = parts[0].ToLowerInvariant();
        if (primary is "und" or "mul" or "zxx")
        {
            return null;
        }
        var shortCode = Iso639Dash2LanguageCode.GetTwoLetterCodeFromThreeLetterCode(primary);
        parts[0] = string.IsNullOrEmpty(shortCode) ? primary : shortCode;
        for (var i = 1; i < parts.Length; i++)
        {
            parts[i] = parts[i].Length == 4 ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(parts[i].ToLowerInvariant()) :
                parts[i].ToUpperInvariant();
        }
        return string.Join("-", parts);
    }

    internal static string LanguageName(string tag, bool native = false)
    {
        try
        {
            var culture = CultureInfo.GetCultureInfo(tag);
            var name = native ? culture.NativeName : culture.EnglishName;
            if (!string.IsNullOrWhiteSpace(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                !name.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
        }
        catch (CultureNotFoundException)
        {
            // Some providers support languages outside the system's culture database.
        }
        return tag;
    }

    internal static string? Tag(MatroskaTrackInfo track) => Language(track.LanguageIetf) ?? Language(track.Language);

    private static bool Matches(string? tag, string requested) =>
        tag == requested || tag?.StartsWith(requested + "-", StringComparison.OrdinalIgnoreCase) == true;

    internal static string? Language(TranslationPair? language) =>
        Language(language?.TwoLetterIsoLanguageName) ?? Language(language?.Code) ?? Language(language?.Name);

    internal static string? FindTool(string name, string? configured = null)
    {
        if (!string.IsNullOrWhiteSpace(configured) && Path.IsPathFullyQualified(configured) && File.Exists(configured))
        {
            return configured;
        }

        var file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        string[] bundled =
        [
            AppContext.BaseDirectory,
            Path.Combine(AppContext.BaseDirectory, "tools"),
            Path.Combine(AppContext.BaseDirectory, "tools", "mkvtoolnix"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MKVToolNix"),
            "/opt/homebrew/bin", "/usr/local/bin", "/usr/bin"
        ];
        return bundled.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            .Select(dir => dir.Trim('"')).Where(Path.IsPathFullyQualified)
            .Select(dir => Path.Combine(dir, file)).FirstOrDefault(File.Exists);
    }

    internal static readonly string[] AudioExtensions =
        [".mp3", ".wav", ".flac", ".m4a", ".m4b", ".aac", ".ogg", ".opus", ".wma", ".aif", ".aiff"];

    internal static bool IsAudioFile(string path) =>
        AudioExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    internal static IEnumerable<string> Enumerate(string folder, bool recursive, string outputFolder)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System
        };
        foreach (var file in Directory.EnumerateFiles(folder, "*", options))
        {
            if (IsAudioFile(file) || (file.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase) &&
                !file.EndsWith(".partial.mkv", StringComparison.OrdinalIgnoreCase)))
            {
                yield return file;
            }
        }

        if (recursive)
        {
            foreach (var dir in Directory.EnumerateDirectories(folder, "*", options))
            {
                if (!Path.GetFileName(dir).Equals(outputFolder, StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var file in Enumerate(dir, true, outputFolder))
                    {
                        yield return file;
                    }
                }
            }
        }
    }

    private static bool IsText(MatroskaTrackInfo t) =>
        t.IsSubtitle && t.CodecId is "S_TEXT/UTF8" or "S_TEXT/ASS" or "S_TEXT/SSA" or "S_TEXT/WEBVTT";

    private static string Kind(MatroskaTrackInfo t)
    {
        if (!IsText(t))
        {
            return t.CodecId is "S_HDMV/PGS" or "S_VOBSUB" or "S_DVBSUB" ? "image" : "unsupported";
        }
        if (t.IsForced || Regex.IsMatch(t.Name ?? "", @"\b(forced|signs only)\b", RegexOptions.IgnoreCase))
        {
            return "forced";
        }
        return Regex.IsMatch(t.Name ?? "", @"\bcommentary\b", RegexOptions.IgnoreCase) ? "commentary" : "Text";
    }

    internal static MkvInventory Inspect(string path)
    {
        if (IsAudioFile(path))
        {
            // Let FFmpeg decode the first audio stream, even if the file also contains cover art.
            return new(path, []) { Audio = [MkvAudio.Standalone] };
        }

        try
        {
            using var file = new MatroskaFile(path);
            if (!file.IsValid)
            {
                return new(path, [], "Invalid Matroska file.");
            }
            var tracks = file.GetTracks();
            return new(path, tracks.Where(t => t.IsSubtitle)
                .Select(t => new MkvSubtitleInfo(t.TrackNumber, Tag(t), Kind(t), t.Name ?? "")).ToList())
            {
                Audio = MkvAudio.Read(tracks)
            };
        }
        catch (Exception ex)
        {
            return new(path, [], ex.Message);
        }
    }

    internal static bool IsSource(MatroskaTrackInfo t, MkvQueueSettings settings)
    {
        if (!IsText(t))
        {
            return false;
        }

        if (settings.Track > 0)
        {
            return settings.Track == t.TrackNumber;
        }

        var tag = Tag(t);
        return Kind(t) == "Text" && (settings.SelectedTag is { } selected ? tag == selected :
            Matches(tag, settings.Source) || tag == settings.Source.Split('-')[0]);
    }

    internal static (int Track, Subtitle Subtitle)? SelectTrack(IEnumerable<(MatroskaTrackInfo Track, Subtitle Subtitle)> candidates)
    {
        var choices = candidates.Where(c => c.Subtitle.Paragraphs.Count > 0).ToList();
        if (choices.Count == 0)
        {
            return null;
        }

        // Treat very short tracks as signs-only even if the file lacks the forced flag.
        var max = choices.Max(c => c.Subtitle.Paragraphs.Count);
        var best = choices.Where(c => c.Subtitle.Paragraphs.Count * 2 >= max)
            .OrderBy(c => Regex.IsMatch(c.Track.Name ?? "", @"\b(SDH|HI|CC)\b", RegexOptions.IgnoreCase) ||
                          c.Subtitle.Paragraphs.Count(p => p.Text.Contains('[') && p.Text.Contains(']')) > Math.Max(2, c.Subtitle.Paragraphs.Count * .035))
            .ThenByDescending(c => c.Subtitle.Paragraphs.Count).ThenBy(c => c.Track.TrackNumber).First();
        return (best.Track.TrackNumber, best.Subtitle);
    }

    private static Subtitle Extract(MatroskaFile file, MatroskaTrackInfo track, CancellationToken token)
    {
        var packets = file.GetSubtitle(track.TrackNumber, (_, _) => token.ThrowIfCancellationRequested());
        var sub = new Subtitle();
        var format = Utilities.LoadMatroskaTextSubtitle(track, file, packets, sub);
        if (format is AdvancedSubStationAlpha or SubStationAlpha)
        {
            format.RemoveNativeFormatting(sub, new SubRip());
        }
        sub.Renumber();
        return sub;
    }

    internal static async Task<string> RunAsync(string path, MkvQueueSettings options, Translate translate,
        Action<MkvJobProgress> report, CancellationToken token)
    {
        var standalone = IsAudioFile(path);
        if (standalone)
        {
            if (options.Speech == null)
            {
                return "Skipped · choose a transcription task";
            }
            options = options with { MkvMerge = null, Ffmpeg = null };
        }

        var source = new FileInfo(path);
        var size = source.Length;
        var modified = source.LastWriteTimeUtc;
        var folder = Path.Combine(source.DirectoryName!, options.Folder);
        var dest = Path.Combine(folder, source.Name);
        var subs = Path.Combine(folder, "Subtitles");
        // Keep the extension for recordings so a matching video or a second audio format has its own output.
        var stem = standalone ? source.Name : Path.GetFileNameWithoutExtension(path);
        var srt = Path.Combine(subs, $"{stem}.{options.Target}.srt");
        if (File.Exists(options.MkvMerge == null ? srt : dest))
        {
            return "Skipped · output exists";
        }

        token.ThrowIfCancellationRequested();
        List<MatroskaTrackInfo> tracks = [];
        (int Track, Subtitle Subtitle)? selected = null;
        if (!standalone)
        {
            report(new("Reading tracks"));
            using var file = new MatroskaFile(path);
            if (!file.IsValid)
            {
                throw new InvalidDataException("Invalid Matroska file.");
            }

            tracks = file.GetTracks();
            if (tracks.Any(t => t.IsSubtitle && Matches(Tag(t), options.Target)))
            {
                return "Skipped · target track exists";
            }

            if (options.TranscriptOnly && tracks.Any(t => t.IsSubtitle))
            {
                return "Skipped · has subtitles";
            }
            selected = SelectTrack(tracks.Where(t => IsSource(t, options)).Select(t => (t, Extract(file, t, token))));
        }

        string? transcriptCache = null;
        if (selected == null)
        {
            if (options.Speech is not { } speech || tracks.Any(t => t.IsSubtitle))
            {
                return "Skipped · no matching text track";
            }

            var spoken = options.SelectedTag ?? options.Source;
            var audio = standalone ? MkvAudio.Standalone : MkvAudio.Select(MkvAudio.Read(tracks), spoken, speech.AudioNumber);
            if (audio == null)
            {
                return "Skipped · no matching audio";
            }

            Directory.CreateDirectory(subs);
            var fingerprint = JsonSerializer.Serialize(new { source.Name, size, modified, audio.Index, spoken,
                speech.Engine, speech.Model, ModelDate = File.GetLastWriteTimeUtc(speech.Model),
                EngineDate = File.GetLastWriteTimeUtc(speech.Engine) });
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint)))[..24];
            transcriptCache = Path.Combine(subs, key + ".speech.srt");
            if (options.Resume && File.Exists(transcriptCache))
            {
                report(new("Resuming transcript"));
                selected = (audio.Track, MkvSpeech.Read(transcriptCache));
            }
            else
            {
                var transcript = await speech.TranscribeAsync(path, audio, spoken, report, token);
                token.ThrowIfCancellationRequested();
                WriteAtomic(transcriptCache, new SubRip().ToText(transcript, ""), true);
                selected = (audio.Track, transcript);
            }
        }

        var (number, original) = selected.Value;
        var translated = original;
        string? checkpoint = null;
        if (!options.TranscriptOnly)
        {
            (translated, checkpoint) = await TranslateAsync(source.Name, size, modified, subs, number, original,
                options, translate, report, token);
        }
        token.ThrowIfCancellationRequested();
        source.Refresh();
        if (source.Length != size || source.LastWriteTimeUtc != modified)
        {
            throw new IOException("Source changed during processing.");
        }
        if (transcriptCache != null && !options.TranscriptOnly)
        {
            SaveSubtitle(Path.Combine(subs, $"{stem}.{options.SelectedTag ?? options.Source}.srt"), original, standalone);
        }
        SaveSubtitle(srt, translated, standalone);
        var count = translated.Paragraphs.Count;

        if (options.MkvMerge != null)
        {
            report(new("Muxing", count, count, number));
            var temp = Path.Combine(folder, $".{Guid.NewGuid():N}.partial.mkv");
            try
            {
                await Execute(options.MkvMerge, ["-q", "--engage", "force_passthrough_packetizer",
                    "--engage", "keep_whitespaces_in_text_subtitles", "-o", temp, path,
                    "--language", "0:" + options.Target, "--track-name", "0:" + options.Title,
                    "--default-track-flag", "0:no", "--forced-display-flag", "0:no", "--sub-charset", "0:UTF-8", srt], token);
                report(new("Verifying", count, count, number));
                Verify(temp, tracks, translated, options, token);
                if (options.Ffmpeg != null)
                {
                    var before = await Hashes(options.Ffmpeg, path, token);
                    var after = await Hashes(options.Ffmpeg, temp, token);
                    if (before.Length == 0 || after.Length != before.Length + 1 || !before.SequenceEqual(after.Take(before.Length)))
                    {
                        throw new InvalidDataException("Original stream checksums differ.");
                    }
                }
                token.ThrowIfCancellationRequested();
                source.Refresh();
                if (source.Length != size || source.LastWriteTimeUtc != modified)
                {
                    throw new IOException("Source changed during translation.");
                }
                File.Move(temp, dest);
            }
            finally
            {
                File.Delete(temp);
            }
        }

        if (transcriptCache != null)
        {
            File.Delete(transcriptCache);
        }
        if (checkpoint != null)
        {
            File.Delete(checkpoint);
        }
        return "Completed";
    }

    private static void SaveSubtitle(string srt, Subtitle subtitle, bool includeTranscript)
    {
        var content = new SubRip().ToText(subtitle, "");
        if (File.Exists(srt) && File.ReadAllText(srt) != content)
        {
            throw new IOException("A different SRT exists. Move it before retrying.");
        }

        // Publish the SRT last. It marks a completed standalone recording on subsequent runs.
        if (includeTranscript)
        {
            var path = Path.ChangeExtension(srt, ".txt");
            var text = string.Join(Environment.NewLine, subtitle.Paragraphs.Select(p => p.Text.ReplaceLineEndings(" ")));
            if (!File.Exists(path))
            {
                WriteAtomic(path, text, false);
            }
            else if (File.ReadAllText(path) != text)
            {
                throw new IOException($"A different transcript exists. Move {Path.GetFileName(path)} before retrying.");
            }
        }
        if (!File.Exists(srt))
        {
            WriteAtomic(srt, content, false);
        }
    }

    private static async Task<(Subtitle Result, string Checkpoint)> TranslateAsync(string name, long size, DateTime modified,
        string subs, int number, Subtitle original, MkvQueueSettings options, Translate translate,
        Action<MkvJobProgress> report, CancellationToken token)
    {
        var rows = new ObservableCollection<TranslateRow>(original.Paragraphs.Select(p => new TranslateRow
        {
            Number = p.Number, Show = p.StartTime.TimeSpan, Hide = p.EndTime.TimeSpan,
            Text = p.Text, Duration = p.Duration.ToShortDisplayString()
        }));
        var id = JsonSerializer.Serialize(new { Name = name, size, modified, number, options.Source, options.Target, options.Profile,
            Lines = rows.Select(r => new { r.Show, r.Hide, r.Text }) });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..24];
        Directory.CreateDirectory(subs);
        var checkpoint = Path.Combine(subs, hash + ".progress.json");
        var start = 0;
        if (options.Resume && File.Exists(checkpoint))
        {
            var saved = JsonSerializer.Deserialize<string[]>(File.ReadAllText(checkpoint));
            if (saved == null || saved.Length > rows.Count || saved.Any(string.IsNullOrWhiteSpace))
            {
                throw new InvalidDataException("Invalid checkpoint. Turn off Resume to start again.");
            }
            foreach (var line in saved)
            {
                rows[start++].TranslatedText = line;
            }
        }

        var savedCount = start;
        void Save(int count)
        {
            if (count < 1 || count > rows.Count || rows.Take(count).Any(r => string.IsNullOrWhiteSpace(r.TranslatedText)))
            {
                throw new InvalidDataException($"Missing translation at or before cue {count}.");
            }

            var text = JsonSerializer.Serialize(rows.Take(count).Select(r => r.TranslatedText));
            WriteAtomic(checkpoint, text, true);
            savedCount = count;
            report(new("Translating", count, rows.Count, number));
        }

        report(new("Translating", start, rows.Count, number));
        using (TransientHttpRetry.Listen(args =>
        {
            var reason = args.StatusCode.HasValue ? ((int)args.StatusCode.Value).ToString(CultureInfo.InvariantCulture) : args.ErrorMessage;
            var message = string.Format(Se.Language.Translate.RetryingInXSeconds, reason, Math.Ceiling(args.Delay.TotalSeconds), args.Retry, args.MaxRetries);
            report(new(message, savedCount, rows.Count, number));
        }))
        {
            await translate(rows, start, Save, token);
        }
        token.ThrowIfCancellationRequested();
        var translated = new Subtitle(original, false);
        for (var i = 0; i < rows.Count; i++)
        {
            var text = rows[i].TranslatedText;
            if (string.IsNullOrWhiteSpace(text) || text.Contains("-->") || Regex.IsMatch(text, @"\n\s*\n"))
            {
                throw new InvalidDataException($"Invalid translation at cue {i + 1}.");
            }
            translated.Paragraphs[i].Text = text.Trim();
        }

        return (translated, checkpoint);
    }

    private static void WriteAtomic(string path, string content, bool replace)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, content, new UTF8Encoding(false));
            File.Move(temp, path, replace);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static void Verify(string path, List<MatroskaTrackInfo> before, Subtitle expected, MkvQueueSettings options, CancellationToken token)
    {
        using var file = new MatroskaFile(path);
        var tracks = file.GetTracks();
        static object Signature(MatroskaTrackInfo t) =>
            (t.CodecId, Language(t.Language) ?? t.Language, t.Name ?? "", t.IsDefault, t.IsForced);
        if (tracks.Count != before.Count + 1 || !before.Select(Signature).SequenceEqual(tracks.Take(before.Count).Select(Signature)))
        {
            throw new InvalidDataException("Original tracks changed.");
        }

        var last = tracks[^1];
        if (!last.IsSubtitle || last.CodecId != "S_TEXT/UTF8" || Tag(last) != options.Target ||
            last.IsDefault || last.IsForced || last.Name != options.Title)
        {
            throw new InvalidDataException("Incorrect target track.");
        }

        var actual = Extract(file, last, token).Paragraphs;
        static string Normalize(string s) => s.ReplaceLineEndings("\n").Trim();
        if (actual.Count != expected.Paragraphs.Count || !actual.Zip(expected.Paragraphs).All(pair =>
            pair.First.StartTime.TotalMilliseconds == pair.Second.StartTime.TotalMilliseconds &&
            pair.First.EndTime.TotalMilliseconds == pair.Second.EndTime.TotalMilliseconds &&
            Normalize(pair.First.Text) == Normalize(pair.Second.Text)))
        {
            throw new InvalidDataException("Embedded cues differ from the translation.");
        }
    }

    private static async Task<string[]> Hashes(string tool, string file, CancellationToken token)
    {
        var text = await Execute(tool, ["-v", "error", "-nostdin", "-i", file, "-map", "0", "-c", "copy",
            "-f", "streamhash", "-hash", "sha256", "-"], token);
        return ParseHashes(text);
    }

    internal static string[] ParseHashes(string text)
    {
        // streamhash v2 writes a variable number of metadata lines before the data rows.
        // Earlier versions use "0,v,SHA256=..." for the same per-stream digest.
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => !s.StartsWith('#')).ToArray();
        if (lines.Length == 0 || lines.Any(s => !Regex.IsMatch(s, @"^\d+,\s*(?:\w,\s*SHA256=|\d+,\s*)[a-fA-F0-9]{64}$")))
        {
            throw new InvalidDataException("FFmpeg did not return valid SHA-256 stream checksums.");
        }
        return lines.Select(s => s[^64..]).ToArray();
    }

    internal static async Task<string> Execute(string tool, string[] args, CancellationToken token,
        Action<string>? onErrorLine = null)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(tool)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }
        using var process = Process.Start(start) ?? throw new IOException($"Could not start {tool}.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        async Task<string> ReadErrors()
        {
            if (onErrorLine == null)
            {
                return await process.StandardError.ReadToEndAsync();
            }
            var log = new StringBuilder();
            while (await process.StandardError.ReadLineAsync() is { } line)
            {
                onErrorLine(line);
                log.AppendLine(line);
                if (log.Length > 8192)
                {
                    log.Remove(0, log.Length - 4096);
                }
            }
            return log.ToString();
        }
        var stderr = ReadErrors();
        try
        {
            await process.WaitForExitAsync(token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(true);
            }
            await process.WaitForExitAsync();
            await Task.WhenAll(stdout, stderr);
            throw;
        }

        var output = await stdout;
        var error = await stderr;
        if (process.ExitCode != 0)
        {
            var detail = onErrorLine == null ? error + " " + output : error;
            throw new IOException($"{Path.GetFileName(tool)} ({process.ExitCode}): {detail}".Trim());
        }
        return output;
    }
}
