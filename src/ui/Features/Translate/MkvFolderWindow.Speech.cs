using Avalonia.Controls;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Media;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Translate;

public sealed partial class MkvFolderWindow
{
    private readonly ComboBox _task = new() { Name = "QueueTask", ItemsSource = new[]
        { "Translate subtitles", "Transcribe only", "Transcribe + translate" }, SelectedIndex = 0 };
    private readonly ComboBox _speechEngine = new() { Name = "SpeechEngine" };
    private readonly ComboBox _model = new() { Name = "SpeechModel" };
    private readonly ComboBox _audio = new() { Name = "AudioStream" };
    private HashSet<string> _speechLanguages = [];
    private bool UseSpeech => _task.SelectedIndex > 0;
    private bool TranscriptOnly => _task.SelectedIndex == 1;
    private int AudioNumber => Math.Max(_audio.SelectedIndex, 0);

    private sealed record SpeechChoice(string Label, ISpeechToTextEngine Engine)
    {
        public override string ToString() => Label;
    }

    private Grid BuildSpeechPanel(TextBlock trackLabel)
    {
        var panel = new Grid { IsVisible = false, ColumnDefinitions = new ColumnDefinitions("*,1.5*,*"), ColumnSpacing = 12 };
        panel.Add(Field("Local speech engine", _speechEngine), 0, 0);
        panel.Add(Field("Speech model", _model), 0, 1);
        panel.Add(Field("Audio track", _audio), 0, 2);
        ToolTip.SetTip(_audio, "Auto matches the source language or a single untagged track. A numbered choice overrides language tags in every file.");
        ToolTip.SetTip(_task, "Transcribe recordings and MKVs without subtitle tracks. Transcribe + translate also translates existing dialogue subtitles.");
        var engines = new WhisperCppEngine().Backends.Select(e =>
            new SpeechChoice("Whisper · " + WhisperCppEngine.GetBackendDisplayName(e), e)).ToList();
        engines.Add(new SpeechChoice("Parakeet · CrispASR", new CrispAsrParakeet()));
        _speechEngine.ItemsSource = engines;
        _speechEngine.SelectionChanged += (_, _) => RefreshModels();
        _model.SelectionChanged += (_, _) =>
        {
            // Replacing the list briefly clears selection. Keep the chosen language during a download refresh.
            if (_model.SelectedItem is SpeechToTextModelDisplay selected)
            {
                _speechLanguages = SupportedSpeechLanguages(selected);
                RefreshSources();
            }
        };
        _audio.SelectionChanged += (_, _) => RefreshSources();
        _task.SelectionChanged += (_, _) =>
        {
            panel.IsVisible = UseSpeech;
            _engine.IsEnabled = _target.IsEnabled = _options.IsEnabled = !TranscriptOnly;
            trackLabel.IsVisible = _track.IsVisible = !UseSpeech;
            ShowOptions(false);
            if (UseSpeech && _speechEngine.SelectedIndex < 0)
            {
                _speechEngine.SelectedItem = engines.FirstOrDefault(e => e.Engine.IsEngineInstalled()) ?? engines[0];
            }
            UpdateAudioChoices();
            RefreshSources();
        };
        return panel;
    }

    private void UpdateAudioChoices()
    {
        var audioOnly = _list.ItemCount > 0 && !HasVideo;
        _mux.IsVisible = _verify.IsVisible = !audioOnly;
        _audio.IsEnabled = !audioOnly;
        if (!UseSpeech)
        {
            return;
        }
        var previous = AudioNumber;
        var count = _list.Items.Cast<Entry>().Where(e => !e.Info.IsAudioFile && e.Info.Tracks.Count == 0)
            .Select(e => e.Info.Audio.Count).DefaultIfEmpty().Max();
        _audio.ItemsSource = Enumerable.Range(1, count).Select(i => $"Audio {i} (override)")
            .Prepend(audioOnly ? "First audio stream" : "Auto · match language").ToList();
        _audio.SelectedIndex = previous <= count ? previous : 0;
    }

    private void RefreshModels()
    {
        if (_speechEngine.SelectedItem is not SpeechChoice choice)
        {
            return;
        }
        var engine = choice.Engine;
        var models = engine.Models.Where(m => engine is not CrispAsrParakeet ||
                m.Name.StartsWith("parakeet-tdt-0.6b-v3", StringComparison.Ordinal))
            .Select(m => new SpeechToTextModelDisplay { Engine = engine, Model = m }).ToList();
        var last = (_model.SelectedItem as SpeechToTextModelDisplay)?.Model.Name;
        _model.ItemsSource = models;
        _model.SelectedItem = models.FirstOrDefault(m => m.Model.Name == last)
            ?? models.FirstOrDefault(m => engine.IsModelInstalled(m.Model))
            ?? models.FirstOrDefault(m => m.Model.Name == "base") ?? models.FirstOrDefault();
    }

