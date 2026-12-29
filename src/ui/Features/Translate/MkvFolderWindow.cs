using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.UiLogic.Translate;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Translate;

public sealed partial class MkvFolderWindow : Window
{
    private const string Croatian = "Prevodi na standardni hrvatski jezik (hr-HR), latinicom i ijekavicom. " +
        "Piši prirodno i sažeto, u skladu s tonom dijaloga. Izbjegavaj ekavicu i srpske jezične oblike. " +
        "Upotrebljavaj hrvatske oblike poput „što”, „tko”, „ovdje”, „uvijek” i „vrijeme”. " +
        "Sačuvaj osobna imena, oznake govornika i oblikovanje. Bez dodatnih objašnjenja.";

    private readonly AutoTranslateViewModel _vm;
    private readonly StackPanel _settings = new() { Margin = new Thickness(16, 12), Spacing = 12 };
    private readonly ComboBox _engine = new() { Name = "QueueEngine" };
    private readonly ComboBox _source = new() { Name = "SourceLanguage", IsEnabled = false };
    private readonly ComboBox _target;
    private readonly Button _options = UiUtil.MakeButton("Engine options  ▾");
    private readonly StackPanel _details = new() { IsVisible = false, Spacing = 8 };
    private bool _initialized;
    private const string Columns = "4*,4*,2.5*,1.5*";
    private readonly ListBox _list = new();
    private readonly TextBox _instructions = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 66,
        PlaceholderText = "Additional instructions for this queue (optional)" };
    private readonly TextBox _track = new() { PlaceholderText = "Auto", Width = 70, MaxLength = 6 };
    private readonly CheckBox _recursive = new() { Content = Se.Language.Tools.BatchConvert.IncludeSubfolders };
    private readonly CheckBox _mux = new() { Content = "Create MKV copies", IsChecked = true };
    private readonly CheckBox _verify = new() { Content = "Verify streams with FFmpeg", IsChecked = true };
    private readonly CheckBox _resume = new() { Content = "Resume from checkpoints", IsChecked = true };
    private readonly Button _start = UiUtil.MakeButton("Start queue");
    private readonly Button _pause = UiUtil.MakeButton("Pause");
    private readonly TextBlock _summary = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxLines = 3 };
    private readonly TextBlock _output = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = EditorChrome.DimTextBrush };
    private bool _busy;
    private string? _lastFolder;
    private readonly Dictionary<string, string> _prompts = new();
    private string? _promptLanguage;

    public MkvFolderWindow(AutoTranslateViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Title = UiUtil.MakeWindowTitle("Transcribe or translate MKV and audio");
        Width = 1140;
        Height = 760;
        MinWidth = 940;
        MinHeight = 560;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Dialog);
        DataContext = vm;
        vm.Window = this;
        _vm = vm;

        _target = UiUtil.MakeComboBox(vm.TargetLanguages, vm, nameof(vm.SelectedTargetLanguage));
        _target.Name = "TargetLanguage";
        _target.PlaceholderText = "Choose a language";
        _engine.SelectionChanged += (_, _) => ChangeEngine();
        _source.SelectionChanged += (_, _) => SelectSource();
        _track.TextChanged += (_, _) => RefreshSources();

        var choices = new Grid { ColumnDefinitions = new ColumnDefinitions("1.2*,*,*,*,Auto"), ColumnSpacing = 12 };
        choices.Add(Field("Task", _task), 0, 0);
        var engineField = Field("Engine", _engine);
        var targetField = Field("Target language", _target);
        choices.Add(engineField, 0, 1);
        choices.Add(Field("Source language", _source), 0, 2);
        choices.Add(targetField, 0, 3);
        var hint = new TextBlock { Text = "Create timed subtitles for audio and unsubtitled MKVs. Audio files also get plain text.",
            TextWrapping = TextWrapping.Wrap, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
        choices.Add(hint, 0, 3);
        _task.SelectionChanged += (_, _) =>
        {
            engineField.IsVisible = targetField.IsVisible = _options.IsVisible = !TranscriptOnly;
            hint.IsVisible = TranscriptOnly;
            choices.ColumnDefinitions = new ColumnDefinitions(TranscriptOnly ? "1.2*,0,1.2*,2*,0" : "1.2*,*,*,*,Auto");
        };
        _options.VerticalAlignment = VerticalAlignment.Bottom;
        _options.Click += (_, _) => ShowOptions(!_details.IsVisible);
        choices.Add(_options, 0, 4);

        var update = UiUtil.MakeButton(Se.Language.General.Update, vm.UpdateEngineCommand);
        update.Bind(IsVisibleProperty, new Binding(nameof(vm.EngineUpdateButtonIsVisible)));
        var preferences = UiUtil.MakeButton("Translation settings…", vm.OpenSettingsCommand);
        var trackLabel = new TextBlock { Text = "Override track number", VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(_track, "For missing or incorrect tags, enter the Matroska track number, then choose its language above. Clear for automatic selection.");
        _details.Children.Add(AutoTranslateWindow.BuildEngineSettingsStrip(vm));
        _details.Children.Add(AutoTranslateWindow.BuildDictionaryToolbar(vm));
        _details.Children.Add(Row(preferences, update, trackLabel, _track));
        _details.Children.Add(_instructions);
        _instructions.WithAccessibleName("Extra translation instructions");

        var add = UiUtil.MakeButton(Se.Language.Tools.BatchConvert.AddFolderDotDotDot);
        add.Click += async (_, _) => await AddFolderAsync();
        var addAudio = UiUtil.MakeButton("Add audio files…");
        addAudio.Click += async (_, _) => await AddAudioAsync();
        var remove = UiUtil.MakeButton("Remove");
        remove.Click += (_, _) =>
        {
            if (_list.SelectedItem is Entry item)
            {
                _list.Items.Remove(item);
                UpdateAudioChoices();
                RefreshSources();
            }
        };
        var clear = UiUtil.MakeButton("Clear");
        clear.Click += (_, _) => { _list.Items.Clear(); UpdateAudioChoices(); RefreshSources(); };
        _mux.IsCheckedChanged += (_, _) => _verify.IsEnabled = _mux.IsChecked == true;
        _settings.Children.Add(Row(add, addAudio, remove, clear, _recursive));
        _settings.Children.Add(choices);
        _settings.Children.Add(BuildSpeechPanel(trackLabel));
        _settings.Children.Add(_details);
        _settings.Children.Add(Row(_mux, _verify, _resume));
        _settings.Children.Add(_output);
        _start.Classes.Add("primary");
        _start.Click += async (_, _) => await StartAsync();
        _pause.Click += (_, _) => Pause();
        var open = UiUtil.MakeButton("Open output folder");
        open.Click += async (_, _) =>
        {
            try
            {
                if ((_list.SelectedItem as Entry)?.Output is { } path && Directory.Exists(path))
                {
                    await vm.FolderPicker.OpenFolder(this, path);
                }
                else
                {
                    _summary.Text = "Select a file that has an output folder.";
                }
            }
            catch (Exception ex)
            {
                _summary.Text = ex.Message;
            }
        };
        var close = UiUtil.MakeButton(Se.Language.General.Close);
        close.Click += (_, _) => Close();
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(14, 10), ColumnSpacing = 12 };
        footer.Add(_summary, 0, 0);
        footer.Add(Row(open, _start, _pause, close), 0, 1);
        var headers = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), ColumnSpacing = 10, Margin = new Thickness(18, 8, 24, 8) };
        var labels = new[] { "File", "Subtitles / audio", "Status", "Progress" };
        for (var i = 0; i < labels.Length; i++)
        {
            headers.Add(new TextBlock { Text = labels[i], FontWeight = FontWeight.SemiBold }, 0, i);
        }
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        var settingsScroll = new ScrollViewer { Content = _settings };
        SizeChanged += (_, _) => settingsScroll.MaxHeight = Math.Max(240, Bounds.Height - 220);
        grid.Add(settingsScroll, 0, 0);
        grid.Add(new Border { Background = EditorChrome.PanelBrush, Child = headers }, 1, 0);
        grid.Add(_list, 2, 0);
        grid.Add(footer, 3, 0);
        Content = grid;
        SetBusy(false);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(vm.SelectedTargetLanguage) or nameof(vm.SelectedAutoTranslator))
            {
                UpdateTarget();
            }
        };
    }

    private static StackPanel Row(params Control[] controls)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        foreach (var control in controls)
        {
            row.Children.Add(control);
        }
        return row;
    }

    private static StackPanel Field(string title, ComboBox box)
    {
        box.HorizontalAlignment = HorizontalAlignment.Stretch;
        box.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        box.WithAccessibleName(title);
        return new StackPanel
        {
            Spacing = 5, Children = { new TextBlock { Text = title, FontWeight = FontWeight.SemiBold }, box }
        };
    }

    private void ShowOptions(bool show)
    {
        _details.IsVisible = show;
        _options.Content = show ? "Hide options  ▴" : "Engine options  ▾";
    }

    private sealed record EngineChoice(IAutoTranslator Engine, bool Local = false)
    {
        public override string ToString() => Local ? "Local Qwen" : Engine.Name;
    }

    private sealed record SourceChoice(string Tag, TranslationPair? Language, int Count, int Total,
        bool SpeechMode = false, bool AudioTagged = false)
    {
        public override string ToString()
        {
            var label = Total == 0 ? Language!.ToString() : MkvFolderJob.LanguageName(Tag);
            if (SpeechMode)
            {
                return label;
            }
            if (Language == null)
            {
                return label + " · unsupported by engine";
            }
            return Total > 1 ? $"{label} · {Count}/{Total} files" : label;
        }
    }

    private void ChangeEngine()
    {
        if (_engine.SelectedItem is not EngineChoice choice)
        {
            return;
        }

        _vm.SelectFolderEngine(choice.Engine, choice.Local);
        if (!_initialized && string.IsNullOrEmpty(Se.Settings.AutoTranslate.AutoTranslateLastTarget))
        {
            _vm.SelectedTargetLanguage = AutoTranslateViewModel.FindLanguage(_vm.TargetLanguages, "hr") ?? _vm.SelectedTargetLanguage;
        }
        RefreshSources();
        UpdateTarget();
        ShowOptions(_initialized);
    }

    private bool Manual => !UseSpeech && !string.IsNullOrWhiteSpace(_track.Text);

    private void RefreshSources()
    {
        var entries = _list.Items.Cast<Entry>().ToList();
        var last = (_source.SelectedItem as SourceChoice)?.Tag;
        var choices = new List<SourceChoice>();
        if (UseSpeech)
        {
            choices = SpeechSources(entries);
        }
        else if (Manual)
        {
            foreach (var language in _vm.SourceLanguages)
            {
                if (MkvFolderJob.Language(language) is { } tag)
                {
                    choices.Add(new(tag, language, 0, 0));
                }
            }
        }
        else
        {
            // Count files, not tracks. Two English tracks in one episode count once.
            var tags = entries.SelectMany(e => e.Info.Tracks.Where(t => t.CanSelect).Select(t => t.Tag!).Distinct())
                .GroupBy(tag => tag).OrderByDescending(g => g.Count()).ThenBy(g => MkvFolderJob.LanguageName(g.Key));
            foreach (var group in tags)
            {
                var tag = group.Key;
                var pair = _vm.SourceLanguages.FirstOrDefault(p => MkvFolderJob.Language(p) == tag)
                    ?? AutoTranslateViewModel.FindLanguage(_vm.SourceLanguages, tag)
                    ?? AutoTranslateViewModel.FindLanguage(_vm.SourceLanguages, tag.Split('-')[0]);
                choices.Add(new(tag, pair, group.Count(), entries.Count));
            }
        }

        _source.ItemsSource = choices;
        _source.IsEnabled = choices.Count > 0;
        _source.PlaceholderText = entries.Count == 0 ? "Add a folder first" :
            UseSpeech ? "Choose spoken language" : "No tagged text subtitles";
        _source.SelectedItem = choices.FirstOrDefault(c => c.Tag == last)
            ?? (Manual ? choices.FirstOrDefault(c => c.Tag == "en") : null)
            ?? (UseSpeech ? choices.FirstOrDefault(c => c.Count > 0 || c.AudioTagged) :
                choices.FirstOrDefault(c => c.Language != null) ?? choices.FirstOrDefault());
        SelectSource();
    }

    private void SelectSource()
    {
        var source = _source.SelectedItem as SourceChoice;
        if (!TranscriptOnly)
        {
            _vm.SelectedSourceLanguage = source?.Language;
        }
        foreach (var entry in _list.Items.Cast<Entry>())
        {
            var status = entry.Info.Error ?? (entry.Info.IsAudioFile && !UseSpeech ? "Choose transcription" :
                UseSpeech && entry.Info.Tracks.Count == 0 ? SpeechStatus(entry.Info, source) :
                TranscriptOnly ? "Has subtitles · skip" :
                Manual ? "Manual track" :
                entry.Info.Tracks.Count == 0 ? "No subtitles" :
                entry.Info.Tracks.All(t => t.Kind is "image" or "unsupported") ? "Requires OCR" :
                source == null ? "Check track tags" :
                !entry.Info.Tracks.Any(t => t.CanSelect && t.Tag == source.Tag) ? "Source missing" :
                "Queued");
            entry.ShowStatus(status);
        }
        UpdateTarget();
    }

    private void UpdateReady(bool updateSummary = true)
    {
        if (_busy)
        {
            return;
        }
        var source = _source.SelectedItem as SourceChoice;
        var target = TranscriptOnly ? source?.Tag : MkvFolderJob.Language(_vm.SelectedTargetLanguage);
        var same = !TranscriptOnly && target != null && (target == source?.Tag || target == MkvFolderJob.Language(source?.Language));
        var invalidTrack = Manual && (!int.TryParse(_track.Text, out var track) || track <= 0);
        var speechCount = UseSpeech && source != null ? CountSpeech(source) : 0;
        _start.Content = speechCount > 0 && !SpeechInstalled() ? "Download & start" : "Start queue";
        _start.IsEnabled = _list.ItemCount > 0 && (TranscriptOnly ? speechCount > 0 : source?.Language != null)
            && target != null && !same && !invalidTrack && (!UseSpeech || speechCount > 0 || source?.Count > 0);
        if (!updateSummary)
        {
            return;
        }
        _summary.Text = _list.ItemCount == 0 ? "Add audio files or a folder of MKVs and recordings." :
            !UseSpeech && !HasVideo ? "Select Transcribe only or Transcribe + translate to process audio files." :
            UseSpeech && source == null ? "Choose the spoken language. For multiple untagged tracks, select an audio number." :
            TranscriptOnly && speechCount == 0 ? "No subtitle-free files match this language and audio track." :
            TranscriptOnly ? $"{speechCount} to transcribe · {_list.ItemCount - speechCount} to skip" :
            invalidTrack ? "Enter a positive track number or clear it for automatic selection." :
            source == null ? "No tagged dialogue tracks. Check the languages column or override the track in Engine options." :
            !TranscriptOnly && source.Language == null ? "Choose an engine that supports this source language." :
            same ? "Choose a different target language." :
            target == null ? "Choose a target language." :
            UseSpeech ? $"{speechCount} to transcribe · {source.Count} with matching subtitles · {_list.ItemCount - speechCount - source.Count} unavailable" :
            Manual ? $"Using track {_track.Text} in all {_list.ItemCount} files." :
            source.Count < source.Total ? $"{source.Count} of {source.Total} files have this source. The rest will be skipped." :
            $"{_list.ItemCount} file(s) in queue";
    }

    private void UpdateTarget()
    {
        var target = MkvFolderJob.Language(_vm.SelectedTargetLanguage);
        if (target != _promptLanguage)
        {
            if (_promptLanguage != null)
            {
                _prompts[_promptLanguage] = _instructions.Text ?? "";
            }
            _promptLanguage = target;
            _instructions.Text = target == null ? "" : _prompts.GetValueOrDefault(target, target == "hr" ? Croatian : "");
        }
        _instructions.IsVisible = _vm.SelectedAutoTranslator is AdvancedTranslatorBase;
        if (TranscriptOnly)
        {
            target = (_source.SelectedItem as SourceChoice)?.Tag;
        }
        _output.Text = target == null ? (TranscriptOnly ? "Choose the spoken language" : "Choose a target language") :
            $"Output in “{MkvFolderJob.LanguageName(target)}” beside each source";
        if (_list.Items.Cast<Entry>().Any(e => e.Info.IsAudioFile))
        {
            _output.Text += UseSpeech ? "   ·   Audio → SRT + TXT" : "   ·   Choose a transcription task to include audio";
        }
        UpdateReady();
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _settings.IsEnabled = !busy;
        _start.IsEnabled = false;
        UpdateReady(false);
        _pause.IsEnabled = false;
    }

    private bool HasVideo => _list.Items.Cast<Entry>().Any(e => !e.Info.IsAudioFile);

    private async Task AddAudioAsync()
    {
        SetBusy(true);
        try
        {
            var files = await NativePickers.OpenFilePickerAsync(this, new FilePickerOpenOptions
            {
                Title = "Add audio files",
                AllowMultiple = true,
                FileTypeFilter = [new FilePickerFileType("Audio files")
                {
                    Patterns = MkvFolderJob.AudioExtensions.Select(ext => "*" + ext).ToArray()
                }]
            });
            if (files.Count > 0)
            {
                await AddAudioFilesAsync(files.Select(f => f.Path.LocalPath));
            }
        }
        catch (Exception ex)
        {
            _summary.Text = ex.Message;
        }
        finally
        {
            SetBusy(false);
        }
    }

    internal Task AddAudioFilesAsync(IEnumerable<string> paths)
    {
        var audio = paths.Where(MkvFolderJob.IsAudioFile).ToArray();
        return AddPathsAsync(audio);
    }

    private async Task AddFolderAsync()
    {
        SetBusy(true);
        try
        {
            var folder = await _vm.FolderPicker.PickFolderAsync(this, Se.Language.Tools.BatchConvert.SelectFolderToConvert, _lastFolder);
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            await ScanFolderAsync(folder, _recursive.IsChecked == true);
        }
        catch (Exception e)
        {
            _summary.Text = e.Message;
        }
        finally
        {
            SetBusy(false);
        }
    }

    internal async Task ScanFolderAsync(string folder, bool recursive)
    {
        _lastFolder = folder;
        var output = (TranscriptOnly ? (_source.SelectedItem as SourceChoice)?.Tag : MkvFolderJob.Language(_vm.SelectedTargetLanguage)) is { } code ? MkvFolderJob.LanguageName(code) : "";
        await AddPathsAsync(MkvFolderJob.Enumerate(folder, recursive, output));
    }

    private async Task AddPathsAsync(IEnumerable<string> paths)
    {
        var seen = _list.Items.Cast<Entry>().Select(e => e.File).ToHashSet(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        _summary.Text = "Reading subtitle and audio languages…";
        var files = await Task.Run(() => paths.Where(seen.Add).Order(StringComparer.OrdinalIgnoreCase).Select(MkvFolderJob.Inspect).ToList());
        foreach (var file in files)
        {
            _list.Items.Add(new Entry(file));
        }
        SetBusy(false);
        if (files.Count == 0)
        {
            _summary.Text = "No new MKVs or supported audio files found.";
            return;
        }
        if (!HasVideo && !UseSpeech)
        {
            _task.SelectedIndex = 1;
        }
        UpdateAudioChoices();
        RefreshSources();
    }

    private void Pause()
    {
        if (_pause.IsEnabled)
        {
            _pause.IsEnabled = false;
            _summary.Text = "Pausing…";
            _vm.PauseFolderQueue();
        }
    }

    private async Task StartAsync()
    {
        var track = 0;
        if (Manual && (!int.TryParse(_track.Text, out track) || track <= 0))
        {
            _summary.Text = "Enter a track number or leave the field blank for automatic selection.";
            return;
        }

        SetBusy(true);
        _summary.Text = "Preparing queue…";
        try
        {
            var source = (SourceChoice)_source.SelectedItem!;
            MkvSpeech? speech = null;
            if (UseSpeech && CountSpeech(source) > 0)
            {
                speech = await PrepareSpeechAsync();
                if (speech == null)
                {
                    _summary.Text = "Speech setup incomplete. Check the engine and model, then retry.";
                    return;
                }
            }
            if (!await _vm.RunFoldersAsync(track, HasVideo && _mux.IsChecked == true, _verify.IsChecked == true, _resume.IsChecked == true,
                    _instructions.Text?.Trim() ?? "", (settings, translate, token) =>
                        ProcessFilesAsync(settings with { Speech = speech, SelectedTag = Manual ? null : source.Tag },
                            translate, token), TranscriptOnly ? source.Tag : null))
            {
                _summary.Text = "Check your translation settings and try again.";
            }
        }
        catch (OperationCanceledException)
        {
            _summary.Text = "Paused. Start the queue again to resume.";
        }
        catch (Exception e)
        {
            _summary.Text = e.Message;
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ProcessFilesAsync(MkvQueueSettings settings, MkvFolderJob.Translate translate, CancellationToken token)
    {
        _pause.IsEnabled = true;
        var entries = _list.Items.Cast<Entry>().ToList();
        var completed = 0;
        var skipped = 0;
        var failed = 0;
        foreach (var entry in entries)
        {
            entry.ShowStatus("Queued");
        }

        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            _list.SelectedItem = entry;
            _list.ScrollIntoView(entry);
            entry.Output = Path.Combine(Path.GetDirectoryName(entry.File)!, settings.Folder);
            _summary.Text = $"File {completed + skipped + failed + 1} of {entries.Count}   ·   {failed} failed";
            void Report(MkvJobProgress p) => Dispatcher.UIThread.Invoke(() => entry.ShowStatus(p.Status, p.Current, p.Total, p.Track));
            try
            {
                var result = await Task.Run(() => MkvFolderJob.RunAsync(entry.File, settings, translate, Report, token), token);
                entry.ShowStatus(result);
                if (result == "Completed")
                {
                    completed++;
                }
                else
                {
                    skipped++;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                entry.ShowStatus("Paused");
                throw;
            }
            catch (Exception e)
            {
                token.ThrowIfCancellationRequested();
                entry.ShowStatus("Failed · " + e.Message);
                failed++;
            }
        }
        _summary.Text = $"{completed} completed   ·   {skipped} skipped   ·   {failed} failed";
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (_initialized)
        {
            return;
        }
        _vm.OnLoaded();
        var local = new EngineChoice(_vm.AutoTranslators.OfType<OllamaAdvancedTranslate>().First(), true);
        _engine.ItemsSource = _vm.AutoTranslators.Select(t => new EngineChoice(t)).Prepend(local).ToList();
        _engine.SelectedItem = local;
        _initialized = true;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_busy)
        {
            e.Cancel = true;
            Pause();
        }
        else
        {
            _vm.OnClosing();
            UiUtil.SaveWindowPosition(this);
        }
        base.OnClosing(e);
    }

    private sealed class Entry : ListBoxItem
    {
        internal MkvInventory Info { get; }
        internal string File => Info.File;
        internal string? Output { get; set; }
        private readonly TextBlock _status = new() { TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly ProgressBar _progress = new() { Height = 5, VerticalAlignment = VerticalAlignment.Center };

        internal Entry(MkvInventory info)
        {
            Info = info;
            var file = info.File;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), ColumnSpacing = 10, Margin = new Thickness(4) };
            var name = new TextBlock { Text = Path.Combine(Path.GetFileName(Path.GetDirectoryName(file)) ?? "", Path.GetFileName(file)),
                TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTip.SetTip(name, file);
            grid.Add(name, 0, 0);
            var languages = new TextBlock { Text = info.IsAudioFile ?
                Path.GetExtension(file).TrimStart('.').ToUpperInvariant() + " audio" :
                info is { Error: null, Tracks.Count: 0 } ?
                info.Audio.Count == 0 ? "No subtitles or audio" :
                "No subtitles · " + string.Join(", ", info.Audio.Select(a => a.Tag == null ? "Untagged audio" : MkvFolderJob.LanguageName(a.Tag) + " audio").Distinct())
                : info.Languages, TextWrapping = TextWrapping.Wrap, Foreground = EditorChrome.DimTextBrush };
            ToolTip.SetTip(languages, info.Details);
            grid.Add(languages, 0, 1);
            grid.Add(_status, 0, 2);
            grid.Add(_progress, 0, 3);
            Content = grid;
            ShowStatus("Queued");
        }

        internal void ShowStatus(string status, int current = 0, int total = 0, int track = 0)
        {
            _progress.IsIndeterminate = total == 0 && (status == "Transcribing" || status.StartsWith("Extracting audio"));
            _status.Text = status == "Transcribing" && total > 0 ? $"Transcribing · {current}%" :
                total > 0 ? $"{status} · Track {track} · {current}/{total}" : status;
            ToolTip.SetTip(_status, _status.Text);
            _progress.Value = total > 0 ? current * 100.0 / total : status == "Completed" ? 100 : 0;
        }
    }
}
