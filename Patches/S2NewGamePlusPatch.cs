extern alias GSD2;

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using BepInEx;
using HarmonyLib;
using Share;
using Share.UI.Panel;
using TMPro;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Suikoden II New Game+ patch with native Title Screen integration:
/// - Detects whether a cleared Suikoden II save exists.
/// - Injects a native "NEW GAME+" TitleMenuItem above MenuNewgameItem in Share.UI.Panel.TitlePanel.
/// - Opens UISaveLoad2 as a save-slot picker when "NEW GAME+" is selected, then enters Difficulty -> New Game.
/// - On BootProgram.BoNewGameSet(), imports Potch, Warehouse items, Character levels/stats/weapon levels/runes/gear
///   (excluding the story-granted Bright Shield Rune #13), unlocked Recipes (detached from story events),
///   and Suggestion Box letter progress (meyasu_data).
/// </summary>
public static class S2NewGamePlusPatch
{
    private const byte BrightShieldRuneId = 13;
    private const byte BlackSwordRuneId = 14;
    private const int NgPlusStateId = 99;

    private static bool _hasClearedSave;
    private static bool _ngPlusFocused;
    private static bool _showingNgPlusIntroModal;
    private static int _ngPlusIntroChoice;
    private static int _ngPlusIntroOpenFrame = -1;
    private static bool _takeOverTextsSaved;
    private static string _savedTakeOverText;
    private static string _savedYesButtonText;
    private static string _savedNoButtonText;
    private static bool _isPickingNgPlusSlot;
    private static bool _ngPlusPickerOpened;
    private static bool _inConfirmDecide;
    private static bool _pendingNewGamePlus;
    private static bool _suppressDlcForNgPlus;
    private static int _selectedSlot = -1;
    private static bool _loggedActiveHierarchy;

    private static TitleMenuItem _ngPlusMenuItem;
    private static GameObject _ngPlusButtonGo;
    private static GSD2::TitleChapter _activeTitleChapter;
    private static int _adjustedLayoutParentId;

    private static bool IsEnabled => GameDetection.IsGSD2() && Plugin.Config?.EnableNewGamePlus?.Value == true;

    private static string GetActiveLanguageCode()
    {
        try
        {
            return TextMasterData.CurrentLanguage switch
            {
                TextMasterData.Lang.Japanese => "ja",
                TextMasterData.Lang.French => "fr",
                TextMasterData.Lang.German => "de",
                TextMasterData.Lang.Spanish => "es",
                TextMasterData.Lang.Italian => "it",
                TextMasterData.Lang.ChineseZhHant => "zh-TW",
                TextMasterData.Lang.ChineseZhHans => "zh-CN",
                TextMasterData.Lang.English => "en",
                _ => LanguageSelectionPatch.ActiveLanguageCode ?? "en"
            };
        }
        catch
        {
            LanguageSelectionPatch.EnsureLanguageDetected();
            return LanguageSelectionPatch.ActiveLanguageCode ?? "en";
        }
    }

    private static string GetNgPlusButtonText() => GetActiveLanguageCode() switch
    {
        "ja" => "ニューゲーム+",
        "fr" => "NOUVELLE PARTIE+",
        "de" => "NEUES SPIEL+",
        "es" => "NUEVA PARTIDA+",
        "it" => "NUOVA PARTITA+",
        "ko" => "새 게임+",
        "zh-TW" => "新遊戲+",
        "zh-CN" => "新游戏+",
        _ => "NEW GAME+"
    };

    private static string GetNgPlusPickerHeader() => GetActiveLanguageCode() switch
    {
        "ja" => "ニューゲーム+ : セーブ選択",
        "fr" => "NOUVELLE PARTIE+ : CHOIX DE SAUVEGARDE",
        "de" => "NEUES SPIEL+ : SPIELSTAND WÄHLEN",
        "es" => "NUEVA PARTIDA+ : ELEGIR PARTIDA",
        "it" => "NUOVA PARTITA+ : SELEZIONA SALVATAGGIO",
        "ko" => "새 게임+ : 저장 데이터 선택",
        "zh-TW" => "新遊戲+ : 選擇存檔",
        "zh-CN" => "新游戏+ : 选择存档",
        _ => "NEW GAME+ : SELECT SAVE"
    };

    private static string GetNgPlusIntroPrompt() => GetActiveLanguageCode() switch
    {
        "ja" => "ニューゲーム+の引き継ぎ元となるセーブデータを選択してください。",
        "fr" => "Veuillez sélectionner une sauvegarde pour baser votre aventure en Nouvelle Partie+.",
        "de" => "Bitte wähle einen Spielstand als Grundlage für dein Neues Spiel+-Abenteuer.",
        "es" => "Selecciona una partida guardada para basar tu aventura de Nueva Partida+.",
        "it" => "Seleziona un salvataggio su cui basare la tua avventura in Nuova Partita+.",
        "ko" => "새 게임+ 모험의 기반이 될 저장 데이터를 선택해 주세요.",
        "zh-TW" => "請選擇一個存檔作為您新遊戲+冒險的基礎。",
        "zh-CN" => "请选择一个存档作为您新游戏+冒险的基础。",
        _ => "Please select a saved game to base your New Game+ adventure on."
    };

    private static string GetNgPlusSelectSaveButtonText() => GetActiveLanguageCode() switch
    {
        "ja" => "セーブ選択",
        "fr" => "Choisir",
        "de" => "Wählen",
        "es" => "Elegir",
        "it" => "Seleziona",
        "ko" => "저장 선택",
        "zh-TW" => "選擇存檔",
        "zh-CN" => "选择存档",
        _ => "Select Save"
    };

    private static string GetNgPlusCancelButtonText() => GetActiveLanguageCode() switch
    {
        "ja" => "キャンセル",
        "fr" => "Annuler",
        "de" => "Abbrechen",
        "es" => "Cancelar",
        "it" => "Annulla",
        "ko" => "취소",
        "zh-TW" => "取消",
        "zh-CN" => "取消",
        _ => "Cancel"
    };

