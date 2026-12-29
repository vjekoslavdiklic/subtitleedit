using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Translate;
using Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;
using System.Text.Json;

namespace UITests.Features.Translate;

public class MkvFolderTests : TestWithFreshSettings
{
    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private static MkvQueueSettings Settings => new("en", "hr", "test", 0, null, null, true);

    [Fact]
    public void ReadsBothFfmpegStreamHashFormatsAndRejectsBadOutput()
    {
        var hash = new string('b', 64);
        Assert.Equal([hash], MkvFolderJob.ParseHashes($"0,v,SHA256={hash}\r\n"));
        Assert.Equal([hash], MkvFolderJob.ParseHashes($"#version: 2\n#codec_id 0: ass\n0,  1234, {hash}\n"));
        Assert.Throws<InvalidDataException>(() => MkvFolderJob.ParseHashes("#version: 2\n"));
        Assert.Throws<InvalidDataException>(() => MkvFolderJob.ParseHashes("0,v,SHA256=bad"));
    }

    [Fact]
    public void LocalRequestPreservesBatchSchemaAndAllowsExplicitOverrides()
    {
        var json = LlamaCppAdvancedClient.ToNativeOllama("""
            {"model":"qwen3.5:latest","messages":[],"stream":true,"max_tokens":250,"temperature":0.2,
             "response_format":{"type":"json_schema","json_schema":{"schema":{"type":"object"}}}}
            """);
        using var request = JsonDocument.Parse(json);
        var root = request.RootElement;
        Assert.False(root.GetProperty("think").GetBoolean());
        Assert.Equal("object", root.GetProperty("format").GetProperty("type").GetString());
        var options = root.GetProperty("options");
        Assert.Equal(4096, options.GetProperty("num_ctx").GetInt32());
        Assert.Equal(250, options.GetProperty("num_predict").GetInt32());
        Assert.Equal(0.2, options.GetProperty("temperature").GetDouble());

        var custom = LlamaCppAdvancedClient.ToNativeOllama("""{"think":true,"options":{"num_ctx":8192}}""");
        using var overrides = JsonDocument.Parse(custom);
        Assert.Equal(8192, overrides.RootElement.GetProperty("options").GetProperty("num_ctx").GetInt32());
        Assert.True(overrides.RootElement.GetProperty("think").GetBoolean());
    }

    [AvaloniaFact]
    public async Task QueueUsesOneEnginePickerAndListsOnlyDetectedSources()
    {
        var vm = new AutoTranslateViewModel(new WindowService(new NullServiceProvider()), new FolderHelper());
        vm.Initialize(new Subtitle());
        var window = new MkvFolderWindow(vm);
        var folder = Directory.CreateTempSubdirectory();
        window.Show();
        try
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            ComboBox Picker(string name) => window.GetVisualDescendants().OfType<ComboBox>().Single(b => b.Name == name);
            var engine = Picker("QueueEngine");
            var source = Picker("SourceLanguage");
            var target = Picker("TargetLanguage");
            Assert.False(source.IsEnabled);
            Assert.Equal("Local Qwen", engine.SelectedItem?.ToString());
            Assert.Equal(vm.AutoTranslators.Count + 1, engine.ItemCount);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Content?.ToString()?.Contains("Qwen") == true);
            Assert.IsType<OllamaAdvancedTranslate>(vm.SelectedAutoTranslator);
            Assert.Equal(OllamaAdvancedTranslate.DefaultUrl, vm.ApiUrlText);
            Assert.Equal("qwen3.5:latest", vm.ModelText);
            Assert.All(ChatGptTranslate.ListLanguages(), pair => Assert.NotNull(MkvFolderJob.Language(pair)));

