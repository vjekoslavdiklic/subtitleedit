using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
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

public sealed class MkvFolderWindow : Window
{
    private const string Croatian = "Prevodi na standardni hrvatski jezik (hr-HR), latinicom i ijekavicom. " +
        "Piši prirodno i sažeto, u skladu s tonom dijaloga. Izbjegavaj ekavicu i srpske jezične oblike. " +
        "Upotrebljavaj hrvatske oblike poput „što”, „tko”, „ovdje”, „uvijek” i „vrijeme”. " +
        "Sačuvaj osobna imena, oznake govornika i oblikovanje. Bez dodatnih objašnjenja.";

    private readonly AutoTranslateViewModel _vm;
    private readonly StackPanel _settings = new();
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
    private readonly TextBlock _output = new() { VerticalAlignment = VerticalAlignment.Center };
    private bool _busy;
    private string? _lastFolder;
    private readonly Dictionary<string, string> _prompts = new();
    private string? _promptLanguage;

    public MkvFolderWindow(AutoTranslateViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Title = UiUtil.MakeWindowTitle("Translate MKV folders");
        Width = 1140;
        Height = 760;
        MinWidth = 940;
        MinHeight = 560;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Dialog);
        DataContext = vm;
        vm.Window = this;
        _vm = vm;

        _settings.Children.Add(AutoTranslateWindow.BuildToolbar(vm));
        _settings.Children.Add(AutoTranslateWindow.BuildEngineSettingsStrip(vm));
        _settings.Children.Add(AutoTranslateWindow.BuildDictionaryToolbar(vm));

        var local = UiUtil.MakeButton("Local Qwen 3.5");
        local.Click += (_, _) => vm.UseLocalQwen();
        ToolTip.SetTip(local, "Use local Ollama with a 4096-token context and thinking off. Keep the current languages when supported.");
        var qwen = UiUtil.MakeButton("Qwen  ·  English → Croatian");
        qwen.Click += (_, _) =>
        {
            vm.UseLocalQwen(croatian: true);
            _instructions.Text = Croatian;
        };
        ToolTip.SetTip(qwen, "Use Ollama advanced on localhost with qwen3.5:latest and standard Croatian instructions.");
        var preset = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16 };
        preset.Add(Row(local, qwen), 0, 0);
        preset.Add(_output, 0, 1);

        var add = UiUtil.MakeButton(Se.Language.Tools.BatchConvert.AddFolderDotDotDot);
        add.Click += async (_, _) => await AddFolderAsync();
        var remove = UiUtil.MakeButton("Remove");
        remove.Click += (_, _) =>
        {
            if (_list.SelectedItem is Entry item)
            {
                _list.Items.Remove(item);
                UpdateCount();
            }
        };
        var clear = UiUtil.MakeButton("Clear");
        clear.Click += (_, _) => { _list.Items.Clear(); UpdateCount(); };
        _mux.IsCheckedChanged += (_, _) => _verify.IsEnabled = _mux.IsChecked == true;
        ToolTip.SetTip(_track, "Leave blank to choose a full text track in the source language. Enter a Matroska track number to override.");
        var options = new StackPanel
        {
            Margin = new Thickness(14, 8), Spacing = 8,
            Children =
            {
                preset, _instructions,
                Row(new TextBlock { Text = "Source track", VerticalAlignment = VerticalAlignment.Center }, _track, _mux, _verify, _resume),
                Row(add, remove, clear, _recursive)
            }
        };
        _settings.Children.Add(options);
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
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        grid.Add(_settings, 0, 0);
        grid.Add(_list, 1, 0);
        grid.Add(footer, 2, 0);
        Content = grid;
        UpdateCount();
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
            _instructions.Text = target == null ? "" : _prompts.GetValueOrDefault(target, "");
        }
        _instructions.IsVisible = _vm.SelectedAutoTranslator is AdvancedTranslatorBase;
        _output.Text = target == null ? "Choose a target language" :
            $"Output in “{MkvFolderJob.LanguageName(target)}” beside each source";
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _settings.IsEnabled = !busy;
        _start.IsEnabled = !busy && _list.ItemCount > 0;
        _pause.IsEnabled = false;
    }

    private void UpdateCount()
    {
        SetBusy(false);
        _summary.Text = _list.ItemCount == 0 ? "Add a folder of MKV files to begin." : $"{_list.ItemCount} files in queue";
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

            _lastFolder = folder;
            var recursive = _recursive.IsChecked == true;
            var output = MkvFolderJob.Language(_vm.SelectedTargetLanguage) is { } code ? MkvFolderJob.LanguageName(code) : "";
            _summary.Text = "Looking for MKV files…";
            var files = await Task.Run(() => MkvFolderJob.Enumerate(folder, recursive, output).Order(StringComparer.OrdinalIgnoreCase).ToList());
            var seen = _list.Items.Cast<Entry>().Select(e => e.File).ToHashSet(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (var file in files.Where(seen.Add))
            {
                _list.Items.Add(new Entry(file));
            }
            UpdateCount();
            if (files.Count == 0)
            {
                _summary.Text = "No MKV files found in this folder.";
            }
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
        if (!string.IsNullOrWhiteSpace(_track.Text) && (!int.TryParse(_track.Text, out track) || track < 0))
        {
            _summary.Text = "Enter a track number or leave the field blank for automatic selection.";
            return;
        }

        SetBusy(true);
        _summary.Text = "Preparing translation…";
        try
        {
            if (!await _vm.RunFoldersAsync(track, _mux.IsChecked == true, _verify.IsChecked == true, _resume.IsChecked == true,
                    _instructions.Text?.Trim() ?? "", ProcessFilesAsync))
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
        _vm.OnLoaded();
        UpdateTarget();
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
        internal string File { get; }
        internal string? Output { get; set; }
        private readonly TextBlock _status = new() { TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly ProgressBar _progress = new() { Height = 5, VerticalAlignment = VerticalAlignment.Center };

        internal Entry(string file)
        {
            File = file;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("5*,4*,2*"), ColumnSpacing = 10, Margin = new Thickness(4) };
            var name = new TextBlock { Text = Path.Combine(Path.GetFileName(Path.GetDirectoryName(file)) ?? "", Path.GetFileName(file)),
                TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTip.SetTip(name, file);
            grid.Add(name, 0, 0);
            grid.Add(_status, 0, 1);
            grid.Add(_progress, 0, 2);
            Content = grid;
            ShowStatus("Queued");
        }

        internal void ShowStatus(string status, int current = 0, int total = 0, int track = 0)
        {
            _status.Text = total > 0 ? $"{status} · Track {track} · {current}/{total}" : status;
            ToolTip.SetTip(_status, _status.Text);
            _progress.Value = total > 0 ? current * 100.0 / total : status == "Completed" ? 100 : 0;
        }
    }
}
