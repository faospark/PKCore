extern alias GSD1;

using BepInEx;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PKCore.Patches
{
    /// <summary>
    /// Expands the Suikoden 1 Event Viewer in the Gallery (UIGallery01) with 8 additional story scenes
    /// inserted in chronological order at slots #4-#11 (shifting vanilla S1 #4 to #12, and S2 #1-#12 to #13-#24):
    ///   #4  (ID 105): Mathiu Joins the Liberation Army - Seika Village (vb1, map 5)
    ///   #5  (ID 100): Gremio's Sacrifice at Soniere Prison (vd5, map 1)
    ///   #6  (ID 101): Tir's Final Duel with His Father - Post-Duel (vb7d, map 1)
    ///   #7  (ID 106): Ted's Sacrifice at Seek Valley (vf4, map 0)
    ///   #8  (ID 102): Futch's Journey to the Floating Garden (va9, map 0)
    ///   #9  (ID 108): Five Tiger Generals - Pre-Shasarazade Unused Scene (vb5b3, map 5)
    ///   #10 (ID 107): Sanchez's Betrayal at Shasarazade (vs2, map 0)
    ///   #11 (ID 104): Gremio's Revival - 108 Stars (vb5c4, map 8)
    ///   #12 (ID 103): Joshua Helping Leknaat at the Final Battle - Pre-Finale (vaad, map 0)
    ///
    /// Custom thumbnails and optional JSON snapshot overrides are loaded from:
    ///   BepInEx\plugins\PKCore\EventViewer\
    /// </summary>
    [HarmonyPatch]
    public static class S1EventViewerPatch
    {
        private const string CUSTOM_THUMB_PREFIX = "pkcore:";
        private const string FALLBACK_VANILLA_THUMB = "share/hd/ui/gallery/omake/omake_086";

        private const int CUSTOM_ID_BASE = 100;
        private const int CUSTOM_ID_GREMIO = 100;  // Slot #5  (UI index 4)
        private const int CUSTOM_ID_TEO = 101;     // Slot #6  (UI index 5)
        private const int CUSTOM_ID_FUTCH = 102;       // Slot #8  (UI index 7)
        private const int CUSTOM_ID_JOSHUA = 103;      // Slot #12 (UI index 11)
        private const int CUSTOM_ID_REVIVAL = 104;     // Slot #11 (UI index 10)
        private const int CUSTOM_ID_MATHIU = 105;      // Slot #4  (UI index 3)
        private const int CUSTOM_ID_TED = 106;         // Slot #7  (UI index 6)
        private const int CUSTOM_ID_SANCHEZ = 107;     // Slot #10 (UI index 9)
        private const int CUSTOM_ID_FIVE_TIGERS = 108; // Slot #9  (UI index 8)
        private const int CUSTOM_ID_MAX = 108;

        private const int CUSTOM_S1_ADDED = 9;
        private const int NEW_S1_COUNT = 13; // 4 vanilla + 9 custom

        private sealed class CustomEventDef
        {
            public int MemoryId;
            public int UiSlotIndex; // 0-based
            public string Name;
            public string ThumbKey;
            public string SnapshotFile;
            public string VillageLabel;
            public byte MapNo;
            public byte PosX;
            public byte PosY;
            public byte? InitialPlayerDir;
            public int[] PartyCharaCodes;
            public (int Index, byte SetMask, byte ClearMask)[] FlagEdits;
            public bool ForceAll108Stars;
            public bool ExitOnEventEnd;
            public int ExitOnFlagIndex = -1;
            public byte ExitOnFlagMask;
        }

        private static readonly Dictionary<int, CustomEventDef> CustomEvents = new()
        {
            [CUSTOM_ID_MATHIU] = new CustomEventDef
            {
                MemoryId = CUSTOM_ID_MATHIU,
                UiSlotIndex = 3,
                Name = "Mathiu Joins the Liberation Army (Seika Village)",
                ThumbKey = "s1_event_04_mathiu",
                SnapshotFile = "g1mem_105.json",
                VillageLabel = "vb1",
                MapNo = 5,
                PosX = 26,
                PosY = 55,
                InitialPlayerDir = 1, // 0=DOWN, 1=UP in Village_c.next_player_dir (matches vanilla g1mem_003)
                PartyCharaCodes = new[] { 8, 2, 1, 35, -1, -1 },
                FlagEdits = new[] { (10, (byte)(128 | 32), (byte)0), (11, (byte)0, (byte)0xFF), (12, (byte)0, (byte)128) }
            },
            [CUSTOM_ID_GREMIO] = new CustomEventDef
            {
                MemoryId = CUSTOM_ID_GREMIO,
                UiSlotIndex = 4,
                Name = "Gremio's Sacrifice at Soniere Prison",
                ThumbKey = "s1_event_04_gremio",
                SnapshotFile = "g1mem_100.json",
                VillageLabel = "vd5",
                MapNo = 1,
                PosX = 9,
                PosY = 51,
                PartyCharaCodes = new[] { 8, 2, 35, 1, 17, -1 },
                FlagEdits = new[] { (196, (byte)2, (byte)4) }
            },
            [CUSTOM_ID_TEO] = new CustomEventDef
            {
                MemoryId = CUSTOM_ID_TEO,
                UiSlotIndex = 5,
                Name = "Tir's Final Duel with His Father (Post-Duel)",
                ThumbKey = "s1_event_05_teo",
                SnapshotFile = "g1mem_101.json",
                VillageLabel = "vb7d",
                MapNo = 1,
                PosX = 25,
                PosY = 25,
                PartyCharaCodes = new[] { 8, 35, 1, 17, -1, -1 },
                FlagEdits = new[] { (34, (byte)4, (byte)0) }
            },
            [CUSTOM_ID_TED] = new CustomEventDef
            {
                MemoryId = CUSTOM_ID_TED,
                UiSlotIndex = 6,
                Name = "Ted's Sacrifice at Seek Valley",
                ThumbKey = "s1_event_08_ted",
                SnapshotFile = "g1mem_106.json",
                VillageLabel = "vf4",
                MapNo = 0,
                PosX = 30,
                PosY = 45,
                PartyCharaCodes = new[] { 8, 35, 17, 28, 29, 26 },
                FlagEdits = new[] { (209, (byte)1, (byte)2) },
                ExitOnEventEnd = true,
                ExitOnFlagIndex = 209,
                ExitOnFlagMask = 2
            },
            [CUSTOM_ID_FUTCH] = new CustomEventDef
            {
                MemoryId = CUSTOM_ID_FUTCH,
                UiSlotIndex = 7,
                Name = "Futch's Journey to the Floating Garden",
                ThumbKey = "s1_event_06_futch",
                SnapshotFile = "g1mem_102.json",
                VillageLabel = "va9",
                MapNo = 0,
                PosX = 23,
                PosY = 1,
                PartyCharaCodes = new[] { 8, 35, 1, -1, -1, -1 },
                FlagEdits = new[] { (208, (byte)16, (byte)0), (210, (byte)0, (byte)0xFF) }
            },
            [CUSTOM_ID_FIVE_TIGERS] = new CustomEventDef
            {
                MemoryId = CUSTOM_ID_FIVE_TIGERS,
                UiSlotIndex = 8,
                Name = "Five Tiger Generals - Pre-Shasarazade (Unused Scene)",
                ThumbKey = "s1_event_09_fivetigers",
                SnapshotFile = "g1mem_108.json",
                VillageLabel = "vb5b3",
                MapNo = 5,
                PosX = 60,
                PosY = 13,
                PartyCharaCodes = new[] { 8, 35, 17, -1, -1, -1 },
                FlagEdits = new[] { (24, (byte)4, (byte)0), (30, (byte)0, (byte)16) },
                ExitOnEventEnd = true,
                ExitOnFlagIndex = 30,
                ExitOnFlagMask = 16
            },
            [CUSTOM_ID_SANCHEZ] = new CustomEventDef
            {
                MemoryId = CUSTOM_ID_SANCHEZ,
                UiSlotIndex = 9,
                Name = "Sanchez's Betrayal at Shasarazade",
                ThumbKey = "s1_event_10_sanchez",
                SnapshotFile = "g1mem_107.json",
                VillageLabel = "vs2",
                MapNo = 0,
                PosX = 43,
                PosY = 25,
                PartyCharaCodes = new[] { 8, 35, 17, 1, -1, -1 },
                FlagEdits = new[] { (214, (byte)32, (byte)16) }
            },
            [CUSTOM_ID_REVIVAL] = new CustomEventDef
            {
                MemoryId = CUSTOM_ID_REVIVAL,
                UiSlotIndex = 10,
                Name = "Gremio's Revival (108 Stars)",
                ThumbKey = "s1_event_10_revival",
                SnapshotFile = "g1mem_104.json",
                VillageLabel = "vb5c4",
                MapNo = 8,
                PosX = 60,
                PosY = 8,
                PartyCharaCodes = new[] { 8, 35, 17, 1, -1, -1 },
                FlagEdits = new[] { (32, (byte)1, (byte)(2 | 4 | 8 | 16 | 32)) },
                ForceAll108Stars = true,
                ExitOnEventEnd = true,
                ExitOnFlagIndex = 31,
                ExitOnFlagMask = 0x20
            },
            [CUSTOM_ID_JOSHUA] = new CustomEventDef
            {
                MemoryId = CUSTOM_ID_JOSHUA,
                UiSlotIndex = 11,
                Name = "Joshua Helping Leknaat at the Final Battle",
                ThumbKey = "s1_event_07_joshua",
                SnapshotFile = "g1mem_103.json",
                VillageLabel = "vaad",
                MapNo = 0,
                PosX = 24,
                PosY = 24,
                PartyCharaCodes = new[] { 8, 35, 17, -1, -1, -1 },
                FlagEdits = new[] { (32, (byte)128, (byte)0), (33, (byte)0, (byte)0xFF) }
            }
        };

        private static bool _thumbListExpanded;
        private static readonly Dictionary<string, Sprite> _cachedThumbSprites = new(StringComparer.OrdinalIgnoreCase);

        // Launch remap state (GSDTitleSelect.Main Prefix -> Postfix)
        private static bool _remappedLaunch;
        private static int _launchOriginalUiSlot;
        private static bool _launchIsS1;
        private static int _launchTargetMemoryIndex;

        // Active S1 custom event playback state
        private static int _activeCustomEventId = -1;
        private static int _activeTargetArea = -1;
        private static int _activeTargetVil = -1;
        private static bool _exitTriggered;
        private static bool _pendingExitMemory;
        private static readonly HashSet<IntPtr> _customThumbInstances = new();

        private static bool IsEnabled => Plugin.Config?.EnableS1ExtraEventViewer?.Value == true;

        private static bool IsCustomS1MemoryId(int id) => id >= CUSTOM_ID_BASE && id <= CUSTOM_ID_MAX;

        private static string GetEventViewerDir()
        {
            // 1. Primary: {GameRoot}\PKCore\EventViewer
            string pkcoreDir = Path.Combine(Paths.GameRootPath, "PKCore", "EventViewer");
            if (Directory.Exists(pkcoreDir))
                return pkcoreDir;

            string asmPath = typeof(Plugin).Assembly.Location;

            // 2. Resolve symlink target (e.g. BepInEx\plugins\PKCore.dll -> ...\PKCore\bin\Debug\net6.0\PKCore.dll)
            try
            {
                if (!string.IsNullOrEmpty(asmPath))
                {
                    var linkTarget = File.ResolveLinkTarget(asmPath, true);
                    if (linkTarget != null)
                    {
                        string targetDir = Path.GetDirectoryName(linkTarget.FullName);
                        if (!string.IsNullOrEmpty(targetDir))
                        {
                            string besideTarget = Path.Combine(targetDir, "EventViewer");
                            if (Directory.Exists(besideTarget))
                                return besideTarget;
                        }
                    }
                }
            }
            catch { }

            // 2. Next to DLL directly
            string asmDir = Path.GetDirectoryName(asmPath) ?? Paths.PluginPath;
            string besideDll = Path.Combine(asmDir, "EventViewer");
            if (Directory.Exists(besideDll))
                return besideDll;

            // 3. BepInEx\plugins\PKCore\EventViewer
            string pluginSub = Path.Combine(Paths.PluginPath, "PKCore", "EventViewer");
            if (Directory.Exists(pluginSub))
                return pluginSub;

            return besideDll;
        }

        private static Il2CppStringArray _originalEventThumbPath;

        private static void EnsureThumbArrayExpanded()
        {
            if (_thumbListExpanded)
                return;

            var orig = UIGallery01.event_thumb_path;
            if (orig == null || orig.Length != 16)
                return;

            _originalEventThumbPath = orig;

            // New order (25 entries):
            //   0..2:   Vanilla S1 #1..#3 (omake_083..085)
            //   3..11:  Custom  S1 #4..#12 (Mathiu, Gremio, Teo, Ted, Futch, Five Tigers, Sanchez, Gremio Revival, Joshua)
            //   12:     Vanilla S1 #4 -> #13 (omake_086)
            //   13..24: Vanilla S2 #1..#12 -> #14..#25 (omake_087..098)
            var expanded = new Il2CppStringArray(25);
            expanded[0] = orig[0];
            expanded[1] = orig[1];
            expanded[2] = orig[2];
            expanded[3] = CUSTOM_THUMB_PREFIX + CustomEvents[CUSTOM_ID_MATHIU].ThumbKey;
            expanded[4] = CUSTOM_THUMB_PREFIX + CustomEvents[CUSTOM_ID_GREMIO].ThumbKey;
            expanded[5] = CUSTOM_THUMB_PREFIX + CustomEvents[CUSTOM_ID_TEO].ThumbKey;
            expanded[6] = CUSTOM_THUMB_PREFIX + CustomEvents[CUSTOM_ID_TED].ThumbKey;
            expanded[7] = CUSTOM_THUMB_PREFIX + CustomEvents[CUSTOM_ID_FUTCH].ThumbKey;
            expanded[8] = CUSTOM_THUMB_PREFIX + CustomEvents[CUSTOM_ID_FIVE_TIGERS].ThumbKey;
            expanded[9] = CUSTOM_THUMB_PREFIX + CustomEvents[CUSTOM_ID_SANCHEZ].ThumbKey;
            expanded[10] = CUSTOM_THUMB_PREFIX + CustomEvents[CUSTOM_ID_REVIVAL].ThumbKey;
            expanded[11] = CUSTOM_THUMB_PREFIX + CustomEvents[CUSTOM_ID_JOSHUA].ThumbKey;
            expanded[12] = orig[3];
            for (int i = 0; i < 12; i++)
            {
                expanded[13 + i] = orig[4 + i];
            }

            UIGallery01.event_thumb_path = expanded;
            _thumbListExpanded = true;
            Plugin.Log?.LogInfo("[S1EventViewer] Expanded Event Viewer list to 25 entries (13 S1 + 12 S2).");
        }

        private static void RestoreOriginalThumbArray()
        {
            if (!_thumbListExpanded || _originalEventThumbPath == null)
                return;

            UIGallery01.event_thumb_path = _originalEventThumbPath;
            _thumbListExpanded = false;
            Plugin.Log?.LogInfo("[S1EventViewer] Restored vanilla Event Viewer list (16 entries).");
        }

        // =====================================================================
        // 1. UIGallery01.Init — Expand list and fix S1 badge/unlock for slots 4..7
        // =====================================================================

        [HarmonyPatch(typeof(UIGallery01), nameof(UIGallery01.Init))]
        [HarmonyPrefix]
        private static void UIGallery01_Init_Prefix(GSDTitleSelect.State _state)
        {
            if (_state != GSDTitleSelect.State.GalleryEvent)
                return;

            try
            {
                if (IsEnabled)
                    EnsureThumbArrayExpanded();
                else
                    RestoreOriginalThumbArray();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] UIGallery01.Init Prefix error: {ex}");
            }
        }

        [HarmonyPatch(typeof(UIGallery01), nameof(UIGallery01.Init))]
        [HarmonyPostfix]
        private static void UIGallery01_Init_Postfix(UIGallery01 __instance, GSDTitleSelect.State _state)
        {
            if (!IsEnabled || _state != GSDTitleSelect.State.GalleryEvent || __instance == null)
                return;

            try
            {
                var slots = __instance.slots;
                if (slots == null)
                    return;

                bool s1Cleared = ShareSaveData.IsGameCleared(0);

                // Vanilla UIGallery01.Init tags index > 3 as GSD2 (game=2, ShareSaveData.IsGameCleared(1)).
                // Fix slots 4, 5, 6, 7 back to GSD1 badge & S1 clear unlock state.
                for (int i = 4; i < NEW_S1_COUNT; i++)
                {
                    if (!slots.ContainsKey(i))
                        continue;

                    var mvSet = slots[i];
                    if (mvSet == null)
                        continue;

                    mvSet.IsPossible = s1Cleared;

                    if (mvSet.num != null && mvSet.nums != null && mvSet.nums.Length > 0)
                        mvSet.num.sprite = mvSet.nums[0]; // index 0 = Suikoden I badge

                    if (mvSet.thumbnail != null && mvSet.thumbnail.material != null)
                        mvSet.thumbnail.material.SetFloat("_Timer", s1Cleared ? 0f : 1f);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] UIGallery01.Init Postfix error: {ex}");
            }
        }

        // =====================================================================
        // 2. UIGalleryMvSet.LoadThumb — Load custom PNG thumbnails from disk
        // =====================================================================

        [HarmonyPatch(typeof(UIGalleryMvSet), nameof(UIGalleryMvSet.LoadThumb))]
        [HarmonyPrefix]
        private static bool UIGalleryMvSet_LoadThumb_Prefix(UIGalleryMvSet __instance, ref string path)
        {
            if (!IsEnabled || string.IsNullOrEmpty(path) || !path.StartsWith(CUSTOM_THUMB_PREFIX, StringComparison.Ordinal))
                return true;

            try
            {
                string thumbName = path.Substring(CUSTOM_THUMB_PREFIX.Length);
                Sprite sprite = LoadCustomThumbnailSprite(thumbName);

                if (sprite != null && __instance != null && __instance.thumbnail != null)
                {
                    __instance.thumbnail.sprite = sprite;
                    _customThumbInstances.Add(__instance.Pointer);
                    __instance.initCallback?.Invoke();
                    return false; // Handled directly; skip Addressables CoLoad
                }

                // Thumbnail PNG not added yet — fall back cleanly to vanilla S1 thumbnail
                if (Plugin.Config?.DetailedLogs?.Value == true)
                    Plugin.Log?.LogInfo($"[S1EventViewer] No custom thumbnail PNG yet for '{thumbName}' in '{GetEventViewerDir()}' — using fallback.");

                path = FALLBACK_VANILLA_THUMB;
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] LoadThumb error for '{path}': {ex}");
                path = FALLBACK_VANILLA_THUMB;
                return true;
            }
        }

        private static Sprite LoadCustomThumbnailSprite(string thumbName)
        {
            if (_cachedThumbSprites.TryGetValue(thumbName, out var cached) && cached != null)
                return cached;

            string dir = GetEventViewerDir();
            string ddsPath = Path.Combine(dir, thumbName + ".dds");
            string pngPath = Path.Combine(dir, thumbName + ".png");

            Texture2D tex = null;
            string loadedPath = null;

            if (File.Exists(ddsPath))
            {
                tex = DDSLoader.LoadDDS(ddsPath);
                loadedPath = ddsPath;
            }
            else if (File.Exists(pngPath))
            {
                byte[] bytes = File.ReadAllBytes(pngPath);
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, bytes, false))
                {
                    UnityEngine.Object.Destroy(tex);
                    tex = null;
                }
                else
                {
                    loadedPath = pngPath;
                }
            }

            if (tex == null)
                return null;

            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.HideAndDontSave;

            var sprite = Sprite.Create(
                tex,
                new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f
            );
            sprite.hideFlags = HideFlags.HideAndDontSave;
            _cachedThumbSprites[thumbName] = sprite;

            Plugin.Log?.LogInfo($"[S1EventViewer] Loaded custom thumbnail: {loadedPath} ({tex.width}x{tex.height})");
            return sprite;
        }

        [HarmonyPatch(typeof(UIGalleryMvSet), nameof(UIGalleryMvSet.OnDestroy))]
        [HarmonyPrefix]
        private static void UIGalleryMvSet_OnDestroy_Prefix(UIGalleryMvSet __instance)
        {
            if (__instance == null)
                return;

            if (_customThumbInstances.Remove(__instance.Pointer) && __instance.thumbnail != null)
            {
                // Detach runtime-created Sprite so Addressables.Release doesn't log an error
                __instance.thumbnail.sprite = null;
            }
        }

        // =====================================================================
        // 3. GSDTitleSelect.Main — Remap Event Viewer slot selection on launch
        // =====================================================================

        [HarmonyPatch(typeof(GSDTitleSelect), nameof(GSDTitleSelect.Main))]
        [HarmonyPrefix]
        private static void GSDTitleSelect_Main_Prefix(GSDTitleSelect __instance)
        {
            _remappedLaunch = false;

            if (!IsEnabled || __instance == null)
                return;

            try
            {
                if (__instance.step != (int)GSDTitleSelect.State.GalleryEvent)
                    return;

                var gallery = __instance.uiGallery01;
                if (gallery == null || gallery.State != GSDTitleSelect.State.GalleryEvent)
                    return;

                // 4 = GRInputManager.Type.Decide
                if (!GRInputManager.IsOn((GRInputManager.Type)4))
                    return;

                if (!gallery.IsPossiblePlay() || SoundManager.IsPlayMovie())
                    return;

                int uiSlot = gallery.Select;
                _launchOriginalUiSlot = uiSlot;

                if (uiSlot >= 0 && uiSlot < NEW_S1_COUNT)
                {
                    // S1 slot mapping:
                    //   UI 0,1,2  -> vanilla g1mem_000..002
                    //   UI 3..11  -> custom chronological order (105, 100, 101, 106, 102, 108, 107, 104, 103)
                    //   UI 12     -> vanilla g1mem_003 (preserves 108-stars member_flag copy)
                    _launchIsS1 = true;
                    _launchTargetMemoryIndex = uiSlot switch
                    {
                        0 => 0,
                        1 => 1,
                        2 => 2,
                        3 => CUSTOM_ID_MATHIU,
                        4 => CUSTOM_ID_GREMIO,
                        5 => CUSTOM_ID_TEO,
                        6 => CUSTOM_ID_TED,
                        7 => CUSTOM_ID_FUTCH,
                        8 => CUSTOM_ID_FIVE_TIGERS,
                        9 => CUSTOM_ID_SANCHEZ,
                        10 => CUSTOM_ID_REVIVAL,
                        11 => CUSTOM_ID_JOSHUA,
                        12 => 3,
                        _ => 0
                    };

                    // Temporarily feed vanilla S1 index 0 so GSDTitleSelect runs the exact vanilla S1 launch flow
                    gallery.Select = 0;
                    _remappedLaunch = true;
                }
                else if (uiSlot >= NEW_S1_COUNT)
                {
                    // S2 slots shifted by +9 (UI 13..24 -> vanilla S2 UI 4..15 -> g2mem_000..011)
                    _launchIsS1 = false;
                    _launchTargetMemoryIndex = uiSlot - NEW_S1_COUNT;
                    gallery.Select = uiSlot - CUSTOM_S1_ADDED;
                    _remappedLaunch = true;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] GSDTitleSelect.Main Prefix error: {ex}");
                _remappedLaunch = false;
            }
        }

        [HarmonyPatch(typeof(GSDTitleSelect), nameof(GSDTitleSelect.Main))]
        [HarmonyPostfix]
        private static void GSDTitleSelect_Main_Postfix(GSDTitleSelect __instance)
        {
            if (!_remappedLaunch || __instance == null)
                return;

            _remappedLaunch = false;

            try
            {
                var gallery = __instance.uiGallery01;
                if (gallery != null)
                    gallery.Select = _launchOriginalUiSlot;

                var omake = Omake.Instance;
                if (omake != null && omake.g_memory_mode == 1)
                {
                    omake.g_event_index = _launchOriginalUiSlot;
                    omake.g_memory_index = _launchTargetMemoryIndex;

                    if (_launchIsS1 && IsCustomS1MemoryId(_launchTargetMemoryIndex))
                    {
                        var def = CustomEvents[_launchTargetMemoryIndex];
                        Plugin.Log?.LogInfo($"[S1EventViewer] Launching custom S1 Event #{_launchOriginalUiSlot + 1}: {def.Name} (ID {_launchTargetMemoryIndex})");
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] GSDTitleSelect.Main Postfix error: {ex}");
            }
        }

        // =====================================================================
        // 4. GSD1 GalleryChapter.Start & SaveDataManager.CoLoadGameWorkData
        // =====================================================================

        [HarmonyPatch(typeof(GSD1::GalleryChapter._Start_d__1), nameof(GSD1::GalleryChapter._Start_d__1.MoveNext))]
        [HarmonyPrefix]
        private static void GalleryChapter_Start_MoveNext_Prefix(GSD1::GalleryChapter._Start_d__1 __instance)
        {
            if (!IsEnabled || __instance == null || !Omake.IsMemoryGalleryMode)
                return;

            try
            {
                var omake = Omake.Instance;
                if (omake == null)
                    return;

                // State 1 is right before ResourceLoader.LoadAssetSync<TextAsset>("Memory/memory1/g1mem_{0:D3}")
                if (__instance.__1__state == 1 && IsCustomS1MemoryId(omake.g_memory_index))
                {
                    _activeCustomEventId = omake.g_memory_index;
                    _activeTargetArea = -1;
                    _activeTargetVil = -1;
                    _exitTriggered = false;
                    _pendingExitMemory = false;

                    // Temporarily point ResourceLoader at g1mem_000 so it succeeds without NullRef;
                    // CoLoadGameWorkData Prefix will inject our custom JSON snapshot if present.
                    omake.g_memory_index = 0;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] GalleryChapter.Start Prefix error: {ex}");
            }
        }

        [HarmonyPatch(typeof(GSD1::SaveDataManager), nameof(GSD1::SaveDataManager.CoLoadGameWorkData))]
        [HarmonyPrefix]
        private static void SaveDataManager_CoLoadGameWorkData_Prefix(ref string __0)
        {
            if (!IsEnabled || !Omake.IsMemoryGalleryMode || !IsCustomS1MemoryId(_activeCustomEventId))
                return;

            try
            {
                if (!CustomEvents.TryGetValue(_activeCustomEventId, out var def))
                    return;

                string snapPath = Path.Combine(GetEventViewerDir(), def.SnapshotFile);
                if (File.Exists(snapPath))
                {
                    __0 = File.ReadAllText(snapPath);
                    Plugin.Log?.LogInfo($"[S1EventViewer] Loaded custom snapshot from disk: {snapPath}");
                }
                else
                {
                    Plugin.Log?.LogInfo($"[S1EventViewer] Snapshot file not found ({snapPath}); using in-memory setup for {def.Name}.");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] CoLoadGameWorkData Prefix error: {ex}");
            }
        }

        [HarmonyPatch(typeof(GSD1::GalleryChapter._Start_d__1), nameof(GSD1::GalleryChapter._Start_d__1.MoveNext))]
        [HarmonyPostfix]
        private static void GalleryChapter_Start_MoveNext_Postfix(GSD1::GalleryChapter._Start_d__1 __instance, bool __result)
        {
            if (!IsEnabled || __instance == null || !Omake.IsMemoryGalleryMode || !IsCustomS1MemoryId(_activeCustomEventId))
                return;

            // __result == false means the coroutine just finished (after state 2 loaded GAME_WORK)
            if (__result)
                return;

            try
            {
                var omake = Omake.Instance;
                if (omake != null)
                    omake.g_memory_index = _activeCustomEventId;

                if (!CustomEvents.TryGetValue(_activeCustomEventId, out var def))
                    return;

                var gameWork = __instance._game_work_5__3;
                if (gameWork == null)
                    return;

                if (!TryResolveVillage(def.VillageLabel, out int areaNo, out int vilNo))
                {
                    Plugin.Log?.LogError($"[S1EventViewer] Could not resolve S1 village label '{def.VillageLabel}'!");
                    return;
                }

                _activeTargetArea = areaNo;
                _activeTargetVil = vilNo;

                // Ensure exact map/position/flags are set even if running from fallback base snapshot
                var party = gameWork.party_data;
                if (party != null)
                {
                    party.area_no = (byte)areaNo;
                    party.vil_no = (byte)vilNo;
                    party.map_no = def.MapNo;
                    party.x = def.PosX;
                    party.y = def.PosY;
                    party.field_village_flag = 0;

                    if (def.PartyCharaCodes != null && party.chara_code != null && party.narabi != null)
                    {
                        int count = 0;
                        for (int i = 0; i < 6 && i < def.PartyCharaCodes.Length; i++)
                        {
                            party.chara_code[i] = (sbyte)def.PartyCharaCodes[i];
                            if (def.PartyCharaCodes[i] >= 0)
                            {
                                party.narabi[i] = (sbyte)count;
                                count++;
                            }
                            else
                            {
                                party.narabi[i] = -1;
                            }
                        }
                        party.player_kazu = (byte)count;
                    }
                }

                if (def.ForceAll108Stars && gameWork.member_flag != null)
                {
                    // Set all 107 living Stars of Destiny (index 2 = Gremio stays 2/dead until Leknaat revives him)
                    int maxStar = Math.Min(108, gameWork.member_flag.Length);
                    for (int i = 0; i < maxStar; i++)
                    {
                        gameWork.member_flag[i] = (byte)(i == 2 ? 2 : 1);
                    }
                }

                if (def.FlagEdits != null && gameWork.tmpEventFlagS != null)
                {
                    foreach (var (idx, setMask, clearMask) in def.FlagEdits)
                    {
                        if (idx < 0 || idx >= gameWork.tmpEventFlagS.Length)
                            continue;

                        byte cur = gameWork.tmpEventFlagS[idx];
                        cur = (byte)((cur & ~clearMask) | setMask);
                        gameWork.tmpEventFlagS[idx] = cur;
                    }
                }

                Plugin.Log?.LogInfo($"[S1EventViewer] Primed '{def.Name}' -> {def.VillageLabel} (area={areaNo}, vil={vilNo}, map={def.MapNo}, pos=({def.PosX},{def.PosY}))");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] GalleryChapter.Start Postfix error: {ex}");
            }
        }

        private static bool TryResolveVillage(string targetLabel, out int areaNo, out int vilNo)
        {
            areaNo = -1;
            vilNo = -1;

            int areaMax = GSD1::VillageManager.GetAreaMax();
            for (int a = 0; a < areaMax; a++)
            {
                int vilMax = GSD1::VillageManager.GetVillageMax(a);
                for (int v = 0; v < vilMax; v++)
                {
                    string lbl = GSD1::VillageManager.GetVilLabel(a, v);
                    if (string.Equals(lbl, targetLabel, StringComparison.OrdinalIgnoreCase))
                    {
                        areaNo = a;
                        vilNo = v;
                        return true;
                    }
                }
            }

            return false;
        }

        // =====================================================================
        // 5. Auto-exit back to Event Viewer when the cutscene leaves its village
        // =====================================================================

        [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.village_init))]
        [HarmonyPrefix]
        private static void Village_c_village_init_Prefix(GSD1::Village_c __instance, int step_level)
        {
            if (!IsEnabled || !Omake.IsMemoryGalleryMode || !IsCustomS1MemoryId(_activeCustomEventId))
                return;

            if (step_level == 0)
            {
                if (__instance != null && CustomEvents.TryGetValue(_activeCustomEventId, out var def) && def.InitialPlayerDir.HasValue)
                {
                    __instance.next_player_dir = def.InitialPlayerDir.Value;
                }

                var p = GSD1::OldSrcBase.game_work?.party_data;
                if (p != null)
                    Plugin.Log?.LogInfo($"[S1EventViewer] village_init(0): area={p.area_no}, vil={p.vil_no}, map={p.map_no}, pos=({p.x},{p.y}), field_vil_flag={p.field_village_flag}");
            }
        }

        [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.InitPlayerSprite))]
        [HarmonyPrefix]
        private static void Village_c_InitPlayerSprite_Prefix(GSD1::Village_c __instance)
        {
            if (!IsEnabled || !Omake.IsMemoryGalleryMode || !IsCustomS1MemoryId(_activeCustomEventId) || __instance == null)
                return;

            if (!CustomEvents.TryGetValue(_activeCustomEventId, out var def) || !def.InitialPlayerDir.HasValue)
                return;

            __instance.next_player_dir = def.InitialPlayerDir.Value;
        }

        [HarmonyPatch(typeof(GSD1::Event_c), nameof(GSD1::Event_c.eventCommandFunction))]
        [HarmonyPostfix]
        private static void Event_c_eventCommandFunction_Postfix(GSD1::EVENT_COMMAND command)
        {
            if (!IsEnabled || !Omake.IsMemoryGalleryMode || !IsCustomS1MemoryId(_activeCustomEventId) || _exitTriggered)
                return;

            // Opcode 253 = event script END (used by scenes like vc5 Elven Village & vf4 Ted's Sacrifice
            // that finish without executing VILLAGEOUT)
            if ((int)command != 253)
                return;

            if (!CustomEvents.TryGetValue(_activeCustomEventId, out var def) || !def.ExitOnEventEnd)
                return;

            try
            {
                if (def.ExitOnFlagIndex >= 0)
                {
                    var flags = GSD1::OldSrcBase.game_work?.tmpEventFlagS;
                    if (flags == null || def.ExitOnFlagIndex >= flags.Length)
                        return;
                    if ((flags[def.ExitOnFlagIndex] & def.ExitOnFlagMask) == 0)
                        return;
                }

                _exitTriggered = true;
                _pendingExitMemory = true;
                Plugin.Log?.LogInfo($"[S1EventViewer] Custom S1 Event (ID {_activeCustomEventId}: {def.Name}) reached END (253) -> scheduling clean return to Event Viewer.");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] eventCommandFunction Postfix error: {ex}");
            }
        }

        [HarmonyPatch(typeof(GSD1::Event_c), nameof(GSD1::Event_c.eventBattle))]
        [HarmonyPrefix]
        private static bool Event_c_eventBattle_Prefix()
        {
            if (!IsEnabled || !Omake.IsMemoryGalleryMode || !IsCustomS1MemoryId(_activeCustomEventId))
                return true;

            if (!_exitTriggered)
            {
                _exitTriggered = true;
                _pendingExitMemory = true;
                Plugin.Log?.LogInfo($"[S1EventViewer] Custom S1 Event (ID {_activeCustomEventId}) reached EVENTBATTLE (war/duel trigger) -> scheduling clean return to Event Viewer.");
            }

            return false;
        }

        [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.village_exit))]
        [HarmonyPrefix]
        private static bool Village_c_village_exit_Prefix(ref int __result)
        {
            if (!IsEnabled || !Omake.IsMemoryGalleryMode || !IsCustomS1MemoryId(_activeCustomEventId))
                return true;

            if (_exitTriggered)
            {
                __result = -1;
                return false;
            }

            try
            {
                var gameWork = GSD1::OldSrcBase.game_work;
                if (gameWork?.party_data == null)
                    return true;

                int curArea = gameWork.party_data.area_no;
                int curVil = gameWork.party_data.vil_no;

                // All 4 custom scenes remain inside their own village (vd5/vb7d/va9/vaad) across submaps
                // and execute VILLAGEOUT to a different village when the cutscene finishes.
                // Defer ChapterManager.ExitMemory() to ChapterManager.Update (matching vanilla Skip)
                // so TextMasterData/Village_c aren't unloaded mid-transition.
                if (_activeTargetArea >= 0 && (curArea != _activeTargetArea || curVil != _activeTargetVil))
                {
                    _exitTriggered = true;
                    _pendingExitMemory = true;
                    Plugin.Log?.LogInfo($"[S1EventViewer] Custom S1 Event (ID {_activeCustomEventId}) finished (leaving to area={curArea}, vil={curVil}) -> scheduling clean return to Event Viewer.");
                    __result = -1;
                    return false;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] village_exit Prefix error: {ex}");
            }

            return true;
        }

        // Saved original vb5b3 eventData[5].eventDat[0].eventCom bytes so we only inject
        // the unused Five Tiger Generals line (6:2 / 1031029171) during Event Viewer playback.
        private static byte[] _origFiveTigersEventCom;

        [HarmonyPatch(typeof(GSD1::VillageManager), nameof(GSD1::VillageManager.GetVillageData), new[] { typeof(int), typeof(int) })]
        [HarmonyPostfix]
        private static void VillageManager_GetVillageData_Postfix(int area_no, int village_no, GSD1::VIL __result)
        {
            if (__result == null || __result.eventData == null || __result.eventData.Length <= 5)
                return;

            bool isTargetScene = IsEnabled
                && Omake.IsMemoryGalleryMode
                && _activeCustomEventId == CUSTOM_ID_FIVE_TIGERS
                && area_no == _activeTargetArea
                && village_no == _activeTargetVil;

            if (!isTargetScene && _origFiveTigersEventCom == null)
                return;

            if (__result.name != "vb5b3")
                return;

            try
            {
                var evList = __result.eventData[5]?.eventDat;
                if (evList == null || evList.Count == 0 || evList[0] == null || evList[0].eventCom == null)
                    return;

                var ed = evList[0];

                if (!isTargetScene)
                {
                    var restored = new Il2CppStructArray<byte>(_origFiveTigersEventCom.Length);
                    for (int i = 0; i < _origFiveTigersEventCom.Length; i++)
                        restored[i] = _origFiveTigersEventCom[i];
                    ed.eventCom = restored;
                    _origFiveTigersEventCom = null;
                    return;
                }

                // Exact 11-byte Mathiu call for sce_msg[6][2] (1031029171 - Five Tiger Generals)
                byte[] insert = { 11, 0, 18, 0, 27, 28, 0, 6, 2, 2, 12 };
                // Anchor: end of message 6:1 (28,1,6,1,2,24) immediately followed by message 6:3 (11,3,18,0,35)
                byte[] anchor = { 28, 1, 6, 1, 2, 24, 11, 3, 18, 0, 35 };

                var cur = ed.eventCom;
                // Avoid double-patching if already injected
                for (int i = 0; i <= cur.Length - 6; i++)
                {
                    if (cur[i] == 28 && cur[i + 1] == 0 && cur[i + 2] == 6 && cur[i + 3] == 2 && cur[i + 4] == 2 && cur[i + 5] == 12)
                        return;
                }

                int insertAt = -1;
                for (int i = 0; i <= cur.Length - anchor.Length; i++)
                {
                    bool match = true;
                    for (int j = 0; j < anchor.Length; j++)
                    {
                        if (cur[i + j] != anchor[j])
                        {
                            match = false;
                            break;
                        }
                    }
                    if (match)
                    {
                        insertAt = i + 6; // Right after 28,1,6,1,2,24
                        break;
                    }
                }

                if (insertAt < 0)
                {
                    Plugin.Log?.LogWarning("[S1EventViewer] Could not locate Five Tiger Generals insertion anchor in vb5b3 eventData[5].eventDat[0].");
                    return;
                }

                if (_origFiveTigersEventCom == null)
                {
                    _origFiveTigersEventCom = new byte[cur.Length];
                    for (int i = 0; i < cur.Length; i++)
                        _origFiveTigersEventCom[i] = cur[i];
                }

                var patched = new Il2CppStructArray<byte>(cur.Length + insert.Length);
                for (int i = 0; i < insertAt; i++)
                    patched[i] = cur[i];
                for (int i = 0; i < insert.Length; i++)
                    patched[insertAt + i] = insert[i];
                for (int i = insertAt; i < cur.Length; i++)
                    patched[i + insert.Length] = cur[i];

                ed.eventCom = patched;
                Plugin.Log?.LogInfo($"[S1EventViewer] Injected unused Five Tiger Generals line (6:2 / 1031029171) into vb5b3 eventData[5].eventDat[0] at offset {insertAt}.");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] Five Tiger Generals eventCom patch error: {ex}");
            }
        }

        [HarmonyPatch(typeof(GSD1::ChapterManager), nameof(GSD1::ChapterManager.Update))]
        [HarmonyPostfix]
        private static void ChapterManager_Update_Postfix()
        {
            if (!_pendingExitMemory)
                return;

            _pendingExitMemory = false;
            _activeCustomEventId = -1;
            _activeTargetArea = -1;
            _activeTargetVil = -1;

            try
            {
                GSD1::ChapterManager.ExitMemory();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1EventViewer] Deferred ExitMemory error: {ex}");
            }
        }
    }
}
