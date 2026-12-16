using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using HarmonyLib;

namespace PKCore.Patches
{
    /// <summary>
    /// Accelerates Save/Load menu opening by caching decoded save JSON in RAM and
    /// in BepInEx's cache directory (BepInEx/cache/PKCore/SaveCache) — completely
    /// outside the PKCore mod folder so mod packaging stays clean.
    ///
    /// Every entry is validated against the real save file's LastWriteTimeUtc and Length
    /// (plus Suikoden Fix's decrypted JSON if present), and invalidated immediately on
    /// SystemSave.Save / SystemSave.Delete so stale save data can never be returned.
    /// </summary>
    [HarmonyPatch]
    public static class SaveLoadCachePatch
    {
        private sealed class CacheEntry
        {
            public string Stamp;
            public string DecodedJson;
        }

        private static readonly Dictionary<string, CacheEntry> s_ramCache =
            new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);

        private static readonly object s_lock = new object();

        private static string s_cachedInstallDir;
        private static string s_cachedAccountId;
        private static string s_cacheDir;

        // Per-menu-open diagnostics
        private static Stopwatch s_menuStopwatch;
        private static int s_ramHits;
        private static int s_diskHits;
        private static int s_misses;
        private static bool s_trackingMenu;

        // Scoped flag set while a SystemSave.Load call was already satisfied from cache,
        // so Suikoden Fix's EditSavePatch.Load prefix does not redundantly re-read, LitJson-parse,
        // PBKDF2/AES re-encrypt, and re-invoke the callback for already-cached slots.
        [ThreadStatic]
        private static bool s_cacheHitActive;

        /// <summary>
        /// Installs a lightweight compatibility prefix on Suikoden Fix's EditSavePatch.Load
        /// (when present) so cached SystemSave.Load hits do not trigger redundant disk reads,
        /// JSON formatting, and PBKDF2/AES re-encryption on every save slot.
        /// </summary>
        public static void PatchSuikodenFixCompat(Harmony harmony)
        {
            if (harmony == null)
                return;

            try
            {
                var suikodenFixAsm = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => string.Equals(a.GetName().Name, "Suikoden_Fix", StringComparison.OrdinalIgnoreCase));
                if (suikodenFixAsm == null)
                    return;

                var editSavePatchType = suikodenFixAsm.GetType("Suikoden_Fix.Patches.EditSavePatch");
                var loadMethod = editSavePatchType?.GetMethod(
                    "Load",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

                if (loadMethod == null)
                    return;

                var prefix = typeof(SaveLoadCachePatch).GetMethod(
                    nameof(EditSavePatch_Load_Prefix),
                    BindingFlags.NonPublic | BindingFlags.Static);

                harmony.Patch(loadMethod, prefix: new HarmonyMethod(prefix));
                Plugin.Log.LogInfo("[SaveLoadCache] Installed Suikoden Fix EditSavePatch.Load cache-hit bypass.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[SaveLoadCache] Failed to install Suikoden Fix compatibility patch: {ex.Message}");
            }
        }

        private static bool EditSavePatch_Load_Prefix(ref bool __result)
        {
            if (!s_cacheHitActive)
                return true;

            // Keep original SystemSave.Load skipped without re-reading or re-encrypting the decrypted JSON
            __result = false;
            return false;
        }

        private static string GetCacheDirectory()
        {
            if (s_cacheDir == null)
            {
                s_cacheDir = Path.Combine(Paths.CachePath, "PKCore", "SaveCache");
            }
            return s_cacheDir;
        }