    private static string GetNgPlusConfirmPrompt() => GetActiveLanguageCode() switch
    {
        "ja" => "このセーブデータでニューゲーム+を開始しますか？\n（ポッチ・倉庫・能力/武器/紋章/装備・レシピ・目安箱を引き継ぎます）\n※既存のセーブデータは上書きされません。",
        "fr" => "Commencer une Nouvelle Partie+ avec cette sauvegarde ?\n(Potch, Entrepôt, Stats/Armes/Runes/Équipement, Recettes et Boîte à idées)\nLes sauvegardes existantes ne seront PAS écrasées.",
        "de" => "Neues Spiel+ mit diesem Spielstand starten?\n(Potch, Lager, Werte/Waffen/Runen/Ausrüstung, Rezepte & Kummerkasten)\nVorhandene Spielstände werden NICHT überschrieben.",
        "es" => "¿Iniciar Nueva Partida+ con los datos de esta partida?\n(Potch, Almacén, Estadísticas/Armas/Runas/Equipo, Recetas y Buzón de sugerencias)\nLas partidas guardadas NO se sobrescribirán.",
        "it" => "Iniziare una Nuova Partita+ con questi dati?\n(Potch, Magazzino, Statistiche/Armi/Rune/Equipaggiamento, Ricette e Cassetta dei suggerimenti)\nI salvataggi esistenti NON verranno sovrascritti.",
        "ko" => "이 저장 데이터로 새 게임+를 시작하시겠습니까?\n(포치, 창고, 능력치/무기/문장/장비, 레시피 및 건의함 계승)\n기존 저장 데이터는 덮어쓰지 않습니다.",
        "zh-TW" => "要使用此存檔開始新遊戲+嗎？\n（繼承波奇、倉庫、能力/武器/紋章/裝備、食譜與意見箱）\n現有存檔不會被覆寫。",
        "zh-CN" => "要使用此存档开始新游戏+吗？\n（继承波奇、仓库、能力/武器/纹章/装备、食谱与意见箱）\n现有存档不会被覆盖。",
        _ => "Start New Game+ using this save's data?\n(Potch, Warehouse, Stats/Weapons/Runes/Gear, Recipes & Suggestion Box)\nExisting saves will NOT be overwritten."
    };

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(TitlePanel_Initialize_Patch));
        harmony.PatchAll(typeof(TitlePanel_ChangeMenuActive_Patch));
        harmony.PatchAll(typeof(TitlePanel_ChangeMenuFadeActive_Patch));
        harmony.PatchAll(typeof(TitleChapter_TitleMain_Patch));
        harmony.PatchAll(typeof(UISaveLoad2_Init_Patch));
        harmony.PatchAll(typeof(UISaveLoad2_Confirm_Patch));
        harmony.PatchAll(typeof(UISaveLoad2_ConfirmDecide_Patch));
        harmony.PatchAll(typeof(UISaveLoad2_AddDLC_Patch));
        harmony.PatchAll(typeof(SystemDLC_IsDLC_Patch));
        harmony.PatchAll(typeof(GSD2SaveData_LoadFile_Patch));
        harmony.PatchAll(typeof(MACHICON_EventInit_Patch));
    }

    #region Native Title Screen UI (TitleMenuItem) & Slot Picker

    [HarmonyPatch(typeof(TitlePanel), nameof(TitlePanel.Initialize))]
    public static class TitlePanel_Initialize_Patch
    {
        [HarmonyPostfix]
        public static void Postfix(TitlePanel __instance)
        {
            try
            {
                _ngPlusFocused = false;
                _showingNgPlusIntroModal = false;
                _ngPlusIntroChoice = 0;
                _ngPlusIntroOpenFrame = -1;
                _takeOverTextsSaved = false;
                _savedTakeOverText = null;
                _savedYesButtonText = null;
                _savedNoButtonText = null;
                _isPickingNgPlusSlot = false;
                _ngPlusPickerOpened = false;
                _pendingNewGamePlus = false;
                _suppressDlcForNgPlus = false;
                _selectedSlot = -1;
                _loggedActiveHierarchy = false;
                _ngPlusMenuItem = null;
                _ngPlusButtonGo = null;

                if (!IsEnabled || __instance == null)
                    return;

                _hasClearedSave = HasAnyClearedS2Save();
                if (!_hasClearedSave)
                {
                    Plugin.Log.LogInfo("[S2NewGamePlus] No cleared Suikoden II save detected; NEW GAME+ hidden on Title Screen.");
                    return;
                }

                var newGameItem = __instance.MenuNewgameItem;
                if (newGameItem == null || newGameItem.gameObject == null)
                {
                    Plugin.Log.LogWarning("[S2NewGamePlus] TitlePanel.MenuNewgameItem is null.");
                    return;
                }

                var parentTransform = newGameItem.transform.parent;
                if (parentTransform == null)
                    return;

                _ngPlusButtonGo = UnityEngine.Object.Instantiate(newGameItem.gameObject, parentTransform);
                _ngPlusButtonGo.name = "PK_NewGamePlusMenuItem";
                _ngPlusButtonGo.transform.SetSiblingIndex(newGameItem.transform.GetSiblingIndex());
                _ngPlusButtonGo.SetActive(true);

                _ngPlusMenuItem = _ngPlusButtonGo.GetComponent<TitleMenuItem>();
                if (_ngPlusMenuItem != null)
                {
                    _ngPlusMenuItem.Initialize(NgPlusStateId);
                    _ngPlusMenuItem.SetText(GetNgPlusButtonText());
                    _ngPlusMenuItem.ChangeVisible(false);
                    _ngPlusMenuItem.InactiveLoop();
                }

                var layout = parentTransform.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
                var parentRt = parentTransform.GetComponent<RectTransform>();
                if (layout != null && parentRt != null)
                {
                    // Vanilla 5-item VerticalLayoutGroup uses a 60px step (height 100, spacing -40) at parent Y = -95
                    // spanning Y = -145..-385. With 6 items, tighten spacing by 8px (52px step) and lift parent by +20px
                    // so items span Y = -125..-385 — matching vanilla's bottom clearance above the copyright text.
                    int parentId = parentTransform.GetInstanceID();
                    if (_adjustedLayoutParentId != parentId)
                    {
                        _adjustedLayoutParentId = parentId;
                        layout.spacing -= 8f;
                        parentRt.anchoredPosition = new Vector2(parentRt.anchoredPosition.x, parentRt.anchoredPosition.y + 20f);
                    }

                    UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(parentRt);
                }
                else
                {
                    var rtNewGame = newGameItem.GetComponent<RectTransform>();
                    var rtNgPlus = _ngPlusButtonGo.GetComponent<RectTransform>();
                    float stepY = -60f;
                    if (__instance.MenuContinueItem != null)
                    {
                        var rtCont = __instance.MenuContinueItem.GetComponent<RectTransform>();
                        if (rtNewGame != null && rtCont != null)
                            stepY = rtCont.anchoredPosition.y - rtNewGame.anchoredPosition.y;
                    }

                    if (rtNewGame != null && rtNgPlus != null)
                        rtNgPlus.anchoredPosition = new Vector2(rtNewGame.anchoredPosition.x, rtNewGame.anchoredPosition.y - stepY);
                }

                var unityBtn = _ngPlusButtonGo.GetComponentInChildren<UnityEngine.UI.Button>(true);
                if (unityBtn != null)
                {
                    unityBtn.onClick.RemoveAllListeners();
                    unityBtn.onClick.AddListener((Action)(() =>
                    {
                        if (_activeTitleChapter != null && _activeTitleChapter.step == (int)GSD2::TitleChapter.State.MenuSelect && !_showingNgPlusIntroModal)
                            OpenNgPlusIntroModal(_activeTitleChapter);
                    }));
                }

                // Also wire EventTrigger for mouse hover/click if TitleMenuItem uses raycast targets
                var trigger = _ngPlusButtonGo.GetComponent<UnityEngine.EventSystems.EventTrigger>()
                              ?? _ngPlusButtonGo.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                trigger.triggers.Clear();

                var enterEntry = new UnityEngine.EventSystems.EventTrigger.Entry
                {
                    eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter
                };
                enterEntry.callback.AddListener((Action<UnityEngine.EventSystems.BaseEventData>)(_ =>
                {
                    if (_activeTitleChapter != null && _activeTitleChapter.step == (int)GSD2::TitleChapter.State.MenuSelect && !_ngPlusFocused)
                    {
                        _ngPlusFocused = true;
                        var p = GSD2::TitleChapter.titlePanel;
                        p?.MenuNewgameItem?.InactiveAnimation();
                        p?.MenuContinueItem?.InactiveAnimation();
                        p?.MenuInstItem?.InactiveAnimation();
                        p?.MenuQuitItem?.InactiveAnimation();
                        p?.MenuExitItem?.InactiveAnimation();
                        _ngPlusMenuItem?.ActiveAnimation();
                        _activeTitleChapter.PlayCursorSe_Up();
                    }
                }));
                trigger.triggers.Add(enterEntry);

                var clickEntry = new UnityEngine.EventSystems.EventTrigger.Entry
                {
                    eventID = UnityEngine.EventSystems.EventTriggerType.PointerClick
                };
                clickEntry.callback.AddListener((Action<UnityEngine.EventSystems.BaseEventData>)(_ =>
                {
                    if (_activeTitleChapter != null && _activeTitleChapter.step == (int)GSD2::TitleChapter.State.MenuSelect && !_showingNgPlusIntroModal)
                        OpenNgPlusIntroModal(_activeTitleChapter);
                }));
                trigger.triggers.Add(clickEntry);

                Plugin.Log.LogInfo("[S2NewGamePlus] Cleared Suikoden II save detected; added 'NEW GAME+' TitleMenuItem above NEW GAME.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2NewGamePlus] Failed to initialize Title Screen NEW GAME+ item: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(TitlePanel), nameof(TitlePanel.ChangeMenuActive))]
    public static class TitlePanel_ChangeMenuActive_Patch
    {
        [HarmonyPostfix]
        public static void Postfix(bool isActive)
        {
            if (IsEnabled && _hasClearedSave && _ngPlusMenuItem != null)
            {
                _ngPlusMenuItem.ChangeVisible(isActive);
                if (isActive)
                    _ngPlusMenuItem.SetText(GetNgPlusButtonText());
            }
        }
    }

    [HarmonyPatch(typeof(TitlePanel), nameof(TitlePanel.ChangeMenuFadeActive))]
    public static class TitlePanel_ChangeMenuFadeActive_Patch
    {
        [HarmonyPostfix]
        public static void Postfix(bool isActive)
        {
            if (IsEnabled && _hasClearedSave && _ngPlusMenuItem != null)
            {
                _ngPlusMenuItem.ChangeFadeVisible(isActive);
                if (isActive)
                    _ngPlusMenuItem.SetText(GetNgPlusButtonText());
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::TitleChapter), nameof(GSD2::TitleChapter.TitleMain))]
    public static class TitleChapter_TitleMain_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix(GSD2::TitleChapter __instance)
        {
            if (__instance == null || !IsEnabled)
                return true;

            _activeTitleChapter = __instance;

            if (_ngPlusMenuItem == null || !_hasClearedSave)
                return true;

            if (__instance.step == (int)GSD2::TitleChapter.State.MenuInit)
            {
                bool restoreMenu = _isPickingNgPlusSlot || _showingNgPlusIntroModal;
                _ngPlusFocused = false;
                _showingNgPlusIntroModal = false;
                _ngPlusIntroChoice = 0;
                _ngPlusIntroOpenFrame = -1;
                _isPickingNgPlusSlot = false;
                _ngPlusPickerOpened = false;
                _pendingNewGamePlus = false;
                _suppressDlcForNgPlus = false;
                _selectedSlot = -1;
                _ngPlusMenuItem.InactiveLoop();
                if (restoreMenu)
                {
                    GSD2::TitleChapter.titlePanel?.ChangeMenuFadeActive(true);
                    Plugin.Log.LogInfo("[S2NewGamePlus] Returned to MenuInit after NG+ save selection; restored Title Screen menu.");
                }
                return true;
            }

            if (__instance.step == (int)GSD2::TitleChapter.State.Continue)
            {
                if (_isPickingNgPlusSlot)
                    _ngPlusPickerOpened = true;
                return true;
            }

            if (__instance.step != (int)GSD2::TitleChapter.State.MenuSelect)
                return true;

            if (!_loggedActiveHierarchy && _ngPlusButtonGo?.transform.parent != null)
            {
                _loggedActiveHierarchy = true;
                LogMenuHierarchy(_ngPlusButtonGo.transform.parent.gameObject);
            }

            var panel = GSD2::TitleChapter.titlePanel;

            if (_isPickingNgPlusSlot && _ngPlusPickerOpened)
            {
                _isPickingNgPlusSlot = false;
                _ngPlusPickerOpened = false;
                _inConfirmDecide = false;
                _pendingNewGamePlus = false;
                _suppressDlcForNgPlus = false;
                _selectedSlot = -1;
                RestoreTitleMenuAfterNgPlus(panel);
                Plugin.Log.LogInfo("[S2NewGamePlus] Cancelled NG+ save selection; restored Title Screen menu.");
                return false;
            }

            if (__instance.isSelect)
                return true;

            if (_showingNgPlusIntroModal)
            {
                if (Time.frameCount == _ngPlusIntroOpenFrame)
                    return false;

                bool left = GRInputManager.IsOn(GRInputManager.Type.Left);
                bool right = GRInputManager.IsOn(GRInputManager.Type.Right);
                bool modalDecide = GRInputManager.IsOn(GRInputManager.Type.Decide);
                bool modalCancel = GRInputManager.IsOn(GRInputManager.Type.Cancel);

                if (left && _ngPlusIntroChoice != 0)
                {
                    _ngPlusIntroChoice = 0;
                    panel?.SelectTakeOverButton(0);
                    __instance.PlayCursorSe_Left();
                    return false;
                }

                if (right && _ngPlusIntroChoice != 1)
                {
                    _ngPlusIntroChoice = 1;
                    panel?.SelectTakeOverButton(1);
                    __instance.PlayCursorSe_Right();
                    return false;
                }

                if (modalCancel || (modalDecide && _ngPlusIntroChoice == 1))
                {
                    __instance.PlayCursorSe_Cancel();
                    CloseNgPlusIntroModal(panel, restoreTitleMenu: true);
                    return false;
                }

                if (modalDecide && _ngPlusIntroChoice == 0)
                {
                    CloseNgPlusIntroModal(panel, restoreTitleMenu: false);
                    _ngPlusFocused = false;
                    _ngPlusMenuItem?.InactiveLoop();
                    _pendingNewGamePlus = true;
                    _suppressDlcForNgPlus = true;
                    _isPickingNgPlusSlot = true;
                    _ngPlusPickerOpened = false;
                    _selectedSlot = -1;
                    __instance.currentMenu = (int)TitlePanel.MenuType.Continue;
                    Plugin.Log.LogInfo("[S2NewGamePlus] Handing off Decide from NG+ intro modal to TitleMain as Continue for slot picker.");
                    return true;
                }

                return false;
            }

            bool up = GRInputManager.IsOn(GRInputManager.Type.Up);
            bool down = GRInputManager.IsOn(GRInputManager.Type.Down);
            bool decide = GRInputManager.IsOn(GRInputManager.Type.Decide);

            if (_ngPlusFocused)
            {
                if (up)
                {
                    _ngPlusFocused = false;
                    _ngPlusMenuItem.InactiveAnimation();
                    __instance.currentMenu = (int)TitlePanel.MenuType.Exit;
                    panel?.SetMenuButton(TitlePanel.MenuType.Exit);
                    __instance.PlayCursorSe_Up();
                    return false;
                }

                if (down)
                {
                    _ngPlusFocused = false;
                    _ngPlusMenuItem.InactiveAnimation();
                    __instance.currentMenu = (int)TitlePanel.MenuType.NewGame;
                    panel?.SetMenuButton(TitlePanel.MenuType.NewGame);
                    __instance.PlayCursorSe_Down();
                    return false;
                }

                if (decide)
                {
                    OpenNgPlusIntroModal(__instance);
                    return false;
                }

                return false;
            }

            if (__instance.currentMenu == (int)TitlePanel.MenuType.NewGame && up)
            {
                _ngPlusFocused = true;
                panel?.MenuNewgameItem?.InactiveAnimation();
                _ngPlusMenuItem.ActiveAnimation();
                __instance.PlayCursorSe_Up();
                return false;
            }

            if (__instance.currentMenu == (int)TitlePanel.MenuType.Exit && down)
            {
                _ngPlusFocused = true;
                panel?.MenuExitItem?.InactiveAnimation();
                _ngPlusMenuItem.ActiveAnimation();
                __instance.PlayCursorSe_Down();
                return false;
            }

            return true;
        }
    }

    private static void LogMenuHierarchy(GameObject parent)
    {
        if (parent == null)
            return;

        var prt = parent.GetComponent<RectTransform>();
        var vlg = parent.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
        var copyrightRt = GSD2::TitleChapter.titlePanel?.copyrightText?.GetComponent<RectTransform>();
        Plugin.Log.LogInfo(
            $"[S2NewGamePlus] ActiveParent='{parent.name}' active={parent.activeInHierarchy} rect={prt?.rect} " +
            $"pos={prt?.anchoredPosition} spacing={vlg?.spacing} copyrightPos={copyrightRt?.anchoredPosition}");

        var tr = parent.transform;
        for (int i = 0; i < tr.childCount; i++)
        {
            var child = tr.GetChild(i).gameObject;
            var crt = child.GetComponent<RectTransform>();
            var cg = child.GetComponent<CanvasGroup>();
            Plugin.Log.LogInfo(
                $"[S2NewGamePlus]   Child[{i}]='{child.name}' active={child.activeSelf}/{child.activeInHierarchy} " +
                $"pos={crt?.anchoredPosition} size={crt?.sizeDelta} scale={crt?.localScale} alpha={cg?.alpha}");
        }
    }

    private static void OpenNgPlusIntroModal(GSD2::TitleChapter chapter)
    {
        var panel = GSD2::TitleChapter.titlePanel;
        if (panel == null || panel.TakeOverWindow == null)
        {
            TriggerNewGamePlusSlotPicker(chapter);
            return;
        }

        if (!_takeOverTextsSaved)
        {
            _savedTakeOverText = panel.takeOverText?.text;
            _savedYesButtonText = panel.yesButton?.text?.text;
            _savedNoButtonText = panel.noButton?.text?.text;
            _takeOverTextsSaved = true;
        }

        if (panel.takeOverText != null)
            panel.takeOverText.text = GetNgPlusIntroPrompt();
        panel.yesButton?.SetText(GetNgPlusSelectSaveButtonText());
        panel.noButton?.SetText(GetNgPlusCancelButtonText());

        panel.ChangeMenuFadeActive(false);
        panel.TakeOverWindow.SetActive(true);
        panel.SetTakeOverWindow(true);

        _ngPlusIntroChoice = 0;
        panel.SelectTakeOverButton(0);
        _showingNgPlusIntroModal = true;
        _ngPlusIntroOpenFrame = Time.frameCount;

        chapter?.PlayCursorSe_Decide();
        Plugin.Log.LogInfo("[S2NewGamePlus] Opened native TakeOverWindow prompt for NG+ save selection.");
    }

    private static void CloseNgPlusIntroModal(TitlePanel panel, bool restoreTitleMenu)
    {
        _showingNgPlusIntroModal = false;
        _ngPlusIntroOpenFrame = -1;

        if (panel != null)
        {
            panel.SetTakeOverWindow(false);

            // Immediately hide via CanvasGroup alpha instead of SetActive(false):
            // TitlePanel.SetTakeOverWindow(true) only runs its fade-in tween and never calls SetActive(true),
            // so deactivating TakeOverWindow breaks the Suikoden I takeover prompt after Difficulty selection.
            if (panel.TakeOverWindow != null)
            {
                var cg = panel.TakeOverWindow.GetComponent<CanvasGroup>();
                if (cg != null)
                    cg.alpha = 0f;
            }

            if (_takeOverTextsSaved)
            {
                if (panel.takeOverText != null && _savedTakeOverText != null)
                    panel.takeOverText.text = _savedTakeOverText;
                if (panel.yesButton != null && _savedYesButtonText != null)
                    panel.yesButton.SetText(_savedYesButtonText);
                if (panel.noButton != null && _savedNoButtonText != null)
                    panel.noButton.SetText(_savedNoButtonText);
            }

            if (restoreTitleMenu)
                RestoreTitleMenuAfterNgPlus(panel);
        }
    }

    private static void RestoreTitleMenuAfterNgPlus(TitlePanel panel)
    {
        if (panel == null)
            return;

        panel.ChangeMenuFadeActive(true);
        panel.MenuNewgameItem?.InactiveLoop();
        panel.MenuContinueItem?.InactiveLoop();
        panel.MenuInstItem?.InactiveLoop();
        panel.MenuQuitItem?.InactiveLoop();
        panel.MenuExitItem?.InactiveLoop();
        _ngPlusFocused = true;
        _ngPlusMenuItem?.ActiveAnimation();
    }

    private static void TriggerNewGamePlusSlotPicker(GSD2::TitleChapter chapter)
    {
        _ngPlusFocused = false;
        _ngPlusMenuItem?.InactiveLoop();
        chapter.PlayCursorSe_Decide();

        _pendingNewGamePlus = true;
        _suppressDlcForNgPlus = true;
        _isPickingNgPlusSlot = true;
        _ngPlusPickerOpened = true;
        _selectedSlot = -1;

        GSD2::TitleChapter.titlePanel?.ChangeMenuFadeActive(false);
        if (GSD2::UISaveLoad2.Inst != null)
        {
            GSD2::UISaveLoad2.Inst.gameObject.transform.SetAsLastSibling();
            GSD2::UISaveLoad2.Inst.gameObject.SetActive(true);
        }
        GSD2::UISaveLoad2.Create(UISaveLoadBase.FuncType.DirectLoad);
        chapter.step = (int)GSD2::TitleChapter.State.Continue;
        Plugin.Log.LogInfo("[S2NewGamePlus] Transitioned TitleChapter to State.Continue for NG+ save slot picker.");
    }

    [HarmonyPatch(typeof(GSD2::UISaveLoad2), nameof(GSD2::UISaveLoad2.Init))]
    public static class UISaveLoad2_Init_Patch
    {
        [HarmonyPostfix]
        public static void Postfix(GSD2::UISaveLoad2 __instance)
        {
            if (!_isPickingNgPlusSlot || __instance == null)
                return;

            try
            {
                var root = __instance.windowGameObject != null ? __instance.windowGameObject : __instance.gameObject;
                if (root == null)
                    return;

                var scrollTr = __instance.scrollContent != null ? __instance.scrollContent.transform : null;
                var texts = root.GetComponentsInChildren<TextMeshProUGUI>(true);
                foreach (var tmp in texts)
                {
                    if (tmp == null)
                        continue;

                    if (scrollTr != null && tmp.transform.IsChildOf(scrollTr))
                        continue;

                    string cur = tmp.text?.Trim() ?? string.Empty;
                    if (cur.Equals("LOAD", StringComparison.OrdinalIgnoreCase) ||
                        cur.Equals("LOAD GAME", StringComparison.OrdinalIgnoreCase) ||
                        cur.Equals("SELECT", StringComparison.OrdinalIgnoreCase) ||
                        cur.IndexOf("Load", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        tmp.text = GetNgPlusPickerHeader();
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug($"[S2NewGamePlus] Could not update UISaveLoad2 header text: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::UISaveLoad2), "Confirm")]
    public static class UISaveLoad2_Confirm_Patch
    {
        [HarmonyPrefix]
        public static void Prefix(ref string message)
        {
            if (_isPickingNgPlusSlot)
                message = GetNgPlusConfirmPrompt();
        }
    }

    [HarmonyPatch(typeof(GSD2::UISaveLoad2), "ConfirmDecide")]
    public static class UISaveLoad2_ConfirmDecide_Patch
    {
        [HarmonyPrefix]
        public static void Prefix()
        {
            if (_isPickingNgPlusSlot)
                _inConfirmDecide = true;
        }

        [HarmonyPostfix]
        public static void Postfix()
        {
            _inConfirmDecide = false;
        }
    }

    [HarmonyPatch(typeof(SystemDLC), nameof(SystemDLC.IsDLC))]
    public static class SystemDLC_IsDLC_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix(ref bool __result)
        {
            if (!_suppressDlcForNgPlus)
                return true;

            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(GSD2::UISaveLoad2), nameof(GSD2::UISaveLoad2.AddDLC))]
    public static class UISaveLoad2_AddDLC_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix()
        {
            if (!_suppressDlcForNgPlus)
                return true;

            _suppressDlcForNgPlus = false;
            Plugin.Log.LogInfo("[S2NewGamePlus] Suppressed DLC giveaway for New Game+.");
            return false;
        }
    }

    [HarmonyPatch(typeof(GSD2::GSD2SaveData), nameof(GSD2::GSD2SaveData.LoadFile))]
    public static class GSD2SaveData_LoadFile_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix(string path, ref Il2CppSystem.Collections.IEnumerator __result)
        {
            if (!_isPickingNgPlusSlot || !_inConfirmDecide)
                return true;

            _inConfirmDecide = false;
            int slot = ExtractSlotFromPath(path);
            FinishSlotPick(slot);
            __result = EmptyIl2CppEnumerator();
            return false;
        }
    }

    private static void FinishSlotPick(int slot)
    {
        _selectedSlot = slot;
        _isPickingNgPlusSlot = false;
        _ngPlusPickerOpened = false;

        Plugin.Log.LogInfo($"[S2NewGamePlus] Selected save slot {slot} for New Game+.");

        if (GSD2::UISaveLoad2.Inst != null && GSD2::UISaveLoad2.Inst.gameObject != null)
        {
            GSD2::UISaveLoad2.Inst.gameObject.SetActive(false);
        }

        if (_activeTitleChapter != null)
            _activeTitleChapter.step = (int)GSD2::TitleChapter.State.DifficultyInit;
    }

    private static int ExtractSlotFromPath(string path)
    {
        if (string.IsNullOrEmpty(path))
            return -1;

        string name = Path.GetFileNameWithoutExtension(path);
        if (name.StartsWith("Data", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(name.Substring(4), out int slot))
        {
            return slot;
        }
        return -1;
    }

    private static Il2CppSystem.Collections.IEnumerator EmptyIl2CppEnumerator()
    {
        return new Il2CppSystem.Collections.ArrayList().GetEnumerator();
    }

    #endregion

    #region New Game Initialization Hook

    [HarmonyPatch(typeof(GSD2::MACHICON), nameof(GSD2::MACHICON.EventInit))]
    public static class MACHICON_EventInit_Patch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            try
            {
                if (!IsEnabled || !_pendingNewGamePlus)
                    return;

                _pendingNewGamePlus = false;
                _suppressDlcForNgPlus = false;

                var gameWork = GSD2::OldSrcBase.game_work;
                if (gameWork == null)
                {
                    Plugin.Log.LogWarning("[S2NewGamePlus] OldSrcBase.game_work is null on MACHICON.EventInit; skipping NG+ import.");
                    return;
                }

                int targetSlot = _selectedSlot;
                _selectedSlot = -1;

                if (!TryLoadSourceSaveJson(targetSlot, out string json, out string sourceName))
                {
                    Plugin.Log.LogWarning($"[S2NewGamePlus] No source S2 save found (requested slot: {targetSlot}); starting normal New Game.");
                    return;
                }

                ApplyNewGamePlus(gameWork, json, sourceName);
            }
            catch (Exception ex)
            {
                _pendingNewGamePlus = false;
                Plugin.Log.LogError($"[S2NewGamePlus] Failed to apply New Game+ data: {ex}");
            }
        }
    }

    #endregion

    #region Cleared Save Detection & Data Import

    private static bool HasAnyClearedS2Save()
    {
        try
        {
            string clearPath = ShareSaveData.ClearSavePath(SystemObject.Mode.GSD2);
            if (!string.IsNullOrEmpty(clearPath) && File.Exists(clearPath))
                return true;
        }
        catch { }

        string suikodenFixClearPath = Path.Combine(Paths.GameRootPath, "SuikodenFix", "Decrypted", "share", "_clrsave_GSD2.json");
        if (File.Exists(suikodenFixClearPath))
            return true;

        string nativeSaveRoot = Path.Combine(Paths.GameRootPath, "Save");
        if (Directory.Exists(nativeSaveRoot))
        {
            foreach (string userDir in Directory.GetDirectories(nativeSaveRoot))
            {
                string shareDir = Path.Combine(userDir, "share");
                if (File.Exists(Path.Combine(shareDir, "_clrsave_GSD2")) ||
                    File.Exists(Path.Combine(shareDir, "_clrsave_GSD2.sav")))
                    return true;
            }
        }

        string suikodenFixDir = Path.Combine(Paths.GameRootPath, "SuikodenFix", "Decrypted", "gsd2");
        if (DirectoryHasClearedSaveJson(suikodenFixDir))
            return true;

        string fallbackDir = Path.Combine(Paths.GameRootPath, "PKCore", "Fallback_save", "gsd2");
        if (DirectoryHasClearedSaveJson(fallbackDir))
            return true;

        if (Directory.Exists(nativeSaveRoot))
        {
            foreach (string userDir in Directory.GetDirectories(nativeSaveRoot))
            {
                string gsd2Dir = Path.Combine(userDir, "gsd2");
                if (!Directory.Exists(gsd2Dir))
                    continue;

                foreach (string savPath in Directory.GetFiles(gsd2Dir, "Data*"))
                {
                    if (TryDecryptNativeSave(savPath, out string json) && IsClearedSaveJson(json))
                        return true;
                }
            }
        }

        return false;
    }

    private static bool DirectoryHasClearedSaveJson(string dir)
    {
        if (!Directory.Exists(dir))
            return false;

        foreach (string file in Directory.GetFiles(dir, "Data*.json"))
        {
            try
            {
                string json = File.ReadAllText(file, Encoding.UTF8);
                if (IsClearedSaveJson(json))
                    return true;
            }
            catch { }
        }
        return false;
    }

    private static bool IsClearedSaveJson(string json)
    {
        if (string.IsNullOrEmpty(json))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("game_data", out var gameData) &&
                gameData.TryGetProperty("staff_save", out var staffSave) &&
                staffSave.TryGetInt32(out int val) &&
                val != 0)
            {
                return true;
            }
        }
        catch { }

        return false;
    }

    private static void ApplyNewGamePlus(GSD2::GAME_WORK gameWork, string json, string sourceName)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        uint importedGold = 0;
        int importedWarehouseCount = 0;
        int importedCharCount = 0;
        int strippedBrightShieldCount = 0;
        int importedRecipeBytes = 0;
        int importedMeyasuBytes = 0;

        if (gameWork.party_data != null &&
            root.TryGetProperty("party_data", out var partyData) &&
            partyData.TryGetProperty("gold", out var goldProp) &&
            goldProp.TryGetUInt32(out uint gold))
        {
            gameWork.party_data.gold = gold;
            importedGold = gold;
        }

        if (gameWork.game_data != null && root.TryGetProperty("game_data", out var gameData))
        {
            if (gameWork.game_data.base_item != null &&
                gameData.TryGetProperty("base_item", out var baseItemArr) &&
                baseItemArr.ValueKind == JsonValueKind.Array)
            {
                var destBase = gameWork.game_data.base_item;
                int count = Math.Min(baseItemArr.GetArrayLength(), destBase.Length);
                for (int i = 0; i < count; i++)
                {
                    var itemElem = baseItemArr[i];
                    byte itemNo = itemElem.TryGetProperty("item_no", out var noProp) ? (byte)noProp.GetInt32() : (byte)0;
                    byte useCnt = itemElem.TryGetProperty("use_cnt", out var cntProp) ? (byte)cntProp.GetInt32() : (byte)0;

                    if (destBase[i] == null)
                        destBase[i] = new GSD2::PARTY_ITEM();

                    destBase[i].item_no = itemNo;
                    destBase[i].use_cnt = useCnt;
                    if (itemNo != 0)
                        importedWarehouseCount++;
                }
            }

            if (gameWork.game_data.food_resipi != null &&
                gameData.TryGetProperty("food_resipi", out var recipeArr) &&
                recipeArr.ValueKind == JsonValueKind.Array)
            {
                var destRecipes = gameWork.game_data.food_resipi;
                int count = Math.Min(recipeArr.GetArrayLength(), destRecipes.Length);
                for (int i = 0; i < count; i++)
                {
                    destRecipes[i] = (byte)(destRecipes[i] | (byte)recipeArr[i].GetInt32());
                    importedRecipeBytes++;
                }
            }

            if (gameWork.game_data.meyasu_data != null &&
                gameData.TryGetProperty("meyasu_data", out var meyasuArr) &&
                meyasuArr.ValueKind == JsonValueKind.Array)
            {
                var destMeyasu = gameWork.game_data.meyasu_data;
                int count = Math.Min(meyasuArr.GetArrayLength(), destMeyasu.Length);
                for (int i = 0; i < count; i++)
                {
                    destMeyasu[i] = (byte)meyasuArr[i].GetInt32();
                    importedMeyasuBytes++;
                }
            }
        }

        if (gameWork.chara_data?.c_varia_dat != null &&
            root.TryGetProperty("chara_data", out var charaData) &&
            charaData.TryGetProperty("c_varia_dat", out var charArr) &&
            charArr.ValueKind == JsonValueKind.Array)
        {
            var destChars = gameWork.chara_data.c_varia_dat;
            int count = Math.Min(charArr.GetArrayLength(), destChars.Length);

            for (int i = 1; i < count; i++)
            {
                var dst = destChars[i];
                if (dst == null)
                    continue;

                var src = charArr[i];
                if (src.ValueKind != JsonValueKind.Object)
                    continue;

                if (src.TryGetProperty("level", out var lvlProp)) dst.level = (byte)lvlProp.GetInt32();
                if (src.TryGetProperty("exp", out var expProp)) dst.exp = (ushort)expProp.GetInt32();
                if (src.TryGetProperty("now_hp", out var nowHpProp)) dst.now_hp = (ushort)nowHpProp.GetInt32();
                if (src.TryGetProperty("max_hp", out var maxHpProp)) dst.max_hp = (ushort)maxHpProp.GetInt32();
                if (src.TryGetProperty("buki_lv", out var bukiLvProp)) dst.buki_lv = (byte)bukiLvProp.GetInt32();
                if (src.TryGetProperty("todome", out var todomeProp)) dst.todome = (ushort)todomeProp.GetInt32();

                if (src.TryGetProperty("buki_mon", out var bukiMonProp))
                {
                    byte bukiMon = (byte)bukiMonProp.GetInt32();
                    if (bukiMon == BrightShieldRuneId || bukiMon == BlackSwordRuneId)
                    {
                        bukiMon = 0;
                        strippedBrightShieldCount++;
                    }
                    dst.buki_mon = bukiMon;
                }

                CopyByteArray(src, "mp", dst.mp);
                CopyByteArray(src, "para", dst.para);
                CopyByteArray(src, "bogu_eqp", dst.bogu_eqp);

                if (dst.mon_eqp != null && src.TryGetProperty("mon_eqp", out var monArr) && monArr.ValueKind == JsonValueKind.Array)
                {
                    int monCount = Math.Min(monArr.GetArrayLength(), dst.mon_eqp.Length);
                    for (int j = 0; j < monCount; j++)
                    {
                        byte runeId = (byte)monArr[j].GetInt32();
                        if (runeId == BrightShieldRuneId || runeId == BlackSwordRuneId)
                        {
                            runeId = 0;
                            strippedBrightShieldCount++;
                        }
                        dst.mon_eqp[j] = runeId;
                    }
                }

                if (dst.item_eqp != null && src.TryGetProperty("item_eqp", out var itemEqpArr) && itemEqpArr.ValueKind == JsonValueKind.Array)
                {
                    int eqpCount = Math.Min(itemEqpArr.GetArrayLength(), dst.item_eqp.Length);
                    for (int j = 0; j < eqpCount; j++)
                    {
                        var eqpElem = itemEqpArr[j];
                        byte itemNo = eqpElem.TryGetProperty("item_no", out var noProp) ? (byte)noProp.GetInt32() : (byte)0;
                        byte useCnt = eqpElem.TryGetProperty("use_cnt", out var cntProp) ? (byte)cntProp.GetInt32() : (byte)0;

                        if (dst.item_eqp[j] == null)
                            dst.item_eqp[j] = new GSD2::PARTY_ITEM();

                        dst.item_eqp[j].item_no = itemNo;
                        dst.item_eqp[j].use_cnt = useCnt;
                    }
                }

                importedCharCount++;
            }
        }

        Plugin.Log.LogInfo(
            $"[S2NewGamePlus] Applied NG+ from '{sourceName}': " +
            $"Potch={importedGold}, WarehouseItems={importedWarehouseCount}, " +
            $"Characters={importedCharCount}, RecipeBytes={importedRecipeBytes}, " +
            $"MeyasuBytes={importedMeyasuBytes}, StrippedBrightShield={strippedBrightShieldCount}");
    }

    private static void CopyByteArray(JsonElement srcObj, string propertyName, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> dest)
    {
        if (dest == null || !srcObj.TryGetProperty(propertyName, out var arr) || arr.ValueKind != JsonValueKind.Array)
            return;

        int count = Math.Min(arr.GetArrayLength(), dest.Length);
        for (int i = 0; i < count; i++)
            dest[i] = (byte)arr[i].GetInt32();
    }

    private static bool TryLoadSourceSaveJson(int targetSlot, out string json, out string sourceName)
    {
        json = null;
        sourceName = null;

        string pattern = targetSlot >= 0 ? $"Data{targetSlot}.json" : "Data*.json";

        string suikodenFixDir = Path.Combine(Paths.GameRootPath, "SuikodenFix", "Decrypted", "gsd2");
        if (TryReadLatestMatchingJson(suikodenFixDir, pattern, out json, out sourceName))
            return true;

        string fallbackDir = Path.Combine(Paths.GameRootPath, "PKCore", "Fallback_save", "gsd2");
        if (TryReadLatestMatchingJson(fallbackDir, pattern, out json, out sourceName))
            return true;

        string nativeSaveRoot = Path.Combine(Paths.GameRootPath, "Save");
        string savPattern = targetSlot >= 0 ? $"Data{targetSlot}" : "Data*";
        if (TryReadLatestNativeSave(nativeSaveRoot, savPattern, out json, out sourceName))
            return true;

        return false;
    }

    private static bool TryReadLatestMatchingJson(string dir, string pattern, out string json, out string sourceName)
    {
        json = null;
        sourceName = null;

        if (!Directory.Exists(dir))
            return false;

        var files = Directory.GetFiles(dir, pattern);
        if (files.Length == 0)
            return false;

        string chosen = files.OrderByDescending(File.GetLastWriteTime).First();
        json = File.ReadAllText(chosen, Encoding.UTF8);
        sourceName = Path.GetFileName(chosen);
        return !string.IsNullOrEmpty(json);
    }

    private static bool TryReadLatestNativeSave(string saveRoot, string pattern, out string json, out string sourceName)
    {
        json = null;
        sourceName = null;

        if (!Directory.Exists(saveRoot))
            return false;

        var candidates = Directory.GetDirectories(saveRoot)
            .Select(userDir => Path.Combine(userDir, "gsd2"))
            .Where(Directory.Exists)
            .SelectMany(gsd2Dir => Directory.GetFiles(gsd2Dir, pattern))
            .OrderByDescending(File.GetLastWriteTime)
            .ToArray();

        foreach (string savPath in candidates)
        {
            if (TryDecryptNativeSave(savPath, out string decrypted))
            {
                json = decrypted;
                sourceName = Path.GetFileName(savPath);
                return true;
            }
        }

        return false;
    }

    private static bool TryDecryptNativeSave(string savPath, out string json)
    {
        json = null;
        try
        {
            string encryptedData = File.ReadAllText(savPath, Encoding.UTF8);
            if (!encryptedData.StartsWith(SystemSave.HEADER, StringComparison.Ordinal))
                return false;

            string encryptedContent = encryptedData.Substring(SystemSave.HEADER.Length);
            string decrypted = Encrypter.Decrypt(encryptedContent, SystemSave.ENCRYPT_PASSWORD);
            if (!string.IsNullOrEmpty(decrypted))
            {
                json = decrypted;
                return true;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogDebug($"[S2NewGamePlus] Failed to decrypt '{Path.GetFileName(savPath)}': {ex.Message}");
        }
        return false;
    }

    #endregion
}
