using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches
{
    public class SaveWindowPatch
    {
        // Hook into GameObject.SetActive to catch save menu activation
        [HarmonyPatch(typeof(GameObject), nameof(GameObject.SetActive))]
        [HarmonyPostfix]
        public static void GameObject_SetActive_Postfix(GameObject __instance, bool value)
        {
            if (!value || !Plugin.Config.EnableCustomTextures.Value)
                return;

            // Only apply if ClassicSaveWindow is enabled
            if (!Plugin.Config.ClassicSaveWindow.Value)
                return;

            // Check which game we're in
            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            bool isSuikoden1 = GameDetection.IsGSD1() || sceneName.Contains("GSD1", System.StringComparison.OrdinalIgnoreCase) || __instance.name.Contains("SaveLoad1") || UISaveLoad1.Inst != null;
            bool isSuikoden2 = GameDetection.IsGSD2() || sceneName.Contains("GSD2", System.StringComparison.OrdinalIgnoreCase) || __instance.name.Contains("SaveLoad2") || UISaveLoad2.Inst != null;
            
            if (!isSuikoden1 && !isSuikoden2)
                return;

            // Check if this is a save/load set (UI_System_SaveLoad_Set00, Set01, etc.)
            if (__instance.name.StartsWith("UI_System_SaveLoad_"))
            {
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
                        if (set01.Find("Img_Line_No_Custom") == null)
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
                            Image existingImage = set01.Find("Img_Line_No_Custom")?.GetComponent<Image>();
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
                string saveLoadContainerName = isSuikoden1 ? "UI_System_SaveLoad1" : "UI_System_SaveLoad2";
                Transform current = __instance.transform;
                Transform uiSystemSaveLoad = null;
                
                // Try to find the appropriate UI_System_SaveLoad container by going up the hierarchy
                while (current != null && uiSystemSaveLoad == null)
                {
                    // Check if any sibling is the target container
                    if (current.parent != null)
                    {
                        // Use indexed loop instead of foreach to avoid IL2CPP cast issues
                        for (int i = 0; i < current.parent.childCount; i++)
                        {
                            Transform sibling = current.parent.GetChild(i);
                            if (sibling.name.StartsWith(saveLoadContainerName))
                            {
                                uiSystemSaveLoad = sibling;

                                break;
                            }
                        }
                    }
                    current = current.parent;
                }
                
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
                            panel.localPosition = new Vector3(0f, -21.6f, 0f);
                        }

                        // Adjust Scrollbar Vertical
                        // Path: Window01/Panel/Panel/Scrollbar Vertical
                        Transform scrollbar = window01.Find("Panel/Panel/Scrollbar Vertical");
                        if (scrollbar != null)
                        {
            
                            scrollbar.localPosition = new Vector3(720.1979f, 368.3988f, 0f);
                            scrollbar.localScale = new Vector3(1.8f, 0.9f, 1f);

                            // Apply color to Handle
                            Transform slidingArea = scrollbar.Find("Sliding Area");
                            if (slidingArea != null)
                            {
                                Transform handle = slidingArea.Find("Handle");
                                if (handle != null)
                                {
                                    Image handleImage = handle.GetComponent<Image>();
                                    if (handleImage != null)
                                    {
                                        // Apply game-specific color
                                        handleImage.color = isSuikoden1 
                                            ? new Color(1f, 1f, 1f, 1f)  // white
                                            : new Color(1f, 1f, 1f, 1f); // white
                                    }
                                }
                            }
                        }

                    }
                    else
                    {
                        Plugin.Log.LogWarning($"[SaveWindowPatch] Could not find Window01, using {saveLoadContainerName} as fallback");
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

        private static void TryInsertBackground(GameObject saveLoadWindow, bool isSuikoden1)
        {
            // Use different object names per game to allow both to coexist
            string customObjName = isSuikoden1 ? "ClassicSaveBackground_S1" : "ClassicSaveBackground_S2";
            if (saveLoadWindow.transform.Find(customObjName) != null)
            {
                if (Plugin.Config.DetailedLogs.Value)
                {
                    // Background already exists
                }
                return;
            }

            if (Plugin.Config.DetailedLogs.Value)
            {
                // Creating custom background
            }

            // Scale and recolor the default HD Remaster Img_bg
            Transform imgBg = saveLoadWindow.transform.Find("Img_bg");
            if (imgBg != null)
            {
                imgBg.localScale = new Vector3(1.3f, 1.3f, 1f);
                Image bgImage = imgBg.GetComponent<Image>();
                if (bgImage != null)
                {
                    bgImage.color = new Color(0f, 0f, 0f, 0.5f); // Black with 50% opacity
                }
                if (Plugin.Config.DetailedLogs.Value)
                {
                    Plugin.Log.LogDebug("[SaveWindowPatch] Scaled and recolored Img_bg");
                }
            }
            
            // Disable Img_Flame
            Transform imgFlame = saveLoadWindow.transform.Find("Img_Flame");
            if (imgFlame != null)
            {
                imgFlame.gameObject.SetActive(false);
                if (Plugin.Config.DetailedLogs.Value)
                {
                    Plugin.Log.LogDebug("[SaveWindowPatch] Disabled Img_Flame");
                }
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
            if (__instance == null || !Plugin.Config.EnableCustomTextures.Value || !Plugin.Config.ClassicSaveWindow.Value)
                return;

            UpdateSlotHeaderColor(__instance, index, info);
        }

        [HarmonyPatch(typeof(UISaveLoadBase), nameof(UISaveLoadBase.OnUpdateItem))]
        [HarmonyPostfix]
        public static void UISaveLoadBase_OnUpdateItem_Postfix(UISaveLoadBase __instance, int itemCount, SaveDataSlotInfo info, GameObject obj)
        {
            if (obj == null || !Plugin.Config.EnableCustomTextures.Value || !Plugin.Config.ClassicSaveWindow.Value)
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
    }
}
