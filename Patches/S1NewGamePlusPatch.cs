extern alias GSD1;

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
/// Suikoden I New Game+ patch with native Title Screen integration:
/// - Detects whether a cleared Suikoden I save exists (clear save or ending_save != 0).
/// - Injects a native "NEW GAME+" TitleMenuItem above MenuNewgameItem in Share.UI.Panel.TitlePanel.
/// - Opens UISaveLoad1 as a save-slot picker when "NEW GAME+" is selected, then enters Difficulty -> New Game.
/// - On first village initialization (Village_c.village_init), imports Potch (mochi_kin),
///   Storage items (azukari + azukari_kantei), and Character levels/EXP/HP/MP/stats/weapon levels/weapon runes/runes/gear
///   (excluding the story-granted Soul Eater Rune #1 on Hero).
/// </summary>
public static class S1NewGamePlusPatch
{
    private const byte SoulEaterRuneId = 1;
    private const int HeroCharaNo = 8;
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
    private static int _titleStepLevel = -1;

    private static TitleMenuItem _ngPlusMenuItem;
    private static GameObject _ngPlusButtonGo;
    private static GSD1::TitleChapter _activeTitleChapter;
    private static int _adjustedLayoutParentId;

    private static bool IsEnabled => GameDetection.IsGSD1() && Plugin.Config?.EnableNewGamePlus?.Value == true;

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
        "ja" => "このセーブデータでニューゲーム+を開始しますか？\n（ポッチ・倉庫・能力/武器/紋章/装備を引き継ぎます）\n※既存のセーブデータは上書きされません。",
        "fr" => "Commencer une Nouvelle Partie+ avec cette sauvegarde ?\n(Potch, Entrepôt, Stats/Armes/Runes/Équipement)\nLes sauvegardes existantes ne seront PAS écrasées.",
        "de" => "Neues Spiel+ mit diesem Spielstand starten?\n(Potch, Lager, Werte/Waffen/Runen/Ausrüstung)\nVorhandene Spielstände werden NICHT überschrieben.",
        "es" => "¿Iniciar Nueva Partida+ con los datos de esta partida?\n(Potch, Almacén, Estadísticas/Armas/Runas/Equipo)\nLas partidas guardadas NO se sobrescribirán.",
        "it" => "Iniziare una Nuova Partita+ con questi dati?\n(Potch, Magazzino, Statistiche/Armi/Rune/Equipaggiamento)\nI salvataggi esistenti NON verranno sovrascritti.",
        "ko" => "이 저장 데이터로 새 게임+를 시작하시겠습니까?\n(포치, 창고, 능력치/무기/문장/장비 계승)\n기존 저장 데이터는 덮어쓰지 않습니다.",
        "zh-TW" => "要使用此存檔開始新遊戲+嗎？\n（繼承波奇、倉庫、能力/武器/紋章/裝備）\n現有存檔不會被覆寫。",
        "zh-CN" => "要使用此存档开始新游戏+吗？\n（继承波奇、仓库、能力/武器/纹章/装备）\n现有存档不会被覆盖。",
        _ => "Start New Game+ using this save's data?\n(Potch, Storage, Stats/Weapons/Runes/Gear)\nExisting saves will NOT be overwritten."
    };

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(TitlePanel_Initialize_Patch));
        harmony.PatchAll(typeof(TitlePanel_ChangeMenuActive_Patch));
        harmony.PatchAll(typeof(TitlePanel_ChangeMenuFadeActive_Patch));
        harmony.PatchAll(typeof(TitleChapter_TitleMain_Patch));
        harmony.PatchAll(typeof(UISaveLoad1_Init_Patch));
        harmony.PatchAll(typeof(UISaveLoad1_Confirm_Patch));
        harmony.PatchAll(typeof(UISaveLoad1_ConfirmDecide_Patch));
        harmony.PatchAll(typeof(UISaveLoad1_AddDLC_Patch));
        harmony.PatchAll(typeof(SystemDLC_IsDLC_Patch));
        harmony.PatchAll(typeof(SaveDataManager_LoadGameWork_Patch));
        harmony.PatchAll(typeof(Village_village_init_Patch));
    }

    private static int GetTitleState(int stepLevel)
    {
        try
        {
            var cm = GSD1::ChapterManager.GR1Instance;
            var seq = cm?.game_seq;
            if (seq != null && stepLevel >= 0 && stepLevel < seq.Length)
                return seq[stepLevel];
        }
        catch { }
        return -1;
    }

    private static void SetTitleState(int stepLevel, GSD1::TitleChapter.State state)
    {
        try
        {
            var cm = GSD1::ChapterManager.GR1Instance;
            var seq = cm?.game_seq;
            if (seq != null && stepLevel >= 0 && stepLevel < seq.Length)
                seq[stepLevel] = (int)state;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1NewGamePlus] Failed to set TitleChapter state to {state}: {ex}");
        }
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
                _inConfirmDecide = false;
                _pendingNewGamePlus = false;
                _suppressDlcForNgPlus = false;
                _selectedSlot = -1;
                _ngPlusMenuItem = null;
                _ngPlusButtonGo = null;

                if (!IsEnabled || __instance == null)
                    return;

                _hasClearedSave = HasAnyClearedS1Save();
                if (!_hasClearedSave)
                {
                    Plugin.Log.LogInfo("[S1NewGamePlus] No cleared Suikoden I save detected; NEW GAME+ hidden on Title Screen.");
                    return;
                }

                var newGameItem = __instance.MenuNewgameItem;
                if (newGameItem == null || newGameItem.gameObject == null)
                {
                    Plugin.Log.LogWarning("[S1NewGamePlus] TitlePanel.MenuNewgameItem is null.");
                    return;
                }

                var parentTransform = newGameItem.transform.parent;
                if (parentTransform == null)
                    return;

                _ngPlusButtonGo = UnityEngine.Object.Instantiate(newGameItem.gameObject, parentTransform);
                _ngPlusButtonGo.name = "PK_S1NewGamePlusMenuItem";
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
                        if (_activeTitleChapter != null &&
                            GetTitleState(_titleStepLevel) == (int)GSD1::TitleChapter.State.MenuSelect &&
                            !_showingNgPlusIntroModal)
                        {
                            OpenNgPlusIntroModal(_activeTitleChapter);
                        }
                    }));
                }

                var trigger = _ngPlusButtonGo.GetComponent<UnityEngine.EventSystems.EventTrigger>()
                              ?? _ngPlusButtonGo.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                trigger.triggers.Clear();

                var enterEntry = new UnityEngine.EventSystems.EventTrigger.Entry
                {
                    eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter
                };
                enterEntry.callback.AddListener((Action<UnityEngine.EventSystems.BaseEventData>)(_ =>
                {
                    if (_activeTitleChapter != null &&
                        GetTitleState(_titleStepLevel) == (int)GSD1::TitleChapter.State.MenuSelect &&
                        !_ngPlusFocused)
                    {
                        _ngPlusFocused = true;
                        var p = _activeTitleChapter.titlePanel;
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
                    if (_activeTitleChapter != null &&
                        GetTitleState(_titleStepLevel) == (int)GSD1::TitleChapter.State.MenuSelect &&
                        !_showingNgPlusIntroModal)
                    {
                        OpenNgPlusIntroModal(_activeTitleChapter);
                    }
                }));
                trigger.triggers.Add(clickEntry);

                Plugin.Log.LogInfo("[S1NewGamePlus] Cleared Suikoden I save detected; added 'NEW GAME+' TitleMenuItem above NEW GAME.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1NewGamePlus] Failed to initialize Title Screen NEW GAME+ item: {ex}");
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

    [HarmonyPatch(typeof(GSD1::TitleChapter), nameof(GSD1::TitleChapter.TitleMain))]
    public static class TitleChapter_TitleMain_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix(GSD1::TitleChapter __instance, int step_level, ref int __result)
        {
            if (__instance == null || !IsEnabled)
                return true;

            _activeTitleChapter = __instance;
            _titleStepLevel = step_level;

            if (_ngPlusMenuItem == null || !_hasClearedSave)
                return true;

            int currentState = GetTitleState(step_level);

            if (currentState == (int)GSD1::TitleChapter.State.MenuInit)
            {
                bool restoreMenu = _isPickingNgPlusSlot || _showingNgPlusIntroModal;
                _ngPlusFocused = false;
                _showingNgPlusIntroModal = false;
                _ngPlusIntroChoice = 0;
                _ngPlusIntroOpenFrame = -1;
                _isPickingNgPlusSlot = false;
                _ngPlusPickerOpened = false;
                _inConfirmDecide = false;
                _pendingNewGamePlus = false;
                _suppressDlcForNgPlus = false;
                _selectedSlot = -1;
                _ngPlusMenuItem.InactiveLoop();
                if (restoreMenu)
                {
                    __instance.titlePanel?.ChangeMenuFadeActive(true);
                    Plugin.Log.LogInfo("[S1NewGamePlus] Returned to MenuInit after NG+ save selection; restored Title Screen menu.");
                }
                return true;
            }

            if (currentState == (int)GSD1::TitleChapter.State.Continue)
            {
                if (_isPickingNgPlusSlot)
                    _ngPlusPickerOpened = true;
                return true;
            }

            if (currentState != (int)GSD1::TitleChapter.State.MenuSelect)
                return true;

            var panel = __instance.titlePanel;

            if (_isPickingNgPlusSlot && _ngPlusPickerOpened)
            {
                _isPickingNgPlusSlot = false;
                _ngPlusPickerOpened = false;
                _inConfirmDecide = false;
                _pendingNewGamePlus = false;
                _suppressDlcForNgPlus = false;
                _selectedSlot = -1;
                RestoreTitleMenuAfterNgPlus(panel);
                Plugin.Log.LogInfo("[S1NewGamePlus] Cancelled NG+ save selection; restored Title Screen menu.");
                __result = -1;
                return false;
            }

            if (__instance.isSelect)
                return true;

            if (_showingNgPlusIntroModal)
            {
                __result = -1;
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
                    Plugin.Log.LogInfo("[S1NewGamePlus] Handing off Decide from NG+ intro modal to TitleMain as Continue for slot picker.");
                    return true;
                }

                return false;
            }

            bool up = GRInputManager.IsOn(GRInputManager.Type.Up);
            bool down = GRInputManager.IsOn(GRInputManager.Type.Down);
            bool decide = GRInputManager.IsOn(GRInputManager.Type.Decide);

            if (_ngPlusFocused)
            {
                __result = -1;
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
                __result = -1;
                return false;
            }

            if (__instance.currentMenu == (int)TitlePanel.MenuType.Exit && down)
            {
                _ngPlusFocused = true;
                panel?.MenuExitItem?.InactiveAnimation();
                _ngPlusMenuItem.ActiveAnimation();
                __instance.PlayCursorSe_Down();
                __result = -1;
                return false;
            }

            return true;
        }
    }

    private static void OpenNgPlusIntroModal(GSD1::TitleChapter chapter)
    {
        var panel = chapter?.titlePanel;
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
        Plugin.Log.LogInfo("[S1NewGamePlus] Opened native TakeOverWindow prompt for NG+ save selection.");
    }

    private static void CloseNgPlusIntroModal(TitlePanel panel, bool restoreTitleMenu)
    {
        _showingNgPlusIntroModal = false;
        _ngPlusIntroOpenFrame = -1;

        if (panel != null)
        {
            panel.SetTakeOverWindow(false);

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

    private static void TriggerNewGamePlusSlotPicker(GSD1::TitleChapter chapter)
    {
        _ngPlusFocused = false;
        _ngPlusMenuItem?.InactiveLoop();
        chapter?.PlayCursorSe_Decide();

        _pendingNewGamePlus = true;
        _suppressDlcForNgPlus = true;
        _isPickingNgPlusSlot = true;
        _ngPlusPickerOpened = true;
        _selectedSlot = -1;

        chapter?.titlePanel?.ChangeMenuFadeActive(false);
        if (GSD1::UISaveLoad1.Inst != null)
        {
            GSD1::UISaveLoad1.Inst.gameObject.transform.SetAsLastSibling();
            GSD1::UISaveLoad1.Inst.gameObject.SetActive(true);
        }
        GSD1::UISaveLoad1.Create(UISaveLoadBase.FuncType.DirectLoad);
        SetTitleState(_titleStepLevel, GSD1::TitleChapter.State.Continue);
        Plugin.Log.LogInfo("[S1NewGamePlus] Transitioned TitleChapter to State.Continue for NG+ save slot picker.");
    }

    [HarmonyPatch(typeof(GSD1::UISaveLoad1), nameof(GSD1::UISaveLoad1.Init))]
    public static class UISaveLoad1_Init_Patch
    {
        [HarmonyPostfix]
        public static void Postfix(GSD1::UISaveLoad1 __instance)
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
                Plugin.Log.LogDebug($"[S1NewGamePlus] Could not update UISaveLoad1 header text: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD1::UISaveLoad1), nameof(GSD1::UISaveLoad1.Confirm))]
    public static class UISaveLoad1_Confirm_Patch
    {
        [HarmonyPrefix]
        public static void Prefix(ref string message)
        {
            if (_isPickingNgPlusSlot)
                message = GetNgPlusConfirmPrompt();
        }
    }

    [HarmonyPatch(typeof(GSD1::UISaveLoad1), nameof(GSD1::UISaveLoad1.ConfirmDecide))]
    public static class UISaveLoad1_ConfirmDecide_Patch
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

    [HarmonyPatch(typeof(GSD1::UISaveLoad1), nameof(GSD1::UISaveLoad1.AddDLC))]
    public static class UISaveLoad1_AddDLC_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix()
        {
            if (!_suppressDlcForNgPlus)
                return true;

            _suppressDlcForNgPlus = false;
            Plugin.Log.LogInfo("[S1NewGamePlus] Suppressed DLC giveaway for New Game+.");
            return false;
        }
    }

    [HarmonyPatch(typeof(GSD1::SaveDataManager), nameof(GSD1::SaveDataManager.LoadGameWork))]
    public static class SaveDataManager_LoadGameWork_Patch
    {
        [HarmonyPrefix]
        public static bool Prefix(string path)
        {
            if (!_isPickingNgPlusSlot || !_inConfirmDecide)
                return true;

            _inConfirmDecide = false;
            int slot = ExtractSlotFromPath(path);
            FinishSlotPick(slot);
            return false;
        }
    }

    private static void FinishSlotPick(int slot)
    {
        _selectedSlot = slot;
        _isPickingNgPlusSlot = false;
        _ngPlusPickerOpened = false;

        Plugin.Log.LogInfo($"[S1NewGamePlus] Selected save slot {slot} for New Game+.");

        if (GSD1::UISaveLoad1.Inst != null && GSD1::UISaveLoad1.Inst.gameObject != null)
        {
            GSD1::UISaveLoad1.Inst.gameObject.SetActive(false);
        }

        SetTitleState(_titleStepLevel, GSD1::TitleChapter.State.DifficultyInit);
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

    #endregion

    #region New Game Initialization Hook

    [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.village_init))]
    public static class Village_village_init_Patch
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

                var gameWork = GSD1::OldSrcBase.game_work;
                if (gameWork == null)
                {
                    Plugin.Log.LogWarning("[S1NewGamePlus] OldSrcBase.game_work is null on Village_c.village_init; skipping NG+ import.");
                    return;
                }

                int targetSlot = _selectedSlot;
                _selectedSlot = -1;

                if (!TryLoadSourceSaveJson(targetSlot, out string json, out string sourceName))
                {
                    Plugin.Log.LogWarning($"[S1NewGamePlus] No source S1 save found (requested slot: {targetSlot}); starting normal New Game.");
                    return;
                }

                ApplyNewGamePlus(gameWork, json, sourceName);
            }
            catch (Exception ex)
            {
                _pendingNewGamePlus = false;
                Plugin.Log.LogError($"[S1NewGamePlus] Failed to apply New Game+ data: {ex}");
            }
        }
    }

    #endregion

    #region Cleared Save Detection & Data Import

    private static bool HasAnyClearedS1Save()
    {
        try
        {
            string clearPath = ShareSaveData.ClearSavePath(SystemObject.Mode.GSD1);
            if (!string.IsNullOrEmpty(clearPath) && File.Exists(clearPath))
                return true;
        }
        catch { }

        string suikodenFixClearPath = Path.Combine(Paths.GameRootPath, "SuikodenFix", "Decrypted", "share", "_clrsave_GSD1.json");
        if (File.Exists(suikodenFixClearPath))
            return true;

        string nativeSaveRoot = Path.Combine(Paths.GameRootPath, "Save");
        if (Directory.Exists(nativeSaveRoot))
        {
            foreach (string userDir in Directory.GetDirectories(nativeSaveRoot))
            {
                string shareDir = Path.Combine(userDir, "share");
                if (File.Exists(Path.Combine(shareDir, "_clrsave_GSD1")) ||
                    File.Exists(Path.Combine(shareDir, "_clrsave_GSD1.sav")))
                    return true;
            }
        }

        string suikodenFixDir = Path.Combine(Paths.GameRootPath, "SuikodenFix", "Decrypted", "gsd1");
        if (DirectoryHasClearedSaveJson(suikodenFixDir))
            return true;

        string fallbackDir = Path.Combine(Paths.GameRootPath, "PKCore", "Fallback_save", "gsd1");
        if (DirectoryHasClearedSaveJson(fallbackDir))
            return true;

        if (Directory.Exists(nativeSaveRoot))
        {
            foreach (string userDir in Directory.GetDirectories(nativeSaveRoot))
            {
                string gsd1Dir = Path.Combine(userDir, "gsd1");
                if (!Directory.Exists(gsd1Dir))
                    continue;

                foreach (string savPath in Directory.GetFiles(gsd1Dir, "Data*"))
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
            if (doc.RootElement.TryGetProperty("ending_save", out var endingSave) &&
                endingSave.TryGetInt32(out int val) &&
                val != 0)
            {
                return true;
            }
        }
        catch { }

        return false;
    }

    private static void ApplyNewGamePlus(GSD1::GAME_WORK gameWork, string json, string sourceName)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        int importedPotch = 0;
        int importedStorageCount = 0;
        int importedCharCount = 0;
        int strippedSoulEaterCount = 0;

        // 1. Potch (party_data.mochi_kin)
        if (gameWork.party_data != null &&
            root.TryGetProperty("party_data", out var partyData) &&
            partyData.TryGetProperty("mochi_kin", out var potchProp) &&
            potchProp.TryGetInt32(out int potch))
        {
            gameWork.SetPocchi(potch);
            importedPotch = gameWork.party_data.mochi_kin;
        }

        // 2. Storage / Warehouse (shiro_data.azukari + shiro_data.azukari_kantei)
        if (gameWork.shiro_data != null && root.TryGetProperty("shiro_data", out var shiroData))
        {
            if (gameWork.shiro_data.azukari != null &&
                shiroData.TryGetProperty("azukari", out var azukariArr) &&
                azukariArr.ValueKind == JsonValueKind.Array)
            {
                var destAzukari = gameWork.shiro_data.azukari;
                int count = Math.Min(azukariArr.GetArrayLength(), destAzukari.Length);
                for (int i = 0; i < count; i++)
                {
                    byte itemId = (byte)azukariArr[i].GetInt32();
                    destAzukari[i] = itemId;
                    if (itemId != 0)
                        importedStorageCount++;
                }
            }

            if (gameWork.shiro_data.azukari_kantei != null &&
                shiroData.TryGetProperty("azukari_kantei", out var kanteiArr) &&
                kanteiArr.ValueKind == JsonValueKind.Array)
            {
                var destKantei = gameWork.shiro_data.azukari_kantei;
                int count = Math.Min(kanteiArr.GetArrayLength(), destKantei.Length);
                for (int i = 0; i < count; i++)
                {
                    var elem = kanteiArr[i];
                    if (elem.ValueKind != JsonValueKind.Array || destKantei[i] == null)
                        continue;

                    int innerCount = Math.Min(elem.GetArrayLength(), destKantei[i].Length);
                    for (int j = 0; j < innerCount; j++)
                        destKantei[i][j] = (byte)elem[j].GetInt32();
                }
            }
        }

        // 3. Characters (player_base[0..77])
        if (gameWork.player_base != null &&
            root.TryGetProperty("player_base", out var charArr) &&
            charArr.ValueKind == JsonValueKind.Array)
        {
            var destChars = gameWork.player_base;
            int count = Math.Min(charArr.GetArrayLength(), destChars.Length);

            for (int i = 0; i < count; i++)
            {
                var dst = destChars[i];
                if (dst == null)
                    continue;

                var src = charArr[i];
                if (src.ValueKind != JsonValueKind.Object)
                    continue;

                if (src.TryGetProperty("level", out var lvlProp)) dst.level = (byte)lvlProp.GetInt32();
                if (src.TryGetProperty("exp", out var expProp)) dst.exp = (ushort)expProp.GetInt32();
                if (src.TryGetProperty("max_hp", out var maxHpProp)) dst.max_hp = (ushort)maxHpProp.GetInt32();
                if (src.TryGetProperty("hp", out var hpProp))
                {
                    ushort hp = (ushort)hpProp.GetInt32();
                    dst.hp = (hp == 0 && dst.max_hp > 0) ? dst.max_hp : hp;
                }

                CopyByteArray(src, "magic_point", dst.magic_point);
                CopyByteArray(src, "noryoku", dst.noryoku);

                // Weapon level & embedded weapon runes (preserve dst.buki_data.buki_id)
                if (dst.buki_data != null &&
                    src.TryGetProperty("buki_data", out var bukiObj) &&
                    bukiObj.ValueKind == JsonValueKind.Object)
                {
                    if (bukiObj.TryGetProperty("level", out var bukiLvProp))
                        dst.buki_data.level = (byte)bukiLvProp.GetInt32();

                    CopyByteArray(bukiObj, "monsyo", dst.buki_data.monsyo);
                }

                // Equipped rune (strip story-granted Soul Eater Rune #1 from Hero)
                if (dst.monsyo_data != null &&
                    src.TryGetProperty("monsyo_data", out var monObj) &&
                    monObj.ValueKind == JsonValueKind.Object)
                {
                    byte monId = monObj.TryGetProperty("monsyo_id", out var idProp) ? (byte)idProp.GetInt32() : (byte)0;
                    byte monLv = monObj.TryGetProperty("monsyo_level", out var mLvProp) ? (byte)mLvProp.GetInt32() : (byte)0;
                    ushort monExp = monObj.TryGetProperty("monsyo_exp", out var mExpProp) ? (ushort)mExpProp.GetInt32() : (ushort)0;

                    bool isHero = i == 0 || dst.chara_no == HeroCharaNo;
                    if (isHero && monId == SoulEaterRuneId)
                    {
                        monId = 0;
                        monLv = 0;
                        monExp = 0;
                        strippedSoulEaterCount++;
                    }

                    dst.monsyo_data.monsyo_id = monId;
                    dst.monsyo_data.monsyo_level = monLv;
                    dst.monsyo_data.monsyo_exp = monExp;
                }

                // Equipped armor/accessories & character inventory
                if (src.TryGetProperty("item_kazu", out var itemKazuProp))
                    dst.item_kazu = (byte)itemKazuProp.GetInt32();

                if (dst.item != null &&
                    src.TryGetProperty("item", out var itemArr) &&
                    itemArr.ValueKind == JsonValueKind.Array)
                {
                    int itemCount = Math.Min(itemArr.GetArrayLength(), dst.item.Length);
                    for (int j = 0; j < itemCount; j++)
                    {
                        var itemElem = itemArr[j];
                        if (itemElem.ValueKind != JsonValueKind.Object)
                            continue;

                        ushort itemId = itemElem.TryGetProperty("item_id", out var iidProp) ? (ushort)iidProp.GetInt32() : (ushort)0;
                        byte soubi = itemElem.TryGetProperty("soubi", out var soubiProp) ? (byte)soubiProp.GetInt32() : (byte)0;
                        byte data = itemElem.TryGetProperty("data", out var dataProp) ? (byte)dataProp.GetInt32() : (byte)0;

                        if (dst.item[j] == null)
                            dst.item[j] = new GSD1::PLAYER_ITEM();

                        dst.item[j].item_id = itemId;
                        dst.item[j].soubi = soubi;
                        dst.item[j].data = data;
                    }
                }

                importedCharCount++;
            }
        }

        Plugin.Log.LogInfo(
            $"[S1NewGamePlus] Applied NG+ from '{sourceName}': " +
            $"Potch={importedPotch}, StorageItems={importedStorageCount}, " +
            $"Characters={importedCharCount}, StrippedSoulEater={strippedSoulEaterCount}");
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

        string suikodenFixDir = Path.Combine(Paths.GameRootPath, "SuikodenFix", "Decrypted", "gsd1");
        if (TryReadLatestMatchingJson(suikodenFixDir, pattern, out json, out sourceName))
            return true;

        string fallbackDir = Path.Combine(Paths.GameRootPath, "PKCore", "Fallback_save", "gsd1");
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
            .Select(userDir => Path.Combine(userDir, "gsd1"))
            .Where(Directory.Exists)
            .SelectMany(gsd1Dir => Directory.GetFiles(gsd1Dir, pattern))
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
            Plugin.Log.LogDebug($"[S1NewGamePlus] Failed to decrypt '{Path.GetFileName(savPath)}': {ex.Message}");
        }
        return false;
    }

    #endregion
}
