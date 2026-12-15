extern alias GSD1;
extern alias GSD2;

using System;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace PKCore.Patches
{
    /// <summary>
    /// Restores each game's classic PS1 default window frame (and Suikoden I's classic dark-green
    /// window background) non-destructively by remapping default slot 0 at runtime:
    /// - Suikoden I (GSD1):
    ///     * Swaps WindowFrameIndexTable[0] (1 -> UI_Com_Frame001) <-> [3] (11 -> UI_Com_Frame011)
    ///     * Swaps WindowColorTable[0] (Black) <-> [4] (Dark Green, RGB 0, 0.2, 0)
    ///     * Remaps frame color index (0 <-> 3) and legacy Q_window_c textures (winType 0 <-> 3, winNo 0 <-> 4)
    /// - Suikoden II (GSD2):
    ///     * Remaps winType 0 <-> 1 (UI_Com_Frame001 <-> UI_Com_Frame002) across WindowManager,
    ///       UIColorSettings.GetWindowFrameColor, and legacy window.WindowFrameTextureName.
    ///
    /// Save data is never modified; toggling the feature off cleanly restores the unified HD default.
    /// </summary>
    public static class ClassicDefaultWindowPatch
    {
        private const int S1ClassicFrameSlot = 3; // Window Setting 2 -> UI_Com_Frame011
        private const int S1ClassicColorSlot = 4; // Dark Green (0.0, 0.2, 0.0, 1.0)
        private const int S2ClassicFrameSlot = 1; // Window Set #1   -> UI_Com_Frame002

        private static bool IsEnabled => Plugin.Config?.ClassicDefaultWindow?.Value ?? false;

        private static int SwapS1Frame(int winType)
        {
            if (winType == 0) return S1ClassicFrameSlot;
            if (winType == S1ClassicFrameSlot) return 0;
            return winType;
        }

        private static int SwapS1Color(int colorIndex)
        {
            if (colorIndex == 0) return S1ClassicColorSlot;
            if (colorIndex == S1ClassicColorSlot) return 0;
            return colorIndex;
        }

        private static int SwapS2Frame(int winType)
        {
            if (winType == 0) return S2ClassicFrameSlot;
            if (winType == S2ClassicFrameSlot) return 0;
            return winType;
        }

        private static void ApplyS1WindowManagerTables(GSD1::WindowManager instance)
        {
            if (instance == null)
                return;

            try
            {
                bool enabled = IsEnabled;

                var frameTable = instance.WindowFrameIndexTable;
                if (frameTable != null && frameTable.Length > S1ClassicFrameSlot)
                {
                    if (enabled && frameTable[0] == 1 && frameTable[S1ClassicFrameSlot] == 11)
                    {
                        frameTable[0] = 11;
                        frameTable[S1ClassicFrameSlot] = 1;

                        if (Plugin.Config.DetailedLogs.Value)
                            Plugin.Log.LogInfo("[ClassicDefaultWindow] S1 WindowFrameIndexTable remapped: [0]=11 (Classic S1), [3]=1 (Unified HD).");
                    }
                    else if (!enabled && frameTable[0] == 11 && frameTable[S1ClassicFrameSlot] == 1)
                    {
                        frameTable[0] = 1;
                        frameTable[S1ClassicFrameSlot] = 11;

                        if (Plugin.Config.DetailedLogs.Value)
                            Plugin.Log.LogInfo("[ClassicDefaultWindow] S1 WindowFrameIndexTable restored: [0]=1 (Unified HD), [3]=11 (Classic S1).");
                    }
                }

                var colorTable = instance.WindowColorTable;
                if (colorTable != null && colorTable.Length > S1ClassicColorSlot)
                {
                    Color c0 = colorTable[0];
                    Color c4 = colorTable[S1ClassicColorSlot];
                    // Vanilla: [0] = (0, 0, 0, 1) Black, [4] = (0, 0.2, 0, 1) Dark Green
                    if (enabled && c0.g < 0.05f && c4.g > 0.15f)
                    {
                        colorTable[0] = c4;
                        colorTable[S1ClassicColorSlot] = c0;

                        if (Plugin.Config.DetailedLogs.Value)
                            Plugin.Log.LogInfo("[ClassicDefaultWindow] S1 WindowColorTable remapped: [0]=Dark Green, [4]=Black.");
                    }
                    else if (!enabled && c0.g > 0.15f && c4.g < 0.05f)
                    {
                        colorTable[0] = c4;
                        colorTable[S1ClassicColorSlot] = c0;

                        if (Plugin.Config.DetailedLogs.Value)
                            Plugin.Log.LogInfo("[ClassicDefaultWindow] S1 WindowColorTable restored: [0]=Black, [4]=Dark Green.");
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[ClassicDefaultWindow] Failed to sync S1 WindowManager tables: {ex.Message}");
            }
        }

        /// <summary>
        /// Immediately reloads the active window frame and refreshes all open windows
        /// when ClassicDefaultWindow is toggled live from the in-game Settings menu.
        /// </summary>
        public static void RefreshLiveWindows()
        {
            try
            {
                if (GameDetection.IsGSD1())
                {
                    var wm = GSD1::WindowManager.Instance;
                    if (wm == null)
                        return;

                    ApplyS1WindowManagerTables(wm);

                    var spriteTable = wm.windowSpritesTable;
                    if (spriteTable != null)
                    {
                        spriteTable.Remove(0);
                        spriteTable.Remove(S1ClassicFrameSlot);
                    }

                    if (GSD1::OldSrcBase.game_work != null)
                        wm.ChangeWindowFrame();
                }
                else if (GameDetection.IsGSD2())
                {
                    var wm = GSD2::WindowManager.Instance;
                    if (wm == null)
                        return;

                    var winTyp = GSD2::OldSrcBase.game_work?.game_data?.win_typ;
                    if (winTyp != null && winTyp.Length > 0)
                        wm.ChangeWindowFrame();
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[ClassicDefaultWindow] Failed to refresh live windows: {ex.Message}");
            }
        }

        // ====================================================================
        // Suikoden I (GSD1) Patches
        // ====================================================================

        [HarmonyPatch(typeof(GSD1::WindowManager), nameof(GSD1::WindowManager.Initialize))]
        [HarmonyPostfix]
        public static void GSD1_WindowManager_Initialize_Postfix(GSD1::WindowManager __instance)
        {
            ApplyS1WindowManagerTables(__instance);
        }

        [HarmonyPatch(typeof(GSD1::WindowManager), nameof(GSD1::WindowManager.FirstLoad))]
        [HarmonyPrefix]
        public static void GSD1_WindowManager_FirstLoad_Prefix(GSD1::WindowManager __instance)
        {
            ApplyS1WindowManagerTables(__instance);
        }

        [HarmonyPatch(typeof(GSD1::WindowManager), nameof(GSD1::WindowManager.LoadWindowFrame))]
        [HarmonyPrefix]
        public static void GSD1_WindowManager_LoadWindowFrame_Prefix(GSD1::WindowManager __instance)
        {
            ApplyS1WindowManagerTables(__instance);
        }

        [HarmonyPatch(typeof(GSD1::WindowManager), nameof(GSD1::WindowManager.GetBGColor))]
        [HarmonyPrefix]
        public static void GSD1_WindowManager_GetBGColor_Prefix(GSD1::WindowManager __instance)
        {
            ApplyS1WindowManagerTables(__instance);
        }

        [HarmonyPatch(typeof(GSD1::Q_window_c), nameof(GSD1::Q_window_c.WindowFrameTextureName))]
        [HarmonyPrefix]
        public static void GSD1_QWindow_WindowFrameTextureName_Prefix(ref byte winType, ref byte winNo)
        {
            if (!IsEnabled) return;
            winType = (byte)SwapS1Frame(winType);
            winNo = (byte)SwapS1Color(winNo);
        }

        [HarmonyPatch(typeof(GSD1::Q_window_c), nameof(GSD1::Q_window_c.UpdateWindowStyle), new Type[] { typeof(GSD1::WIN), typeof(byte), typeof(byte) })]
        [HarmonyPrefix]
        public static void GSD1_QWindow_UpdateWindowStyle_Prefix(ref byte style, ref byte col)
        {
            if (!IsEnabled) return;
            style = (byte)SwapS1Frame(style);
            col = (byte)SwapS1Color(col);
        }

        // ====================================================================
        // Suikoden II (GSD2) Patches
        // ====================================================================

        [HarmonyPatch(typeof(GSD2::WindowManager), nameof(GSD2::WindowManager.LoadWindowFrame))]
        [HarmonyPrefix]
        public static void GSD2_WindowManager_LoadWindowFrame_Prefix(ref int winType)
        {
            if (!IsEnabled) return;
            winType = SwapS2Frame(winType);
        }

        [HarmonyPatch(typeof(GSD2::WindowManager), nameof(GSD2::WindowManager.GetWindowFrameSprite), new Type[] { typeof(int) })]
        [HarmonyPrefix]
        public static void GSD2_WindowManager_GetWindowFrameSprite_Int_Prefix(ref int winType)
        {
            if (!IsEnabled) return;
            winType = SwapS2Frame(winType);
        }

        [HarmonyPatch(typeof(GSD2::WindowManager), nameof(GSD2::WindowManager.GetWindowPanelSprite), new Type[] { typeof(int) })]
        [HarmonyPrefix]
        public static void GSD2_WindowManager_GetWindowPanelSprite_Int_Prefix(ref int winType)
        {
            if (!IsEnabled) return;
            winType = SwapS2Frame(winType);
        }

        [HarmonyPatch(typeof(GSD2::WindowManager), nameof(GSD2::WindowManager.GetWindowFrameSprite), new Type[0])]
        [HarmonyPrefix]
        public static bool GSD2_WindowManager_GetWindowFrameSprite_NoArg_Prefix(GSD2::WindowManager __instance, ref Sprite __result)
        {
            if (!IsEnabled || __instance == null) return true;

            try
            {
                var winTyp = GSD2::OldSrcBase.game_work?.game_data?.win_typ;
                if (winTyp != null && winTyp.Length > 0)
                {
                    int raw = winTyp[0];
                    if (raw == 0 || raw == S2ClassicFrameSlot)
                    {
                        __result = __instance.GetWindowFrameSprite(raw);
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[ClassicDefaultWindow] S2 GetWindowFrameSprite() error: {ex.Message}");
            }

            return true;
        }

        [HarmonyPatch(typeof(GSD2::WindowManager), nameof(GSD2::WindowManager.GetWindowGrayoutSprite))]
        [HarmonyPrefix]
        public static bool GSD2_WindowManager_GetWindowGrayoutSprite_Prefix(GSD2::WindowManager __instance, ref Sprite __result)
        {
            if (!IsEnabled || __instance == null) return true;

            try
            {
                var winTyp = GSD2::OldSrcBase.game_work?.game_data?.win_typ;
                if (winTyp != null && winTyp.Length > 0)
                {
                    int raw = winTyp[0];
                    if (raw == 0 || raw == S2ClassicFrameSlot)
                    {
                        __result = __instance.GetWindowPanelSprite(raw);
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[ClassicDefaultWindow] S2 GetWindowGrayoutSprite() error: {ex.Message}");
            }

            return true;
        }

        [HarmonyPatch(typeof(GSD2::window), nameof(GSD2::window.WindowFrameTextureName))]
        [HarmonyPrefix]
        public static void GSD2_Window_WindowFrameTextureName_Prefix(ref byte winType)
        {
            if (!IsEnabled) return;
            winType = (byte)SwapS2Frame(winType);
        }

        [HarmonyPatch(typeof(GSD2::window), nameof(GSD2::window.UpdateWindowStyle), new Type[] { typeof(GSD2::WIN), typeof(int), typeof(int) })]
        [HarmonyPrefix]
        public static void GSD2_Window_UpdateWindowStyle_Prefix(ref int style)
        {
            if (!IsEnabled) return;
            style = SwapS2Frame(style);
        }

        // ====================================================================
        // Shared Frame Tint Color (GSDShare.UIColorSettings)
        // ====================================================================

        [HarmonyPatch(typeof(UIColorSettings), nameof(UIColorSettings.GetWindowFrameColor))]
        [HarmonyPrefix]
        public static void UIColorSettings_GetWindowFrameColor_Prefix(ref int frame_no)
        {
            if (!IsEnabled) return;

            if (GameDetection.IsGSD1())
                frame_no = SwapS1Frame(frame_no);
            else if (GameDetection.IsGSD2())
                frame_no = SwapS2Frame(frame_no);
        }
    }
}