        private static bool TryResolvePaths(string savePath, out string nativeFullPath, out string suikodenFixPath)
        {
            nativeFullPath = null;
            suikodenFixPath = null;

            if (string.IsNullOrEmpty(savePath))
                return false;

            try
            {
                if (string.IsNullOrEmpty(s_cachedInstallDir) || string.IsNullOrEmpty(s_cachedAccountId))
                {
                    var steam = SystemSave.GetSteamService();
                    if (steam != null)
                    {
                        if (string.IsNullOrEmpty(s_cachedInstallDir))
                            s_cachedInstallDir = steam.GetAppInstallDir();
                        if (string.IsNullOrEmpty(s_cachedAccountId))
                            s_cachedAccountId = steam.GetAccountID();
                    }
                }

                if (string.IsNullOrEmpty(s_cachedInstallDir) || string.IsNullOrEmpty(s_cachedAccountId))
                    return false;

                string relPath = savePath.Replace("Save/", $"Save/{s_cachedAccountId}/");
                nativeFullPath = Path.Combine(s_cachedInstallDir, relPath);

                // Also track Suikoden Fix decrypted JSON if EditSavePatch is in use
                string normalized = savePath.Replace('\\', '/');
                if (normalized.IndexOf("GSD1/", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string fileName = Path.GetFileNameWithoutExtension(normalized);
                    if (!string.IsNullOrEmpty(fileName))
                    {
                        suikodenFixPath = Path.Combine(Paths.GameRootPath, "SuikodenFix", "Decrypted", "gsd1", fileName + ".json");
                    }
                }
                else if (normalized.IndexOf("GSD2/", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string fileName = Path.GetFileNameWithoutExtension(normalized);
                    if (!string.IsNullOrEmpty(fileName))
                    {
                        suikodenFixPath = Path.Combine(Paths.GameRootPath, "SuikodenFix", "Decrypted", "gsd2", fileName + ".json");
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryBuildStamp(string nativeFullPath, string suikodenFixPath, out string stamp)
        {
            stamp = null;
            try
            {
                long nativeTicks = 0;
                long nativeLen = -1;
                if (!string.IsNullOrEmpty(nativeFullPath) && File.Exists(nativeFullPath))
                {
                    var fi = new FileInfo(nativeFullPath);
                    nativeTicks = fi.LastWriteTimeUtc.Ticks;
                    nativeLen = fi.Length;
                }

                long fixTicks = 0;
                long fixLen = -1;
                if (!string.IsNullOrEmpty(suikodenFixPath) && File.Exists(suikodenFixPath))
                {
                    var fi = new FileInfo(suikodenFixPath);
                    fixTicks = fi.LastWriteTimeUtc.Ticks;
                    fixLen = fi.Length;
                }

                // Neither file exists on disk — let vanilla handle missing save
                if (nativeLen < 0 && fixLen < 0)
                    return false;

                stamp = $"{nativeTicks}|{nativeLen}|{fixTicks}|{fixLen}";
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string GetDiskCacheFilePath(string savePath, bool isHikitugi)
        {
            string accountPart = string.IsNullOrEmpty(s_cachedAccountId) ? "default" : s_cachedAccountId;
            var sb = new StringBuilder(savePath.Length + accountPart.Length + 16);
            sb.Append(accountPart).Append('_');
            if (isHikitugi) sb.Append("hk_");

            for (int i = 0; i < savePath.Length; i++)
            {
                char c = savePath[i];
                if (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_')
                    sb.Append(c);
                else
                    sb.Append('_');
            }

            sb.Append(".cache");
            return Path.Combine(GetCacheDirectory(), sb.ToString());
        }

        private static bool TryReadDiskCache(string cacheFilePath, string expectedStamp, out string decodedJson)
        {
            decodedJson = null;
            try
            {
                if (!File.Exists(cacheFilePath))
                    return false;

                string content = File.ReadAllText(cacheFilePath, Encoding.UTF8);
                int nl = content.IndexOf('\n');
                if (nl <= 0)
                    return false;

                string fileStamp = content.Substring(0, nl).TrimEnd('\r');
                if (!string.Equals(fileStamp, expectedStamp, StringComparison.Ordinal))
                    return false;

                string payload = content.Substring(nl + 1);
                if (string.IsNullOrEmpty(payload))
                    return false;

                decodedJson = payload;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void WriteDiskCache(string cacheFilePath, string stamp, string decodedJson)
        {
            try
            {
                if (string.IsNullOrEmpty(decodedJson))
                    return;

                string dir = Path.GetDirectoryName(cacheFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                File.WriteAllText(cacheFilePath, stamp + "\n" + decodedJson, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug($"[SaveLoadCache] Failed writing disk cache '{cacheFilePath}': {ex.Message}");
            }
        }

        private static void InvalidatePath(string savePath)
        {
            if (string.IsNullOrEmpty(savePath))
                return;

            lock (s_lock)
            {
                s_ramCache.Remove(savePath + "|0");
                s_ramCache.Remove(savePath + "|1");
            }

            try
            {
                string f0 = GetDiskCacheFilePath(savePath, false);
                if (File.Exists(f0)) File.Delete(f0);

                string f1 = GetDiskCacheFilePath(savePath, true);
                if (File.Exists(f1)) File.Delete(f1);
            }
            catch { }
        }

        [HarmonyPatch(typeof(UISaveLoadBase), nameof(UISaveLoadBase.Init))]
        [HarmonyPrefix]
        public static void UISaveLoadBase_Init_Prefix()
        {
            s_ramHits = 0;
            s_diskHits = 0;
            s_misses = 0;
            s_trackingMenu = true;
            s_menuStopwatch = Stopwatch.StartNew();
        }

        [HarmonyPatch(typeof(UISaveLoadBase), nameof(UISaveLoadBase.OnPostSetupItems))]
        [HarmonyPostfix]
        public static void UISaveLoadBase_OnPostSetupItems_Postfix()
        {
            if (!s_trackingMenu)
                return;

            s_trackingMenu = false;
            long elapsedMs = s_menuStopwatch != null ? s_menuStopwatch.ElapsedMilliseconds : 0;
            s_menuStopwatch?.Stop();

            int total = s_ramHits + s_diskHits + s_misses;
            if (total > 0)
            {
                Plugin.Log.LogInfo(
                    $"[SaveLoadCache] Menu ready in {elapsedMs}ms " +
                    $"(loads={total}: {s_ramHits} RAM, {s_diskHits} disk cache, {s_misses} decrypted)");
            }
        }

        [HarmonyPatch(typeof(SystemSave), nameof(SystemSave.Load))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool SystemSave_Load_Prefix(string path, ref Il2CppSystem.Action<string> cb, bool isHikitugi)
        {
            s_cacheHitActive = false;

            if (string.IsNullOrEmpty(path) || cb == null)
                return true;

            if (!TryResolvePaths(path, out string nativeFullPath, out string fixPath))
                return true;

            if (!TryBuildStamp(nativeFullPath, fixPath, out string stamp))
                return true;

            string ramKey = path + (isHikitugi ? "|1" : "|0");

            // 1. RAM cache hit (<0.01ms)
            lock (s_lock)
            {
                if (s_ramCache.TryGetValue(ramKey, out var entry) &&
                    string.Equals(entry.Stamp, stamp, StringComparison.Ordinal))
                {
                    s_ramHits++;
                    s_cacheHitActive = true;
                    cb.Invoke(entry.DecodedJson);
                    return false;
                }
            }

            // 2. Disk cache hit in BepInEx/cache/PKCore/SaveCache (<0.2ms, skips PBKDF2 + AES)
            string diskCachePath = GetDiskCacheFilePath(path, isHikitugi);
            if (TryReadDiskCache(diskCachePath, stamp, out string diskJson))
            {
                lock (s_lock)
                {
                    s_ramCache[ramKey] = new CacheEntry { Stamp = stamp, DecodedJson = diskJson };
                }
                s_diskHits++;
                s_cacheHitActive = true;
                cb.Invoke(diskJson);
                return false;
            }

            // 3. Cache miss — let original SystemSave.Load (and any other mod patches) run,
            //    capture the decoded JSON from the callback, and cache it for next time.
            s_misses++;
            var originalCb = cb;
            string capturedPath = path;
            string capturedNative = nativeFullPath;
            string capturedFix = fixPath;
            string capturedRamKey = ramKey;
            string capturedDiskPath = diskCachePath;
            string capturedStamp = stamp;

            cb = (Il2CppSystem.Action<string>)((string decodedJson) =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(decodedJson))
                    {
                        // Re-read stamp in case another mod (e.g. EditSavePatch) updated the decrypted file during Load
                        if (!TryBuildStamp(capturedNative, capturedFix, out string finalStamp))
                            finalStamp = capturedStamp;

                        lock (s_lock)
                        {
                            s_ramCache[capturedRamKey] = new CacheEntry
                            {
                                Stamp = finalStamp,
                                DecodedJson = decodedJson
                            };
                        }

                        WriteDiskCache(capturedDiskPath, finalStamp, decodedJson);
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogDebug($"[SaveLoadCache] Cache store error for '{capturedPath}': {ex.Message}");
                }

                originalCb?.Invoke(decodedJson);
            });

            return true;
        }

        [HarmonyPatch(typeof(SystemSave), nameof(SystemSave.Load))]
        [HarmonyFinalizer]
        public static void SystemSave_Load_Finalizer()
        {
            s_cacheHitActive = false;
        }

        [HarmonyPatch(typeof(SystemSave), nameof(SystemSave.Save))]
        [HarmonyPrefix]
        public static void SystemSave_Save_Prefix(string path)
        {
            InvalidatePath(path);
        }

        [HarmonyPatch(typeof(SystemSave), nameof(SystemSave.Save))]
        [HarmonyPostfix]
        public static void SystemSave_Save_Postfix(string path)
        {
            InvalidatePath(path);
        }

        [HarmonyPatch(typeof(SystemSave), nameof(SystemSave.Delete))]
        [HarmonyPrefix]
        public static void SystemSave_Delete_Prefix(string path)
        {
            InvalidatePath(path);
        }
    }
}
