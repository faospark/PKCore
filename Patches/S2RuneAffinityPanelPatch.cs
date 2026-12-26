extern alias GSD2;

using System;
using System.IO;
using HarmonyLib;
using ShareUI;
using ShareUI.Component;
using ShareUI.Menu;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches;

/// <summary>
/// Adds a native-styled "Rune Affinities" panel directly below the equipped runes box
/// on the Suikoden II field Runes menu (ShareUI.Menu.UIMainEmblemMenu).
/// Clones m_emblemList so it inherits the active native window frame and background.
/// Reads c_kotei_dat.mon_zoku_aisyo packed nibbles (even = high nibble, odd = low nibble,
/// matching BattlePlayerCharacter.CalcMagicDamageAtrbHosei) and displays element icons
/// (Eff_tex_Coat_XX) with rank letters only.
/// </summary>
public static class S2RuneAffinityPanelPatch
{
    private const string PanelObjectName = "PKCore_S2RuneAffinityPanel";

    private static readonly string[] ElementNames =
    {
        "Fire",
        "Water",
        "Wind",
        "Earth",
        "Lightning",
        "Resurrection",
        "Darkness",
        "Bright Shield"
    };

    private static readonly string[] ElementTextureNames =
    {
        "Eff_tex_Coat_01", // Fire
        "Eff_tex_Coat_06", // Water
        "Eff_tex_Coat_03", // Wind
        "Eff_tex_Coat_05", // Earth
        "Eff_tex_Coat_04", // Lightning (Thunder)
        "Eff_tex_Coat_07", // Resurrection
        "Eff_tex_Coat_09", // Darkness
        "Eff_tex_Coat_08"  // Bright Shield
    };

    private static GameObject _panelObj;
    private static CanvasGroup _panelCanvasGroup;
    private static TextMeshProUGUI _titleText;
    private static Image[] _slotIcons = new Image[8];
    private static TextMeshProUGUI[] _slotRanks = new TextMeshProUGUI[8];
    private static Sprite[] _cachedSprites = new Sprite[8];
    private static bool _spritesSearched;
    private static int _lastPartyIndex;
    private static UIMainEmblemMenu _activeMenu;

