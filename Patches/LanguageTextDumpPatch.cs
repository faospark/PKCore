using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace PKCore.Patches;

/// <summary>
/// One-shot Addressables text dumper.
/// When ModConfiguration.DumpAllLanguageTexts is enabled, waits for Addressables to initialize,
/// discovers all TextAsset tables across S1, S2, and Shared for all built-in languages,
/// decodes them natively via TextMasterData.TextSet.ReadBin, and exports UTF-8 JSON files to:
///   PKCore/Languages/dump/{s1,s2,shared}/{langCode}/{tableName}.json
/// Automatically resets DumpAllLanguageTexts back to false on completion.
/// </summary>
public static class LanguageTextDumpPatch
{
    private enum DumpState
    {
        Idle,
        WaitingForAddressables,
        Dumping,
        Finished
    }

    private sealed class DumpItem
    {
        public string PrimaryKey;
        public string InternalId;
        public IResourceLocation Location;
    }

    private sealed class ActiveLoad
    {
        public DumpItem Item;
        public AsyncOperationHandle<TextAsset> Handle;
    }

    private const int MaxConcurrentLoads = 4;
    private const float InitialWaitSeconds = 2.0f;

    private static DumpState _state = DumpState.Idle;
    private static float _waitTimer = 0f;
    private static string _dumpRoot;

    private static readonly Queue<DumpItem> _pending = new();
    private static readonly List<ActiveLoad> _active = new();
    private static readonly Dictionary<string, string> _extToLangCode = new(StringComparer.OrdinalIgnoreCase);

    private static int _totalQueued = 0;
    private static int _processed = 0;
    private static int _dumpedBinFiles = 0;
    private static int _dumpedJsonFiles = 0;
    private static int _skippedNonText = 0;
    private static int _failedLoads = 0;
    private static long _totalStrings = 0;

    // Breakdown: game -> lang -> (files, strings)
    private static readonly Dictionary<string, Dictionary<string, (int Files, long Strings)>> _stats =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<string> _skippedSamples = new();
    private static readonly List<string> _failedSamples = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static void Initialize()
    {
        if (Plugin.Config?.DumpAllLanguageTexts?.Value != true)
            return;

        _dumpRoot = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "Languages", "dump");
        Directory.CreateDirectory(Path.Combine(_dumpRoot, "s1"));
        Directory.CreateDirectory(Path.Combine(_dumpRoot, "s2"));
        Directory.CreateDirectory(Path.Combine(_dumpRoot, "shared"));

        _state = DumpState.WaitingForAddressables;
        _waitTimer = 0f;

