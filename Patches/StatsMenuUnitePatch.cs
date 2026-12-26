extern alias GSD1;
extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ShareUI;
using ShareUI.Component;
using ShareUI.Menu;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches;

/// <summary>
/// Adds a native-styled "Unite" window beneath the party list on the Stats menu
/// (ShareUI.Menu.UIMainStrengthMenu) in both Suikoden I and Suikoden II.
/// Displays all Unite attacks for the currently selected character using the game's
/// built-in localized text, highlighting partners currently in the active party
/// and dimming partners not currently in the party.
/// </summary>
public static class StatsMenuUnitePatch
{
    private const string UniteWindowName = "PKCore_StatsUniteWindow";
    private const int S2UniteCommandTextId = 1047; // Built-in S2 localized "Unite" string

    private struct UniteEntry
    {
        public string Name;
        public List<byte> MemberIds;
    }

    // Cached UI references per UIMainStrengthMenu instance
    private static UIMainStrengthMenu _activeMenu;
    private static GameObject _uniteWindowObj;
    private static TextMeshProUGUI _titleText;
    private static TextMeshProUGUI _bodyText;
    private static int _lastSelectedIndex = 0;

    // Cached S2 unite table (loaded once via ResourceLoader or BattleManager)
    private static Il2CppReferenceArray<GSD2::UNITE_DATA> _s2UniteTable;
    private static ResourceLoader _s2UniteLoader;
    private static bool _s2LoadFailed = false;

    // Cached S1 character name table (from Azukari_ch_name_c)
    private static Il2CppStructArray<uint> _s1NameTable;