    // Exact native UIWindowBasis animation curve (verified via LogOutput.log):
    // Scale (0.4, 0.4, 1.0) <-> (1.0, 1.0, 1.0), Fade 0.0 <-> 1.0, 0.2s OutQuad
    private const float AnimDuration = 0.2f;
    private const float AnimMinScale = 0.4f;
    private static bool _animRunning;
    private static bool _animOpening;
    private static float _animElapsed;

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(S2RuneAffinityPanelPatch));
    }

    [HarmonyPatch(typeof(UIMainEmblemMenu), nameof(UIMainEmblemMenu.OpenWindow))]
    [HarmonyPostfix]
    public static void OpenWindow_Postfix(UIMainEmblemMenu __instance, UIMainEmblemMenu.WindowType windowType)
    {
        if (!GameDetection.IsGSD2())
            return;

        if (Plugin.Config == null || !Plugin.Config.ShowRuneAffinitiesInMenu.Value)
        {
            HidePanel();
            return;
        }

        if (__instance == null)
            return;

        try
        {
            _activeMenu = __instance;
            StatsMenuUnitePatch.HideWindow();

            bool isNew = _panelObj == null;
            EnsurePanel(__instance);
            PositionPanel(__instance);
            TryResolveSprites();
            RefreshPanel(_lastPartyIndex);
            if (isNew || (_panelObj != null && (!_panelObj.activeSelf || (_animRunning && !_animOpening))))
                ShowPanel();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S2RuneAffinityPanel] Error in OpenWindow postfix: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(UIMainEmblemMenu), nameof(UIMainEmblemMenu.CloseWindow))]
    [HarmonyPostfix]
    public static void CloseWindow_Postfix(UIMainEmblemMenu __instance, UIMainEmblemMenu.WindowType windowType)
    {
        // Intentionally kept visible while any Runes menu window is active;
        // hidden only on CloseAll().
    }

    [HarmonyPatch(typeof(UIMainEmblemMenu), nameof(UIMainEmblemMenu.Closed))]
    [HarmonyPostfix]
    public static void Closed_Postfix(UIMainEmblemMenu __instance)
    {
        if (!GameDetection.IsGSD2())
            return;

        HidePanel();
        if (_activeMenu == __instance)
            _activeMenu = null;
    }

    [HarmonyPatch(typeof(UIMainEmblemMenu), nameof(UIMainEmblemMenu.CloseAll))]
    [HarmonyPostfix]
    public static void CloseAll_Postfix(UIMainEmblemMenu __instance)
    {
        if (!GameDetection.IsGSD2())
            return;

        HidePanel();
        if (_activeMenu == __instance)
            _activeMenu = null;
    }

    [HarmonyPatch(typeof(UIMainEmblemMenu), nameof(UIMainEmblemMenu.SetPartyListSelectCursor))]
    [HarmonyPostfix]
    public static void SetPartyListSelectCursor_Postfix(UIMainEmblemMenu __instance, int index)
    {
        if (!GameDetection.IsGSD2())
            return;

        _lastPartyIndex = index;

        if (Plugin.Config == null || !Plugin.Config.ShowRuneAffinitiesInMenu.Value)
        {
            HidePanel();
            return;
        }

        if (__instance == null || !__instance.IsOpen)
            return;

        try
        {
            _activeMenu = __instance;
            EnsurePanel(__instance);
            PositionPanel(__instance);
            TryResolveSprites();
            RefreshPanel(index);
            if (_panelObj != null)
                _panelObj.SetActive(true);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S2RuneAffinityPanel] Error in SetPartyListSelectCursor postfix: {ex.Message}");
        }
    }

    public static void Update()
    {
        try
        {
            // Tie visibility strictly to whether the Runes party list window is active on screen.
            // This keeps Rune Affinities visible through every rune/spell/command sub-view and
            // closes it only when actually leaving the Runes tab.
            if (_panelObj != null && _activeMenu != null)
            {
                bool runesTabActive = _activeMenu.m_partyList != null && _activeMenu.m_partyList.gameObject.activeInHierarchy;
                if (!runesTabActive && _panelObj.activeSelf && (!_animRunning || _animOpening))
                {
                    HidePanel();
                }
                else if (runesTabActive && (!_panelObj.activeSelf || (_animRunning && !_animOpening)))
                {
                    ShowPanel();
                }
            }

            if (!_animRunning)
                return;

            if (_panelObj == null)
            {
                _animRunning = false;
                return;
            }

            _animElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_animElapsed / AnimDuration);
            // OutQuad easing: 1 - (1 - t)^2
            float eased = 1f - (1f - t) * (1f - t);

            float alpha = _animOpening ? eased : (1f - eased);
            float scale = Mathf.Lerp(AnimMinScale, 1f, alpha);

            _panelObj.transform.localScale = new Vector3(scale, scale, 1f);
            if (_panelCanvasGroup != null)
                _panelCanvasGroup.alpha = alpha;

            if (t >= 1f)
            {
                _animRunning = false;
                if (!_animOpening)
                    _panelObj.SetActive(false);
            }
        }
        catch (Exception ex)
        {
            _animRunning = false;
            Plugin.Log.LogWarning($"[S2RuneAffinityPanel] Update error: {ex.Message}");
        }
    }

    private static void ShowPanel()
    {
        if (_panelObj == null)
            return;

        _panelObj.SetActive(true);
        _animOpening = true;
        _animElapsed = 0f;
        _animRunning = true;
        _panelObj.transform.localScale = new Vector3(AnimMinScale, AnimMinScale, 1f);
        if (_panelCanvasGroup != null)
            _panelCanvasGroup.alpha = 0f;
    }

    private static void HidePanel()
    {
        if (_panelObj == null || !_panelObj.activeSelf)
        {
            _animRunning = false;
            return;
        }

        _animOpening = false;
        _animElapsed = 0f;
        _animRunning = true;
    }

    private static void TryResolveSprites()
    {
        if (_spritesSearched)
            return;

        _spritesSearched = true;
        string texDir = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "Textures", "GSD2");

        for (int i = 0; i < ElementTextureNames.Length; i++)
        {
            if (_cachedSprites[i] != null)
                continue;

            string targetName = ElementTextureNames[i];
            string ddsPath = Path.Combine(texDir, $"{targetName}.DDS");
            if (!File.Exists(ddsPath))
                ddsPath = Path.Combine(texDir, $"{targetName}.dds");

            if (!File.Exists(ddsPath))
            {
                Plugin.Log.LogWarning($"[S2RuneAffinityPanel] Missing DDS icon: {ddsPath}");
                continue;
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(ddsPath);
                var tex = DDSLoader.LoadDDSFromBytes(bytes, targetName);
                if (tex != null)
                {
                    _cachedSprites[i] = Sprite.Create(
                        tex,
                        new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f),
                        100f
                    );
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[S2RuneAffinityPanel] Failed to load DDS '{ddsPath}': {ex.Message}");
            }
        }
    }

    private static void EnsurePanel(UIMainEmblemMenu menu)
    {
        if (_panelObj != null && _slotRanks[0] != null)
            return;

        var emblemList = menu.m_emblemList;
        if (emblemList == null || emblemList.transform == null || emblemList.transform.parent == null)
            return;

        var parent = emblemList.transform.parent;

        var existing = parent.Find(PanelObjectName);
        if (existing != null)
            UnityEngine.Object.DestroyImmediate(existing.gameObject);

        // Clone the native m_emblemList window as a sibling so it inherits the exact
        // native border, corner ornaments, dark background, AND UIWindowBasis animations.
        var clone = UnityEngine.Object.Instantiate(emblemList.gameObject, parent);
        clone.SetActive(false);
        clone.name = PanelObjectName;

        // Sample native font & size from an active TMP child (preferring m_emblemList, falling back to m_partyList)
        // so we never accidentally grab an inactive placeholder using a default font.
        TMP_FontAsset sharedFont = null;
        Material sharedMat = null;
        Color nativeColor = new Color(0.90f, 0.83f, 0.53f, 1f);
        float nativeFontSize = 36f;
        TextMeshProUGUI sourceTmp = null;

        var emblemTmps = emblemList.GetComponentsInChildren<TextMeshProUGUI>(false);
        if (emblemTmps != null && emblemTmps.Length > 0)
            sourceTmp = emblemTmps[0];
        else if (menu.m_partyList != null)
        {
            var partyTmps = menu.m_partyList.GetComponentsInChildren<TextMeshProUGUI>(false);
            if (partyTmps != null && partyTmps.Length > 0)
                sourceTmp = partyTmps[0];
        }

        if (sourceTmp == null)
            sourceTmp = emblemList.GetComponentInChildren<TextMeshProUGUI>(true);

        if (sourceTmp != null)
        {
            sharedFont = sourceTmp.font;
            sharedMat = sourceTmp.fontSharedMaterial;
            nativeColor = sourceTmp.color;
            if (sourceTmp.fontSize >= 24f)
                nativeFontSize = sourceTmp.fontSize;
        }

        // Destroy cloned list contents and page root immediately so they never run OnEnable
        var clonedList = clone.GetComponent<UIWindowList>();
        if (clonedList != null)
        {
            if (clonedList.contents != null && clonedList.contents.gameObject != null)
                UnityEngine.Object.DestroyImmediate(clonedList.contents.gameObject);
            if (clonedList.pageRoot != null && clonedList.pageRoot.gameObject != null)
                UnityEngine.Object.DestroyImmediate(clonedList.pageRoot.gameObject);
        }

        DestroyComponentImmediate<UIWindowList>(clone);
        DestroyComponentImmediate<UIWindowBasis>(clone);
        DestroyComponentImmediate<ContentSizeFitter>(clone);
        DestroyComponentImmediate<VerticalLayoutGroup>(clone);
        DestroyComponentImmediate<HorizontalLayoutGroup>(clone);
        DestroyComponentImmediate<LayoutElement>(clone);

        var tweens = clone.GetComponentsInChildren<DG.Tweening.DOTweenAnimation>(true);
        if (tweens != null)
        {
            foreach (var tw in tweens)
            {
                if (tw != null)
                    UnityEngine.Object.DestroyImmediate(tw);
            }
        }

        var allTransforms = clone.GetComponentsInChildren<Transform>(true);
        if (allTransforms != null)
        {
            foreach (var tr in allTransforms)
            {
                if (tr == null || tr == clone.transform)
                    continue;

                string n = tr.name.ToLowerInvariant();
                if (n.Contains("cursor") || n.Contains("gray") || n.Contains("arrow") ||
                    n.Contains("page") || n.Contains("cell") || n.Contains("content") ||
                    n.Contains("scroll") || n.Contains("viewport") || n.Contains("item") ||
                    n.Contains("line") || n.Contains("text"))
                {
                    UnityEngine.Object.DestroyImmediate(tr.gameObject);
                }
            }
        }

        var oldTexts = clone.GetComponentsInChildren<TextMeshProUGUI>(true);
        if (oldTexts != null)
        {
            foreach (var t in oldTexts)
            {
                if (t != null)
                    UnityEngine.Object.DestroyImmediate(t.gameObject);
            }
        }

        var allGraphics = clone.GetComponentsInChildren<Graphic>(true);
        if (allGraphics != null)
        {
            foreach (var g in allGraphics)
            {
                if (g != null)
                    g.raycastTarget = false;
            }
        }

        var canvasGroups = clone.GetComponentsInChildren<CanvasGroup>(true);
        if (canvasGroups != null)
        {
            foreach (var cg in canvasGroups)
            {
                if (cg != null)
                {
                    cg.alpha = 1f;
                    cg.interactable = false;
                    cg.blocksRaycasts = false;
                }
            }
        }

        var rootCg = clone.GetComponent<CanvasGroup>();
        if (rootCg == null)
            rootCg = clone.AddComponent<CanvasGroup>();
        rootCg.alpha = 1f;
        rootCg.interactable = false;
        rootCg.blocksRaycasts = false;
        _panelCanvasGroup = rootCg;

        // Header label
        var titleGo = new GameObject("PKCore_AffinityTitle");
        titleGo.transform.SetParent(clone.transform, false);
        var titleRect = titleGo.AddComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.offsetMin = new Vector2(36f, -54f);
        titleRect.offsetMax = new Vector2(-36f, -14f);

        _titleText = titleGo.AddComponent<TextMeshProUGUI>();
        ApplyFont(_titleText, sharedFont, sharedMat, nativeFontSize);
        _titleText.text = "Rune Affinities";
        _titleText.color = nativeColor;
        _titleText.alignment = TextAlignmentOptions.MidlineLeft;
        _titleText.raycastTarget = false;

        // 4 columns x 2 rows grid inside the panel
        var gridGo = new GameObject("PKCore_AffinityGrid");
        gridGo.transform.SetParent(clone.transform, false);
        var gridRect = gridGo.AddComponent<RectTransform>();
        gridRect.anchorMin = new Vector2(0f, 0f);
        gridRect.anchorMax = new Vector2(1f, 1f);
        gridRect.offsetMin = new Vector2(28f, 18f);
        gridRect.offsetMax = new Vector2(-28f, -54f);

        for (int i = 0; i < 8; i++)
        {
            int col = i % 4;
            int row = i / 4; // 0 = top row, 1 = bottom row

            float xMin = col * 0.25f;
            float xMax = (col + 1) * 0.25f;
            float yMax = row == 0 ? 1f : 0.5f;
            float yMin = row == 0 ? 0.5f : 0f;

            var cellGo = new GameObject($"PKCore_AffinitySlot_{i}");
            cellGo.transform.SetParent(gridGo.transform, false);
            var cellRect = cellGo.AddComponent<RectTransform>();
            cellRect.anchorMin = new Vector2(xMin, yMin);
            cellRect.anchorMax = new Vector2(xMax, yMax);
            cellRect.offsetMin = new Vector2(6f, 4f);
            cellRect.offsetMax = new Vector2(-6f, -4f);

            // Element emblem icon
            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(cellGo.transform, false);
            var iconRect = iconGo.AddComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0f, 0.5f);
            iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(6f, 0f);
            iconRect.sizeDelta = new Vector2(52f, 52f);

            var iconImg = iconGo.AddComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            iconImg.enabled = false;
            _slotIcons[i] = iconImg;

            // Rank letter text
            var rankGo = new GameObject("Rank");
            rankGo.transform.SetParent(cellGo.transform, false);
            var rankRect = rankGo.AddComponent<RectTransform>();
            rankRect.anchorMin = new Vector2(0f, 0f);
            rankRect.anchorMax = new Vector2(1f, 1f);
            rankRect.offsetMin = new Vector2(66f, 0f);
            rankRect.offsetMax = new Vector2(-4f, 0f);

            var rankTmp = rankGo.AddComponent<TextMeshProUGUI>();
            ApplyFont(rankTmp, sharedFont, sharedMat, nativeFontSize);
            rankTmp.alignment = TextAlignmentOptions.MidlineLeft;
            rankTmp.richText = true;
            rankTmp.enableWordWrapping = false;
            rankTmp.raycastTarget = false;
            _slotRanks[i] = rankTmp;
        }

        clone.transform.SetAsLastSibling();
        _panelObj = clone;
        Plugin.Log.LogInfo($"[S2RuneAffinityPanel] Created native affinity panel under '{parent.name}' (font size: {nativeFontSize:F1}).");
    }

    private static void ApplyFont(TextMeshProUGUI tmp, TMP_FontAsset font, Material mat, float size)
    {
        if (font != null)
            tmp.font = font;
        if (mat != null)
            tmp.fontSharedMaterial = mat;
        tmp.fontSize = size;
    }

    private static void DestroyComponentImmediate<T>(GameObject go) where T : Component
    {
        var comp = go.GetComponent<T>();
        if (comp != null)
            UnityEngine.Object.DestroyImmediate(comp);
    }

    private static void PositionPanel(UIMainEmblemMenu menu)
    {
        if (_panelObj == null || menu.m_emblemList == null)
            return;

        var emblemRect = menu.m_emblemList.GetComponent<RectTransform>();
        var panelRect = _panelObj.GetComponent<RectTransform>();
        if (emblemRect == null || panelRect == null)
            return;

        // Always keep Rune Affinities stationary directly below m_emblemList.
        panelRect.localScale = Vector3.one;
        panelRect.anchorMin = emblemRect.anchorMin;
        panelRect.anchorMax = emblemRect.anchorMax;
        panelRect.pivot = new Vector2(emblemRect.pivot.x, 1f);

        float panelWidth = emblemRect.rect.width > 10f ? emblemRect.rect.width : emblemRect.sizeDelta.x;
        float panelHeight = 200f;
        float gap = 8f;
        float bottomY = emblemRect.anchoredPosition.y - (emblemRect.rect.height * emblemRect.pivot.y);

        panelRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, panelWidth);
        panelRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, panelHeight);
        panelRect.anchoredPosition = new Vector2(emblemRect.anchoredPosition.x, bottomY - gap);

        // Move the spell list (m_magicList) to the right directly below m_emblemSummary
        // so it sits underneath the rune description and never overlaps Rune Affinities.
        if (menu.m_magicList != null && menu.m_emblemSummary != null)
        {
            var magicRect = menu.m_magicList.GetComponent<RectTransform>();
            var summaryRect = menu.m_emblemSummary.GetComponent<RectTransform>();
            if (magicRect != null && summaryRect != null)
            {
                magicRect.anchorMin = summaryRect.anchorMin;
                magicRect.anchorMax = summaryRect.anchorMax;
                magicRect.pivot = new Vector2(summaryRect.pivot.x, 1f);

                float summaryBottomY = summaryRect.anchoredPosition.y - (summaryRect.rect.height * summaryRect.pivot.y);
                magicRect.anchoredPosition = new Vector2(summaryRect.anchoredPosition.x, summaryBottomY - gap);

                // Also keep m_magicSummary (spell description) stacked cleanly below m_magicList
                if (menu.m_magicSummary != null)
                {
                    var magicSummaryRect = menu.m_magicSummary.GetComponent<RectTransform>();
                    if (magicSummaryRect != null)
                    {
                        magicSummaryRect.anchorMin = summaryRect.anchorMin;
                        magicSummaryRect.anchorMax = summaryRect.anchorMax;
                        magicSummaryRect.pivot = new Vector2(summaryRect.pivot.x, 1f);

                        float magicListHeight = magicRect.rect.height > 10f ? magicRect.rect.height : magicRect.sizeDelta.y;
                        magicSummaryRect.anchoredPosition = new Vector2(
                            summaryRect.anchoredPosition.x,
                            summaryBottomY - gap - magicListHeight - gap
                        );
                    }
                }
            }
        }
    }

    private static void RefreshPanel(int partyIndex)
    {
        byte charaId = GetSelectedPartyCharaId(partyIndex);
        if (charaId == 0)
        {
            for (int i = 0; i < 8; i++)
            {
                if (_slotRanks[i] != null) _slotRanks[i].text = string.Empty;
                if (_slotIcons[i] != null) _slotIcons[i].enabled = false;
            }
            return;
        }

        var kotei = GetCharacterKoteiData(charaId);
        if (kotei == null || kotei.mon_zoku_aisyo == null || kotei.mon_zoku_aisyo.Length < 4)
        {
            for (int i = 0; i < 8; i++)
            {
                if (_slotRanks[i] != null) _slotRanks[i].text = string.Empty;
                if (_slotIcons[i] != null) _slotIcons[i].enabled = false;
            }
            return;
        }

        for (int i = 0; i < 8; i++)
        {
            int byteIdx = i >> 1;
            // Matches BattlePlayerCharacter.CalcMagicDamageAtrbHosei (0x181B6E040):
            // even index = HIGH nibble, odd index = LOW nibble
            int rank = (i & 1) == 0
                ? (kotei.mon_zoku_aisyo[byteIdx] >> 4) & 0x0F
                : kotei.mon_zoku_aisyo[byteIdx] & 0x0F;

            var icon = _slotIcons[i];
            var tmp = _slotRanks[i];
            if (tmp == null) continue;

            FormatRank(rank, out string letter, out string colorHex);

            if (icon != null && _cachedSprites[i] != null)
            {
                icon.sprite = _cachedSprites[i];
                icon.enabled = true;
            }
            else if (icon != null)
            {
                icon.enabled = false;
            }

            // Icon + rank letter only (no element word labels)
            tmp.text = $"<color={colorHex}><b>{letter}</b></color>";
        }
    }

    private static void FormatRank(int rank, out string letter, out string colorHex)
    {
        switch (rank)
        {
            case 1:
                letter = "A";
                colorHex = "#FFD966";
                break;
            case 2:
                letter = "B";
                colorHex = "#8BE08B";
                break;
            case 3:
                letter = "C";
                colorHex = "#FFFFFF";
                break;
            case 4:
                letter = "D";
                colorHex = "#D9A066";
                break;
            case 5:
                letter = "E";
                colorHex = "#E07070";
                break;
            default:
                letter = "-";
                colorHex = "#808080";
                break;
        }
    }

    private static byte GetSelectedPartyCharaId(int partyIndex)
    {
        var party = GSD2::OldSrcBase.game_work?.party_data?.party_cha_no;
        if (party == null || partyIndex < 0 || partyIndex >= party.Length)
            return 0;

        return party[partyIndex];
    }

    private static GSD2::C_KOTEI_DAT GetCharacterKoteiData(byte charaId)
    {
        // Route through G2_SYS.G2_kotei_dat so Harmony patches (e.g. S2BrightShieldEnhancementPatch)
        // are reflected identically to battle calculations.
        return GSD2::G2_SYS.G2_kotei_dat(charaId);
    }
}
