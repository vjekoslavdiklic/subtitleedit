using Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.UiLogic.Translate;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Translate;

public partial class AutoTranslateViewModel
{
    internal IFolderHelper FolderPicker => _folderHelper;

    internal void PauseFolderQueue() => _cancellationTokenSource.Cancel();

    internal void SelectFolderEngine(IAutoTranslator engine, bool localQwen)
    {
        var target = SelectedTargetLanguage;
        if (engine is OllamaAdvancedTranslate ollama)
        {
            ollama.LocalQueuePreset = localQwen;
        }
        SetAutoTranslatorEngine(engine);
        UpdateSourceLanguages(engine);
        UpdateTargetLanguages(engine);
        SelectedTargetLanguage = FindSameLanguage(target, TargetLanguages) ?? SelectedTargetLanguage;
        if (localQwen)
        {
            ApiUrlText = OllamaAdvancedTranslate.DefaultUrl;
            ApiKeyText = string.Empty;
            ApiUrlIsVisible = ApiKeyIsVisible = false;
            ModelText = "qwen3.5:latest";
        }
    }

    internal async Task<bool> PrepareSpeechAsync(SpeechToTextModelDisplay selected)
    {
        var engine = selected.Engine;
        if (!engine.IsEngineInstalled())
        {
            var dialog = await _windowService.ShowDialogAsync<DownloadSpeechToTextEngineWindow, DownloadSpeechToTextEngineViewModel>(
                Window!, vm =>
                {
                    vm.Engine = engine;
                    vm.CrispAsrWindowsVariant = "cpu";
                    vm.StartDownload();
                });
            if (!dialog.OkPressed || !engine.IsEngineInstalled())
            {
                return false;
            }
        }
        if (!engine.IsModelInstalled(selected.Model))
        {
            var dialog = await _windowService.ShowDialogAsync<DownloadSpeechToTextModelsWindow, DownloadSpeechToTextModelsViewModel>(
                Window!, vm =>
                {
                    vm.SetModels([selected], engine, selected);
                    vm.StartDownload();
                });
            if (!dialog.OkPressed || !engine.IsModelInstalled(selected.Model))
            {
                return false;
            }
        }
        return true;
    }

    internal async Task<bool> RunFoldersAsync(int track, bool mux, bool checksums, bool resume, string instructions,
        Func<MkvQueueSettings, MkvFolderJob.Translate, CancellationToken, Task> run, string? transcriptLanguage = null)
    {
        var from = transcriptLanguage ?? MkvFolderJob.Language(SelectedSourceLanguage);
        var to = transcriptLanguage ?? MkvFolderJob.Language(SelectedTargetLanguage);
        if (from == null || to == null || (transcriptLanguage == null && from == to))
        {
            throw new InvalidOperationException("Select distinct source and target languages with ISO codes.");
        }

        string? merge = null;
        string? ffmpeg = null;
        if (mux)
        {
            merge = MkvFolderJob.FindTool("mkvmerge") ??
                throw new FileNotFoundException("Install MKVToolNix or place mkvmerge in the application's tools folder.");
            if (checksums)
            {
                ffmpeg = MkvFolderJob.FindTool("ffmpeg", FfmpegHelper.GetFfmpegLocation()) ??
                    throw new FileNotFoundException("Set up FFmpeg in Subtitle Edit or turn off stream checksums.");
            }
        }

        if (transcriptLanguage != null)
        {
            if (_cancellationTokenSource.IsCancellationRequested)
            {
                _cancellationTokenSource.Dispose();
                _cancellationTokenSource = new CancellationTokenSource();
            }
            var options = new MkvQueueSettings(from, to, "transcript", 0, merge, ffmpeg, resume);
            await run(options, (_, _, _, _) => throw new InvalidOperationException("Translation disabled."), _cancellationTokenSource.Token);
            return true;
        }

        var translator = SelectedAutoTranslator;
        var advanced = translator as AdvancedTranslatorBase;
        var ollama = translator as OllamaAdvancedTranslate;
        var settings = Se.Settings.AutoTranslate;
        if (ollama?.LocalQueuePreset == true)
        {
            ollama.LocalModel = string.IsNullOrWhiteSpace(ModelText) ? "qwen3.5:latest" : ModelText.Trim();
        }
        if (advanced != null)
        {
            advanced.AdditionalInstructions = instructions;
        }

        try
        {
            return await StartTranslation(translator, async (source, target, token) =>
            {
                var dictionary = IsPostProcessDictionaryActive
                    ? TranslationPostProcessDictionary.Get(source, target, Se.TranslationPostProcessDictionariesFolder)
                    : null;
                // This profile is only used as input to the checkpoint hash, never written to disk.
                var profile = JsonSerializer.Serialize(new
                {
                    translator.Name, ModelText, ApiUrlText, Source = source.Code, Target = target.Code,
                    Settings = advanced?.Settings, Instructions = advanced?.AdditionalInstructions, IsPostProcessDictionaryActive,
                    LocalQwen = ollama?.LocalQueuePreset, SeparateLines = settings.IsTranslateEachLineSeparately(translator.Name),
                    settings.KeepMusicLinesUntranslated, settings.DeepLFormality
                });
                var options = new MkvQueueSettings(from, to, profile, track, merge, ffmpeg, resume);
                await run(options, async (rows, start, save, ct) =>
                {
                    var completed = new List<TranslateRow>();
                    await TranslateRange(rows, start, save, source, target, translator, ct, completed);
                    ct.ThrowIfCancellationRequested();
                    if (dictionary != null)
                    {
                        foreach (var row in rows)
                        {
                            var rule = dictionary.Match(row.Text, row.TranslatedText);
                            if (rule?.Replacement is { } replacement)
                            {
                                row.TranslatedText = replacement;
                            }
                        }
                    }
                }, token);
            });
        }
        finally
        {
            if (advanced != null)
            {
                advanced.AdditionalInstructions = string.Empty;
            }
        }
    }
}
