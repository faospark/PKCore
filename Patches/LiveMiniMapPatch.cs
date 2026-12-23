extern alias GSD1;
extern alias GSD2;

using System;
using HarmonyLib;
using Share.UI.Panel;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches;

/// <summary>
/// Revives the unused native circular corner minimap (Set01) inside Share.UI.Panel.MiniMapPanel
/// (UI_Com_MiniMap) and drives it live during town/dungeon exploration for both Suikoden I & II.
/// Uses the official UI_Map_Flame01_001 frame, UI_Com_Round01_001 circular mask, and
/// UI_Map_Icon03_001 player arrow, while leaving the vanilla Square-button WholeMap untouched.
/// </summary>
public static class LiveMiniMapPatch
{
    private const float DefaultZoom = 0.75f;

    private static MiniMapPanel _activePanel;

    // Cloned native Set01 HUD (parented to MiniMapPanel's parent Canvas)
    private static GameObject _hudRoot;
    private static CanvasGroup _hudCanvasGroup;
    private static RectTransform _mapContainer;
    private static RectTransform _playerMarkerRect;
    private static GameObject _clonedMapContent;
    private static string _clonedMapId;
    private static int _clonedSourceInstanceId;
    private static float _hudFadeAlpha;

    // S1 live village reference & free-roam frame stamp (from Village_c.NewPlayerMove/OldPlayerMove)
    private static GSD1::Village_c _currentS1Village;
    internal static GSD1::Village_c CurrentS1Village => _currentS1Village;
    private static int _lastS1FreeRoamFrame = -999;

    // Smooth movement-based heading
    private static float _lastPlayerX = float.NaN;
    private static float _lastPlayerY = float.NaN;
    private static float _currentArrowAngleDeg = 180f;

    // Square-button toggle state (overrides the vanilla static large map when LiveMiniMap is enabled)
    private static int _suppressBuzzerFrame = -1;

