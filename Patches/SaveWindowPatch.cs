using HarmonyLib;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches
{
    public class SaveWindowPatch
    {
        private static readonly Dictionary<int, Vector3> s_origSlotScale = new();
        private static readonly Dictionary<int, Color> s_origSlotBgColor = new();
        private static readonly Dictionary<int, Vector3> s_origWindowBgScale = new();
        private static readonly Dictionary<int, Color> s_origWindowBgColor = new();
        private static readonly Dictionary<int, Vector3> s_origPanelPos = new();
        private static readonly Dictionary<int, Vector3> s_origScrollbarPos = new();
        private static readonly Dictionary<int, Vector3> s_origScrollbarScale = new();
        private static readonly Dictionary<int, Color> s_origHandleColor = new();

        // Hook into GameObject.SetActive to catch save menu activation
        [HarmonyPatch(typeof(GameObject), nameof(GameObject.SetActive))]
        [HarmonyPostfix]
        public static void GameObject_SetActive_Postfix(GameObject __instance, bool value)
        {
            if (!value || !Plugin.Config.EnableCustomTextures.Value)
                return;

            // Check if this is a save/load set (UI_System_SaveLoad_Set00, Set01, etc.)
            if (!__instance.name.StartsWith("UI_System_SaveLoad_"))
                return;

            // Check which game we're in
            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            bool isSuikoden1 = GameDetection.IsGSD1() || sceneName.Contains("GSD1", System.StringComparison.OrdinalIgnoreCase) || __instance.name.Contains("SaveLoad1") || UISaveLoad1.Inst != null;
            bool isSuikoden2 = GameDetection.IsGSD2() || sceneName.Contains("GSD2", System.StringComparison.OrdinalIgnoreCase) || __instance.name.Contains("SaveLoad2") || UISaveLoad2.Inst != null;

            if (!isSuikoden1 && !isSuikoden2)
                return;

            bool enhanced = Plugin.Config.EnhancedSaveWindow.Value;

            if (!enhanced)
            {
                RestoreVanillaSaveSlot(__instance, isSuikoden1);
                return;
            }

            {
                int slotId = __instance.GetInstanceID();
                if (!s_origSlotScale.ContainsKey(slotId))
                    s_origSlotScale[slotId] = __instance.transform.localScale;

                // Apply scaling as requested (0.9, 0.9, 1)
                __instance.transform.localScale = new Vector3(0.9f, 0.9f, 1f);
                
                // Find Img_BG child and make it black with 75% transparency (25% opacity)
                // Find Img_Frame first
                Transform imgFrame = __instance.transform.Find("Img_Frame");
                if (imgFrame != null)
                {
                    // Then find Img_BG as a child of Img_Frame
                    Transform imgBgChild = imgFrame.Find("Img_BG");
                    if (imgBgChild != null)
                    {
                        Image bgImage = imgBgChild.GetComponent<Image>();
                        if (bgImage != null)
                        {
                            int bgId = bgImage.GetInstanceID();
                            if (!s_origSlotBgColor.ContainsKey(bgId))
                                s_origSlotBgColor[bgId] = bgImage.color;
                            bgImage.color = new Color(0f, 0f, 0f, 0.8f); // Black with 50% opacity
                        }
                    }
                }

                // Replace Img_Line_No with custom colored version
                Transform set01 = __instance.transform.Find("Set01");
                if (set01 != null)
                {
                    Transform imgLineNo = set01.Find("Img_Line_No");
                    if (imgLineNo != null)
                    {
                        // Disable original
                        imgLineNo.gameObject.SetActive(false);
                        
                        // Check if we already created replacement
                        Transform existingCustomLine = set01.Find("Img_Line_No_Custom");
                        if (existingCustomLine == null)
                        {
                            // Get original Image component for reference
                            Image originalImage = imgLineNo.GetComponent<Image>();
                            RectTransform originalRect = imgLineNo.GetComponent<RectTransform>();
                            int originalSiblingIndex = imgLineNo.GetSiblingIndex();
                            
                            // Create replacement
                            GameObject customLineNo = new GameObject("Img_Line_No_Custom");
                            customLineNo.transform.SetParent(set01, false);
                            
                            // Set sibling index to match original (so it renders in same order)
                            customLineNo.transform.SetSiblingIndex(originalSiblingIndex);
                            
                            // Copy RectTransform properties
                            RectTransform newRect = customLineNo.AddComponent<RectTransform>();
                            if (originalRect != null)
                            {
                                newRect.anchorMin = originalRect.anchorMin;
                                newRect.anchorMax = originalRect.anchorMax;
                                newRect.anchoredPosition = originalRect.anchoredPosition;
                                newRect.sizeDelta = originalRect.sizeDelta;
                                newRect.pivot = originalRect.pivot;
                                newRect.localScale = originalRect.localScale;
                                newRect.localPosition = originalRect.localPosition;
                                newRect.localRotation = originalRect.localRotation;
                            }
                            
                            // Add Image component with custom color
                            Image newImage = customLineNo.AddComponent<Image>();
                            if (originalImage != null && originalImage.sprite != null)
                            {
                                newImage.sprite = originalImage.sprite;
                            }
                            UISaveLoadSlot slotComp = __instance.GetComponent<UISaveLoadSlot>() ?? __instance.GetComponentInParent<UISaveLoadSlot>();
                            newImage.color = GetHeaderColor(isSuikoden1, IsAutoSaveSlot(slotComp, -1, null));
                            newImage.raycastTarget = false;
                        }
                        else
                        {
                            existingCustomLine.gameObject.SetActive(true);
                            Image existingImage = existingCustomLine.GetComponent<Image>();
                            if (existingImage != null)
                            {
                                UISaveLoadSlot slotComp = __instance.GetComponent<UISaveLoadSlot>() ?? __instance.GetComponentInParent<UISaveLoadSlot>();
                                existingImage.color = GetHeaderColor(isSuikoden1, IsAutoSaveSlot(slotComp, -1, null));
                            }
                        }
                    }
                }

                if (Plugin.Config.DetailedLogs.Value)
                {
                    // Processed save window
                }
                
                // Continue with searching for the main window to insert background
                // Find UI_System_SaveLoad1 (S1) or UI_System_SaveLoad2 (S2) - traverse up the hierarchy
                Transform uiSystemSaveLoad = FindSaveLoadContainer(__instance.transform, isSuikoden1);
                
                if (uiSystemSaveLoad != null)
                {
                    // Find Window01 inside the container
                    Transform window01 = uiSystemSaveLoad.Find("Window01");
                    if (window01 != null)
                    {

                        TryInsertBackground(window01.gameObject, isSuikoden1);

                        // Adjust Panel position
                        Transform panel = window01.Find("Panel");
                        if (panel != null)
                        {
                            int panelId = panel.GetInstanceID();
                            if (!s_origPanelPos.ContainsKey(panelId))
                                s_origPanelPos[panelId] = panel.localPosition;
                            panel.localPosition = new Vector3(0f, -21.6f, 0f);
                        }

                        // Adjust Scrollbar Vertical
                        // Path: Window01/Panel/Panel/Scrollbar Vertical
                        Transform scrollbar = window01.Find("Panel/Panel/Scrollbar Vertical");
                        if (scrollbar != null)
                        {
                            int sbId = scrollbar.GetInstanceID();
                            if (!s_origScrollbarPos.ContainsKey(sbId))
                                s_origScrollbarPos[sbId] = scrollbar.localPosition;
                            if (!s_origScrollbarScale.ContainsKey(sbId))
                                s_origScrollbarScale[sbId] = scrollbar.localScale;

                            scrollbar.localPosition = new Vector3(720.1979f, 368.3988f, 0f);
                            scrollbar.localScale = new Vector3(1.8f, 0.9f, 1f);

                            Scrollbar scrollbarComp = scrollbar.GetComponent<Scrollbar>();
                            if (scrollbarComp != null)
                            {
                                ConfigureCircularScrollIndicator(scrollbarComp, GetClassicScrollCircleColor(isSuikoden1));
                            }
                        }

                    }
                    else
                    {
                        Plugin.Log.LogWarning($"[SaveWindowPatch] Could not find Window01, using {(isSuikoden1 ? "UI_System_SaveLoad1" : "UI_System_SaveLoad2")} as fallback");
                        TryInsertBackground(uiSystemSaveLoad.gameObject, isSuikoden1);
                    }
                }
                else
                {

                    // Fallback: use the parent of UI_System_SaveLoad_Set00
                    if (__instance.transform.parent != null)
                    {

                        TryInsertBackground(__instance.transform.parent.gameObject, isSuikoden1);
                    }
                }
            }
        }

        private static Transform FindSaveLoadContainer(Transform start, bool isSuikoden1)
        {
            string saveLoadContainerName = isSuikoden1 ? "UI_System_SaveLoad1" : "UI_System_SaveLoad2";
            Transform current = start;
            while (current != null)
            {
                if (current.parent != null)
                {
                    for (int i = 0; i < current.parent.childCount; i++)
                    {
                        Transform sibling = current.parent.GetChild(i);
                        if (sibling.name.StartsWith(saveLoadContainerName))
                            return sibling;
                    }
                }
                current = current.parent;
            }
            return null;
        }

        private static void RestoreVanillaSaveSlot(GameObject slotObj, bool isSuikoden1)
        {
            try
            {
                int slotId = slotObj.GetInstanceID();
                if (s_origSlotScale.TryGetValue(slotId, out Vector3 origScale))
                    slotObj.transform.localScale = origScale;

                Transform imgFrame = slotObj.transform.Find("Img_Frame");
                if (imgFrame != null)
                {
                    Transform imgBgChild = imgFrame.Find("Img_BG");
                    Image bgImage = imgBgChild != null ? imgBgChild.GetComponent<Image>() : null;
                    if (bgImage != null && s_origSlotBgColor.TryGetValue(bgImage.GetInstanceID(), out Color origColor))
                        bgImage.color = origColor;
                }

                Transform set01 = slotObj.transform.Find("Set01");
                if (set01 != null)
                {
                    Transform imgLineNo = set01.Find("Img_Line_No");
                    if (imgLineNo != null)
                        imgLineNo.gameObject.SetActive(true);

                    Transform customLine = set01.Find("Img_Line_No_Custom");
                    if (customLine != null)
                        customLine.gameObject.SetActive(false);
                }

                Transform uiSystemSaveLoad = FindSaveLoadContainer(slotObj.transform, isSuikoden1);
                Transform window01 = uiSystemSaveLoad != null ? uiSystemSaveLoad.Find("Window01") : null;
                GameObject bgOwner = window01 != null
                    ? window01.gameObject
                    : (uiSystemSaveLoad != null ? uiSystemSaveLoad.gameObject : slotObj.transform.parent?.gameObject);

                if (bgOwner != null)
                {
                    string customObjName = isSuikoden1 ? "ClassicSaveBackground_S1" : "ClassicSaveBackground_S2";
                    Transform customBg = bgOwner.transform.Find(customObjName);
                    if (customBg != null)
                        customBg.gameObject.SetActive(false);

                    Transform imgBg = bgOwner.transform.Find("Img_bg");
                    if (imgBg != null)
                    {
                        if (s_origWindowBgScale.TryGetValue(imgBg.GetInstanceID(), out Vector3 origBgScale))
                            imgBg.localScale = origBgScale;
                        Image bgImg = imgBg.GetComponent<Image>();
                        if (bgImg != null && s_origWindowBgColor.TryGetValue(bgImg.GetInstanceID(), out Color origBgColor))
                            bgImg.color = origBgColor;
                    }

                    Transform imgFlame = bgOwner.transform.Find("Img_Flame");
                    if (imgFlame != null)
                        imgFlame.gameObject.SetActive(true);
                }

                if (window01 != null)
                {
                    Transform panel = window01.Find("Panel");
                    if (panel != null && s_origPanelPos.TryGetValue(panel.GetInstanceID(), out Vector3 origPanelPos))
                        panel.localPosition = origPanelPos;

                    Transform scrollbar = window01.Find("Panel/Panel/Scrollbar Vertical");
                    if (scrollbar != null)
                    {
                        int sbId = scrollbar.GetInstanceID();
                        if (s_origScrollbarPos.TryGetValue(sbId, out Vector3 origSbPos))
                            scrollbar.localPosition = origSbPos;
                        if (s_origScrollbarScale.TryGetValue(sbId, out Vector3 origSbScale))
                            scrollbar.localScale = origSbScale;

                        Scrollbar scrollbarComp = scrollbar.GetComponent<Scrollbar>();
                        if (scrollbarComp != null)
                            RestoreVanillaScrollIndicator(scrollbarComp);
                    }
                }
            }
            catch { }
        }

        private static void TryInsertBackground(GameObject saveLoadWindow, bool isSuikoden1)
        {
            // Scale and recolor the default HD Remaster Img_bg
            Transform imgBg = saveLoadWindow.transform.Find("Img_bg");
            if (imgBg != null)
            {
                int bgTId = imgBg.GetInstanceID();
                if (!s_origWindowBgScale.ContainsKey(bgTId))
                    s_origWindowBgScale[bgTId] = imgBg.localScale;
                imgBg.localScale = new Vector3(1.3f, 1.3f, 1f);
                Image bgImage = imgBg.GetComponent<Image>();
                if (bgImage != null)
                {
                    int bgIId = bgImage.GetInstanceID();
                    if (!s_origWindowBgColor.ContainsKey(bgIId))
                        s_origWindowBgColor[bgIId] = bgImage.color;
                    bgImage.color = new Color(0f, 0f, 0f, 0.5f); // Black with 50% opacity
                }
            }

            // Disable Img_Flame
            Transform imgFlame = saveLoadWindow.transform.Find("Img_Flame");
            if (imgFlame != null)
            {
                imgFlame.gameObject.SetActive(false);
            }

            // Use different object names per game to allow both to coexist
            string customObjName = isSuikoden1 ? "ClassicSaveBackground_S1" : "ClassicSaveBackground_S2";
            Transform existingCustom = saveLoadWindow.transform.Find(customObjName);
            if (existingCustom != null)
            {
                existingCustom.gameObject.SetActive(true);
                return;
            }

            // Create custom object as child of the save/load window
            GameObject customObj = new GameObject(customObjName);
            
            // Set parent with worldPositionStays=false to prevent destruction
            customObj.transform.SetParent(saveLoadWindow.transform, false);
            
            // Place it as the FIRST child (index 0) to render BEHIND everything else
            // In Unity UI, lower sibling index = rendered first = appears behind
            customObj.transform.SetSiblingIndex(0);
            
            // Setup RectTransform to cover fullscreen from Window01
            RectTransform rt = customObj.AddComponent<RectTransform>();
            
            // Use center anchors with explicit size for fullscreen coverage (1920x1080)
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(1920f, 1080f);
            rt.anchoredPosition = Vector2.zero;
            rt.localScale = Vector3.one;
            rt.localPosition = new Vector3(0, 0, 100); // Z=100 to match other UI elements
            if (Plugin.Config.DetailedLogs.Value)
            {

            }

            // Add Image component (this automatically adds CanvasRenderer)
            Image img = customObj.AddComponent<Image>();
            img.color = Color.white; // Ensure image is fully opaque
            img.raycastTarget = false; // Don't block input
            if (Plugin.Config.DetailedLogs.Value)
            {

            }
            
            // Load appropriate texture based on game
            string textureName = isSuikoden1 ? "hp_classicmap_01" : "hp_classicmap_02";
            Sprite bgSprite = isSuikoden1 ? s_cachedClassicMapS1 : s_cachedClassicMapS2;

            if (bgSprite == null || bgSprite.texture == null)
            {
                Texture2D tex = CustomTexturePatch.LoadCustomTexture(textureName);
                if (tex != null)
                {
                    bgSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    UnityEngine.Object.DontDestroyOnLoad(bgSprite);
                    UnityEngine.Object.DontDestroyOnLoad(tex);

                    if (isSuikoden1) s_cachedClassicMapS1 = bgSprite;
                    else s_cachedClassicMapS2 = bgSprite;
                }
            }

            if (bgSprite != null)
            {
                img.sprite = bgSprite;
                if (Plugin.Config.DetailedLogs.Value)
                {
                    Plugin.Log.LogInfo($"[SaveWindowPatch] ✓ Applied {textureName} to save window background");
                }
            }
            else
            {
                Plugin.Log.LogError($"[SaveWindowPatch] Failed to load {textureName}");
            }
        }

        [HarmonyPatch(typeof(UISaveLoadSlot), nameof(UISaveLoadSlot.UpdateItem))]
        [HarmonyPostfix]
        public static void UISaveLoadSlot_UpdateItem_Postfix(UISaveLoadSlot __instance, int index, SaveDataSlotInfo info)
        {
            if (__instance == null || !Plugin.Config.EnableCustomTextures.Value || !Plugin.Config.EnhancedSaveWindow.Value)
                return;

            UpdateSlotHeaderColor(__instance, index, info);
        }

        [HarmonyPatch(typeof(UISaveLoadBase), nameof(UISaveLoadBase.OnUpdateItem))]
        [HarmonyPostfix]
        public static void UISaveLoadBase_OnUpdateItem_Postfix(UISaveLoadBase __instance, int itemCount, SaveDataSlotInfo info, GameObject obj)
        {
            if (obj == null || !Plugin.Config.EnableCustomTextures.Value || !Plugin.Config.EnhancedSaveWindow.Value)
                return;

            UISaveLoadSlot slot = obj.GetComponent<UISaveLoadSlot>();
            if (slot != null)
            {
                UpdateSlotHeaderColor(slot, itemCount, info);
            }
        }

        private static bool IsAutoSaveSlot(UISaveLoadSlot slot, int index, SaveDataSlotInfo info)
        {
            if (index == 0)
                return true;

            if (info != null && (info.isAutoData || info.index == 0))
                return true;

            if (slot != null)
            {
                if (slot.objAuto != null && slot.objAuto.activeSelf)
                    return true;
                if (slot.imageAuto != null && slot.imageAuto.activeSelf)
                    return true;

                string noText = slot.txtNo != null ? slot.txtNo.text : null;
                if (!string.IsNullOrEmpty(noText))
                {
                    string trimmed = noText.Trim();
                    if (trimmed == "No.0" || trimmed == "0")
                        return true;
                }
            }

            return false;
        }

        private static Color GetHeaderColor(bool isSuikoden1, bool isAutoSave)
        {
            if (isSuikoden1)
            {
                return isAutoSave
                    ? new Color(0.22f, 0.28f, 0.58f, 1f)  // Lighter blue for S1 Auto Save
                    : new Color(0.1f, 0.1f, 0.3f, 1f);    // Dark blue for S1 Normal
            }

            return isAutoSave
                ? new Color(0.54f, 0.30f, 0.12f, 1f)      // Lighter warm brown for S2 Auto Save
                : new Color(0.3f, 0.15f, 0.05f, 1f);      // Dark brown for S2 Normal
        }

        private static void UpdateSlotHeaderColor(UISaveLoadSlot slot, int index, SaveDataSlotInfo info)
        {
            try
            {
                if (slot == null) return;

                Transform customLine = slot.transform.Find("Set01/Img_Line_No_Custom");
                if (customLine == null && slot.objSet01 != null)
                    customLine = slot.objSet01.transform.Find("Img_Line_No_Custom");
                if (customLine == null)
                    customLine = slot.transform.Find("Img_Line_No_Custom");
                if (customLine == null) return;

                Image img = customLine.GetComponent<Image>();
                if (img == null) return;

                string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                bool isSuikoden1 = GameDetection.IsGSD1()
                    || sceneName.Contains("GSD1", System.StringComparison.OrdinalIgnoreCase)
                    || slot.gameObject.name.Contains("SaveLoad1")
                    || (UISaveLoad1.Inst != null && UISaveLoad2.Inst == null);

                img.color = GetHeaderColor(isSuikoden1, IsAutoSaveSlot(slot, index, info));
            }
            catch { }
        }

        private static Sprite s_cachedClassicMapS1 = null;
        private static Sprite s_cachedClassicMapS2 = null;

        private const string CircleIndicatorName = "PK_ScrollCircleIndicator";
        private const float CircleVisualDiameter = 24f;

        private sealed class CircleScrollbarState
        {
            public Scrollbar Scrollbar;
            public RectTransform SlidingAreaRect;
            public RectTransform CircleRect;
            public Image HandleImage;
            public Image CircleImage;
            public Color BaseColor;
        }

        private static readonly Dictionary<int, CircleScrollbarState> s_circleScrollbars = new();
        private static Sprite s_cachedScrollCircleSprite = null;

        [HarmonyPatch(typeof(UISaveLoadBase), nameof(UISaveLoadBase.OnPostSetupItems))]
        [HarmonyPostfix]
        public static void UISaveLoadBase_OnPostSetupItems_Postfix(UISaveLoadBase __instance)
        {
            try
            {
                if (__instance == null || __instance.scrollRect == null)
                    return;

                Scrollbar verticalScrollbar = __instance.scrollRect.verticalScrollbar;
                if (verticalScrollbar == null)
                    return;

                bool useEnhanced = Plugin.Config.EnableCustomTextures.Value && Plugin.Config.EnhancedSaveWindow.Value;
                if (!useEnhanced)
                {
                    RestoreVanillaScrollIndicator(verticalScrollbar);
                    return;
                }

                string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                bool isSuikoden1 = GameDetection.IsGSD1()
                    || sceneName.Contains("GSD1", System.StringComparison.OrdinalIgnoreCase)
                    || __instance.gameObject.name.Contains("SaveLoad1")
                    || (UISaveLoad1.Inst != null && UISaveLoad2.Inst == null);
                Color? overrideColor = GetClassicScrollCircleColor(isSuikoden1);

                ConfigureCircularScrollIndicator(verticalScrollbar, overrideColor);
            }
            catch { }
        }

        private static Color GetClassicScrollCircleColor(bool isSuikoden1)
        {
            return isSuikoden1
                ? new Color(0.20f, 0.85f, 1.00f, 1f) // Cyan for Suikoden 1
                : new Color(1.00f, 0.82f, 0.25f, 1f); // Gold for Suikoden 2
        }

        [HarmonyPatch(typeof(Scrollbar), "UpdateVisuals")]
        [HarmonyPostfix]
        public static void Scrollbar_UpdateVisuals_Postfix(Scrollbar __instance)
        {
            if (__instance == null || s_circleScrollbars.Count == 0)
                return;

            int id = __instance.GetInstanceID();
            if (!s_circleScrollbars.TryGetValue(id, out CircleScrollbarState state))
                return;

            if (state.CircleRect == null || state.SlidingAreaRect == null || state.Scrollbar == null)
            {
                s_circleScrollbars.Remove(id);
                return;
            }

            UpdateCircleIndicatorPosition(state);
        }

        private static void ConfigureCircularScrollIndicator(Scrollbar scrollbar, Color? overrideColor)
        {
            if (scrollbar == null)
                return;

            Transform slidingArea = scrollbar.transform.Find("Sliding Area");
            if (slidingArea == null && scrollbar.handleRect != null)
                slidingArea = scrollbar.handleRect.parent;
            if (slidingArea == null)
                return;

            RectTransform slidingAreaRect = slidingArea.GetComponent<RectTransform>();
            if (slidingAreaRect == null)
                return;

            Transform handleTransform = scrollbar.handleRect != null
                ? scrollbar.handleRect.transform
                : slidingArea.Find("Handle");

            Image handleImage = handleTransform != null ? handleTransform.GetComponent<Image>() : null;

            int id = scrollbar.GetInstanceID();
            Color baseColor = Color.white;
            if (overrideColor.HasValue)
            {
                baseColor = overrideColor.Value;
            }
            else if (s_circleScrollbars.TryGetValue(id, out CircleScrollbarState existingState) && existingState != null)
            {
                baseColor = existingState.BaseColor;
            }
            else if (handleImage != null && handleImage.color.a > 0.01f)
            {
                Color c = handleImage.color;
                baseColor = new Color(c.r, c.g, c.b, 1f);
            }

            // Hide the squishable native handle graphic while keeping its RectTransform/raycast active for dragging
            if (handleImage != null)
            {
                int handleId = handleImage.GetInstanceID();
                if (!s_origHandleColor.ContainsKey(handleId) && handleImage.color.a > 0.01f)
                    s_origHandleColor[handleId] = handleImage.color;

                Color c = handleImage.color;
                handleImage.color = new Color(c.r, c.g, c.b, 0f);
            }

            Transform existingCircle = slidingArea.Find(CircleIndicatorName);
            GameObject circleObj;
            RectTransform circleRect;
            Image circleImage;

            if (existingCircle == null)
            {
                circleObj = new GameObject(CircleIndicatorName);
                circleObj.transform.SetParent(slidingArea, false);
                circleRect = circleObj.AddComponent<RectTransform>();
                circleRect.anchorMin = new Vector2(0.5f, 0.5f);
                circleRect.anchorMax = new Vector2(0.5f, 0.5f);
                circleRect.pivot = new Vector2(0.5f, 0.5f);
                circleRect.sizeDelta = new Vector2(CircleVisualDiameter, CircleVisualDiameter);

                circleImage = circleObj.AddComponent<Image>();
                circleImage.sprite = GetOrCreateScrollCircleSprite();
                circleImage.preserveAspect = true;
                circleImage.raycastTarget = false;
            }
            else
            {
                circleObj = existingCircle.gameObject;
                circleRect = circleObj.GetComponent<RectTransform>();
                circleImage = circleObj.GetComponent<Image>();
                if (circleImage != null && circleImage.sprite == null)
                    circleImage.sprite = GetOrCreateScrollCircleSprite();
            }

            if (circleRect == null || circleImage == null)
                return;

            circleObj.SetActive(true);
            circleObj.transform.SetAsLastSibling();
            circleImage.color = baseColor;

            CircleScrollbarState state = new CircleScrollbarState
            {
                Scrollbar = scrollbar,
                SlidingAreaRect = slidingAreaRect,
                CircleRect = circleRect,
                HandleImage = handleImage,
                CircleImage = circleImage,
                BaseColor = baseColor
            };

            s_circleScrollbars[id] = state;
            UpdateCircleIndicatorPosition(state);
        }

        private static void RestoreVanillaScrollIndicator(Scrollbar scrollbar)
        {
            if (scrollbar == null)
                return;

            int id = scrollbar.GetInstanceID();
            s_circleScrollbars.Remove(id);

            Transform slidingArea = scrollbar.transform.Find("Sliding Area");
            if (slidingArea == null && scrollbar.handleRect != null)
                slidingArea = scrollbar.handleRect.parent;
            if (slidingArea == null)
                return;

            Transform existingCircle = slidingArea.Find(CircleIndicatorName);
            if (existingCircle != null)
                existingCircle.gameObject.SetActive(false);

            Transform handleTransform = scrollbar.handleRect != null
                ? scrollbar.handleRect.transform
                : slidingArea.Find("Handle");
            Image handleImage = handleTransform != null ? handleTransform.GetComponent<Image>() : null;
            if (handleImage != null)
            {
                if (s_origHandleColor.TryGetValue(handleImage.GetInstanceID(), out Color origColor))
                    handleImage.color = origColor;
                else if (handleImage.color.a <= 0.01f)
                    handleImage.color = new Color(handleImage.color.r, handleImage.color.g, handleImage.color.b, 1f);
            }
        }

        private static void UpdateCircleIndicatorPosition(CircleScrollbarState state)
        {
            if (state == null || state.Scrollbar == null || state.CircleRect == null || state.SlidingAreaRect == null)
                return;

            // Keep native handle graphic hidden in case Unity UI transitions re-tint it
            if (state.HandleImage != null && state.HandleImage.color.a > 0f)
            {
                Color hc = state.HandleImage.color;
                state.HandleImage.color = new Color(hc.r, hc.g, hc.b, 0f);
            }

            // Compensate for any non-uniform scale on the scrollbar (e.g. ClassicSaveWindow's (1.8, 0.9, 1))
            Vector3 parentScale = state.Scrollbar.transform.localScale;
            float scaleX = Mathf.Max(0.01f, Mathf.Abs(parentScale.x));
            float scaleY = Mathf.Max(0.01f, Mathf.Abs(parentScale.y));

            state.CircleRect.sizeDelta = new Vector2(CircleVisualDiameter, CircleVisualDiameter);
            state.CircleRect.localScale = new Vector3(1f / scaleX, 1f / scaleY, 1f);

            float t = Mathf.Clamp01(state.Scrollbar.value);
            if (state.Scrollbar.direction == Scrollbar.Direction.TopToBottom)
                t = 1f - t;

            Rect trackRect = state.SlidingAreaRect.rect;
            float halfHeightLocal = (CircleVisualDiameter * 0.5f) / scaleY;
            float usableHalfHeight = Mathf.Max(0f, (trackRect.height * 0.5f) - halfHeightLocal);
            float yFromCenter = Mathf.Lerp(-usableHalfHeight, usableHalfHeight, t);

            state.CircleRect.anchoredPosition = new Vector2(0f, yFromCenter);
        }

        private static Sprite GetOrCreateScrollCircleSprite()
        {
            if (s_cachedScrollCircleSprite != null && s_cachedScrollCircleSprite.texture != null)
                return s_cachedScrollCircleSprite;

            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "PK_ScrollCircleTexture";
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color[] pixels = new Color[size * size];
            float center = (size - 1) * 0.5f;
            const float outerRadius = 29.5f;
            const float innerRadius = 25.0f;
            const float edgeFeather = 1.5f;
            Color outlineColor = new Color(0.08f, 0.08f, 0.08f, 1f);

            for (int y = 0; y < size; y++)
            {
                float dy = y - center;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float outerAlpha = 1f - SmoothStep(outerRadius - edgeFeather, outerRadius, dist);
                    if (outerAlpha <= 0f)
                    {
                        pixels[y * size + x] = new Color(0f, 0f, 0f, 0f);
                        continue;
                    }

                    float outlineBlend = SmoothStep(innerRadius - 1.25f, innerRadius + 0.75f, dist);
                    Color c = Color.Lerp(Color.white, outlineColor, outlineBlend);
                    c.a = outerAlpha;
                    pixels[y * size + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            UnityEngine.Object.DontDestroyOnLoad(tex);

            Sprite sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f
            );
            sprite.name = "PK_ScrollCircleSprite";
            UnityEngine.Object.DontDestroyOnLoad(sprite);

            s_cachedScrollCircleSprite = sprite;
            return sprite;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