    private static HashSet<string> SupportedSpeechLanguages(SpeechToTextModelDisplay model)
    {
        var englishOnly = SpeechToTextViewModel.IsModelEnglishOnly(model.Model) || model.Model.Name.Contains(".en-");
        return model.Engine.Languages.Select(l => l.Code)
            .Where(code => code != "auto" && (model.Engine is not CrispAsrParakeet || code != "ja") && (!englishOnly || code == "en"))
            .ToHashSet();
    }

    private List<SourceChoice> SpeechSources(List<Entry> entries)
    {
        if (entries.Count == 0 || _model.SelectedItem == null)
        {
            return [];
        }
        var tags = entries.Where(e => e.Info.Tracks.Count > 0 && !TranscriptOnly)
            .SelectMany(e => e.Info.Tracks.Where(t => t.CanSelect).Select(t => t.Tag!).Distinct())
            .GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
        var audioTags = entries.Where(e => e.Info.Tracks.Count == 0).SelectMany(e => e.Info.Audio)
            .Where(a => a.Tag != null && (AudioNumber == 0 || a.Index == AudioNumber - 1))
            .Select(a => a.Tag!.Split('-')[0]).ToHashSet();
        var choices = new List<SourceChoice>();
        foreach (var tag in _speechLanguages.Concat(tags.Keys).Distinct())
        {
            var pair = TranscriptOnly ? null : _vm.SourceLanguages.FirstOrDefault(p => MkvFolderJob.Language(p) == tag)
                ?? AutoTranslateViewModel.FindLanguage(_vm.SourceLanguages, tag)
                ?? AutoTranslateViewModel.FindLanguage(_vm.SourceLanguages, tag.Split('-')[0]);
            if (TranscriptOnly || pair != null)
            {
                choices.Add(new(tag, pair, tags.GetValueOrDefault(tag), entries.Count, true, audioTags.Contains(tag)));
            }
        }
        return choices.OrderByDescending(c => c.Count).ThenByDescending(c => audioTags.Contains(c.Tag))
            .ThenBy(c => MkvFolderJob.LanguageName(c.Tag)).ToList();
    }

    private string SpeechStatus(MkvInventory info, SourceChoice? source)
    {
        if (info.Audio.Count == 0)
        {
            return "No audio";
        }
        if (source == null)
        {
            return "Choose language";
        }
        if (!_speechLanguages.Contains(source.Tag.Split('-')[0]))
        {
            return "Unsupported speech language";
        }
        return HasMatchingAudio(info, source) ? "Transcribe" : "Check audio track";
    }

    private bool HasMatchingAudio(MkvInventory info, SourceChoice source) =>
        info.IsAudioFile || MkvAudio.Select(info.Audio, source.Tag, AudioNumber) != null;

    private int CountSpeech(SourceChoice source) => !_speechLanguages.Contains(source.Tag.Split('-')[0]) ? 0 :
        _list.Items.Cast<Entry>().Count(e => e.Info.Tracks.Count == 0 &&
            HasMatchingAudio(e.Info, source));

    private bool SpeechInstalled() => _model.SelectedItem is SpeechToTextModelDisplay m &&
        m.Engine.IsEngineInstalled() && m.Engine.IsModelInstalled(m.Model);

    private async Task<MkvSpeech?> PrepareSpeechAsync()
    {
        var ffmpeg = MkvFolderJob.FindTool("ffmpeg", FfmpegHelper.GetFfmpegLocation()) ??
            throw new FileNotFoundException("Set up FFmpeg to extract audio for transcription.");
        var selected = (SpeechToTextModelDisplay)_model.SelectedItem!;
        if (!SpeechInstalled())
        {
            var ready = await _vm.PrepareSpeechAsync(selected);
            RefreshModels();
            if (!ready)
            {
                return null;
            }
        }
        var engine = selected.Engine;
        return new(ffmpeg, engine.GetExecutable(), engine.GetModelForCmdLine(selected.Model.Name),
            engine is CrispAsrParakeet, AudioNumber);
    }
}
