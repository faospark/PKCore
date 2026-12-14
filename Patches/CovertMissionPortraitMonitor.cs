using System;
using UnityEngine;
using HarmonyLib;
using Share.UI.Window;
using System.Collections.Generic;
using BepInEx.Logging;

namespace PKCore.Patches
{
    /// <summary>
    /// Tracks the Suikoden II covert mission state via MACHICON map transitions.
    /// Redirects Hero and Jowy portraits to their disguised versions on vc30_01 and vc08_00.
    /// </summary>
    [HarmonyPatch]
    public static class CovertMissionPortraitMonitor
    {
        private static ManualLogSource Logger => Plugin.Log;
        private static bool _initialized = false;

        // Map IDs where the covert mission disguise portraits are active
        private const string COVERT_MAP_ID_1 = "vc30_01";
        private const string COVERT_MAP_ID_2 = "vc08_00";

        // Portrait filenames
        private const string HERO_PORTRAIT_ORIGINAL = "fp_001";
        private const string HERO_PORTRAIT_DISGUISE = "s2_hero_disguise";
        private const string JOWY_PORTRAIT_ORIGINAL = "fp_080";
        private const string JOWY_PORTRAIT_DISGUISE = "fp_080_highland";

        // State
        public static bool IsCovertMissionActive { get; private set; } = false;

        // Caching sprites to avoid reloading on each dialog open
        private static Sprite cachedHeroDisguise;
        private static Sprite cachedJowyDisguise;

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            MACHICON_OnMapInitPatch.OnMapChangedEvent += RefreshMissionState;
            GameDetection.OnGameChanged += OnGameChanged;

            RefreshMissionState();

            if (Plugin.Config.DetailedLogs.Value)
                Logger.LogInfo("[CovertMissionPortraitMonitor] Initialized (event-driven via MACHICON_OnMapInitPatch)");
        }

        private static void OnGameChanged(string gameId)
        {
            if (gameId != "GSD2")
            {
                SetMissionActive(false);
            }
            else
            {
                RefreshMissionState();
            }
        }

        private static void RefreshMissionState()
        {
            if (!GameDetection.IsGSD2())
            {
                SetMissionActive(false);
                return;
            }

            string mapId = MACHICON_OnMapInitPatch.CurrentMapId ?? "";
            bool isActive = mapId.StartsWith(COVERT_MAP_ID_1, StringComparison.OrdinalIgnoreCase) ||
                            mapId.StartsWith(COVERT_MAP_ID_2, StringComparison.OrdinalIgnoreCase);

            SetMissionActive(isActive);
        }

        private static void SetMissionActive(bool isActive)
        {
            if (isActive == IsCovertMissionActive)
                return;

            IsCovertMissionActive = isActive;
            Logger.LogInfo($"[CovertMissionPortraitMonitor] Covert Mission State Changed: {IsCovertMissionActive} (Map: {MACHICON_OnMapInitPatch.CurrentMapId})");

            if (IsCovertMissionActive)
            {
                PreloadSprites();
            }
        }
        
        private static void PreloadSprites()
        {
            if (cachedHeroDisguise == null)
                cachedHeroDisguise = LoadSprite(HERO_PORTRAIT_DISGUISE);
                
            if (cachedJowyDisguise == null)
                cachedJowyDisguise = LoadSprite(JOWY_PORTRAIT_DISGUISE);
        }

        private static Sprite LoadSprite(string portraitName)
        {
            Texture2D tex = PortraitSystemPatch.LoadPortraitTexture(portraitName);
            if (tex != null)
            {
                // Create sprite with standard pivot/PPU
                Sprite sprite = Sprite.Create(
                    tex, 
                    new Rect(0, 0, tex.width, tex.height), 
                    new Vector2(0.5f, 0.5f), 
                    100f, 
                    0, 
                    SpriteMeshType.FullRect
                );
                UnityEngine.Object.DontDestroyOnLoad(sprite);
                UnityEngine.Object.DontDestroyOnLoad(tex);
                return sprite;
            }
            return null;
        }

        // --- Harmony Patches ---

        /// <summary>
        /// Patch OpenChoicesWindow to replace Hero portrait (fp_000) with s2_hero_disguise
        /// when Covert Mission is active.
        /// </summary>
        [HarmonyPatch(typeof(UIMessageWindow), nameof(UIMessageWindow.OpenChoicesWindow))]
        [HarmonyPrefix]
        public static void OpenChoicesWindow_Prefix(ref Sprite faceImage)
        {
            if (!IsCovertMissionActive) return;
            if (faceImage == null) return;
            
            // Check if it's the Hero's portrait
            // Note: faceImage.name might be instance name, check texture name or rely on sprite name if consistent
            if (faceImage.name.Contains(HERO_PORTRAIT_ORIGINAL) || (faceImage.texture != null && faceImage.texture.name.Contains(HERO_PORTRAIT_ORIGINAL)))
            {
                Logger.LogInfo($"[CovertMissionPortraitMonitor] Replacing Hero portrait in Choices Window");
                
                if (cachedHeroDisguise == null) PreloadSprites(); // Just in case
                
                if (cachedHeroDisguise != null)
                {
                    faceImage = cachedHeroDisguise;
                }
            }
        }

        /// <summary>
        /// Patch OpenMessageWindow to replace Jowy/fp_080 with s2_jowy_disguise
        /// when Covert Mission is active.
        /// </summary>
        [HarmonyPatch(typeof(UIMessageWindow), nameof(UIMessageWindow.OpenMessageWindow))]
        [HarmonyPatch(new[] { typeof(Sprite), typeof(string), typeof(string), typeof(Vector3), typeof(bool) })]
        [HarmonyPrefix]
        public static void OpenMessageWindow_Prefix(ref Sprite faceImage, ref string name)
        {
            if (!IsCovertMissionActive) return;

            // Condition 1: Name is "Jowy" (simple check)
            // Condition 2: Portrait is fp_080 using the provided "any calll on fp_080" rule
            
            string canonicalName = !string.IsNullOrEmpty(name) ? PortraitVariants.ResolveCanonicalName(name) : null;
            bool isJowyName = !string.IsNullOrEmpty(name) && (
                name.Contains("Jowy", StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(canonicalName) && canonicalName.Contains("Jowy", StringComparison.OrdinalIgnoreCase)));
            bool isJowyPortrait = faceImage != null && (faceImage.name.Contains(JOWY_PORTRAIT_ORIGINAL) || (faceImage.texture != null && faceImage.texture.name.Contains(JOWY_PORTRAIT_ORIGINAL)));

            if (isJowyName || isJowyPortrait)
            {
                Logger.LogInfo($"[CovertMissionPortraitMonitor] Replacing Jowy portrait in Message Window (Name: {name}, Sprite: {(faceImage ? faceImage.name : "null")})");

                if (cachedJowyDisguise == null) PreloadSprites();
                
                if (cachedJowyDisguise != null)
                {
                    faceImage = cachedJowyDisguise;
                }
            }
        }
    }
}