    public static void Initialize(Harmony harmony)
    {
        try
        {
            harmony.PatchAll(typeof(MiniMapPanelHooks));
            harmony.PatchAll(typeof(S1VillageHooks));
            harmony.PatchAll(typeof(SquareToggleHooks));
            GameDetection.OnGameChanged += OnGameChanged;
            Plugin.Log.LogInfo("[LiveMiniMap] Hooks installed for Share.UI.Panel.MiniMapPanel, GSD1.Village_c, and Square-button toggle (GSD1 + GSD2).");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LiveMiniMap] Failed to install hooks: {ex}");
        }
    }

    private static void OnGameChanged(string newGame)
    {
        _activePanel = null;
        _hudRoot = null;
        _hudCanvasGroup = null;
        _mapContainer = null;
        _playerMarkerRect = null;
        _clonedMapContent = null;
        _clonedSourceInstanceId = 0;
        _clonedMapId = null;
        _currentS1Village = null;
        _lastS1FreeRoamFrame = -999;
        _lastPlayerX = float.NaN;
        _lastPlayerY = float.NaN;
        _hudFadeAlpha = 0f;
    }

    public static void Update()
    {
        if (Plugin.Config == null || !Plugin.Config.EnableLiveMiniMap.Value || GameDetection.IsMain())
        {
            SetHudVisible(false);
            return;
        }

        try
        {
            // Wait until the game itself initializes MiniMapPanel (never call WindowManager.Instance early!)
            if (_activePanel == null || _activePanel.Pointer == IntPtr.Zero)
            {
                SetHudVisible(false);
                return;
            }

            // Hide immediately when no minimap is loaded or the full-screen Square map is open
            // Note: MiniMapPanel.IsSetMiniMap is leftover from the gutted SetMiniMapImage() and stays false;
            // IsMinimapEnableMap() (mapData != null) is the real loaded check.
            if (!_activePanel.IsMinimapEnableMap() || _activePanel.IsWholeMapShow)
            {
                SetHudVisible(false, instant: true);
                return;
            }

            // Smart auto-hide during dialogue, choices, cutscenes, common dialogs, backlog/header UI, or user toggle
            if (!Plugin.Config.ShowLiveMiniMap.Value || IsMessageOrCutsceneActive())
            {
                SetHudVisible(false, instant: false);
                return;
            }

            // Need valid mapData to clone and display
            var mapData = _activePanel.MiniMapData;
            if (mapData == null || mapData.gameObject == null)
            {
                SetHudVisible(false, instant: true);
                return;
            }

            // Read live player coordinates from S1 or S2
            if (!TryGetLivePlayerState(out float posX, out float posY, out int rawDir))
            {
                SetHudVisible(false, instant: false);
                return;
            }

            // Ensure cloned native Set01 HUD root and map content are ready
            if (!EnsureHudRoot(_activePanel))
            {
                SetHudVisible(false, instant: true);
                return;
            }

            EnsureMapContentCloned(_activePanel, mapData);
            if (_clonedMapContent == null)
            {
                SetHudVisible(false, instant: true);
                return;
            }

            // Sync opacity with the game's area fade-in/fade-out filter so the minimap fades in
            // smoothly with the scene instead of popping in over a black loading/transition screen.
            float screenVisibility = GetScreenFadeVisibility();
            SetHudVisible(screenVisibility > 0.01f, instant: false, maxAlpha: screenVisibility);

            // Compute exact player position in MiniMapPanel's local space (mirrors MiniMapPanel.ShowWholeMap)
            Vector2 wholeSize = _activePanel.wholeMapSize;
            float playerLocalX = posX - wholeSize.x * 0.5f;
            float playerLocalY = -(posY - wholeSize.y * 0.5f);

            // Scroll the cloned map underneath the centered player marker
            if (_mapContainer != null)
            {
                _mapContainer.localScale = new Vector3(DefaultZoom, DefaultZoom, 1f);
                _mapContainer.anchoredPosition = new Vector2(-playerLocalX * DefaultZoom, -playerLocalY * DefaultZoom);
            }

            // Smooth arrow rotation from movement vector
            if (!float.IsNaN(_lastPlayerX))
            {
                float dx = posX - _lastPlayerX;
                float dy = posY - _lastPlayerY;
                if (dx * dx + dy * dy > 0.25f)
                {
                    // Game Y increases downward, Unity UI Y increases upward
                    float targetAngle = Mathf.Atan2(-dy, dx) * Mathf.Rad2Deg - 90f;
                    _currentArrowAngleDeg = Mathf.LerpAngle(_currentArrowAngleDeg, targetAngle, 0.35f);
                }
            }
            _lastPlayerX = posX;
            _lastPlayerY = posY;

            if (_playerMarkerRect != null)
            {
                _playerMarkerRect.anchoredPosition = Vector2.zero;
                _playerMarkerRect.localRotation = Quaternion.Euler(0f, 0f, _currentArrowAngleDeg);
            }
        }
        catch (Exception ex)
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogWarning($"[LiveMiniMap] Update error: {ex.Message}");
            SetHudVisible(false);
        }
    }

    private static bool TryGetLivePlayerState(out float posX, out float posY, out int rawDir)
    {
        posX = 0f;
        posY = 0f;
        rawDir = 0;

        if (GameDetection.IsGSD2())
        {
            var machicon = MACHICON_OnMapInitPatch.CurrentMachicon;
            if (machicon == null) return false;

            var econ = machicon.econ;
            if (econ == null || econ.ehuman == null || econ.ehuman.Count == 0)
                return false;

            // Exact S2 Square-button minimap guards (from MACHICON.MachiMain @ 0x1818C0EF8-0x1818C0FFA):
            // - machist & 2: town input/menu lock
            // - econ.syust & 0x8000 / 0x1000: cutscene & dialogue/event lock
            // - econ.mstep < 2: map init
            // Note: Do NOT gate on econ.ewflg; ambient/parallel etyp=128 animation events
            // (e.g. Wakaba & L.C. Chan sparring in vk03_00) repeatedly toggle ewflg during free roam,
            // causing the live minimap to fade in and out.
            if (econ.mstep < 2)
                return false;
            if ((machicon.machist & 2) != 0)
                return false;
            if ((econ.syust & 0x9000) != 0)
                return false;

            var player = econ.ehuman[0];
            if (player == null)
                return false;

            // Fixed-point 16.16 pixel coordinates for smooth sub-pixel scrolling
            posX = player.x.all / 65536f;
            posY = player.y.all / 65536f;
            rawDir = player.ano;

            // Mirror S2 WindowManager.ShowWholeMiniMap special clipped maps
            int globalMapId = GSD2::MachiLoader.GetGlobalMapID(machicon.ano, machicon.vno, machicon.mno);
            if (IsS2ClippedMap(globalMapId) && player.anime != null)
            {
                int clipX = 0;
                int clipY = 0;
                player.anime.ClipAnime(ref clipX, ref clipY);
                posX += clipX;
                posY += clipY;
            }

            return true;
        }
        else if (GameDetection.IsGSD1())
        {
            if (_currentS1Village == null || _currentS1Village.Pointer == IntPtr.Zero)
                return false;

            // Exact S1 Square-button minimap guards (from Village_c.NewPlayerMove @ 0x181395247-0x181395284):
            // NewPlayerMove / OldPlayerMove only run during free-roam (never during cutscenes, dialogue, menus, or battles).
            if (Time.frameCount - _lastS1FreeRoamFrame > 2)
                return false;

            if (GSD1::Event_c.event_hensuu_chk((GSD1::G1_event_h.GMN)0x13))
                return false;

            var player = _currentS1Village.player;
            if (player == null)
                return false;

            // Mirror S1 Village_c.MiniMap: (map_x << 3, map_y << 3) + sub-tile offset
            posX = (player.map_x << 3) + player.map_dx;
            posY = (player.map_y << 3) + player.map_dy;
            rawDir = player.dir;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Returns true whenever an in-game dialogue window, choice prompt, common dialog,
    /// backlog, or header overlay is open. Only called after _activePanel is initialized
    /// so WindowManager.Instance is guaranteed to already exist.
    /// </summary>
    private static bool IsMessageOrCutsceneActive()
    {
        try
        {
            if (GameDetection.IsGSD2())
            {
                var wm = GSD2::WindowManager.Instance;
                if (wm == null) return false;

                var msg = wm.hdMessageWindow;
                if (msg != null && (msg.IsOpen || msg.IsOpening || msg.IsMessageDisplaying || msg.IsChoicesSelecting || msg.IsChoicesSelect))
                    return true;

                if (wm.IsOpenCommonDialogWindow() || wm.IsOpenBackLog() || wm.IsOpenHeaderUI())
                    return true;
            }
            else if (GameDetection.IsGSD1())
            {
                var wm = GSD1::WindowManager.Instance;
                if (wm == null) return false;

                var msg = wm.hdMessageWindow;
                if (msg != null && (msg.IsOpen || msg.IsOpening || msg.IsMessageDisplaying || msg.IsChoicesSelecting || msg.IsChoicesSelect))
                    return true;

                if (wm.GetIsOpen() || wm.GetIsOpening() || wm.GetIsMessageDisplaying() || wm.IsOpenCommonDialogWindow())
                    return true;
            }
        }
        catch { }

        return false;
    }

    private static bool IsS2ClippedMap(int globalMapId)
    {
        return globalMapId == 0xA0900
            || globalMapId == 0xA1100
            || globalMapId == 0xA1101
            || globalMapId == 0xA1401
            || globalMapId == 0xA1700
            || globalMapId == 0xA1800
            || globalMapId == 0xA1900;
    }

    /// <summary>
    /// Clones the unused native Set01 circular minimap directly from UI_Com_MiniMap(Clone)
    /// onto MiniMapPanel's parent canvas, preserving the official UI_Map_Flame01_001 frame,
    /// UI_Com_Round01_001 circular mask, and UI_Map_Icon03_001 player arrow.
    /// </summary>
    private static bool EnsureHudRoot(MiniMapPanel panel)
    {
        if (_hudRoot != null && _hudRoot.Pointer != IntPtr.Zero)
            return true;

        if (panel == null || panel.transform == null || panel.transform.parent == null)
            return false;

        Transform nativeSet01 = panel.transform.Find("Set01");
        if (nativeSet01 == null)
        {
            Plugin.Log.LogWarning("[LiveMiniMap] Native Set01 not found inside UI_Com_MiniMap.");
            return false;
        }

        Transform canvasParent = panel.transform.parent;

        // Clone the official Set01 circular minimap onto the parent canvas
        _hudRoot = UnityEngine.Object.Instantiate(nativeSet01.gameObject, canvasParent, false);
        _hudRoot.name = "PKCore_LiveMiniMap_Set01";
        _hudCanvasGroup = _hudRoot.GetComponent<CanvasGroup>() ?? _hudRoot.AddComponent<CanvasGroup>();
        _hudCanvasGroup.alpha = 0f;
        _hudCanvasGroup.interactable = false;
        _hudCanvasGroup.blocksRaycasts = false;
        _hudFadeAlpha = 0f;
        _hudRoot.SetActive(false);

        Transform imgMaskTr = _hudRoot.transform.Find("Img_Mask");
        if (imgMaskTr == null)
        {
            Plugin.Log.LogWarning("[LiveMiniMap] Img_Mask not found inside cloned Set01.");
            UnityEngine.Object.Destroy(_hudRoot);
            _hudRoot = null;
            return false;
        }

        // Add a dark translucent circular backing behind Img_Mask using the native UI_Com_Round01_001 sprite
        var maskImg = imgMaskTr.GetComponent<Image>();
        if (maskImg != null && maskImg.sprite != null)
        {
            var bgObj = new GameObject("Img_Backdrop");
            bgObj.transform.SetParent(_hudRoot.transform, false);
            bgObj.transform.SetSiblingIndex(0);
            var bgRect = bgObj.AddComponent<RectTransform>();
            var maskRect = imgMaskTr.GetComponent<RectTransform>();
            bgRect.anchorMin = maskRect.anchorMin;
            bgRect.anchorMax = maskRect.anchorMax;
            bgRect.pivot = maskRect.pivot;
            bgRect.anchoredPosition = maskRect.anchoredPosition;
            bgRect.sizeDelta = maskRect.sizeDelta;
            var bgImg = bgObj.AddComponent<Image>();
            bgImg.sprite = maskImg.sprite;
            bgImg.color = new Color(0.04f, 0.05f, 0.08f, 0.72f);
            bgImg.raycastTarget = false;
        }

        // Disable the leftover placeholder test image (UI_Map_MiniTest01_001)
        Transform placeholderMap = imgMaskTr.Find("Img_MiniMap");
        if (placeholderMap != null)
        {
            placeholderMap.gameObject.SetActive(false);
        }

        // Create scrolling map container inside Img_Mask, right behind Img_Player
        var mapContObj = new GameObject("LiveMapContainer");
        mapContObj.transform.SetParent(imgMaskTr, false);
        mapContObj.transform.SetSiblingIndex(0);
        _mapContainer = mapContObj.AddComponent<RectTransform>();
        _mapContainer.anchorMin = new Vector2(0.5f, 0.5f);
        _mapContainer.anchorMax = new Vector2(0.5f, 0.5f);
        _mapContainer.pivot = new Vector2(0.5f, 0.5f);
        _mapContainer.anchoredPosition = Vector2.zero;
        _mapContainer.sizeDelta = Vector2.zero;

        // Wire the native centered player arrow (UI_Map_Icon03_001) on top
        Transform imgPlayerTr = imgMaskTr.Find("Img_Player");
        if (imgPlayerTr != null)
        {
            imgPlayerTr.SetAsLastSibling();
            imgPlayerTr.gameObject.SetActive(true);
            _playerMarkerRect = imgPlayerTr.GetComponent<RectTransform>();
            if (_playerMarkerRect != null)
            {
                _playerMarkerRect.anchoredPosition = Vector2.zero;
            }
        }

        // Disable raycast targets on all HUD graphics so mouse input never gets blocked
        var allGraphics = _hudRoot.GetComponentsInChildren<Graphic>(true);
        if (allGraphics != null)
        {
            for (int i = 0; i < allGraphics.Length; i++)
            {
                if (allGraphics[i] != null)
                    allGraphics[i].raycastTarget = false;
            }
        }

        Plugin.Log.LogInfo("[LiveMiniMap] Revived native Set01 circular minimap HUD (UI_Map_Flame01_001 + UI_Com_Round01_001).");
        return true;
    }

    private static void EnsureMapContentCloned(MiniMapPanel panel, MiniMapDataCmp mapData)
    {
        int srcId = mapData.gameObject.GetInstanceID();
        string mapId = panel.currentmapID ?? "";

        if (_clonedMapContent != null && _clonedMapContent.Pointer != IntPtr.Zero &&
            _clonedSourceInstanceId == srcId && _clonedMapId == mapId)
        {
            return;
        }

        ClearClonedMapContent();

        _clonedMapContent = UnityEngine.Object.Instantiate(mapData.gameObject, _mapContainer, false);
        _clonedMapContent.name = $"ClonedMap_{mapId}";
        _clonedMapContent.SetActive(true);

        var rect = _clonedMapContent.GetComponent<RectTransform>();
        if (rect != null)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.localScale = Vector3.one;
        }

        var graphics = _clonedMapContent.GetComponentsInChildren<Graphic>(true);
        if (graphics != null)
        {
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != null)
                    graphics[i].raycastTarget = false;
            }
        }

        _clonedSourceInstanceId = srcId;
        _clonedMapId = mapId;
        _lastPlayerX = float.NaN;
        _lastPlayerY = float.NaN;
        _hudFadeAlpha = 0f;
        if (_hudCanvasGroup != null && _hudCanvasGroup.Pointer != IntPtr.Zero)
            _hudCanvasGroup.alpha = 0f;

        Plugin.Log.LogInfo($"[LiveMiniMap] Cloned map '{mapId}' (wholeMapSize={panel.wholeMapSize.x}x{panel.wholeMapSize.y}).");
    }

    private static void ClearClonedMapContent()
    {
        if (_clonedMapContent != null && _clonedMapContent.Pointer != IntPtr.Zero)
        {
            UnityEngine.Object.Destroy(_clonedMapContent);
        }
        _clonedMapContent = null;
        _clonedSourceInstanceId = 0;
        _clonedMapId = null;
        _hudFadeAlpha = 0f;
        if (_hudCanvasGroup != null && _hudCanvasGroup.Pointer != IntPtr.Zero)
            _hudCanvasGroup.alpha = 0f;
    }

    private static float GetScreenFadeVisibility()
    {
        try
        {
            if (GameDetection.IsGSD2())
            {
                int filterRgb = GSD2::G2_BACK.GetFilterRgb();
                return 1f - Mathf.Clamp01(filterRgb / 255f);
            }
            else if (GameDetection.IsGSD1())
            {
                int backAlpha = GSD1::BackPoly.GetBackPolyAlpha();
                return 1f - Mathf.Clamp01(backAlpha / 255f);
            }
        }
        catch { }

        return 1f;
    }

    private static void SetHudVisible(bool visible, bool instant = true, float maxAlpha = 1f)
    {
        if (_hudRoot == null || _hudRoot.Pointer == IntPtr.Zero)
            return;

        float target = visible ? Mathf.Clamp01(maxAlpha) : 0f;
        if (instant)
        {
            _hudFadeAlpha = target;
        }
        else
        {
            float speed = target > _hudFadeAlpha ? 5f : 8f;
            _hudFadeAlpha = Mathf.MoveTowards(_hudFadeAlpha, target, Time.unscaledDeltaTime * speed);
            // Never exceed the current screen fade visibility during area fade-in/out
            if (visible && _hudFadeAlpha > target)
                _hudFadeAlpha = target;
        }

        if (_hudCanvasGroup != null && _hudCanvasGroup.Pointer != IntPtr.Zero)
        {
            _hudCanvasGroup.alpha = _hudFadeAlpha;
        }

        bool shouldBeActive = _hudFadeAlpha > 0.005f;
        if (_hudRoot.activeSelf != shouldBeActive)
        {
            _hudRoot.SetActive(shouldBeActive);
        }
    }

    private static class MiniMapPanelHooks
    {
        [HarmonyPatch(typeof(MiniMapPanel), nameof(MiniMapPanel.Initialize))]
        [HarmonyPostfix]
        public static void Initialize_Postfix(MiniMapPanel __instance)
        {
            if (__instance == null || GameDetection.IsMain()) return;
            _activePanel = __instance;
        }

        [HarmonyPatch(typeof(MiniMapPanel), nameof(MiniMapPanel.ClearMap))]
        [HarmonyPostfix]
        public static void ClearMap_Postfix()
        {
            if (GameDetection.IsMain()) return;
            ClearClonedMapContent();
            SetHudVisible(false);
        }

        [HarmonyPatch(typeof(MiniMapPanel), nameof(MiniMapPanel.OnDestroy))]
        [HarmonyPostfix]
        public static void OnDestroy_Postfix(MiniMapPanel __instance)
        {
            if (_activePanel == __instance)
            {
                _activePanel = null;
                ClearClonedMapContent();
                if (_hudRoot != null && _hudRoot.Pointer != IntPtr.Zero)
                {
                    UnityEngine.Object.Destroy(_hudRoot);
                }
                _hudRoot = null;
                _hudCanvasGroup = null;
                _mapContainer = null;
                _playerMarkerRect = null;
                _hudFadeAlpha = 0f;
            }
        }
    }

    private static class S1VillageHooks
    {
        [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.InitPlayer))]
        [HarmonyPostfix]
        public static void InitPlayer_Postfix(GSD1::Village_c __instance)
        {
            _currentS1Village = __instance;
        }

        [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.DeletePlayer))]
        [HarmonyPostfix]
        public static void DeletePlayer_Postfix(GSD1::Village_c __instance)
        {
            if (_currentS1Village == __instance)
            {
                _currentS1Village = null;
                _lastS1FreeRoamFrame = -999;
            }
        }

        [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.NewPlayerMove))]
        [HarmonyPostfix]
        public static void NewPlayerMove_Postfix(GSD1::Village_c __instance)
        {
            _currentS1Village = __instance;
            _lastS1FreeRoamFrame = Time.frameCount;
        }

        [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.OldPlayerMove))]
        [HarmonyPostfix]
        public static void OldPlayerMove_Postfix(GSD1::Village_c __instance)
        {
            _currentS1Village = __instance;
            _lastS1FreeRoamFrame = Time.frameCount;
        }
    }

    /// <summary>
    /// Overrides the vanilla Square-button large minimap trigger in both S1 and S2 so pressing
    /// Square toggles the live corner minimap on/off instead of opening the static full-screen map.
    /// WindowManager.IsMinimapEnable() is called exclusively from the Square-button handler after
    /// all engine cutscene/dialogue/lock guards pass.
    /// </summary>
    private static class SquareToggleHooks
    {
        [HarmonyPatch(typeof(GSD2::WindowManager), nameof(GSD2::WindowManager.IsMinimapEnable))]
        [HarmonyPrefix]
        public static bool S2_IsMinimapEnable_Prefix(ref bool __result)
        {
            return HandleSquareToggle(ref __result);
        }

        [HarmonyPatch(typeof(GSD1::WindowManager), nameof(GSD1::WindowManager.IsMinimapEnable))]
        [HarmonyPrefix]
        public static bool S1_IsMinimapEnable_Prefix(ref bool __result)
        {
            return HandleSquareToggle(ref __result);
        }

        private static bool HandleSquareToggle(ref bool __result)
        {
            if (Plugin.Config == null || !Plugin.Config.EnableLiveMiniMap.Value)
                return true;

            // Only intercept when a minimap is actually available on this map;
            // otherwise let vanilla return false and play SD_BUZZER as normal.
            if (_activePanel == null || _activePanel.Pointer == IntPtr.Zero || !_activePanel.IsMinimapEnableMap())
                return true;

            bool show = !Plugin.Config.ShowLiveMiniMap.Value;
            Plugin.Config.ShowLiveMiniMap.Value = show;
            PlayToggleSound(show);
            _suppressBuzzerFrame = Time.frameCount;
            __result = false;
            return false;
        }

        private static void PlayToggleSound(bool show)
        {
            try
            {
                if (GameDetection.IsGSD2())
                {
                    // Exact OG S2 town map open (0x509 in MACHICON.MachiMain state 0x82)
                    // and close (0x504 in MACHICON.MachiMain state 0x85) sound effects.
                    GSD2::OldSrcBase.SD_call(show ? 0x509 : 0x504, null);
                }
                else if (GameDetection.IsGSD1())
                {
                    // Exact OG S1 town map open (0x501 in WindowManager.OpenHeaderUI via Village_c.MiniMap)
                    // and close (0x504 in Village_c.MiniMap) sound effects.
                    GSD1::P_sound_c.Qsd_call(show ? 0x501 : 0x504, false);
                }
            }
            catch (Exception ex)
            {
                if (Plugin.Config.DetailedLogs.Value)
                    Plugin.Log.LogWarning($"[LiveMiniMap] Failed to play toggle SE: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.PlaySE), new[] { typeof(string), typeof(int), typeof(float), typeof(bool) })]
        [HarmonyPrefix]
        public static bool PlaySE_Prefix(string clip, ref int __result)
        {
            if (Time.frameCount == _suppressBuzzerFrame && clip == "SD_BUZZER")
            {
                _suppressBuzzerFrame = -1;
                __result = -1;
                return false;
            }
            return true;
        }
    }
}