    // Cached colors sampled from native Stats menu text
    private static string _accentColorHex = "#E5D487";
    private static string _activeMemberHex = "#FFFFFF";
    private static string _inactiveMemberHex = "#808080";

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(StatsMenuUnitePatch));
    }

    public static void HideWindow()
    {
        if (_uniteWindowObj != null)
            _uniteWindowObj.SetActive(false);
    }

    /// <summary>
    /// Polled from Plugin.Update() to complete async S2 UNITE_DATAS loading if needed.
    /// </summary>
    public static void Update()
    {
        if (_s2UniteLoader == null)
            return;

        try
        {
            if (_s2UniteLoader.IsLoading)
                return;

            var asset = _s2UniteLoader.Asset;
            _s2UniteLoader = null;

            if (asset != null)
            {
                var uniteDatas = asset.TryCast<GSD2::UNITE_DATAS>();
                if (uniteDatas != null && uniteDatas.unite_data != null && uniteDatas.unite_data.Length > 0)
                {
                    _s2UniteTable = uniteDatas.unite_data;
                    Plugin.Log.LogInfo($"[StatsMenuUnite] Loaded S2 UNITE_DATAS ({_s2UniteTable.Length} entries).");

                    if (_activeMenu != null && _activeMenu.IsOpen && _uniteWindowObj != null)
                        RefreshUniteBox(_activeMenu, _lastSelectedIndex);
                    return;
                }
            }

            _s2LoadFailed = true;
            Plugin.Log.LogWarning("[StatsMenuUnite] Failed to load S2 UNITE_DATAS from gsd2/classic/unite (bc_udat).");
        }
        catch (Exception ex)
        {
            _s2UniteLoader = null;
            _s2LoadFailed = true;
            Plugin.Log.LogError($"[StatsMenuUnite] Error finishing S2 UNITE_DATAS load: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(UIMainStrengthMenu), nameof(UIMainStrengthMenu.Open))]
    [HarmonyPostfix]
    public static void UIMainStrengthMenu_Open_Postfix(UIMainStrengthMenu __instance)
    {
        if (Plugin.Config == null || !Plugin.Config.ShowStatsMenuUniteInfo.Value)
        {
            if (_uniteWindowObj != null)
                _uniteWindowObj.SetActive(false);
            return;
        }

        if (__instance == null)
            return;

        try
        {
            _activeMenu = __instance;
            _lastSelectedIndex = 0;

            if (GameDetection.IsGSD2())
                EnsureS2UniteDataLoaded();

            EnsureUniteWindow(__instance);
            PositionUniteWindow(__instance);
            SyncWindowFrameVisuals(__instance);
            RefreshUniteBox(__instance, _lastSelectedIndex);
            NormalizeClonedHeader();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[StatsMenuUnite] Error in Open postfix: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(UIMainStrengthMenu), nameof(UIMainStrengthMenu.Close))]
    [HarmonyPostfix]
    public static void UIMainStrengthMenu_Close_Postfix(UIMainStrengthMenu __instance)
    {
        try
        {
            if (_uniteWindowObj != null)
                _uniteWindowObj.SetActive(false);

            if (_activeMenu == __instance)
                _activeMenu = null;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[StatsMenuUnite] Error in Close postfix: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(UIMainStrengthMenu), nameof(UIMainStrengthMenu.SetMemberSelectCursor))]
    [HarmonyPostfix]
    public static void UIMainStrengthMenu_SetMemberSelectCursor_Postfix(UIMainStrengthMenu __instance, int index)
    {
        if (Plugin.Config == null || !Plugin.Config.ShowStatsMenuUniteInfo.Value)
        {
            if (_uniteWindowObj != null)
                _uniteWindowObj.SetActive(false);
            return;
        }

        // UIMainStrengthMenu.SetMemberSelectCursor (0x1825f6cf0) is COMDAT-folded with
        // UIMainEmblemMenu.SetEmblemListSelectCursor in GameAssembly.dll.
        // Only react when this call belongs to the currently open UIMainStrengthMenu instance.
        if (__instance == null || _activeMenu == null || __instance.Pointer != _activeMenu.Pointer || !__instance.IsOpen)
            return;

        try
        {
            _lastSelectedIndex = index;

            if (GameDetection.IsGSD2())
                EnsureS2UniteDataLoaded();

            EnsureUniteWindow(__instance);
            RefreshUniteBox(__instance, index);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[StatsMenuUnite] Error in SetMemberSelectCursor postfix: {ex.Message}");
        }
    }

    private static void EnsureS2UniteDataLoaded()
    {
        if (_s2UniteTable != null || _s2UniteLoader != null || _s2LoadFailed)
            return;

        try
        {
            // Fast path: if BattleManager already loaded unite_data_table in memory, reuse it
            var bm = GSD2::BattleManager.Instance;
            if (bm != null && bm.battle_work != null && bm.battle_work.unite_data_table != null &&
                bm.battle_work.unite_data_table.Length > 0)
            {
                _s2UniteTable = bm.battle_work.unite_data_table;
                Plugin.Log.LogInfo($"[StatsMenuUnite] Reused BattleManager S2 unite_data_table ({_s2UniteTable.Length} entries).");
                return;
            }

            // Use UnityEngine.Object generic instantiation (matches BattleManager.BattleWorkDataLoad AOT signature)
            _s2UniteLoader = ResourceLoader.LoadAssetFile<UnityEngine.Object>("gsd2/classic/unite", "bc_udat");
        }
        catch (Exception ex)
        {
            _s2LoadFailed = true;
            Plugin.Log.LogError($"[StatsMenuUnite] Failed to start S2 UNITE_DATAS load: {ex.Message}");
        }
    }

    private static void EnsureUniteWindow(UIMainStrengthMenu menu)
    {
        if (_uniteWindowObj != null)
            return;

        var partyList = menu.m_partyList;
        var charStatus = menu.CharacterStatus;
        if (partyList == null || partyList.transform == null || partyList.transform.parent == null)
            return;

        // Clone CharacterStatus.statusWindow ("Stats") directly so we inherit the exact native
        // gold border, dark background, AND properly-layered header bar + title text!
        GameObject sourceWindowObj = (charStatus != null && charStatus.statusWindow != null)
            ? charStatus.statusWindow.gameObject
            : partyList.gameObject;

        string titleObjName = (charStatus != null && charStatus.statusWindowTitleText != null)
            ? charStatus.statusWindowTitleText.gameObject.name
            : null;

        var clone = UnityEngine.Object.Instantiate(sourceWindowObj, partyList.transform.parent);
        clone.name = UniteWindowName;
        clone.transform.SetAsLastSibling();

        // Locate the cloned native title text AND native header background ("Img_TitleBG")
        // FIRST so we can preserve both untouched before stripping Contents / list children.
        _titleText = null;
        Image titleBgImage = null;
        if (!string.IsNullOrEmpty(titleObjName))
        {
            var allCloneTmps = clone.GetComponentsInChildren<TextMeshProUGUI>(true);
            if (allCloneTmps != null)
            {
                foreach (var t in allCloneTmps)
                {
                    if (t != null && string.Equals(t.gameObject.name, titleObjName, StringComparison.Ordinal))
                    {
                        _titleText = t;
                        break;
                    }
                }
            }
        }

        var initialCloneImages = clone.GetComponentsInChildren<Image>(true);
        if (initialCloneImages != null)
        {
            foreach (var img in initialCloneImages)
            {
                if (img != null && string.Equals(img.gameObject.name, "Img_TitleBG", StringComparison.Ordinal))
                {
                    titleBgImage = img;
                    break;
                }
            }
        }

        // Rescue Img_TitleBG and _titleText directly onto clone BEFORE destroying Contents
        // so Contents (and all NestSelectCursor / NestWindowListLine children) can be destroyed cleanly.
        if (titleBgImage != null)
            titleBgImage.transform.SetParent(clone.transform, false);
        if (_titleText != null)
            _titleText.transform.SetParent(clone.transform, false);

        // Capture references to interactive list sub-objects before stripping UIWindowList
        var clonedList = clone.GetComponent<UIWindowList>();
        if (clonedList != null)
        {
            if (clonedList.contents != null && clonedList.contents.gameObject != null)
                UnityEngine.Object.Destroy(clonedList.contents.gameObject);

            if (clonedList.pageRoot != null && clonedList.pageRoot.gameObject != null)
                UnityEngine.Object.Destroy(clonedList.pageRoot.gameObject);
        }

        // Strip interactive list/animation/layout components from the cloned root
        DestroyComponentIfPresent<UIWindowList>(clone);
        DestroyComponentIfPresent<UIWindowBasis>(clone);
        DestroyComponentIfPresent<ContentSizeFitter>(clone);
        DestroyComponentIfPresent<VerticalLayoutGroup>(clone);
        DestroyComponentIfPresent<HorizontalLayoutGroup>(clone);
        DestroyComponentIfPresent<LayoutElement>(clone);

        // Remove DOTween animations on the clone and reset any mid-tween scale/alpha
        var tweens = clone.GetComponentsInChildren<DG.Tweening.DOTweenAnimation>(true);
        if (tweens != null)
        {
            foreach (var tw in tweens)
            {
                if (tw != null)
                {
                    if (tw.transform != null)
                        tw.transform.localScale = Vector3.one;
                    UnityEngine.Object.Destroy(tw);
                }
            }
        }

        // Strip only interactive/list sub-objects while keeping the frame, background, and header bar intact
        var allTransforms = clone.GetComponentsInChildren<Transform>(true);
        if (allTransforms != null)
        {
            foreach (var tr in allTransforms)
            {
                if (tr == null || tr == clone.transform)
                    continue;

                // Never destroy the native title text or Img_TitleBG
                if ((_titleText != null && (_titleText.transform == tr || _titleText.transform.IsChildOf(tr))) ||
                    (titleBgImage != null && (titleBgImage.transform == tr || titleBgImage.transform.IsChildOf(tr))))
                    continue;

                string n = tr.name.ToLowerInvariant();
                if (n.Contains("cursor") || n.Contains("gray") || n.Contains("arrow") ||
                    n.Contains("page") || n.Contains("cell") || n.Contains("content") ||
                    n.Contains("scroll") || n.Contains("viewport") || n.Contains("status") ||
                    n.Contains("param") || n.Contains("item") || n.Contains("line"))
                {
                    UnityEngine.Object.Destroy(tr.gameObject);
                }
            }
        }

        // Strip any leftover TMP text from the clone EXCEPT our preserved native title text
        var oldTexts = clone.GetComponentsInChildren<TextMeshProUGUI>(true);
        if (oldTexts != null)
        {
            foreach (var t in oldTexts)
            {
                if (t != null && t != _titleText && t.gameObject != null)
                    UnityEngine.Object.Destroy(t.gameObject);
            }
        }

        // Force all CanvasGroups to visible (cloning during Open() can capture alpha = 0 from fade-in tween)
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

        clone.transform.localScale = Vector3.one;

        // Sample native font/color from CharacterDetailSetter
        TextMeshProUGUI titleTemplate = charStatus != null ? charStatus.statusWindowTitleText : null;
        TextMeshProUGUI labelTemplate = null;
        if (charStatus != null && charStatus.statusNameTextList != null && charStatus.statusNameTextList.Length > 0)
            labelTemplate = charStatus.statusNameTextList[0];

        if (titleTemplate == null)
            titleTemplate = partyList.GetComponentInChildren<TextMeshProUGUI>(true);

        if (labelTemplate != null)
            _accentColorHex = "#" + ColorUtility.ToHtmlStringRGB(labelTemplate.color);

        // Position native Img_TitleBG (height 58, inset 8 matching Img_BG) directly behind Img_Flame
        // so the gold border frames the dark-red header bar identically to Stats/Runes/Equipment/Weapon.
        const float headerInset = 8f;
        const float headerHeight = 58f;
        if (titleBgImage != null && titleBgImage.rectTransform != null)
        {
            Transform flameTr = clone.transform.Find("Img_Flame");
            if (flameTr != null)
                titleBgImage.transform.SetSiblingIndex(flameTr.GetSiblingIndex());

            var hRect = titleBgImage.rectTransform;
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(1f, 1f);
            hRect.pivot = new Vector2(0.5f, 1f);
            hRect.offsetMin = new Vector2(headerInset, -(headerInset + headerHeight));
            hRect.offsetMax = new Vector2(-headerInset, -headerInset);
            hRect.localScale = Vector3.one;
            titleBgImage.preserveAspect = false;
            titleBgImage.raycastTarget = false;
            titleBgImage.enabled = true;
        }

        // Fallback only if native title text wasn't found inside statusWindow
        if (_titleText == null)
        {
            var titleObj = new GameObject("UniteTitleText");
            titleObj.transform.SetParent(clone.transform, false);
            titleObj.transform.SetAsLastSibling();
            var titleRect = titleObj.AddComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.offsetMin = new Vector2(headerInset, -(headerInset + headerHeight));
            titleRect.offsetMax = new Vector2(-headerInset, -headerInset);

            _titleText = titleObj.AddComponent<TextMeshProUGUI>();
            CopyTmpStyle(titleTemplate, _titleText, 28f);
            _titleText.alignment = TextAlignmentOptions.Center;
            _titleText.enableWordWrapping = false;
            _titleText.overflowMode = TextOverflowModes.Overflow;
            _titleText.raycastTarget = false;
        }
        else
        {
            _titleText.transform.SetParent(clone.transform, false);
            _titleText.transform.SetAsLastSibling();
            _titleText.color = Color.white;
            _titleText.alignment = TextAlignmentOptions.Center;
            _titleText.enableWordWrapping = false;
            _titleText.overflowMode = TextOverflowModes.Overflow;
            _titleText.raycastTarget = false;

            var tr = _titleText.rectTransform;
            if (tr != null)
            {
                tr.anchorMin = new Vector2(0f, 1f);
                tr.anchorMax = new Vector2(1f, 1f);
                tr.pivot = new Vector2(0.5f, 1f);
                tr.offsetMin = new Vector2(headerInset, -(headerInset + headerHeight));
                tr.offsetMax = new Vector2(-headerInset, -headerInset);
                tr.localScale = Vector3.one;
            }
        }

        // Create Body text for Unite names + combatants inside the cloned Stats window
        var bodyObj = new GameObject("UniteBodyText");
        bodyObj.transform.SetParent(clone.transform, false);
        bodyObj.transform.SetAsLastSibling();
        var bodyRect = bodyObj.AddComponent<RectTransform>();
        bodyRect.anchorMin = new Vector2(0f, 0f);
        bodyRect.anchorMax = new Vector2(1f, 1f);
        bodyRect.pivot = new Vector2(0.5f, 0.5f);
        bodyRect.offsetMin = new Vector2(28f, 16f);
        bodyRect.offsetMax = new Vector2(-24f, -(headerInset + headerHeight + 8f));

        _bodyText = bodyObj.AddComponent<TextMeshProUGUI>();
        CopyTmpStyle(labelTemplate ?? titleTemplate, _bodyText, 26f);
        _bodyText.color = Color.white;
        _bodyText.alignment = TextAlignmentOptions.TopLeft;
        _bodyText.richText = true;
        _bodyText.enableWordWrapping = true;
        _bodyText.enableAutoSizing = true;
        _bodyText.fontSizeMax = labelTemplate != null && labelTemplate.fontSize > 10f
            ? Mathf.Clamp(labelTemplate.fontSize * 0.92f, 24f, 30f)
            : 26f;
        _bodyText.fontSizeMin = 17f;
        _bodyText.lineSpacing = 4f;
        _bodyText.overflowMode = TextOverflowModes.Ellipsis;
        _bodyText.raycastTarget = false;

        _uniteWindowObj = clone;
        _uniteWindowObj.SetActive(false);
    }

    private static void NormalizeClonedHeader()
    {
        // Img_TitleBG is now rescued directly onto clone behind Img_Flame in EnsureUniteWindow.
    }

    private static void PositionUniteWindow(UIMainStrengthMenu menu)
    {
        if (_uniteWindowObj == null || menu.m_partyList == null)
            return;

        var partyRect = menu.m_partyList.GetComponent<RectTransform>();
        var uniteRect = _uniteWindowObj.GetComponent<RectTransform>();
        if (partyRect == null || uniteRect == null)
            return;

        // Use unscaled local rect + anchoredPosition so mid-tween localScale on Open() never collapses bounds
        Canvas.ForceUpdateCanvases();
        float partyWidth = partyRect.rect.width;
        float partyHeight = partyRect.rect.height;
        if (partyWidth < 40f) partyWidth = 280f;
        if (partyHeight < 40f) partyHeight = 320f;

        // Compute partyRect's top and bottom edges in its own anchor/pivot space
        uniteRect.anchorMin = partyRect.anchorMin;
        uniteRect.anchorMax = partyRect.anchorMax;
        uniteRect.pivot = new Vector2(partyRect.pivot.x, 1f); // Top-anchored relative to party bottom

        float partyTopY = partyRect.anchoredPosition.y + partyHeight * (1f - partyRect.pivot.y);
        float partyBottomY = partyTopY - partyHeight;
        float gap = 6f;
        float uniteTopY = partyBottomY - gap;

        // Read the center portrait/HP/MP window's height (its top is aligned with partyTopY)
        // so as m_partyList grows/shrinks with party size, the Unite box always fills cleanly
        // down to the exact bottom of the center portrait box!
        float portraitHeight = 0f;
        var charStatus = menu.CharacterStatus;
        if (charStatus != null && charStatus.windows != null)
        {
            if (charStatus.faceImage != null)
            {
                for (int i = 0; i < charStatus.windows.Length; i++)
                {
                    var w = charStatus.windows[i];
                    if (w != null && charStatus.faceImage.transform.IsChildOf(w.transform))
                    {
                        var wr = w.GetComponent<RectTransform>();
                        if (wr != null && wr.rect.height > 200f)
                            portraitHeight = wr.rect.height;
                        break;
                    }
                }
            }

            if (portraitHeight < 200f && charStatus.windows.Length > 0 && charStatus.windows[0] != null)
            {
                var wr0 = charStatus.windows[0].GetComponent<RectTransform>();
                if (wr0 != null && wr0.rect.height > 200f)
                    portraitHeight = wr0.rect.height;
            }
        }

        if (portraitHeight < 200f)
            portraitHeight = 678f;

        float portraitBottomY = partyTopY - portraitHeight;
        float uniteHeight = Mathf.Max(140f, uniteTopY - portraitBottomY);

        uniteRect.sizeDelta = new Vector2(partyWidth, uniteHeight);
        uniteRect.anchoredPosition = new Vector2(partyRect.anchoredPosition.x, uniteTopY);
        uniteRect.localScale = Vector3.one;
    }

    private static void SyncWindowFrameVisuals(UIMainStrengthMenu menu)
    {
        if (_uniteWindowObj == null)
            return;

        Transform srcRoot = (menu.CharacterStatus != null && menu.CharacterStatus.statusWindow != null)
            ? menu.CharacterStatus.statusWindow.transform
            : menu.m_partyList?.transform;
        if (srcRoot == null)
            return;

        var srcImages = srcRoot.GetComponentsInChildren<Image>(true);
        var dstImages = _uniteWindowObj.GetComponentsInChildren<Image>(true);
        if (srcImages == null || dstImages == null)
            return;

        foreach (var dst in dstImages)
        {
            if (dst == null || dst.gameObject == null)
                continue;

            foreach (var src in srcImages)
            {
                if (src == null || src.gameObject == null)
                    continue;

                if (string.Equals(src.gameObject.name, dst.gameObject.name, StringComparison.Ordinal))
                {
                    dst.sprite = src.sprite;
                    dst.color = src.color;
                    dst.material = src.material;
                    dst.type = src.type;
                    dst.enabled = true;
                    break;
                }
            }
        }
    }

    private static void RefreshUniteBox(UIMainStrengthMenu menu, int cursorIndex)
    {
        if (_uniteWindowObj == null || _titleText == null || _bodyText == null)
            return;

        byte selectedCharaId = 0;
        var activePartyIds = new HashSet<byte>();
        List<UniteEntry> unites = null;
        string headerText = "Unite";

        if (GameDetection.IsGSD2())
        {
            selectedCharaId = GetS2SelectedAndParty(cursorIndex, activePartyIds);
            headerText = GetS2UniteHeaderText();
            if (selectedCharaId != 0)
                unites = GetS2UnitesForCharacter(selectedCharaId);
        }
        else if (GameDetection.IsGSD1())
        {
            selectedCharaId = GetS1SelectedAndParty(cursorIndex, activePartyIds);
            headerText = GetS1UniteHeaderText();
            if (selectedCharaId != 0)
                unites = GetS1UnitesForCharacter(selectedCharaId);
        }

        if (Plugin.Config != null && Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[StatsMenuUnite] Refresh cursor={cursorIndex}, charaId={selectedCharaId}, unites={unites?.Count ?? 0}, s2Table={_s2UniteTable?.Length ?? -1}");

        if (selectedCharaId == 0)
        {
            _uniteWindowObj.SetActive(false);
            return;
        }

        _titleText.text = headerText;

        if (unites == null || unites.Count == 0)
        {
            _bodyText.text = $"<color={_inactiveMemberHex}>None</color>";
            _uniteWindowObj.SetActive(true);
            return;
        }

        var activePartyNames = new HashSet<string>(StringComparer.Ordinal);
        bool isS2 = GameDetection.IsGSD2();
        foreach (byte pid in activePartyIds)
        {
            string pName = isS2 ? GetS2CharacterName(pid) : GetS1CharacterName(pid);
            if (!string.IsNullOrEmpty(pName))
                activePartyNames.Add(pName);
        }

        // Group genuine alternative combinations under a single Unite title (preserving first-seen order)
        var groupedOrder = new List<string>();
        var groupedCombos = new Dictionary<string, List<List<byte>>>(StringComparer.Ordinal);
        for (int i = 0; i < unites.Count; i++)
        {
            var u = unites[i];
            if (!groupedCombos.TryGetValue(u.Name, out var combos))
            {
                combos = new List<List<byte>>();
                groupedCombos[u.Name] = combos;
                groupedOrder.Add(u.Name);
            }
            combos.Add(u.MemberIds);
        }

        var sb = new StringBuilder();
        for (int g = 0; g < groupedOrder.Count; g++)
        {
            string uniteName = groupedOrder[g];
            var combos = groupedCombos[uniteName];

            if (g > 0)
                sb.Append('\n');

            sb.Append("<color=").Append(_accentColorHex).Append('>').Append(uniteName).Append("</color>");

            for (int c = 0; c < combos.Count; c++)
            {
                var memberIds = combos[c];
                sb.Append("\n<size=92%>");
                for (int m = 0; m < memberIds.Count; m++)
                {
                    if (m > 0)
                        sb.Append("<color=").Append(_inactiveMemberHex).Append(">, </color>");

                    byte memberId = memberIds[m];
                    string memberName = isS2
                        ? GetS2CharacterName(memberId)
                        : GetS1CharacterName(memberId);

                    bool isActive = activePartyIds.Contains(memberId) || activePartyNames.Contains(memberName);
                    string col = isActive ? _activeMemberHex : _inactiveMemberHex;
                    sb.Append("<color=").Append(col).Append('>').Append(memberName).Append("</color>");
                }
                sb.Append("</size>");
            }
        }

        _bodyText.text = sb.ToString();
        _uniteWindowObj.SetActive(true);
    }

    // =========================================================================
    // Suikoden II Data & Localization Helpers
    // =========================================================================

    private static byte GetS2SelectedAndParty(int cursorIndex, HashSet<byte> activePartyIds)
    {
        var gw = GSD2::OldSrcBase.game_work;
        var party = gw?.party_data?.party_cha_no;
        if (party == null)
            return 0;

        byte selected = 0;
        for (int i = 0; i < party.Length; i++)
        {
            byte cid = party[i];
            if (cid != 0)
                activePartyIds.Add(cid);

            if (i == cursorIndex)
                selected = cid;
        }

        return selected;
    }

    private static string GetS2UniteHeaderText()
    {
        try
        {
            string s = GSD2::string_h.SID_MAIN(S2UniteCommandTextId);
            if (!string.IsNullOrWhiteSpace(s))
                return s.Trim();
        }
        catch { }

        return "Unite";
    }

    private static string GetS2CharacterName(byte charaId)
    {
        try
        {
            string name = GSD2::G2_SYS.G2_name_get(charaId);
            if (!string.IsNullOrWhiteSpace(name))
                return name.Trim();
        }
        catch { }

        return $"#{charaId}";
    }

    private static List<UniteEntry> GetS2UnitesForCharacter(byte charaId)
    {
        var result = new List<UniteEntry>();
        if (_s2UniteTable == null)
            return result;

        var seenKeys = new HashSet<string>();

        for (int i = 0; i < _s2UniteTable.Length; i++)
        {
            var data = _s2UniteTable[i];
            if (data == null || data.player_kazu == 0 || data.player_id == null)
                continue;

            int count = Math.Min((int)data.player_kazu, data.player_id.Length);
            bool containsSelected = false;
            var members = new List<byte>(count);

            for (int j = 0; j < count; j++)
            {
                // Bit 7 (0x80) is a status/unbalanced flag in S2 UNITE_DATA.player_id;
                // BattleManager.check_unite masks with 0x7F to get the actual character ID.
                byte pid = (byte)(data.player_id[j] & 0x7F);
                if (pid == 0)
                    continue;

                if (pid == charaId)
                    containsSelected = true;

                if (!members.Contains(pid))
                    members.Add(pid);
            }

            if (!containsSelected || members.Count < 2)
                continue;

            string uniteName = null;
            try { uniteName = data.Name; } catch { }
            if (string.IsNullOrWhiteSpace(uniteName))
                continue;

            uniteName = uniteName.Trim();

            // Deduplicate by unite name + resolved display names (collapses alternate character IDs like Millie 24/83 or Jowy 80/81)
            var sortedNames = new List<string>(members.Count);
            for (int m = 0; m < members.Count; m++)
                sortedNames.Add(GetS2CharacterName(members[m]));
            sortedNames.Sort(StringComparer.Ordinal);
            string dedupKey = uniteName + "|" + string.Join(",", sortedNames);
            if (!seenKeys.Add(dedupKey))
                continue;

            result.Add(new UniteEntry { Name = uniteName, MemberIds = members });
        }

        return result;
    }

    // =========================================================================
    // Suikoden I Data & Localization Helpers
    // =========================================================================

    private static byte GetS1SelectedAndParty(int cursorIndex, HashSet<byte> activePartyIds)
    {
        var gw = GSD1::OldSrcBase.game_work;
        if (gw == null)
            return 0;

        byte selected = 0;
        var playerData = gw.player_data;
        if (playerData != null)
        {
            for (int i = 0; i < playerData.Length; i++)
            {
                var pd = playerData[i];
                if (pd != null && pd.chara_id != 0)
                {
                    activePartyIds.Add(pd.chara_id);
                    if (i == cursorIndex)
                        selected = pd.chara_id;
                }
            }
        }

        if (selected == 0 && gw.party_data != null && gw.party_data.member != null)
        {
            var members = gw.party_data.member;
            for (int i = 0; i < members.Length; i++)
            {
                byte cid = members[i];
                if (cid != 0)
                    activePartyIds.Add(cid);

                if (i == cursorIndex)
                    selected = cid;
            }
        }

        return selected;
    }

    private static string GetS1UniteHeaderText()
    {
        try
        {
            string s = GSD1::G1_string_id_h.G1_SID_MSG(GSD1::G1_string_id_h.SID_B_MESSAG_MESS_COMMAND_5);
            if (!string.IsNullOrWhiteSpace(s))
                return s.Trim();
        }
        catch { }

        return "Unite";
    }

    private static string GetS1CharacterName(byte charaId)
    {
        try
        {
            if (charaId == 8)
            {
                string heroName = GSD1::OldSrcBase.game_work?.playerName;
                if (!string.IsNullOrWhiteSpace(heroName))
                    return heroName.Trim();
            }

            if (_s1NameTable == null)
            {
                var azukariNames = new GSD1::Azukari_ch_name_c();
                _s1NameTable = azukariNames.name_table;
            }

            if (_s1NameTable != null && charaId < _s1NameTable.Length)
            {
                uint sid = _s1NameTable[charaId];
                if (sid != 0)
                {
                    string name = GSD1::G1_string_id_h.G1_SID_MSG((int)sid);
                    if (!string.IsNullOrWhiteSpace(name))
                        return name.Trim();
                }
            }

            var playerData = GSD1::OldSrcBase.game_work?.player_data;
            if (playerData != null)
            {
                for (int i = 0; i < playerData.Length; i++)
                {
                    var pd = playerData[i];
                    if (pd != null && pd.chara_id == charaId)
                    {
                        string name = GSD1::G1_string_id_h.G1_SID_MSG((int)pd.chara_name);
                        if (!string.IsNullOrWhiteSpace(name))
                            return name.Trim();
                    }
                }
            }
        }
        catch { }

        return $"#{charaId}";
    }

    private static List<UniteEntry> GetS1UnitesForCharacter(byte charaId)
    {
        var result = new List<UniteEntry>();
        var table = GSD1::BattleBase.kyoryoku_data_table;
        if (table == null)
            return result;

        var seenKeys = new HashSet<string>();

        for (int i = 0; i < table.Length; i++)
        {
            var data = table[i];
            if (data == null || data.player_kazu == 0 || data.player_id == null)
                continue;

            int count = Math.Min((int)data.player_kazu, data.player_id.Length);
            bool containsSelected = false;
            var members = new List<byte>(count);

            for (int j = 0; j < count; j++)
            {
                byte pid = data.player_id[j];
                if (pid == 0)
                    continue;

                if (pid == charaId)
                    containsSelected = true;

                if (!members.Contains(pid))
                    members.Add(pid);
            }

            if (!containsSelected || members.Count < 2)
                continue;

            string uniteName = null;
            try { uniteName = GSD1::G1_string_id_h.G1_SID_MSG(data.name); } catch { }
            if (string.IsNullOrWhiteSpace(uniteName))
                continue;

            uniteName = uniteName.Trim();

            // Deduplicate by unite name + resolved display names
            var sortedNames = new List<string>(members.Count);
            for (int m = 0; m < members.Count; m++)
                sortedNames.Add(GetS1CharacterName(members[m]));
            sortedNames.Sort(StringComparer.Ordinal);
            string dedupKey = uniteName + "|" + string.Join(",", sortedNames);
            if (!seenKeys.Add(dedupKey))
                continue;

            result.Add(new UniteEntry { Name = uniteName, MemberIds = members });
        }

        return result;
    }

    // =========================================================================
    // Unity UI Helpers
    // =========================================================================

    private static float GetUnscaledLocalXInAncestor(Transform target, float localOffsetX, Transform ancestor)
    {
        float x = localOffsetX;
        Transform cur = target;
        while (cur != null && cur != ancestor)
        {
            x += cur.localPosition.x;
            cur = cur.parent;
        }
        return cur == ancestor ? x : float.NaN;
    }

    private static float GetUnscaledLocalYInAncestor(Transform target, float localOffsetY, Transform ancestor)
    {
        float y = localOffsetY;
        Transform cur = target;
        while (cur != null && cur != ancestor)
        {
            y += cur.localPosition.y;
            cur = cur.parent;
        }
        return cur == ancestor ? y : float.NaN;
    }

    private static void CopyTmpStyle(TextMeshProUGUI src, TextMeshProUGUI dst, float fallbackSize)
    {
        if (src != null)
        {
            dst.font = src.font;
            dst.fontSharedMaterial = src.fontSharedMaterial;
            dst.fontSize = src.fontSize;
            dst.fontStyle = src.fontStyle;
            dst.color = src.color;
            dst.characterSpacing = src.characterSpacing;
        }
        else
        {
            dst.fontSize = fallbackSize;
            dst.color = Color.white;
        }
    }

    private static void EnsureAncestorsStretchFull(Transform cur, Transform root)
    {
        while (cur != null && cur != root)
        {
            // Only stretch layout/container transforms that don't render an Image of their own
            if (cur.GetComponent<Image>() == null)
            {
                var rt = cur.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;
                    rt.localScale = Vector3.one;
                }
            }
            cur = cur.parent;
        }
    }

    private static void DestroyComponentIfPresent<T>(GameObject obj) where T : Component
    {
        var comp = obj.GetComponent<T>();
        if (comp != null)
            UnityEngine.Object.Destroy(comp);
    }
}
