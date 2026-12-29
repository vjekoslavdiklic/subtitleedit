using Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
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

    private bool _localQwen;

    internal void UseLocalQwen(bool croatian = false)
    {
        var source = SelectedSourceLanguage;
        var target = SelectedTargetLanguage;
        var engine = AutoTranslators.OfType<OllamaAdvancedTranslate>().First();
        SetAutoTranslatorEngine(engine);
        UpdateSourceLanguages(engine);
        UpdateTargetLanguages(engine);
        SelectedSourceLanguage = croatian ? FindLanguage(SourceLanguages, "en") : FindSameLanguage(source, SourceLanguages) ?? SelectedSourceLanguage;
        SelectedTargetLanguage = croatian ? FindLanguage(TargetLanguages, "hr") : FindSameLanguage(target, TargetLanguages) ?? SelectedTargetLanguage;
        ApiUrlText = OllamaAdvancedTranslate.DefaultUrl;
        ApiKeyText = string.Empty;
        ModelText = "qwen3.5:latest";
        _localQwen = true;
    }

    internal async Task<bool> RunFoldersAsync(int track, bool mux, bool checksums, bool resume, string instructions,
        Func<MkvQueueSettings, MkvFolderJob.Translate, CancellationToken, Task> run)
    {
        var from = MkvFolderJob.Language(SelectedSourceLanguage);
        var to = MkvFolderJob.Language(SelectedTargetLanguage);
        if (from == null || to == null || from == to)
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

        var translator = SelectedAutoTranslator;
        var advanced = translator as AdvancedTranslatorBase;
        var ollama = translator as OllamaAdvancedTranslate;
        var settings = Se.Settings.AutoTranslate;
        var savedOllama = (settings.OllamaAdvancedUrl, settings.OllamaAdvancedApiKey, settings.OllamaAdvancedModel);
        if (ollama != null)
        {
            ollama.LocalQueuePreset = _localQwen && ApiUrlText == OllamaAdvancedTranslate.DefaultUrl &&
                ModelText == "qwen3.5:latest" && string.IsNullOrEmpty(ApiKeyText);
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
            if (ollama?.LocalQueuePreset == true)
            {
                (settings.OllamaAdvancedUrl, settings.OllamaAdvancedApiKey, settings.OllamaAdvancedModel) = savedOllama;
                ollama.LocalQueuePreset = false;
            }
            if (advanced != null)
            {
                advanced.AdditionalInstructions = string.Empty;
            }
        }
    }
}
