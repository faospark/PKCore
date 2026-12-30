extern alias GSD1;

using System;
using System.IO;
using System.Text.Json;
using BepInEx;
using HarmonyLib;
using Share.UI.Window;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PKCore.Patches;

/// <summary>
/// Restores the Sega Saturn-exclusive Toran Castle pet cat feature in Suikoden I HD Remaster
/// using the game's native dialogue and choice window system (WindowManager.hdMessageWindow).
///
/// Authentic Saturn strings decoded from MURA_B1.BIN Map 02 (Kouan, 0x057B4C) and
/// Map 05 (Great Forest Village, 0x11D1A4):
///   - "A kitten is crying."
///   - "Take it back with us" / "It's pitiful, though..."
///   - "You can raise a cat in {HERO}'s room in {CASTLE} Castle."
/// </summary>
public static class S1CatPatch
{
    private const int VillageIdKouan = 794;
    private const int VillageIdGreatForest = 796;
    private const int VillageIdToranCastle = 2488;
    private const int VillageIdHeadquarters = 2490;

    private const int FeedCostPotch = 50;

    private enum DialogState
    {
        None,
        AdoptPrompt,
        AdoptConfirmInfo,
        CatMenu,
        MessageOnly,
    }

    private sealed class CatSaveState
    {
        public bool Adopted { get; set; }
        public int Affection { get; set; }
        public int TimesPetted { get; set; }
        public int TimesFed { get; set; }
        public int TimesPlayed { get; set; }
        public int Stage { get; set; } // 0 = Kitten, 1 = Young Cat, 2 = Full-Grown
        public string LastAdoptedFrom { get; set; } = "";
    }

    private static readonly string StateFilePath = Path.Combine(Paths.ConfigPath, "PKCore_S1Cat.json");
    private static CatSaveState _state = new CatSaveState();
    private static bool _stateLoaded;

    private static DialogState _dialogState = DialogState.None;
    private static DialogState _returnStateAfterMessage = DialogState.None;
    private static bool _waitingForClose;
    private static Action _pendingNextOpen;
    private static float _openCooldown;
    private static float _postCloseGrace;
    private static float _stateEnterTime;

    private static int _lastLoggedArea = -1;
    private static int _lastLoggedVil = -1;
    private static int _lastLoggedMap = -1;

    // World-space cat visual inside Toran Castle
    private static GameObject _catSpriteGo;
    private static SpriteRenderer _catSpriteRenderer;
    private static Sprite _catSprite;
    private static Vector3 _catBaseLocalPos = Vector3.zero;
    private static float _catAnimTimer;

    private static bool IsEnabled => GameDetection.IsGSD1() && Plugin.Config?.EnableS1SaturnCat?.Value == true;

    public static void Initialize(Harmony harmony)
    {
        LoadState();
        harmony.PatchAll(typeof(CatChkMapEventPatch));
        harmony.PatchAll(typeof(CatPadBlockPatch));
        harmony.PatchAll(typeof(CatUpdateLoopPatch));
        harmony.PatchAll(typeof(CatMapClearPatch));
    }

    // -----------------------------------------------------------------------
    // 1. Persistent State
    // -----------------------------------------------------------------------