            // Replace the existing fixed-size "und" language element in two fixture copies.
            var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Files", "sample_MKV_SRT.mkv"));
            var index = bytes.AsSpan().IndexOf(Convert.FromHexString("22B59C83756E64"));
            Assert.True(index >= 0);
            foreach (var tag in new[] { "eng", "fre", "und" })
            {
                System.Text.Encoding.ASCII.GetBytes(tag).CopyTo(bytes, index + 4);
                File.WriteAllBytes(Path.Combine(folder.FullName, tag + ".mkv"), bytes);
            }
            await window.ScanFolderAsync(folder.FullName, false);
            await window.ScanFolderAsync(folder.FullName, false);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.True(source.IsEnabled);
            Assert.Equal(["English · 1/3 files", "French · 1/3 files"], source.Items.Cast<object>().Select(x => x.ToString()!).ToArray());
            Assert.True(target.ItemCount > source.ItemCount);
            Assert.Equal("en", MkvFolderJob.Language(vm.SelectedSourceLanguage));
            var rows = window.GetVisualDescendants().OfType<ListBoxItem>().ToList();
            foreach (var label in new[] { "English", "French", "Untagged" })
            {
                Assert.Contains(rows, item => item.GetVisualDescendants().OfType<TextBlock>().Any(b => b.Text == label));
            }