        Plugin.Log.LogInfo($"[LanguageDump] Armed! Will dump all game text tables to: {_dumpRoot}");
    }

    public static void Update()
    {
        if (_state == DumpState.Idle || _state == DumpState.Finished)
            return;

        if (_state == DumpState.WaitingForAddressables)
        {
            _waitTimer += Time.unscaledDeltaTime;
            if (_waitTimer < InitialWaitSeconds)
                return;

            if (TryDiscoverTextAssets())
            {
                _state = DumpState.Dumping;
            }
            else if (_waitTimer > 30f)
            {
                Plugin.Log.LogWarning("[LanguageDump] Timed out waiting for Addressables ResourceLocators.");
                _state = DumpState.Finished;
            }
            return;
        }

        if (_state == DumpState.Dumping)
        {
            PumpActiveLoads();
            StartMoreLoads();

            if (_active.Count == 0 && _pending.Count == 0)
            {
                FinalizeDump();
                _state = DumpState.Finished;
            }
        }
    }

    private static void BuildLangExtMap()
    {
        _extToLangCode.Clear();

        // Fallback defaults
        _extToLangCode["jp"] = "ja";
        _extToLangCode["ja"] = "ja";
        _extToLangCode["en"] = "en";
        _extToLangCode["us"] = "en";
        _extToLangCode["fr"] = "fr";
        _extToLangCode["it"] = "it";
        _extToLangCode["de"] = "de";
        _extToLangCode["es"] = "es";
        _extToLangCode["sp"] = "es";
        _extToLangCode["zh-hant"] = "zh-TW";
        _extToLangCode["zh_hant"] = "zh-TW";
        _extToLangCode["zh-tw"] = "zh-TW";
        _extToLangCode["zhtw"] = "zh-TW";
        _extToLangCode["tc"] = "zh-TW";
        _extToLangCode["tw"] = "zh-TW";
        _extToLangCode["zh-hans"] = "zh-CN";
        _extToLangCode["zh_hans"] = "zh-CN";
        _extToLangCode["zh-cn"] = "zh-CN";
        _extToLangCode["zhcn"] = "zh-CN";
        _extToLangCode["sc"] = "zh-CN";
        _extToLangCode["cn"] = "zh-CN";
        _extToLangCode["ko"] = "ko";
        _extToLangCode["kr"] = "ko";

        try
        {
            var langExt = TextMasterData.LangExt;
            if (langExt != null)
            {
                foreach (var kvp in langExt)
                {
                    string ext = kvp.Value;
                    if (string.IsNullOrWhiteSpace(ext)) continue;
                    string cleanExt = ext.Trim().TrimStart('_', '.');
                    string code = MapLangEnumToCode(kvp.Key);
                    _extToLangCode[cleanExt] = code;
                    Plugin.Log.LogInfo($"[LanguageDump] TextMasterData.LangExt[{kvp.Key}] = \"{ext}\" -> {code}");
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[LanguageDump] Could not read TextMasterData.LangExt: {ex.Message}");
        }
    }

    private static string MapLangEnumToCode(TextMasterData.Lang lang) => lang switch
    {
        TextMasterData.Lang.Japanese => "ja",
        TextMasterData.Lang.English => "en",
        TextMasterData.Lang.French => "fr",
        TextMasterData.Lang.Italian => "it",
        TextMasterData.Lang.German => "de",
        TextMasterData.Lang.Spanish => "es",
        TextMasterData.Lang.ChineseZhHant => "zh-TW",
        TextMasterData.Lang.ChineseZhHans => "zh-CN",
        _ => lang.ToString()
    };

    private static bool TryDiscoverTextAssets()
    {
        try
        {
            var locators = Addressables.ResourceLocators;
            if (locators == null)
                return false;

            var textAssetType = Il2CppType.Of<TextAsset>();
            string textPathHint = null;
            try { textPathHint = TextMasterData.TextPath; } catch { }

            BuildLangExtMap();

            var seenInternalIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int locatorCount = 0;

            var enumerator = locators.GetEnumerator();
            var baseEnum = enumerator.Cast<Il2CppSystem.Collections.IEnumerator>();
            while (baseEnum.MoveNext())
            {
                var locator = enumerator.Current;
                if (locator == null) continue;
                locatorCount++;

                var map = locator.TryCast<ResourceLocationMap>();
                if (map == null || map.Locations == null) continue;

                foreach (var entry in map.Locations)
                {
                    var list = entry.Value;
                    if (list == null) continue;

                    var col = list.Cast<Il2CppSystem.Collections.Generic.ICollection<IResourceLocation>>();
                    int count = col.Count;
                    for (int i = 0; i < count; i++)
                    {
                        var loc = list[i];
                        if (loc == null) continue;

                        if (loc.ResourceType != textAssetType)
                            continue;

                        string primaryKey = loc.PrimaryKey ?? "";
                        string internalId = loc.InternalId ?? primaryKey;

                        if (string.IsNullOrEmpty(internalId) || !seenInternalIds.Add(internalId))
                            continue;

                        if (!IsCandidateTextAsset(primaryKey, internalId, textPathHint))
                            continue;

                        _pending.Enqueue(new DumpItem
                        {
                            PrimaryKey = primaryKey,
                            InternalId = internalId,
                            Location = loc
                        });
                    }
                }
            }

            if (locatorCount == 0)
                return false;

            _totalQueued = _pending.Count;
            Plugin.Log.LogInfo($"[LanguageDump] Discovered {_totalQueued} candidate TextAsset(s) across {locatorCount} Addressables locator(s) (TextPath=\"{textPathHint}\"). Starting dump...");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LanguageDump] Error discovering Addressables text assets: {ex}");
            return false;
        }
    }

    private static bool IsCandidateTextAsset(string primaryKey, string internalId, string textPathHint)
    {
        string combined = primaryKey + "|" + internalId;

        if (!string.IsNullOrEmpty(textPathHint) &&
            combined.IndexOf(textPathHint, StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        if (combined.IndexOf("text", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        if (combined.IndexOf("message", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        if (combined.IndexOf("_tbl", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        return false;
    }

    private static void StartMoreLoads()
    {
        while (_active.Count < MaxConcurrentLoads && _pending.Count > 0)
        {
            var item = _pending.Dequeue();
            try
            {
                var handle = Addressables.LoadAssetAsync<TextAsset>(item.Location);
                _active.Add(new ActiveLoad { Item = item, Handle = handle });
            }
            catch (Exception ex)
            {
                _processed++;
                _failedLoads++;
                if (_failedSamples.Count < 30)
                    _failedSamples.Add($"{item.PrimaryKey}: {ex.Message}");
            }
        }
    }

    private static void PumpActiveLoads()
    {
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var active = _active[i];
            if (!active.Handle.IsDone)
                continue;

            _active.RemoveAt(i);
            _processed++;

            try
            {
                if (active.Handle.Status == AsyncOperationStatus.Succeeded && active.Handle.Result != null)
                {
                    ProcessTextAsset(active.Item, active.Handle.Result);
                }
                else
                {
                    _failedLoads++;
                    if (_failedSamples.Count < 30)
                        _failedSamples.Add($"{active.Item.PrimaryKey} (Status={active.Handle.Status})");
                }
            }
            catch (Exception ex)
            {
                _failedLoads++;
                if (_failedSamples.Count < 30)
                    _failedSamples.Add($"{active.Item.PrimaryKey}: {ex.Message}");
            }
            finally
            {
                try { Addressables.Release(active.Handle); } catch { }
            }

            if (_processed % 25 == 0 || _processed == _totalQueued)
            {
                Plugin.Log.LogInfo($"[LanguageDump] Progress: {_processed}/{_totalQueued} | Bin tables: {_dumpedBinFiles} ({_totalStrings:N0} strings) | Raw JSON: {_dumpedJsonFiles} | Skipped: {_skippedNonText} | Failed: {_failedLoads}");
            }
        }
    }

    private static void ProcessTextAsset(DumpItem item, TextAsset asset)
    {
        string key = !string.IsNullOrEmpty(item.PrimaryKey) ? item.PrimaryKey : asset.name;
        string game = DetectGame(key, item.InternalId);
        string lang = DetectLanguage(key, item.InternalId, asset);
        bool isDedupTable = key.IndexOf("_tbl", StringComparison.OrdinalIgnoreCase) >= 0;
        string cleanName = MakeCleanTableName(key, game, isDedupTable);

        // 1. Primary path: JSON TextMasterObject ({ "textList": [...] }) or DupTextTable ({ "tableList": [...] })
        try
        {
            string rawText = asset.text;
            if (!string.IsNullOrWhiteSpace(rawText))
            {
                string trimmed = rawText.TrimStart();
                if (trimmed.StartsWith("{") || trimmed.StartsWith("["))
                {
                    using var doc = JsonDocument.Parse(trimmed);
                    var root = doc.RootElement;

                    JsonElement textListEl = default;
                    bool hasTextList = root.ValueKind == JsonValueKind.Object &&
                                       root.TryGetProperty("textList", out textListEl) &&
                                       textListEl.ValueKind == JsonValueKind.Array;

                    JsonElement tableListEl = default;
                    bool hasTableList = root.ValueKind == JsonValueKind.Object &&
                                        root.TryGetProperty("tableList", out tableListEl) &&
                                        tableListEl.ValueKind == JsonValueKind.Array;

                    if (hasTextList || hasTableList)
                    {
                        string outDir = isDedupTable
                            ? Path.Combine(_dumpRoot, game)
                            : Path.Combine(_dumpRoot, game, lang);
                        Directory.CreateDirectory(outDir);

                        string outPath = Path.Combine(outDir, $"{cleanName}.json");
                        string prettyJson = JsonSerializer.Serialize(root, JsonOptions);
                        File.WriteAllText(outPath, prettyJson, Encoding.UTF8);

                        _dumpedJsonFiles++;
                        if (hasTextList)
                        {
                            int count = textListEl.GetArrayLength();
                            _totalStrings += count;
                            RecordStat(game, lang, count);
                        }
                        else if (hasTableList)
                        {
                            RecordStat(game, "tbl", tableListEl.GetArrayLength());
                        }
                        return;
                    }
                }
            }
        }
        catch
        {
            // Not JSON — fall through to binary TextSet.ReadBin
        }

        // 2. Fallback: native binary TextMasterData.TextSet.ReadBin
        try
        {
            var textSet = new TextMasterData.TextSet();
            textSet.ReadBin(asset);

            if (textSet.fileNodes != null && textSet.fileNodes.Count > 0)
            {
                var sorted = new SortedDictionary<uint, string>();
                foreach (var kvp in textSet.fileNodes)
                {
                    sorted[kvp.Key] = kvp.Value ?? "";
                }

                string outDir = Path.Combine(_dumpRoot, game, lang);
                Directory.CreateDirectory(outDir);
                string outPath = Path.Combine(outDir, $"{cleanName}.json");

                var entries = new List<Dictionary<string, object>>(sorted.Count);
                foreach (var kvp in sorted)
                {
                    entries.Add(new Dictionary<string, object>
                    {
                        ["id"] = kvp.Key,
                        ["text"] = kvp.Value
                    });
                }

                var payload = new Dictionary<string, object> { ["textList"] = entries };
                File.WriteAllText(outPath, JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8);

                _dumpedBinFiles++;
                _totalStrings += sorted.Count;
                RecordStat(game, lang, sorted.Count);
                return;
            }
        }
        catch
        {
            // Ignore non-TextMasterData binary assets
        }

        _skippedNonText++;
        if (_skippedSamples.Count < 40)
            _skippedSamples.Add(key);
    }

    private static string MakeCleanTableName(string key, string game, bool isDedupTable)
    {
        string lower = (key ?? "").ToLowerInvariant();
        if (isDedupTable)
        {
            if (game == "s1") return "text_gsd1_tbl";
            if (game == "s2") return "text_gsd2_tbl";
        }
        if (lower.Contains("text_gsd1")) return "text_gsd1";
        if (lower.Contains("text_gsd2")) return "text_gsd2";
        if (lower.Contains("text_add")) return "text_add";
        return MakeSafeFileName(key);
    }

    private static string DetectGame(string primaryKey, string internalId)
    {
        string s = (primaryKey + " " + internalId).ToLowerInvariant();
        if (s.Contains("gsd1") || s.Contains("/s1/") || s.Contains("_s1_"))
            return "s1";
        if (s.Contains("gsd2") || s.Contains("/s2/") || s.Contains("_s2_"))
            return "s2";
        return "shared";
    }

    private static string DetectLanguage(string primaryKey, string internalId, TextAsset asset)
    {
        // Check filename / key tokens first (e.g. text_gsd1_en, message_jp, ..._zh-Hant)
        string fileName = Path.GetFileNameWithoutExtension(primaryKey ?? "");
        if (string.IsNullOrEmpty(fileName))
            fileName = Path.GetFileNameWithoutExtension(internalId ?? "");

        string lower = fileName.ToLowerInvariant();

        // Check multi-part known language codes first
        if (lower.Contains("zh-hant") || lower.Contains("zh_hant") || lower.Contains("zh-tw") || lower.Contains("zh_tw") || lower.EndsWith("_tc"))
            return "zh-TW";
        if (lower.Contains("zh-hans") || lower.Contains("zh_hans") || lower.Contains("zh-cn") || lower.Contains("zh_cn") || lower.EndsWith("_sc"))
            return "zh-CN";

        // Split tokens by '_', '/', '.', '-'
        var tokens = lower.Split(new[] { '_', '/', '\\', '.' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = tokens.Length - 1; i >= 0; i--)
        {
            string tok = tokens[i];
            if (_extToLangCode.TryGetValue(tok, out string mapped))
                return mapped;
        }

        // Also check path segments in full primaryKey/internalId
        string pathLower = (primaryKey + "/" + internalId).ToLowerInvariant();
        var segments = pathLower.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = segments.Length - 1; i >= 0; i--)
        {
            string seg = segments[i];
            if (_extToLangCode.TryGetValue(seg, out string mapped))
                return mapped;
        }

        // Fallback: inspect binary header FileInfo.language_id_ if present
        try
        {
            var bytes = asset.bytes;
            // TextMasterData binary header: FileHeader (identifier + file_size + version + encryption + padding) + FileInfo
            // If undecodable from path, label as "unknown" so it's easy to spot in dump_summary.json
            if (bytes != null && bytes.Length > 24)
            {
                // Leave as "unknown" unless path matched — avoids mislabeling non-standard headers
            }
        }
        catch { }

        return "unknown";
    }

    private static string MakeSafeFileName(string key)
    {
        string name = key ?? "unnamed";
        // Strip common leading prefixes to keep filenames concise and readable
        name = name.Replace('\\', '/');
        if (name.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            name = name.Substring("Assets/".Length);

        // Replace path separators with "__" so folder hierarchy stays unambiguous without creating deep nesting
        name = name.Replace('/', '_');

        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');

        if (name.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase))
            name = name.Substring(0, name.Length - 6);
        else if (name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            name = name.Substring(0, name.Length - 4);
        else if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            name = name.Substring(0, name.Length - 5);

        return string.IsNullOrWhiteSpace(name) ? "unnamed" : name;
    }

    private static void RecordStat(string game, string lang, int stringCount)
    {
        if (!_stats.TryGetValue(game, out var byLang))
        {
            byLang = new Dictionary<string, (int, long)>(StringComparer.OrdinalIgnoreCase);
            _stats[game] = byLang;
        }

        byLang.TryGetValue(lang, out var cur);
        byLang[lang] = (cur.Files + 1, cur.Strings + stringCount);
    }

    private static void FinalizeDump()
    {
        try
        {
            var breakdown = new Dictionary<string, Dictionary<string, object>>();
            foreach (var g in _stats)
            {
                var langObj = new Dictionary<string, object>();
                foreach (var l in g.Value)
                {
                    langObj[l.Key] = new { files = l.Value.Files, strings = l.Value.Strings };
                }
                breakdown[g.Key] = langObj;
            }

            var langExtDump = new Dictionary<string, string>();
            try
            {
                if (TextMasterData.LangExt != null)
                {
                    foreach (var kvp in TextMasterData.LangExt)
                        langExtDump[kvp.Key.ToString()] = kvp.Value;
                }
            }
            catch { }

            string textPath = "";
            string textFileFormat = "";
            string textBinMain = "";
            try { textPath = TextMasterData.TextPath; } catch { }
            try { textFileFormat = TextMasterData.TextFileFormat; } catch { }
            try { textBinMain = TextMasterData.TEXT_BIN_MAIN; } catch { }

            var summary = new Dictionary<string, object>
            {
                ["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ["dumpRoot"] = _dumpRoot,
                ["textMasterData"] = new
                {
                    TextPath = textPath,
                    TextFileFormat = textFileFormat,
                    TEXT_BIN_MAIN = textBinMain,
                    LangExt = langExtDump
                },
                ["totals"] = new
                {
                    candidateAssets = _totalQueued,
                    dumpedBinTables = _dumpedBinFiles,
                    dumpedRawJsonFiles = _dumpedJsonFiles,
                    totalStrings = _totalStrings,
                    skippedNonText = _skippedNonText,
                    failedLoads = _failedLoads
                },
                ["breakdown"] = breakdown,
                ["skippedSamples"] = _skippedSamples,
                ["failedSamples"] = _failedSamples
            };

            string summaryPath = Path.Combine(_dumpRoot, "dump_summary.json");
            File.WriteAllText(summaryPath, JsonSerializer.Serialize(summary, JsonOptions), Encoding.UTF8);

            // Auto-reset toggle so the next launch doesn't re-dump
            if (Plugin.Config?.DumpAllLanguageTexts != null)
            {
                Plugin.Config.DumpAllLanguageTexts.Value = false;
            }

            Plugin.Log.LogInfo("=================================================================");
            Plugin.Log.LogInfo($"[LanguageDump] COMPLETE! Dumped {_dumpedBinFiles} binary tables ({_totalStrings:N0} strings) + {_dumpedJsonFiles} raw JSON files.");
            Plugin.Log.LogInfo($"[LanguageDump] Output folder: {_dumpRoot}");
            Plugin.Log.LogInfo($"[LanguageDump] Summary written to: {summaryPath}");
            Plugin.Log.LogInfo("[LanguageDump] DumpAllLanguageTexts has been automatically reset to false.");
            Plugin.Log.LogInfo("=================================================================");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LanguageDump] Error finalizing dump: {ex}");
        }
    }
}