    private static void LoadState()
    {
        if (_stateLoaded) return;
        _stateLoaded = true;
        try
        {
            if (File.Exists(StateFilePath))
            {
                string json = File.ReadAllText(StateFilePath);
                var parsed = JsonSerializer.Deserialize<CatSaveState>(json);
                if (parsed != null)
                {
                    _state = parsed;
                    Plugin.Log?.LogInfo($"[S1 Cat] Loaded state: adopted={_state.Adopted}, stage={_state.Stage}, affection={_state.Affection}");
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[S1 Cat] Failed to load state: {ex.Message}");
        }
    }

    private static void SaveState()
    {
        try
        {
            string dir = Path.GetDirectoryName(StateFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            string json = JsonSerializer.Serialize(_state, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(StateFilePath, json);
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[S1 Cat] Failed to save state: {ex.Message}");
        }
    }

    // -----------------------------------------------------------------------
    // 2. Helpers (Location, Names, Native Window)
    // -----------------------------------------------------------------------

    private static int GetCurrentVillageNameId(out GSD1::PARTY_DATA pd)
    {
        pd = GSD1::OldSrcBase.global_work?.game_work?.party_data;
        if (pd == null) return -1;

        return GSD1::VillageManager.GetVillageNameID(pd.area_no, pd.vil_no) & 0xFFFF;
    }

    private static bool IsInToranCastle(int nameId) =>
        nameId == VillageIdToranCastle || nameId == VillageIdHeadquarters;

    private static bool IsInAdoptionTown(int nameId) =>
        nameId == VillageIdKouan || nameId == VillageIdGreatForest;

    private static string GetHeroName()
    {
        string n = GSD1::OldSrcBase.global_work?.game_work?.playerName;
        return string.IsNullOrWhiteSpace(n) ? "Tir" : n.Trim();
    }

    private static string GetCastleName() => "Toran";

    private static string GetStageLabel() => _state.Stage switch
    {
        0 => "Kitten",
        1 => "Young Cat",
        _ => "Full-Grown Cat",
    };

    private static string GetMoodLabel()
    {
        if (_state.Affection >= 80) return "Adoring";
        if (_state.Affection >= 50) return "Playful";
        if (_state.Affection >= 25) return "Content";
        return "Shy";
    }

    private static void AddAffection(int delta)
    {
        _state.Affection = Math.Min(100, _state.Affection + delta);
        if (_state.Affection >= 70 && _state.Stage < 2)
            _state.Stage = 2;
        else if (_state.Affection >= 30 && _state.Stage < 1)
            _state.Stage = 1;
        SaveState();
    }

    private static UIMessageWindow GetNativeMessageWindow()
    {
        var wm = GSD1::WindowManager.Instance;
        return wm != null ? wm.hdMessageWindow : null;
    }

    private static void EnsureNativeWindowDelegates(UIMessageWindow msg)
    {
        if (msg == null) return;

        // GSD1 does not wire playSEDelegate on WindowManager.hdMessageWindow,
        // but OpenChoicesWindow / OpenMessageWindow invoke it unconditionally.
        if (msg.playSEDelegate == null)
        {
            msg.playSEDelegate = (Il2CppSystem.Action<WINDOW_PLAY_SE_TYPE>)((WINDOW_PLAY_SE_TYPE _) => { });
        }
    }

    private static bool OpenNativeMessage(string name, string message, DialogState state, DialogState returnTo = DialogState.None)
    {
        var msg = GetNativeMessageWindow();
        if (msg == null)
        {
            Plugin.Log?.LogWarning("[S1 Cat] Native WindowManager.hdMessageWindow is null.");
            return false;
        }

        // UIMessageWindow.OpenMessageWindow returns early if the window is still open/opening/closing.
        if (msg.IsOpen || msg.IsOpening || msg.IsClosing)
        {
            _pendingNextOpen = () => OpenNativeMessage(name, message, state, returnTo);
            _waitingForClose = true;
            if (msg.IsOpen && !msg.IsClosing)
                msg.CloseWindow(Vector3.zero);
            return true;
        }

        EnsureNativeWindowDelegates(msg);
        _dialogState = state;
        _returnStateAfterMessage = returnTo;
        _waitingForClose = false;
        _pendingNextOpen = null;
        _stateEnterTime = Time.unscaledTime;
        msg.OpenMessageWindow(null, name ?? "", message ?? "", Vector3.zero, true);
        return true;
    }

    private static bool OpenNativeChoices(string name, string message, string[] choices, DialogState state)
    {
        var msg = GetNativeMessageWindow();
        if (msg == null)
        {
            Plugin.Log?.LogWarning("[S1 Cat] Native WindowManager.hdMessageWindow is null.");
            return false;
        }

        // UIMessageWindow.OpenChoicesWindow returns early if the window is still open/opening/closing.
        if (msg.IsOpen || msg.IsOpening || msg.IsClosing)
        {
            _pendingNextOpen = () => OpenNativeChoices(name, message, choices, state);
            _waitingForClose = true;
            if (msg.IsOpen && !msg.IsClosing)
                msg.CloseWindow(Vector3.zero);
            return true;
        }

        EnsureNativeWindowDelegates(msg);
        var list = new Il2CppSystem.Collections.Generic.List<string>();
        for (int i = 0; i < choices.Length; i++)
            list.Add(choices[i]);

        _dialogState = state;
        _returnStateAfterMessage = DialogState.None;
        _waitingForClose = false;
        _pendingNextOpen = null;
        _stateEnterTime = Time.unscaledTime;
        msg.OpenChoicesWindow(null, name ?? "", message ?? "", list, Vector3.zero, true);
        return true;
    }

    private static void CloseNativeDialog()
    {
        var msg = GetNativeMessageWindow();
        if (msg != null && msg.IsOpen && !msg.IsClosing)
            msg.CloseWindow(Vector3.zero);

        _dialogState = DialogState.None;
        _returnStateAfterMessage = DialogState.None;
        _waitingForClose = false;
        _pendingNextOpen = null;
        _postCloseGrace = 0.35f;
    }

    private static bool WasConfirmPressedThisFrame()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.zKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame))
            return true;

        var gp = Gamepad.current;
        if (gp != null && (gp.buttonSouth.wasPressedThisFrame || gp.buttonEast.wasPressedThisFrame))
            return true;

        return false;
    }

    // -----------------------------------------------------------------------
    // 3. Native Dialogue State Machine
    // -----------------------------------------------------------------------

    private static void UpdateNativeDialog()
    {
        if (_dialogState == DialogState.None)
            return;

        var msg = GetNativeMessageWindow();
        if (msg == null)
        {
            _dialogState = DialogState.None;
            return;
        }

        // Ignore very first frame(s) so the button press that opened the box doesn't immediately advance it
        if (Time.unscaledTime - _stateEnterTime < 0.15f)
            return;

        if (_waitingForClose)
        {
            if (msg.IsOpen && !msg.IsClosing)
                msg.CloseWindow(Vector3.zero);

            if (!msg.IsOpen && !msg.IsOpening && !msg.IsClosing)
            {
                _waitingForClose = false;
                var next = _pendingNextOpen;
                _pendingNextOpen = null;
                if (next != null)
                {
                    next();
                }
                else
                {
                    _dialogState = DialogState.None;
                    _postCloseGrace = 0.35f;
                }
            }
            return;
        }

        // UIMessageWindow.Update() exits immediately in GSD1 (it is gated to GSD2),
        // so we manually drive its choice & message update/input pumps while our dialog is open.
        if (msg.IsOpen && !msg.IsOpening && !msg.IsClosing)
        {
            if (msg.IsChoicesSelecting)
            {
                msg.ChoicesInputMonitor();
            }
            else if (!msg.IsMessageDispFinish)
            {
                msg.MessageInputMonitor();
                if (msg.IsMessageDisplaying)
                    msg.MessageUpdate();
            }
        }

        switch (_dialogState)
        {
            case DialogState.AdoptPrompt:
                if (msg.IsChoicesSelect)
                {
                    int choice = msg.SelectChoicesNum;
                    if (choice == 0)
                    {
                        _state.Adopted = true;
                        _state.Affection = Math.Max(_state.Affection, 10);
                        SaveState();
                        OpenNativeMessage(
                            "",
                            $"You can raise a cat in {GetHeroName()}'s room in {GetCastleName()} Castle.",
                            DialogState.AdoptConfirmInfo);
                    }
                    else
                    {
                        CloseNativeDialog();
                    }
                }
                else if (!msg.IsOpen && !msg.IsOpening)
                {
                    CloseNativeDialog();
                }
                break;

            case DialogState.AdoptConfirmInfo:
                if (!msg.IsOpen && !msg.IsOpening)
                {
                    CloseNativeDialog();
                }
                else if (msg.IsMessageDispFinish || (msg.IsMessageInputWait && WasConfirmPressedThisFrame()))
                {
                    CloseNativeDialog();
                }
                break;

            case DialogState.CatMenu:
                if (msg.IsChoicesSelect)
                {
                    HandleCatMenuChoice(msg.SelectChoicesNum);
                }
                else if (!msg.IsOpen && !msg.IsOpening)
                {
                    CloseNativeDialog();
                }
                break;

            case DialogState.MessageOnly:
                if ((!msg.IsOpen && !msg.IsOpening) || msg.IsMessageDispFinish || (msg.IsMessageInputWait && WasConfirmPressedThisFrame()))
                {
                    if (_returnStateAfterMessage == DialogState.CatMenu)
                        OpenCatMenu();
                    else
                        CloseNativeDialog();
                }
                break;
        }
    }

    private static void OpenCatMenu()
    {
        OpenNativeChoices(
            $"{GetHeroName()}'s {GetStageLabel()}",
            $"Meow!  (Mood: {GetMoodLabel()}, Affection: {_state.Affection}/100)",
            new[]
            {
                "Pet",
                $"Feed ({FeedCostPotch} Potch)",
                "Play",
                "Check Status",
                "Leave",
            },
            DialogState.CatMenu);
    }

    private static void HandleCatMenuChoice(int choice)
    {
        var gw = GSD1::OldSrcBase.global_work?.game_work;
        switch (choice)
        {
            case 0: // Pet
                _state.TimesPetted++;
                AddAffection(5);
                OpenNativeMessage(
                    $"{GetHeroName()}'s {GetStageLabel()}",
                    _state.Stage == 0
                        ? "You gently pet the kitten. \"Mew...\" It curls up beside your hand and purrs."
                        : "You scratch behind its ears. \"Purrrr...\" It rubs its head happily against you.",
                    DialogState.MessageOnly,
                    DialogState.CatMenu);
                break;

            case 1: // Feed
                if (gw?.party_data != null && gw.party_data.mochi_kin >= FeedCostPotch)
                {
                    gw.party_data.mochi_kin -= FeedCostPotch;
                    _state.TimesFed++;
                    AddAffection(10);
                    OpenNativeMessage(
                        "Feeding Time",
                        $"You share a saucer of milk and fish ({FeedCostPotch} Potch). It eats eagerly!",
                        DialogState.MessageOnly,
                        DialogState.CatMenu);
                }
                else
                {
                    OpenNativeMessage(
                        "Not Enough Potch",
                        $"You need {FeedCostPotch} Potch to buy milk and fish.",
                        DialogState.MessageOnly,
                        DialogState.CatMenu);
                }
                break;

            case 2: // Play
                _state.TimesPlayed++;
                AddAffection(7);
                OpenNativeMessage(
                    "Playtime",
                    _state.Stage == 0
                        ? "The kitten pounces playfully at a loose ribbon and tumbles over!"
                        : "Your cat leaps through the air and bats excitedly at your fingers!",
                    DialogState.MessageOnly,
                    DialogState.CatMenu);
                break;

            case 3: // Status
                OpenNativeMessage(
                    $"{GetHeroName()}'s Cat — Status",
                    $"Stage: {GetStageLabel()}  |  Mood: {GetMoodLabel()} ({_state.Affection}/100)\n" +
                    $"Found in: {(string.IsNullOrEmpty(_state.LastAdoptedFrom) ? "Kouan" : _state.LastAdoptedFrom)}\n" +
                    $"Petted: {_state.TimesPetted}  |  Fed: {_state.TimesFed}  |  Played: {_state.TimesPlayed}",
                    DialogState.MessageOnly,
                    DialogState.CatMenu);
                break;

            default:
                CloseNativeDialog();
                break;
        }
    }

    // -----------------------------------------------------------------------
    // 4. World-Space Cat Sprite (Toran Castle)
    // -----------------------------------------------------------------------

    private static Sprite GetOrCreateCatSprite()
    {
        if (_catSprite != null) return _catSprite;

        string customPath = Path.Combine(Paths.GameRootPath, "PKCore", "Textures", "s1_cat.png");
        if (!File.Exists(customPath))
            customPath = Path.Combine(Paths.PluginPath, "PKCore", "Textures", "s1_cat.png");

        if (File.Exists(customPath))
        {
            try
            {
                byte[] png = File.ReadAllBytes(customPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (ImageConversion.LoadImage(tex, png))
                {
                    tex.filterMode = FilterMode.Point;
                    _catSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.0f), 16f);
                    return _catSprite;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[S1 Cat] Failed to load custom cat sprite: {ex.Message}");
            }
        }

        const int w = 16;
        const int h = 16;
        var fallback = new Texture2D(w, h, TextureFormat.RGBA32, false);
        fallback.filterMode = FilterMode.Point;
        var clear = new Color(0, 0, 0, 0);
        var fur = new Color(0.95f, 0.72f, 0.35f, 1f);
        var stripe = new Color(0.68f, 0.40f, 0.14f, 1f);
        var cream = new Color(0.99f, 0.94f, 0.80f, 1f);
        var eye = new Color(0.15f, 0.12f, 0.10f, 1f);
        var nose = new Color(0.95f, 0.55f, 0.55f, 1f);

        string[] pattern =
        {
            "................",
            "................",
            "...S........S...",
            "..SFS......SFS..",
            "..FFFSFFFFSFFF..",
            "..FFFFFFFFFFFF..",
            "..FFEFCCCCFEFF..",
            "..FFFCCNCCFFFF..",
            "...FFFFFFFFFF...",
            "...FFSSSSSSFF...",
            "..FFFFFFFFFFFFS.",
            "..FFCCCCCCCFFFS.",
            "..FFCCCCCCCFFF..",
            "...FFFFFFFFFF...",
            "...FF..FF..FF...",
            "...CC..CC..CC...",
        };

        for (int y = 0; y < h; y++)
        {
            string row = pattern[h - 1 - y];
            for (int x = 0; x < w; x++)
            {
                Color c = row[x] switch
                {
                    'F' => fur,
                    'S' => stripe,
                    'C' => cream,
                    'E' => eye,
                    'N' => nose,
                    _ => clear,
                };
                fallback.SetPixel(x, y, c);
            }
        }
        fallback.Apply();
        _catSprite = Sprite.Create(fallback, new Rect(0, 0, w, h), new Vector2(0.5f, 0.0f), 16f);
        return _catSprite;
    }

    private static void DestroyCatVisual()
    {
        if (_catSpriteGo != null)
        {
            UnityEngine.Object.Destroy(_catSpriteGo);
            _catSpriteGo = null;
            _catSpriteRenderer = null;
        }
    }

    private static void UpdateCatVisual(bool shouldShow)
    {
        if (!shouldShow)
        {
            DestroyCatVisual();
            return;
        }

        if (_catSpriteGo == null)
        {
            var player = GameObject.Find("Player") ?? GameObject.Find("player");
            _catSpriteGo = new GameObject("PKCore_S1_ToranCat");
            _catSpriteRenderer = _catSpriteGo.AddComponent<SpriteRenderer>();
            _catSpriteRenderer.sprite = GetOrCreateCatSprite();
            _catSpriteRenderer.sortingOrder = 10;

            if (player != null)
            {
                _catBaseLocalPos = player.transform.position + new Vector3(1.5f, -0.5f, 0f);
                _catSpriteRenderer.sortingLayerID = player.GetComponentInChildren<SpriteRenderer>()?.sortingLayerID ?? 0;
            }
            else
            {
                _catBaseLocalPos = Vector3.zero;
            }
            _catSpriteGo.transform.position = _catBaseLocalPos;
        }

        _catAnimTimer += Time.deltaTime;
        float bob = Mathf.Sin(_catAnimTimer * 3.0f) * 0.05f;
        float wanderX = Mathf.Sin(_catAnimTimer * 0.45f) * 0.6f;
        float scale = 0.85f + (_state.Stage * 0.15f);
        _catSpriteGo.transform.position = _catBaseLocalPos + new Vector3(wanderX, bob, 0f);
        _catSpriteGo.transform.localScale = new Vector3(Mathf.Cos(_catAnimTimer * 0.45f) >= 0f ? scale : -scale, scale, 1f);
    }

    // -----------------------------------------------------------------------
    // 5. Harmony Patches
    // -----------------------------------------------------------------------

    [HarmonyPatch(typeof(GSD1::Event_c), "chk_map_event")]
    internal static class CatChkMapEventPatch
    {
        [HarmonyPostfix]
        public static void Postfix(int mode, int __result)
        {
            if (!IsEnabled || _dialogState != DialogState.None || _postCloseGrace > 0f || _openCooldown > 0f)
                return;

            // Only react to an explicit player button press on a spot with no vanilla event
            if (__result != 0 || !WasConfirmPressedThisFrame())
                return;

            var msg = GetNativeMessageWindow();
            if (msg != null && (msg.IsOpen || msg.IsOpening || msg.IsClosing))
                return;

            int nameId = GetCurrentVillageNameId(out var pd);
            if (pd == null) return;

            if (!_state.Adopted && IsInAdoptionTown(nameId))
            {
                var gw = GSD1::OldSrcBase.global_work?.game_work;
                int castleLv = gw?.shiro_data?.level ?? 0;
                Plugin.Log?.LogInfo($"[S1 Cat] Adoption town inspect (nameId={nameId}, mode={mode}, x={pd.x}, y={pd.y}, castleLv={castleLv}, result={__result})");

                if (castleLv < 1)
                    return;

                _state.LastAdoptedFrom = nameId == VillageIdKouan ? "Kouan" : "Great Forest Village";
                _openCooldown = 0.25f;
                OpenNativeChoices(
                    "",
                    "A kitten is crying.",
                    new[]
                    {
                        "Take it back with us",
                        "It's pitiful, though...",
                    },
                    DialogState.AdoptPrompt);
                return;
            }

            if (_state.Adopted && IsInToranCastle(nameId))
            {
                Plugin.Log?.LogInfo($"[S1 Cat] Castle interact (area={pd.area_no}, vil={pd.vil_no}, map={pd.map_no}, x={pd.x}, y={pd.y})");

                _openCooldown = 0.25f;
                OpenCatMenu();
            }
        }
    }

    [HarmonyPatch(typeof(GSD1::Pad), "PadRead")]
    internal static class CatPadBlockPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(ref uint __result)
        {
            if (IsEnabled && (_dialogState != DialogState.None || _postCloseGrace > 0f))
            {
                __result = 0;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(GSD1::MapBGManager), "Clear")]
    internal static class CatMapClearPatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            DestroyCatVisual();
            _dialogState = DialogState.None;
            _returnStateAfterMessage = DialogState.None;
            _waitingForClose = false;
            _pendingNextOpen = null;
        }
    }

    [HarmonyPatch(typeof(GSD1::Village_c), "village_main")]
    internal static class CatUpdateLoopPatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            if (!IsEnabled) return;

            if (_postCloseGrace > 0f)
                _postCloseGrace = Mathf.Max(0f, _postCloseGrace - Time.deltaTime);
            if (_openCooldown > 0f)
                _openCooldown = Mathf.Max(0f, _openCooldown - Time.deltaTime);

            int nameId = GetCurrentVillageNameId(out var pd);
            if (pd != null && (pd.area_no != _lastLoggedArea || pd.vil_no != _lastLoggedVil || pd.map_no != _lastLoggedMap))
            {
                _lastLoggedArea = pd.area_no;
                _lastLoggedVil = pd.vil_no;
                _lastLoggedMap = pd.map_no;
                if (Plugin.Config.DetailedLogs.Value)
                    Plugin.Log?.LogInfo($"[S1 Cat] Entered map: nameId={nameId}, area={pd.area_no}, vil={pd.vil_no}, map={pd.map_no}, pos=({pd.x},{pd.y})");
            }

            UpdateCatVisual(_state.Adopted && IsInToranCastle(nameId));
            UpdateNativeDialog();
        }
    }
}