            source.SelectedIndex = 1;
            target.SelectedItem = AutoTranslateViewModel.FindLanguage(vm.TargetLanguages, "hr");
            Assert.Equal("fr", MkvFolderJob.Language(vm.SelectedSourceLanguage));
            Assert.Equal("hr", MkvFolderJob.Language(vm.SelectedTargetLanguage));
            var prompt = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Text?.Contains("ijekavicom") == true);
            target.SelectedItem = AutoTranslateViewModel.FindLanguage(vm.TargetLanguages, "de");
            Assert.True(string.IsNullOrEmpty(prompt.Text));
            engine.SelectedIndex = vm.AutoTranslators.IndexOf(vm.AutoTranslators.OfType<OllamaAdvancedTranslate>().First()) + 1;
            Assert.True(vm.ApiUrlIsVisible);
            engine.SelectedIndex = 0;
            Assert.False(vm.ApiUrlIsVisible);
            Assert.Equal("fr", MkvFolderJob.Language(vm.SelectedSourceLanguage));
            Assert.Equal("de", MkvFolderJob.Language(vm.SelectedTargetLanguage));
            var list = window.GetVisualDescendants().OfType<ListBox>().Single(b => b.ItemCount == 3);
            list.SelectedIndex = 0;
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Remove")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("French · 1/2 files", Assert.Single(source.Items)?.ToString());
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Clear")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.False(source.IsEnabled);
            Assert.Empty(source.Items);
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    }

    [Fact]
    public void FileLanguagesIncludeImageAndUntaggedTracksButOnlySelectDialogue()
    {
        var inventory = new MkvInventory("episode.mkv",
        [
            new(3, "en", "Text", "Dialogue"), new(4, "en", "Text", "SDH"),
            new(5, "fr", "image", ""), new(6, null, "Text", ""), new(7, "de", "forced", "")
        ]);
        Assert.Equal("English, French (image), German (forced), Untagged", inventory.Languages);
        Assert.Contains("SDH", inventory.Details);
        Assert.Equal(["en"], inventory.Tracks.Where(t => t.CanSelect).Select(t => t.Tag).Distinct());
    }

    [Theory]
    [InlineData("fre", "fr")]
    [InlineData("deu", "de")]
    [InlineData("ger", "de")]
    [InlineData("zh_Hant", "zh-Hant")]
    [InlineData("hrv", "hr")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("bjn-Arab", "bjn-Arab")]
    [InlineData("und", null)]
    [InlineData("../bad", null)]
    public void ResolvesTrackLanguages(string code, string? expected) => Assert.Equal(expected, MkvFolderJob.Language(code));

    [Fact]
    public void AutoSelectionPrefersDialogueOverSdhForcedAndShortTracks()
    {
        static (MatroskaTrackInfo Track, Subtitle Subtitle) Make(int n, int count, string name)
        {
            var sub = new Subtitle();
            for (var i = 0; i < count; i++)
            {
                sub.Paragraphs.Add(new Paragraph("Hello", i * 2000, i * 2000 + 1000));
            }
            return (new MatroskaTrackInfo { TrackNumber = n, CodecId = "S_TEXT/UTF8", Language = "eng", IsSubtitle = true, Name = name }, sub);
        }
        var candidates = new[] { Make(1, 25, "English SDH"), Make(2, 20, "Dialogue"), Make(3, 3, ""), Make(4, 30, "Forced") };
        Assert.Equal(2, MkvFolderJob.SelectTrack(candidates.Where(c => MkvFolderJob.IsSource(c.Track, Settings)))?.Track);
        var track = candidates[0].Track;
        track.LanguageIetf = "fr-CA";
        Assert.False(MkvFolderJob.IsSource(track, Settings));
        Assert.True(MkvFolderJob.IsSource(track, Settings with { Source = "fr" }));
        Assert.True(MkvFolderJob.IsSource(track, Settings with { Track = 1 }));
        track.CodecId = "S_HDMV/PGS";
        Assert.False(MkvFolderJob.IsSource(track, Settings with { Track = 1 }));
    }

    [Fact]
    public async Task ResumesAndNeverOverwritesExistingOutput()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(folder.FullName, "sample.MKV");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Files", "sample_MKV_SRT.mkv"), file);
            var options = Settings with { Track = 2, Target = "de", Source = "ja" };
            await Assert.ThrowsAsync<OperationCanceledException>(() => MkvFolderJob.RunAsync(file, options, (rows, start, save, _) =>
            {
                Assert.Equal(0, start);
                rows[0].TranslatedText = "Guten Tag!";
                save(1);
                throw new OperationCanceledException();
            }, _ => { }, CancellationToken.None));

            var result = await MkvFolderJob.RunAsync(file, options, (rows, start, save, _) =>
            {
                Assert.Equal(1, start);
                Assert.Equal("Guten Tag!", rows[0].TranslatedText);
                foreach (var row in rows.Skip(start))
                {
                    row.TranslatedText = "Tschüss!";
                }
                save(rows.Count);
                return Task.CompletedTask;
            }, _ => { }, CancellationToken.None);
            Assert.Equal("Completed", result);
            var output = Path.Combine(folder.FullName, "German", "Subtitles", "sample.de.srt");
            Assert.Contains("Guten Tag!", File.ReadAllText(output));
            Assert.Empty(folder.GetFiles("*.progress.json", SearchOption.AllDirectories));
            File.WriteAllText(output, "Hand edited");
            Assert.StartsWith("Skipped", await MkvFolderJob.RunAsync(file, options, (_, _, _, _) => throw new Exception(),
                _ => { }, CancellationToken.None));
            Assert.Equal("Hand edited", File.ReadAllText(output));
            File.Copy(file, Path.Combine(folder.FullName, "German", "sample.mkv"));
            File.Copy(file, Path.Combine(folder.FullName, "sample.partial.mkv"));
            Assert.Equal([file], MkvFolderJob.Enumerate(folder.FullName, true, "German"));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void AudioSelectionUsesLanguageAndAvoidsCommentaryAndAmbiguousDubs()
    {
        var tracks = MkvAudio.Read([
            new() { IsVideo = true, TrackNumber = 1 },
            new() { IsAudio = true, TrackNumber = 3, Language = "eng", IsDefault = true, Name = "Commentary" },
            new() { IsAudio = true, TrackNumber = 5, LanguageIetf = "en-US" },
            new() { IsAudio = true, TrackNumber = 6, Language = "hrv" }
        ]);
        Assert.Equal(1, MkvAudio.Select(tracks, "en", 0)?.Index);
        Assert.Equal(6, MkvAudio.Select(tracks, "hr", 0)?.Track);
        Assert.Null(MkvAudio.Select(tracks, "fr", 0));
        Assert.Equal(3, MkvAudio.Select(tracks, "fr", 1)?.Track);
        Assert.Null(MkvAudio.Select(tracks, "en", 4));
        var unknown = new MkvAudio(0, 1, null, "", true);
        Assert.Equal(unknown, MkvAudio.Select([unknown], "fr", 0));
        Assert.Null(MkvAudio.Select([unknown, unknown with { Index = 1 }], "fr", 0));
    }

    [Fact]
    public void SpeechReaderRequiresTimedText()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "audio.srt");
            Assert.Throws<InvalidDataException>(() => MkvSpeech.Read(path));
            File.WriteAllText(path, "No speech");
            Assert.Throws<InvalidDataException>(() => MkvSpeech.Read(path));
            File.WriteAllText(path, "1\n00:00:02,000 --> 00:00:01,500\nInvalid\n");
            Assert.Throws<InvalidDataException>(() => MkvSpeech.Read(path));
            File.WriteAllText(path, "1\n00:00:02,000 --> 00:00:03,500\n  Dobar dan!\n");
            var cue = Assert.Single(MkvSpeech.Read(path).Paragraphs);
            Assert.Equal(2000, cue.StartTime.TotalMilliseconds);
            Assert.Equal(3500, cue.EndTime.TotalMilliseconds);
            Assert.Equal("Dobar dan!", cue.Text);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task SpeechDoesNotReplaceAnyEmbeddedSubtitleOrRunOnUnmatchedAudio()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(folder.FullName, "sample.mkv");
            var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Files", "sample_MKV_SRT.mkv"));
            File.WriteAllBytes(file, bytes);
            var options = Settings with { Speech = new("unused", "unused", "unused", false, 0) };
            Task<string> Run(MkvQueueSettings settings) => MkvFolderJob.RunAsync(file, settings,
                (_, _, _, _) => throw new Exception("Unexpected translation"), _ => { }, CancellationToken.None);
            Assert.Equal("Skipped · no matching text track", await Run(options));
            Assert.Equal("Skipped · has subtitles", await Run(options with { Target = "en" }));
            // Change the fixture's TrackType element from subtitles to audio, leaving it untagged.
            var type = bytes.AsSpan().IndexOf(Convert.FromHexString("838111"));
            Assert.True(type >= 0);
            bytes[type + 2] = 2;
            File.WriteAllBytes(file, bytes);
            var inventory = MkvFolderJob.Inspect(file);
            Assert.Empty(inventory.Tracks);
            Assert.Single(inventory.Audio);
            Assert.Equal("Skipped · no matching text track", await Run(Settings));
            Assert.Equal("Skipped · no matching audio", await Run(options with { Speech = options.Speech! with { AudioNumber = 2 } }));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [AvaloniaFact]
    public async Task TranscribeOnlyAcceptsUntaggedAudioWithoutTranslationSettings()
    {
        var vm = new AutoTranslateViewModel(new WindowService(new NullServiceProvider()), new FolderHelper());
        vm.Initialize(new Subtitle());
        var window = new MkvFolderWindow(vm);
        var folder = Directory.CreateTempSubdirectory();
        window.Show();
        try
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Files", "sample_MKV_SRT.mkv"));
            var index = bytes.AsSpan().IndexOf(Convert.FromHexString("838111"));
            Assert.True(index >= 0);
            bytes[index + 2] = 2;
            File.WriteAllBytes(Path.Combine(folder.FullName, "audio.mkv"), bytes);
            await window.ScanFolderAsync(folder.FullName, false);
            ComboBox Picker(string name) => window.GetVisualDescendants().OfType<ComboBox>().Single(b => b.Name == name);
            var source = Picker("SourceLanguage");
            var task = Picker("QueueTask");
            Assert.False(source.IsEnabled);
            task.SelectedIndex = 1;
            var speech = Picker("SpeechEngine");
            speech.SelectedIndex = 0;
            var models = Picker("SpeechModel");
            models.SelectedItem = models.Items.Cast<object>().First(m => m.ToString()!.StartsWith("base ("));
            Assert.False(Picker("QueueEngine").IsEnabled);
            Assert.False(Picker("TargetLanguage").IsEnabled);
            Assert.True(source.IsEnabled);
            Assert.Null(source.SelectedItem);
            source.SelectedItem = source.Items.Cast<object>().Single(o => o.ToString() == "Croatian");
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            speech.SelectedIndex = speech.ItemCount - 1;
            Assert.Equal("Croatian", source.SelectedItem?.ToString());
            Assert.Equal(2, Picker("AudioStream").ItemCount);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Transcribe");
            vm.SelectedSourceLanguage = null;
            vm.SelectedTargetLanguage = null;
            var called = false;
            Assert.True(await vm.RunFoldersAsync(0, false, false, true, "", (settings, _, token) =>
            {
                Assert.False(token.IsCancellationRequested);
                Assert.Equal("hr", settings.Source);
                Assert.Equal("hr", settings.Target);
                called = true;
                return Task.CompletedTask;
            }, "hr"));
            Assert.True(called);
            task.SelectedIndex = 2;
            Assert.True(Picker("QueueEngine").IsEnabled);
            Assert.True(Picker("TargetLanguage").IsEnabled);
            task.SelectedIndex = 0;
            Assert.False(source.IsEnabled);
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task StandaloneAudioIsScannedWithoutMatroskaParsingAndNeverMuxed()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var nested = folder.CreateSubdirectory("recordings");
            var mp3 = Path.Combine(folder.FullName, "Talk.mp3");
            var m4a = Path.Combine(nested.FullName, "Talk.M4A");
            foreach (var file in new[] { mp3, m4a, mp3 + ".part", m4a + ".txt" })
            {
                File.WriteAllText(file, "fixture");
            }

            Assert.Equal([mp3], MkvFolderJob.Enumerate(folder.FullName, false, "English"));
            Assert.Equal([mp3, m4a], MkvFolderJob.Enumerate(folder.FullName, true, "English"));
            var audio = MkvFolderJob.Inspect(m4a);
            Assert.Null(audio.Error);
            Assert.True(audio.IsAudioFile);
            Assert.Equal(0, Assert.Single(audio.Audio).Index);
            Assert.Empty(audio.Tracks);
            Task<string> Run(MkvQueueSettings options) => MkvFolderJob.RunAsync(m4a, options,
                (_, _, _, _) => throw new Exception("Unexpected translation"), _ => { }, CancellationToken.None);
            Assert.StartsWith("Skipped", await Run(Settings));
            var subtitles = nested.CreateSubdirectory(Path.Combine("English", "Subtitles"));
            var srt = Path.Combine(subtitles.FullName, "Talk.M4A.en.srt");
            File.WriteAllText(srt, "edited");
            var settings = Settings with { Target = "en", MkvMerge = "unused", Speech = new("unused", "unused", "unused", false, 0) };
            Assert.Equal("Skipped · output exists", await Run(settings));
            Assert.Equal("edited", File.ReadAllText(srt));
            Assert.Equal("fixture", File.ReadAllText(m4a));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [AvaloniaFact]
    public async Task AudioPickerAndFolderShareOneTranscriptionQueue()
    {
        var vm = new AutoTranslateViewModel(new WindowService(new NullServiceProvider()), new FolderHelper());
        vm.Initialize(new Subtitle());
        var window = new MkvFolderWindow(vm);
        var folder = Directory.CreateTempSubdirectory();
        window.Show();
        try
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var mp3 = Path.Combine(folder.FullName, "Talk.mp3");
            var m4a = Path.Combine(folder.FullName, "Talk.m4a");
            File.WriteAllText(mp3, "fixture");
            File.WriteAllText(m4a, "fixture");
            await window.AddAudioFilesAsync([m4a, m4a]);
            await window.ScanFolderAsync(folder.FullName, false);
            ComboBox Picker(string name) => window.GetVisualDescendants().OfType<ComboBox>().Single(b => b.Name == name);
            Assert.Equal(1, Picker("QueueTask").SelectedIndex);
            Assert.False(Picker("AudioStream").IsEnabled);
            Assert.False(Picker("TargetLanguage").IsEnabled);
            var language = Picker("SourceLanguage");
            Assert.Null(language.SelectedItem);
            language.SelectedItem = language.Items.Cast<object>().Single(o => o.ToString() == "English");
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains("MP3 audio", texts);
            Assert.Contains("M4A audio", texts);
            Assert.Contains("2 to transcribe · 0 to skip", texts);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<CheckBox>(),
                c => c.IsVisible && c.Content?.ToString() == "Create MKV copies");
            Picker("QueueTask").SelectedIndex = 2;
            Assert.True(Picker("TargetLanguage").IsEnabled);
            Assert.Equal("en", MkvFolderJob.Language(vm.SelectedSourceLanguage));
        }
        finally
        {
            window.Close();
            folder.Delete(true);
        }
    }
}
