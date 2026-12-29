extern alias GSD1;

using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PKCore.Patches;

/// <summary>
/// Restores the Sega Saturn-exclusive Eikei's Colosseum / Battle Arena in Suikoden I HD Remaster.
/// All rosters, enemy stats, entry rules, Rank 6 story gate (tmpEventFlagS[209] &amp; 0x80),
/// and 6-rank 50/50 prize tables are extracted directly from Saturn TOGI.BIN, TG.BIN, MELO.BIN, and 0.
/// </summary>
public static class S1ColosseumPatch
{
    private const short EikeiCharacterId = (short)GSD1::CHARACTER_ID.FP_EIK;
    private const int EntryFeePotch = 5000;
    private const int Rank6GateFlagIndex = 209; // 0xD1 (Saturn game_work + 0x0261 - 0x0190)
    private const byte Rank6GateFlagMask = 0x80;
    private const int ColosseumPartyFlag = unchecked((int)0xC0000000); // No escape + no potch/drops

    private readonly struct ColosseumEnemy
    {
        public readonly string Name;
        public readonly bool IsField;
        public readonly int Area;
        public readonly int Village;
        public readonly string VilLabel;
        public readonly byte VanillaLv;
        public readonly ushort VanillaHp;
        public readonly byte Level;
        public readonly ushort Hp;
        public readonly ushort[] Noryoku; // PWR, TEC, GRD, SPD, MAG, LUK
        public readonly byte[] Aisyo;     // 6 elemental affinities
        public readonly ushort Seishitsu;

        public ColosseumEnemy(
            string name, bool isField, int area, int village, string vilLabel,
            byte vanillaLv, ushort vanillaHp,
            byte level, ushort hp,
            ushort pwr, ushort tec, ushort grd, ushort spd, ushort mag, ushort luk,
            byte a0, byte a1, byte a2, byte a3, byte a4, byte a5,
            ushort seishitsu)
        {
            Name = name;
            IsField = isField;
            Area = area;
            Village = village;
            VilLabel = vilLabel;
            VanillaLv = vanillaLv;
            VanillaHp = vanillaHp;
            Level = level;
            Hp = hp;
            Noryoku = new[] { pwr, tec, grd, spd, mag, luk };
            Aisyo = new[] { a0, a1, a2, a3, a4, a5 };
            Seishitsu = seishitsu;
        }
    }

    private readonly struct PrizeEntry
    {
        public readonly ushort ItemIdA;
        public readonly string NameA;
        public readonly ushort ItemIdB;
        public readonly string NameB;

        public PrizeEntry(ushort idA, string nameA, ushort idB, string nameB)
        {
            ItemIdA = idA;
            NameA = nameA;
            ItemIdB = idB;
            NameB = nameB;
        }
    }

    // Authentic Saturn prize table (TOGI.BIN @ 0x0606e024, 1-based item IDs)
    private static readonly PrizeEntry[] RankPrizes =
    {
        new(41,  "Crimson Cape",    120, "Celadon Urn"),     // Rank 1
        new(165, "Rage Rune",        37, "Power Gloves"),    // Rank 2
        new(150, "Prosperity Rune",  20, "Master Robe"),     // Rank 3
        new(141, "Double-Beat Rune",  8, "Horned Helmet"),   // Rank 4
        new(149, "Fortune Rune",     24, "Windspun Armor"),  // Rank 5
        new(180, "Darkness Rune",   181, "Silver Armor"),    // Rank 6
    };

    // Authentic Saturn 6-rank rosters (TG.BIN + 0 @ 0x0601ad20: 5, 5, 5, 5, 3, 2 fights = 25 total)
    private static readonly ColosseumEnemy[][] RankRosters =
    {
        // Rank 1 (5 fights)
        new[]
        {
            new ColosseumEnemy("Eagle Man",   false, 2, 0, "vc1", 22, 150, 22, 150, 165,  75,  55,  68,  40,  40, 0,0,0,0,1,0, 0x4028),
            new ColosseumEnemy("Kobold",      true,  2, 0, null,  20,  50, 20,  50, 100,  70,  40,  60, 130,  37, 3,2,2,2,2,2, 0x400c),
            new ColosseumEnemy("Strong Arm",  true,  2, 0, null,  21, 300, 21, 300, 200,  50,  60,  40,  20,  29, 0,0,1,0,0,0, 0x400c),
            new ColosseumEnemy("Pot",         false, 3, 3, "vd5", 25, 150, 25, 150, 180,  30,  85,  30,  40,  30, 2,0,1,0,0,0, 0x4005),
            new ColosseumEnemy("Slot Man",    false, 1, 2, "vb3", 19, 200, 19, 200, 180,  70,  50,  80, 110,  30, 1,0,0,0,0,0, 0x4000),
        },
        // Rank 2 (5 fights)
        new[]
        {
            new ColosseumEnemy("Ghost Shield",  false, 2, 5, "vc6", 27, 250, 27, 250, 195,  56,  55,  45,  90,  30, 2,0,0,1,0,1, 0x4005),
            new ColosseumEnemy("Death Machine", false, 2, 2, "vc3", 25, 150, 25, 150, 180,  40,  60,  55,   0,   0, 2,0,0,1,0,0, 0x4003),
            new ColosseumEnemy("Mad Ivy",       true,  3, 0, null,  28, 600, 28, 600, 235,  75,  25,  70,  35,  33, 1,0,0,1,0,0, 0x4008),
            new ColosseumEnemy("Arm Bear",      true,  6, 0, null,  34, 470, 34, 470, 280,  50,  30,  50,  35,  10, 1,0,0,0,0,0, 0x4005),
            new ColosseumEnemy("Kazler",        true,  3, 0, null,  29, 300, 29, 300, 210,  90,  25,  73,  40,  25, 1,0,0,1,0,0, 0x4005),
        },
        // Rank 3 (5 fights)
        new[]
        {
            new ColosseumEnemy("Magician",  false, 3, 3, "vd5", 32,  150, 32,  150, 250,  60,  45,  90, 240,  70, 2,2,2,2,2,1, 0x400c),
            new ColosseumEnemy("Sorcerer",  true,  4, 0, null,  40,  200, 40,  200, 270, 100,  30,  90, 190,  90, 2,2,2,2,2,1, 0x4024),
            new ColosseumEnemy("Banshee",   false, 4, 1, "ve2", 41,  120, 41,  120, 270, 110,  40,  90, 180,  70, 2,0,0,2,1,0, 0x4004),
            new ColosseumEnemy("Hellhound", false, 6, 1, "vg2", 37,  700, 37,  700, 250,  70,  60,  65,  75,  45, 3,1,1,0,0,0, 0x4005),
            new ColosseumEnemy("Gigantes",  false, 2, 2, "vc3", 35, 3900, 35, 2000, 260,  60,  25,  80, 120,  55, 3,0,0,1,1,0, 0x4024),
        },
        // Rank 4 (5 fights)
        new[]
        {
            new ColosseumEnemy("Mirage",          false, 5, 0, "vf1", 48,  120, 48,  120, 270, 100,  60, 140, 240,  66, 1,0,0,0,0,0, 0x4020),
            new ColosseumEnemy("Sorcerer Zombie", false, 4, 2, "ve3", 46,  350, 46,  350, 320,  70,  50, 100, 290,  60, 2,2,2,2,2,1, 0x4021),
            new ColosseumEnemy("Rabbit Bird",     true,  7, 0, null,  51,  300, 51,  300, 305, 110,  50,  60, 160, 110, 0,0,1,0,0,0, 0x4004),
            new ColosseumEnemy("Unicorn Zombie",  false, 4, 2, "ve3", 47,  700, 47,  700, 380,  85,  60,  90, 265, 100, 2,2,2,2,2,1, 0x4004),
            new ColosseumEnemy("Dragon",          false, 2, 5, "vc6", 40, 6000, 40, 3000, 250,  60,  35,  40, 200,  65, 2,2,2,2,1,0, 0x4004),
        },
        // Rank 5 (3 fights — starts at Party[2])
        new[]
        {
            new ColosseumEnemy("Rock Buster", false, 5, 1, "vf2", 51, 600, 51, 600, 300,  75, 110,  80, 240,  39, 2,0,0,1,2,0, 0x4004),
            new ColosseumEnemy("Siren",       false, 9, 0, "vs1", 53, 300, 53, 500, 260,  70,  80,  90, 300,  80, 2,0,0,2,1,0, 0x4004),
            new ColosseumEnemy("Magus",       false, 7, 0, "vh1", 54, 300, 54, 600, 270,  90,  90, 140, 320, 120, 2,2,2,2,2,1, 0x4005),
        },
        // Rank 6 — Final Rank (2 boss fights — starts at Party[3])
        new[]
        {
            new ColosseumEnemy("Zombie Dragon", false, 1, 4, "vb5", 30, 3700, 60, 2700, 450, 100, 100,  65, 800,  40, 1,0,0,0,0,1, 0x4005),
            new ColosseumEnemy("Crystal Core",  false, 5, 1, "vf2", 60, 5000, 70, 5000, 350,  70, 170,  65, 325,  80, 2,1,1,2,2,3, 0x4000),
        },
    };

    private enum UiState
    {
        None,
        MainMenu,
        Rules,
        SelectChallenger,
        ConfirmChallenger,
        BetweenRounds,
        RankCleared,
        Rank6Blocked,
        FinalVictory,
        MessageOnly,
    }

    // Eikei talk-event detection (same pattern as S1ApplePartySwitchPatch)
    private static bool _isManualTalkEvent;
    private static bool _eikeiSpoke;
    private static bool _otherCharacterSpoke;

    // Active Colosseum session state
    private static UiState _uiState = UiState.None;
    private static int _cursor;
    private static int _optionCount;
    private static bool _inSession;
    private static bool _inBattle;
    private static bool _loadingBattleAsset;
    private static bool _restoringHqVillage;
    private static float _loadStartTime;
    private static bool _loadingIsField;
    private static int _loadingArea;
    private static int _loadingVillage;
    private static bool _pendingBattleReturn;
    private static bool _lastBattleWon;
    private static int _returnDelayFrames;

    // Keep managed roots to cloned battle ScriptableObjects during active fight
    private static GSD1::VIL_BATTLE_SO _activeBattleSo;
    private static GSD1::MONSTER_DATA_SO _activeMonsterSo;
    private static GSD1::MONSTER_PARTY_DATA_SO _activePartySo;

    private static int _currentRank;  // 0..5 (Rank 1..6)
    private static int _currentFight; // 0..N-1
    private static short _challengerCharaId;
    private static string _challengerName = "";
    private static ushort _rolledPrizeId;
    private static string _rolledPrizeName = "";
    private static string _messageTitle = "";
    private static string _messageBody = "";

    // Party snapshot for clean restoration after gauntlet ends
    private static bool _hasSnapshot;
    private static byte _snapPlayerKazu;
    private static short[] _snapCharaCode = new short[6];
    private static sbyte[] _snapNarabi = new sbyte[6];
    private static byte _snapAreaNo;
    private static byte _snapVilNo;
    private static byte _snapMapNo;
    private static int _snapX;
    private static int _snapY;
    private static int _snapPrevStep;

    // Input repeat debounce & post-close pad block grace timer
    private static float _inputCooldown;
    private static float _padBlockTimer;

    private static bool ShouldBlockGamePad =>
        _uiState != UiState.None || _loadingBattleAsset || _restoringHqVillage || _pendingBattleReturn || _padBlockTimer > 0f;

    // uGUI elements
    private static GameObject _canvasGo;
    private static TextMeshProUGUI _titleText;
    private static TextMeshProUGUI _bodyText;
    private static TextMeshProUGUI _optionsText;
    private static TextMeshProUGUI _footerText;

    private static bool IsEnabled => GameDetection.IsGSD1() && Plugin.Config?.EnableS1Colosseum?.Value == true;

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(EikeiChkMapEventPatch));
        harmony.PatchAll(typeof(EikeiFaceMatterChkPatch));
        harmony.PatchAll(typeof(EikeiEventRoopPatch));
        harmony.PatchAll(typeof(ColosseumPadBlockPatch));
        harmony.PatchAll(typeof(ColosseumBattleEndingPatch));
        harmony.PatchAll(typeof(ColosseumCheckNextChapterPatch));
    }

    private static void ResetTalkState()
    {
        _isManualTalkEvent = false;
        _eikeiSpoke = false;
        _otherCharacterSpoke = false;
    }

    // -----------------------------------------------------------------------
    // 1. Eikei Toran Castle HQ Trigger
    // -----------------------------------------------------------------------

    [HarmonyPatch(typeof(GSD1::Event_c), "chk_map_event")]
    internal static class EikeiChkMapEventPatch
    {
        [HarmonyPostfix]
        public static void Postfix(int mode, int __result)
        {
            if (!IsEnabled || _uiState != UiState.None || _inSession)
                return;
            if (__result == 0)
                return;

            _isManualTalkEvent = true;
            _eikeiSpoke = false;
            _otherCharacterSpoke = false;
        }
    }

    [HarmonyPatch(typeof(GSD1::Event_c), "face_matter_chk")]
    internal static class EikeiFaceMatterChkPatch
    {
        [HarmonyPostfix]
        public static void Postfix(short __result)
        {
            if (!_isManualTalkEvent || !IsEnabled)
                return;

            var gw = GSD1::OldSrcBase.global_work;
            if (gw?.eventdat_c == null || gw.eventdat_c.eventDoingF == 0)
                return;

            if (__result == EikeiCharacterId)
                _eikeiSpoke = true;
            else if (__result >= 0)
                _otherCharacterSpoke = true;
        }
    }

    [HarmonyPatch(typeof(GSD1::Event_c), "eventRoop")]
    internal static class EikeiEventRoopPatch
    {
        [HarmonyPostfix]
        public static void Postfix(GSD1::Event_c __instance)
        {
            if (!_isManualTalkEvent)
                return;

            if (!IsEnabled)
            {
                ResetTalkState();
                return;
            }

            try
            {
                var gw = GSD1::OldSrcBase.global_work;
                if (gw?.eventdat_c == null)
                {
                    ResetTalkState();
                    return;
                }

                if (gw.eventdat_c.eventDoingF != 0)
                    return;

                bool shouldOpen = _eikeiSpoke && !_otherCharacterSpoke;
                ResetTalkState();
                if (!shouldOpen)
                    return;

                var gameWork = gw.game_work;
                if (gameWork == null || gameWork.shiro_data == null || gameWork.shiro_data.level <= 0)
                    return;

                var memberFlags = gameWork.member_flag;
                if (memberFlags == null || memberFlags.Length <= EikeiCharacterId || (memberFlags[EikeiCharacterId] & 0x08) == 0)
                    return;

                var vWork = __instance?.v_work;
                if (vWork == null || vWork.event_func != null || vWork.eventMapChangeFlag != 0 || vWork.exit_flag != 0)
                    return;

                OpenMainMenu();
            }
            catch (Exception ex)
            {
                ResetTalkState();
                Plugin.Log.LogError($"[S1 Colosseum] Error opening Colosseum menu: {ex}");
            }
        }
    }

    // -----------------------------------------------------------------------
    // 2. Game Pad Suppression (Prevents Walking / Re-Talking While UI Is Open)
    // -----------------------------------------------------------------------

    [HarmonyPatch(typeof(GSD1::Pad), "PadRead")]
    internal static class ColosseumPadBlockPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(ref uint __result)
        {
            if (IsEnabled && ShouldBlockGamePad)
            {
                __result = 0;
                return false;
            }
            return true;
        }
    }

    // -----------------------------------------------------------------------
    // 3. BattleChapter & ChapterManager Hooks (Victory/Defeat + No Game Over)
    // -----------------------------------------------------------------------

    [HarmonyPatch(typeof(GSD1::BattleChapter), "BattleEndingInternal")]
    internal static class ColosseumBattleEndingPatch
    {
        [HarmonyPrefix]
        public static void Prefix()
        {
            if (!_inSession || !_inBattle)
                return;

            try
            {
                var bw = GSD1::BattleBase.battle_work;
                if (bw != null)
                    bw.monster_okane = 0;

                var gameWork = GSD1::OldSrcBase.global_work?.game_work;
                var pb = FindPlayerBase(gameWork, _challengerCharaId);
                bool challengerAlive = pb != null && pb.hp > 0;
                bool goingToTitle = gameWork != null && gameWork.nextgame_step_no == (int)GSD1::ChapterManager.ChapterType.Title;
                bool won = challengerAlive && !goingToTitle;

                _lastBattleWon = won;
                _inBattle = false;
                _pendingBattleReturn = true;
                _returnDelayFrames = 15;

                // Ensure battle ALWAYS returns to Toran Castle HQ (ChapterType.Field = 2), never GameOver or looping back to Battle
                if (gameWork != null)
                {
                    if (!won)
                        ReviveChallengerIfKo(gameWork);
                    gameWork.nextgame_step_no = (int)GSD1::ChapterManager.ChapterType.Field;
                    RestorePartyLocationOnly(gameWork);
                }

                Plugin.Log.LogInfo($"[S1 Colosseum] Battle ended: {(won ? "VICTORY" : "DEFEAT")} (Rank {_currentRank + 1}, Fight {_currentFight + 1}, challengerHP={pb?.hp ?? -1}, nextStep={gameWork?.nextgame_step_no ?? -1}).");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1 Colosseum] BattleEndingInternal hook error: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD1::ChapterManager), "CheckNextChapter")]
    internal static class ColosseumCheckNextChapterPatch
    {
        [HarmonyPrefix]
        public static void Prefix(ref int next_step_no)
        {
            if (!_inSession)
                return;

            // After a Colosseum battle ends, ALWAYS return to Field (Toran Castle HQ), never Title/GameOver or Battle loop
            if (!_inBattle && _pendingBattleReturn && next_step_no != (int)GSD1::ChapterManager.ChapterType.Field)
            {
                Plugin.Log.LogInfo($"[S1 Colosseum] Intercepted post-battle chapter {next_step_no} -> redirecting to Field (Toran Castle HQ).");
                next_step_no = (int)GSD1::ChapterManager.ChapterType.Field;
            }
        }
    }

    private static int FindBestMonsterSoIndex(Il2CppReferenceArray<GSD1::MONSTER_DATA_SO> table, ColosseumEnemy op, out int outScore)
    {
        int bestIdx = 0;
        int bestScore = int.MaxValue;
        for (int i = 0; i < table.Length; i++)
        {
            var m = table[i];
            if (m == null) continue;
            int score = Math.Abs(m.level - op.VanillaLv) * 1000 + Math.Abs(m.hp - op.VanillaHp) * 10;
            if (m.noryoku != null && m.noryoku.Length >= 6)
            {
                for (int k = 0; k < 6; k++)
                    score += Math.Abs(m.noryoku[k] - op.Noryoku[k]);
            }
            if (m.seishitsu_flg != op.Seishitsu)
                score += 50;
            if (score < bestScore)
            {
                bestScore = score;
                bestIdx = i;
                if (score == 0)
                    break;
            }
        }
        outScore = bestScore;
        return bestIdx;
    }

    private static ColosseumEnemy GetCurrentEnemy()
    {
        int r = Math.Clamp(_currentRank, 0, RankRosters.Length - 1);
        var roster = RankRosters[r];
        int f = Math.Clamp(_currentFight, 0, roster.Length - 1);
        return roster[f];
    }

    // -----------------------------------------------------------------------
    // 3. Per-Frame Update & Input Handling
    // -----------------------------------------------------------------------

    public static void Update()
    {
        if (!IsEnabled)
        {
            if (_uiState != UiState.None)
                CloseUi();
            return;
        }

        if (_padBlockTimer > 0f)
            _padBlockTimer = Math.Max(0f, _padBlockTimer - Time.unscaledDeltaTime);

        // Poll async FieldData / VilData load before launching BattleChapter
        if (_loadingBattleAsset)
        {
            PollAndFinishBattleAssetLoad();
            return;
        }

        // Poll async Toran Castle HQ village reload before entering BattleChapter
        // (so Village_c.map_init has HQ loaded when BattleChapter returns)
        if (_restoringHqVillage)
        {
            PollAndFinishHqRestoreBeforeBattle();
            return;
        }

        // Wait until Toran Castle HQ finishes reloading after a Colosseum battle
        if (_pendingBattleReturn && !_inBattle)
        {
            if (GSD1::BattleBase.battle_work != null)
                return;

            if (_returnDelayFrames > 0)
            {
                _returnDelayFrames--;
                return;
            }

            _pendingBattleReturn = false;
            HandlePostBattleReturn();
            return;
        }

        if (_uiState == UiState.None)
            return;

        if (_inputCooldown > 0f)
        {
            _inputCooldown -= Time.unscaledDeltaTime;
            return;
        }

        int move = ReadVerticalInput();
        if (move != 0 && _optionCount > 1)
        {
            _cursor = (_cursor + move + _optionCount) % _optionCount;
            _inputCooldown = 0.16f;
            RefreshUi();
            return;
        }

        if (ReadConfirmInput())
        {
            _inputCooldown = 0.22f;
            HandleConfirm();
            return;
        }

        if (ReadCancelInput())
        {
            _inputCooldown = 0.22f;
            HandleCancel();
        }
    }

    private static int ReadVerticalInput()
    {
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) return -1;
            if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) return 1;
        }
        var gp = Gamepad.current;
        if (gp != null)
        {
            if (gp.dpad.up.wasPressedThisFrame || gp.leftStick.up.wasPressedThisFrame) return -1;
            if (gp.dpad.down.wasPressedThisFrame || gp.leftStick.down.wasPressedThisFrame) return 1;
        }
        return 0;
    }

    private static bool ReadConfirmInput()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.zKey.wasPressedThisFrame))
            return true;
        var gp = Gamepad.current;
        if (gp != null && gp.buttonSouth.wasPressedThisFrame)
            return true;
        return false;
    }

    private static bool ReadCancelInput()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.xKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame))
            return true;
        var gp = Gamepad.current;
        if (gp != null && gp.buttonEast.wasPressedThisFrame)
            return true;
        return false;
    }

    // -----------------------------------------------------------------------
    // 4. Colosseum State Transitions
    // -----------------------------------------------------------------------

    private static void OpenMainMenu()
    {
        _uiState = UiState.MainMenu;
        _cursor = 0;
        _optionCount = 3;
        _inputCooldown = 0.25f;
        RefreshUi();
    }

    private static void HandleConfirm()
    {
        var gameWork = GSD1::OldSrcBase.global_work?.game_work;
        if (gameWork == null)
        {
            AbortAndRestore();
            return;
        }

        switch (_uiState)
        {
            case UiState.MainMenu:
                if (_cursor == 0)
                {
                    if (gameWork.party_data.mochi_kin < EntryFeePotch)
                    {
                        ShowMessage("Eikei's Colosseum",
                            "\"What's this? You don't even have enough Potch.\nAnyone who can't even earn the 5,000 Potch entry fee has no business standing in this Colosseum.\"");
                        return;
                    }
                    _uiState = UiState.SelectChallenger;
                    _cursor = 0;
                    _optionCount = Math.Max(1, (int)gameWork.party_data.player_kazu);
                    RefreshUi();
                }
                else if (_cursor == 1)
                {
                    _uiState = UiState.Rules;
                    _cursor = 0;
                    _optionCount = 1;
                    RefreshUi();
                }
                else
                {
                    ShowMessage("Eikei's Colosseum", "\"Quitting already? No need to force yourself.\"");
                }
                break;

            case UiState.Rules:
                OpenMainMenu();
                break;

            case UiState.SelectChallenger:
            {
                int slot = Math.Clamp(_cursor, 0, gameWork.party_data.player_kazu - 1);
                _challengerCharaId = gameWork.party_data.chara_code[slot];
                _challengerName = GetCharacterDisplayName(gameWork, _challengerCharaId);
                _uiState = UiState.ConfirmChallenger;
                _cursor = 0;
                _optionCount = 2;
                RefreshUi();
                break;
            }

            case UiState.ConfirmChallenger:
                if (_cursor == 0)
                {
                    StartColosseumGauntlet(gameWork);
                }
                else
                {
                    _uiState = UiState.SelectChallenger;
                    _cursor = 0;
                    _optionCount = Math.Max(1, (int)gameWork.party_data.player_kazu);
                    RefreshUi();
                }
                break;

            case UiState.BetweenRounds:
                LaunchNextColosseumBattle();
                break;

            case UiState.RankCleared:
                if (_cursor == 0)
                {
                    // Claim prize & exit
                    bool sentToStorage = AwardPrizeItem(gameWork, _challengerCharaId, _rolledPrizeId);
                    RestoreFullParty(gameWork);
                    _inSession = false;
                    string dest = sentToStorage
                        ? $"Obtained {_rolledPrizeName}!\n\n\"Looks like you can't carry any more items. I'll send it to Rock's Warehouse for you.\"\n\"Keep training and come back anytime. The gates are always open.\""
                        : $"Obtained {_rolledPrizeName}!\n\n\"Keep training to reach even greater heights. The gates are always open.\"";
                    ShowMessage("Prize Claimed!", dest);
                }
                else
                {
                    // Forfeit prize & advance to next rank
                    if (_currentRank == 4) // Rank 5 -> Rank 6 gate check!
                    {
                        bool gateOpen = gameWork.tmpEventFlagS != null
                            && gameWork.tmpEventFlagS.Length > Rank6GateFlagIndex
                            && (gameWork.tmpEventFlagS[Rank6GateFlagIndex] & Rank6GateFlagMask) != 0;

                        if (!gateOpen)
                        {
                            _uiState = UiState.Rank6Blocked;
                            _cursor = 0;
                            _optionCount = 1;
                            RefreshUi();
                            return;
                        }
                    }

                    _currentRank++;
                    _currentFight = 0;
                    _uiState = UiState.BetweenRounds;
                    _cursor = 0;
                    _optionCount = 1;
                    RefreshUi();
                }
                break;

            case UiState.Rank6Blocked:
            {
                bool sentToStorage = AwardPrizeItem(gameWork, _challengerCharaId, _rolledPrizeId);
                RestoreFullParty(gameWork);
                _inSession = false;
                string dest = sentToStorage
                    ? $"Obtained {_rolledPrizeName} (sent to Rock's Warehouse)."
                    : $"Obtained {_rolledPrizeName}!";
                ShowMessage("Rank 5 Prize Claimed", dest);
                break;
            }

            case UiState.FinalVictory:
            {
                bool sentToStorage = AwardPrizeItem(gameWork, _challengerCharaId, _rolledPrizeId);
                RestoreFullParty(gameWork);
                _inSession = false;
                string dest = sentToStorage
                    ? $"Obtained {_rolledPrizeName}!\n(Personal bag full — deposited in Rock's Warehouse.)"
                    : $"Obtained {_rolledPrizeName}!";
                ShowMessage("Colosseum Champion!", dest);
                break;
            }

            case UiState.MessageOnly:
                CloseUi();
                break;
        }
    }

    private static void HandleCancel()
    {
        switch (_uiState)
        {
            case UiState.MainMenu:
            case UiState.MessageOnly:
                CloseUi();
                break;
            case UiState.Rules:
            case UiState.SelectChallenger:
                OpenMainMenu();
                break;
            case UiState.ConfirmChallenger:
            {
                var gw = GSD1::OldSrcBase.global_work?.game_work;
                _uiState = UiState.SelectChallenger;
                _cursor = 0;
                _optionCount = Math.Max(1, (int)(gw?.party_data?.player_kazu ?? 1));
                RefreshUi();
                break;
            }
        }
    }

    private static void StartColosseumGauntlet(GSD1::GAME_WORK gameWork)
    {
        // Deduct authentic 5,000 Potch fee
        gameWork.party_data.mochi_kin = Math.Max(0, gameWork.party_data.mochi_kin - EntryFeePotch);

        // Snapshot full party & HQ location
        SnapshotParty(gameWork);

        // Isolate chosen challenger as solo Front-Row combatant
        gameWork.party_data.player_kazu = 1;
        gameWork.party_data.chara_code[0] = _challengerCharaId;
        gameWork.party_data.narabi[0] = 0; // Front row center/left
        for (int i = 1; i < 6; i++)
        {
            gameWork.party_data.chara_code[i] = 0;
            gameWork.party_data.narabi[i] = -1;
        }

        _inSession = true;
        _currentRank = 0;
        _currentFight = 0;
        LaunchNextColosseumBattle();
    }

    private static void LaunchNextColosseumBattle()
    {
        CloseUi();
        _pendingBattleReturn = false;

        try
        {
            var gw = GSD1::OldSrcBase.global_work;
            if (gw == null || PkCoreMainLoop.Instance == null)
            {
                Plugin.Log.LogError("[S1 Colosseum] GlobalWork or PkCoreMainLoop is null; aborting.");
                AbortAndRestore();
                return;
            }

            var op = GetCurrentEnemy();
            int resolvedVil = op.Village;
            if (!op.IsField && !string.IsNullOrEmpty(op.VilLabel))
            {
                int maxV = GSD1::VillageManager.GetVillageMax(op.Area);
                for (int v = 0; v < maxV; v++)
                {
                    if (string.Equals(GSD1::VillageManager.GetVilLabel(op.Area, v), op.VilLabel, StringComparison.OrdinalIgnoreCase))
                    {
                        resolvedVil = v;
                        break;
                    }
                }
            }
            _loadingIsField = op.IsField;
            _loadingArea = op.Area;
            _loadingVillage = resolvedVil;
            _loadingBattleAsset = true;
            _restoringHqVillage = false;
            _loadStartTime = Time.unscaledTime;

            Plugin.Log.LogInfo($"[S1 Colosseum] Rank {_currentRank + 1} Fight {_currentFight + 1}: Loading {op.Name} from {(op.IsField ? "Field" : "Vil")}({op.Area}, {resolvedVil}{(op.VilLabel != null ? $" '{op.VilLabel}'" : "")})...");

            if (op.IsField)
            {
                gw.field_manager.UnloadFieldData();
                gw.field_manager.is_loadasync_end = false;
                gw.field_manager.is_loadasync_result = false;
                gw.field_manager.PreloadFieldData(op.Area);
            }
            else
            {
                var cor = gw.village_manager.VilDataLoadAsync(op.Area, resolvedVil);
                PkCoreMainLoop.Instance.StartCoroutine(cor);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1 Colosseum] Failed to start async battle asset load: {ex}");
            AbortAndRestore();
        }
    }

    private static void PollAndFinishBattleAssetLoad()
    {
        try
        {
            var gw = GSD1::OldSrcBase.global_work;
            if (gw == null)
            {
                AbortAndRestore();
                return;
            }

            bool timedOut = (Time.unscaledTime - _loadStartTime) > 10f;
            GSD1::VIL_BATTLE_SO sourceBattleSo = null;
            int targetMonsterIdx = 0;
            var op = GetCurrentEnemy();

            if (_loadingIsField)
            {
                // CRITICAL: NEVER call GetFieldData() before FieldDataLoadAsync populates field_cache!
                // Calling GetFieldData() on a miss inserts (area, null), poisoning field_cache forever.
                var cache = gw.field_manager.field_cache;
                bool hasKey = cache != null && cache.ContainsKey(_loadingArea);
                if (!hasKey)
                {
                    if (!timedOut)
                        return;
                    Plugin.Log.LogError($"[S1 Colosseum] Timed out waiting for FieldData({_loadingArea}) in field_cache (done={gw.field_manager.is_loadasync_end}, ok={gw.field_manager.is_loadasync_result}) for {op.Name}.");
                }

                var fieldData = hasKey ? cache[_loadingArea] : null;
                if (fieldData == null)
                {
                    Plugin.Log.LogError($"[S1 Colosseum] FieldData({_loadingArea}) is null in field_cache (hasKey={hasKey}, done={gw.field_manager.is_loadasync_end}, ok={gw.field_manager.is_loadasync_result}) for {op.Name}.");
                }
                else
                {
                    sourceBattleSo = fieldData.hanyou_battle_data;
                    if (sourceBattleSo?.monster_data != null && sourceBattleSo.monster_data.Length > 0)
                        targetMonsterIdx = FindBestMonsterSoIndex(sourceBattleSo.monster_data, op, out _);
                }
            }
            else
            {
                // CRITICAL: NEVER call GetVillageData() before IsVilDataLoadAsyncEnd() is true!
                // VillageManager.GetVillageData() inserts (label, null) on a cache miss, which
                // causes VilDataLoadAsync's Dictionary.Add() to throw ArgumentException!
                if (!gw.village_manager.IsVilDataLoadAsyncEnd())
                {
                    if (!timedOut)
                        return;
                    Plugin.Log.LogError($"[S1 Colosseum] Timed out waiting for VilDataLoadAsync({_loadingArea},{_loadingVillage}) for {op.Name}.");
                }

                var vil = gw.village_manager.GetVillageData(_loadingArea, _loadingVillage);

                int candidateCount = 0;
                if (vil?.map_table != null)
                {
                    int bestGlobalScore = int.MaxValue;
                    for (int m = 0; m < vil.map_table.Length; m++)
                    {
                        var map = vil.map_table[m];
                        if (map == null) continue;

                        // 1. Check normal random-encounter battle ground (ext == 0 -> map.battle_data.battle_ground)
                        var mainBso = map.battle_data?.battle_ground;
                        if (mainBso?.monster_data != null && mainBso.monster_data.Length > 0)
                        {
                            candidateCount++;
                            int idx = FindBestMonsterSoIndex(mainBso.monster_data, op, out int score);
                            if (score < bestGlobalScore)
                            {
                                bestGlobalScore = score;
                                sourceBattleSo = mainBso;
                                targetMonsterIdx = idx;
                                if (score == 0) break;
                            }
                        }

                        // 2. Check event/boss encounter patches (ext > 0 -> map.opd_ext_patch[ext - 1])
                        var patches = map.opd_ext_patch;
                        if (patches == null) continue;
                        for (int e = 0; e < patches.Length; e++)
                        {
                            var bso = patches[e];
                            if (bso?.monster_data == null || bso.monster_data.Length == 0) continue;
                            candidateCount++;
                            int idx = FindBestMonsterSoIndex(bso.monster_data, op, out int score);
                            if (score < bestGlobalScore)
                            {
                                bestGlobalScore = score;
                                sourceBattleSo = bso;
                                targetMonsterIdx = idx;
                                if (score == 0) break;
                            }
                        }
                        if (bestGlobalScore == 0) break;
                    }
                }

                if (sourceBattleSo == null)
                {
                    Plugin.Log.LogError($"[S1 Colosseum] Vil({_loadingArea},{_loadingVillage}) lookup failed: vil={(vil != null)}, map_table={vil?.map_table?.Length ?? -1}, candidates={candidateCount}.");
                }
            }

            _loadingBattleAsset = false;

            if (sourceBattleSo == null || sourceBattleSo.monster_data == null || sourceBattleSo.monster_data.Length == 0)
            {
                Plugin.Log.LogError($"[S1 Colosseum] Could not find VIL_BATTLE_SO for {op.Name} ({(_loadingIsField ? "Field" : "Vil")} {_loadingArea},{_loadingVillage}).");
                AbortAndRestore();
                return;
            }

            // Clone VIL_BATTLE_SO, MONSTER_DATA_SO, and MONSTER_PARTY_DATA_SO so vanilla assets stay untouched
            var matchedMon = sourceBattleSo.monster_data[targetMonsterIdx];
            Plugin.Log.LogInfo($"[S1 Colosseum] Matched {op.Name} -> SO[{targetMonsterIdx}] id='{matchedMon?.id}' nameId={matchedMon?.monster_name ?? -1} (vanilla Lv={matchedMon?.level}, HP={matchedMon?.hp}).");
            _activeBattleSo = UnityEngine.Object.Instantiate(sourceBattleSo);
            _activeMonsterSo = UnityEngine.Object.Instantiate(matchedMon);
            _activeMonsterSo.level = op.Level;
            _activeMonsterSo.hp = op.Hp;
            if (_activeMonsterSo.noryoku != null && _activeMonsterSo.noryoku.Length >= 6)
            {
                for (int i = 0; i < 6; i++)
                    _activeMonsterSo.noryoku[i] = op.Noryoku[i];
            }
            if (_activeMonsterSo.aisyo != null && _activeMonsterSo.aisyo.Length >= 6)
            {
                for (int i = 0; i < 6; i++)
                    _activeMonsterSo.aisyo[i] = op.Aisyo[i];
            }
            _activeMonsterSo.seishitsu_flg = op.Seishitsu;
            _activeMonsterSo.mochi_kin = 0;
            if (_activeMonsterSo.item != null)
            {
                for (int i = 0; i < _activeMonsterSo.item.Length; i++)
                    _activeMonsterSo.item[i] = 0;
            }

            var srcParty = (sourceBattleSo.monster_party != null && sourceBattleSo.monster_party.Length > 0)
                ? sourceBattleSo.monster_party[0]
                : null;
            _activePartySo = srcParty != null
                ? UnityEngine.Object.Instantiate(srcParty)
                : ScriptableObject.CreateInstance<GSD1::MONSTER_PARTY_DATA_SO>();
            _activePartySo.monster_kazu = 1;
            _activePartySo.party_flg = ColosseumPartyFlag;
            _activePartySo.item_no = 0;
            var codes = new Il2CppStructArray<byte>(8);
            codes[0] = 1; // 1-based index into our single-element monster_data array
            _activePartySo.monster_code = codes;

            var mArr = new Il2CppReferenceArray<GSD1::MONSTER_DATA_SO>(1);
            mArr[0] = _activeMonsterSo;
            _activeBattleSo.monster_data = mArr;

            var pArr = new Il2CppReferenceArray<GSD1::MONSTER_PARTY_DATA_SO>(1);
            pArr[0] = _activePartySo;
            _activeBattleSo.monster_party = pArr;

            // Populate game_work.battle_data (required by BattleChapter.<Start>d__35.MoveNext!)
            var gameWork = gw.game_work;
            var bd = new GSD1::BATTLE_DATA();
            bd.kakuritsu = 0;
            bd.hosuu = 0;
            bd.battle_ground = _activeBattleSo;
            gameWork.battle_data = bd;

            // If we loaded a different village to borrow its enemy, restore Toran Castle HQ into village_manager
            // BEFORE entering BattleChapter so Village_c.map_init finds HQ cleanly when the battle ends!
            if (!_loadingIsField && (_loadingArea != _snapAreaNo || _loadingVillage != _snapVilNo) && PkCoreMainLoop.Instance != null)
            {
                _restoringHqVillage = true;
                _loadStartTime = Time.unscaledTime;
                var restoreCor = gw.village_manager.VilDataLoadAsync(_snapAreaNo, _snapVilNo);
                PkCoreMainLoop.Instance.StartCoroutine(restoreCor);
                return;
            }

            EnterBattleChapterNow(op);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1 Colosseum] PollAndFinishBattleAssetLoad failed: {ex}");
            AbortAndRestore();
        }
    }

    private static void PollAndFinishHqRestoreBeforeBattle()
    {
        try
        {
            var gw = GSD1::OldSrcBase.global_work;
            if (gw == null)
            {
                AbortAndRestore();
                return;
            }

            bool timedOut = (Time.unscaledTime - _loadStartTime) > 10f;
            if (!gw.village_manager.IsVilDataLoadAsyncEnd() && !timedOut)
                return;

            _restoringHqVillage = false;
            EnterBattleChapterNow(GetCurrentEnemy());
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1 Colosseum] PollAndFinishHqRestoreBeforeBattle failed: {ex}");
            AbortAndRestore();
        }
    }

    private static void EnterBattleChapterNow(ColosseumEnemy op)
    {
        var gw = GSD1::OldSrcBase.global_work;
        if (gw?.game_work != null)
            gw.game_work.nextgame_step_no = (int)GSD1::ChapterManager.ChapterType.Field;

        _inBattle = true;
        Plugin.Log.LogInfo($"[S1 Colosseum] Launching BattleChapter for {op.Name} (Lv={op.Level}, HP={op.Hp}, scene='{_activeBattleSo?.hd_scene_name}').");

        var cm = GSD1::ChapterManager.GR1Instance;
        if (cm == null)
        {
            Plugin.Log.LogError("[S1 Colosseum] ChapterManager.GR1Instance is null; aborting.");
            AbortAndRestore();
            return;
        }
        cm.CheckNextChapter((int)GSD1::ChapterManager.ChapterType.Battle);
    }

    private static void HandlePostBattleReturn()
    {
        var gameWork = GSD1::OldSrcBase.global_work?.game_work;
        if (gameWork == null)
        {
            AbortAndRestore();
            return;
        }

        if (!_lastBattleWon)
        {
            RestoreFullParty(gameWork);
            _inSession = false;
            ShowMessage("Defeat", "\"You still need more training!\"");
            return;
        }

        var roster = RankRosters[_currentRank];
        _currentFight++;

        if (_currentFight < roster.Length)
        {
            // More fights left in this Rank
            _uiState = UiState.BetweenRounds;
            _cursor = 0;
            _optionCount = 1;
            RefreshUi();
            return;
        }

        // Rank cleared! Roll 50/50 prize (authentic Saturn frame_counter % 2)
        var prize = RankPrizes[_currentRank];
        bool pickB = (Time.frameCount & 1) != 0;
        _rolledPrizeId = pickB ? prize.ItemIdB : prize.ItemIdA;
        _rolledPrizeName = pickB ? prize.NameB : prize.NameA;

        if (_currentRank == RankRosters.Length - 1)
        {
            // Rank 6 cleared — Champion!
            _uiState = UiState.FinalVictory;
            _cursor = 0;
            _optionCount = 1;
            RefreshUi();
        }
        else
        {
            _uiState = UiState.RankCleared;
            _cursor = 1; // Default to advancing to the next Rank so Confirm doesn't accidentally end a gauntlet
            _optionCount = 2;
            RefreshUi();
        }
    }

    // -----------------------------------------------------------------------
    // 5. Party Snapshot / Restore & Prize Delivery
    // -----------------------------------------------------------------------

    private static void SnapshotParty(GSD1::GAME_WORK gameWork)
    {
        var pd = gameWork.party_data;
        _snapPlayerKazu = pd.player_kazu;
        for (int i = 0; i < 6; i++)
        {
            _snapCharaCode[i] = pd.chara_code[i];
            _snapNarabi[i] = pd.narabi[i];
        }
        _snapAreaNo = pd.area_no;
        _snapVilNo = pd.vil_no;
        _snapMapNo = pd.map_no;
        _snapX = pd.x;
        _snapY = pd.y;
        _snapPrevStep = gameWork.prevgame_step_no;
        _hasSnapshot = true;
    }

    private static void RestorePartyLocationOnly(GSD1::GAME_WORK gameWork)
    {
        if (!_hasSnapshot || gameWork?.party_data == null)
            return;
        var pd = gameWork.party_data;
        pd.area_no = _snapAreaNo;
        pd.vil_no = _snapVilNo;
        pd.map_no = _snapMapNo;
        pd.x = _snapX;
        pd.y = _snapY;
    }

    private static void RestoreFullParty(GSD1::GAME_WORK gameWork)
    {
        if (!_hasSnapshot || gameWork?.party_data == null)
            return;
        var pd = gameWork.party_data;
        pd.player_kazu = _snapPlayerKazu;
        for (int i = 0; i < 6; i++)
        {
            pd.chara_code[i] = _snapCharaCode[i];
            pd.narabi[i] = _snapNarabi[i];
        }
        RestorePartyLocationOnly(gameWork);
        _hasSnapshot = false;
    }

    private static void ReviveChallengerIfKo(GSD1::GAME_WORK gameWork)
    {
        var pb = FindPlayerBase(gameWork, _challengerCharaId);
        if (pb != null && pb.hp == 0)
        {
            pb.hp = 1;
            pb.status = 0;
        }
    }

    private static void AbortAndRestore()
    {
        var gameWork = GSD1::OldSrcBase.global_work?.game_work;
        if (gameWork != null)
            RestoreFullParty(gameWork);
        _inSession = false;
        _inBattle = false;
        _loadingBattleAsset = false;
        _restoringHqVillage = false;
        _pendingBattleReturn = false;
        CloseUi();
    }

    /// <summary>
    /// Adds item to challenger's personal bag (up to 9 slots); if full, deposits directly into
    /// Rock's Warehouse (shiro_data.azukari_kantei[itemId][0]++), matching Saturn TOGI.BIN.
    /// Returns true if deposited into Castle Storage.
    /// </summary>
    private static bool AwardPrizeItem(GSD1::GAME_WORK gameWork, short charaId, ushort itemId)
    {
        var pb = FindPlayerBase(gameWork, charaId);
        if (pb != null && pb.item != null && pb.item_kazu < 9 && pb.item_kazu < pb.item.Length)
        {
            int slot = pb.item_kazu;
            var entry = pb.item[slot];
            if (entry != null)
            {
                entry.item_id = itemId;
                entry.soubi = 0;
                entry.data = 0;
                pb.item_kazu = (byte)(slot + 1);
                Plugin.Log.LogInfo($"[S1 Colosseum] Awarded item {itemId} to {GetCharacterDisplayName(gameWork, charaId)} slot {slot}.");
                return false;
            }
        }

        // Personal inventory full -> Rock's Warehouse (azukari_kantei[itemId][0])
        var kantei = gameWork?.shiro_data?.azukari_kantei;
        if (kantei != null && itemId < kantei.Length && kantei[itemId] != null && kantei[itemId].Length > 0)
        {
            byte cur = kantei[itemId][0];
            if (cur < 99)
                kantei[itemId][0] = (byte)(cur + 1);
            Plugin.Log.LogInfo($"[S1 Colosseum] Bag full — deposited item {itemId} into Rock's Warehouse (qty={kantei[itemId][0]}).");
            return true;
        }
        return false;
    }

    private static GSD1::PLAYER_BASE FindPlayerBase(GSD1::GAME_WORK gameWork, short charaId)
    {
        var arr = gameWork?.player_base;
        if (arr == null) return null;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != null && arr[i].chara_no == charaId)
                return arr[i];
        }
        return null;
    }

    private static string GetCharacterDisplayName(GSD1::GAME_WORK gameWork, short charaId)
    {
        if (charaId == 8 && !string.IsNullOrEmpty(gameWork?.playerName))
            return gameWork.playerName;
        var enumName = Enum.GetName(typeof(GSD1::CHARACTER_ID), charaId);
        return !string.IsNullOrEmpty(enumName) ? enumName.Replace("FP_", "") : $"Chara #{charaId}";
    }

    // -----------------------------------------------------------------------
    // 6. Lightweight uGUI Colosseum Window
    // -----------------------------------------------------------------------

    private static void ShowMessage(string title, string body)
    {
        _messageTitle = title;
        _messageBody = body;
        _uiState = UiState.MessageOnly;
        _cursor = 0;
        _optionCount = 1;
        RefreshUi();
    }

    private static void CloseUi()
    {
        if (_uiState != UiState.None)
            _padBlockTimer = 0.25f;
        _uiState = UiState.None;
        if (_canvasGo != null)
            _canvasGo.SetActive(false);
    }

    private static void RefreshUi()
    {
        EnsureUi();
        _canvasGo.SetActive(true);

        var gameWork = GSD1::OldSrcBase.global_work?.game_work;
        int potch = gameWork?.party_data?.mochi_kin ?? 0;

        switch (_uiState)
        {
            case UiState.MainMenu:
                _titleText.text = $"Eikei's Colosseum  |  Potch: {potch:N0}";
                _bodyText.text = "\"This is the Colosseum — built to test your true strength.\nIs there anyone fearless enough to step into the arena?\"";
                _optionsText.text = FormatOptions(new[]
                {
                    "Choose a Challenger (Entry Fee: 5,000 Potch)",
                    "Hear the Rules",
                    "Leave"
                });
                break;

            case UiState.Rules:
                _titleText.text = "Colosseum Rules (Sega Saturn Authentic)";
                _bodyText.text =
                    "- Choose 1 character from your active party. Entry fee is 5,000 Potch.\n" +
                    "- Fight consecutive 1-on-1 battles across Ranks 1 to 6 (5 / 5 / 5 / 5 / 3 / 2 fights).\n" +
                    "- No fleeing, no Potch earned, no item drops, and NO healing between fights.\n" +
                    "- After clearing Ranks 1-5, choose to claim that Rank's prize and exit, OR forfeit it to climb higher.\n" +
                    "- Rank 6 (Final Rank) awards Darkness Rune or Silver Armor (50/50) once unlocked late-game.";
                _optionsText.text = FormatOptions(new[] { "Back" });
                break;

            case UiState.SelectChallenger:
            {
                _titleText.text = $"Choose Your Solo Challenger  |  Potch: {potch:N0}";
                _bodyText.text = "\"Who will step into the arena?\"";
                var list = new List<string>();
                int count = gameWork?.party_data?.player_kazu ?? 0;
                for (int i = 0; i < count; i++)
                {
                    short cid = gameWork.party_data.chara_code[i];
                    var pb = FindPlayerBase(gameWork, cid);
                    string cname = GetCharacterDisplayName(gameWork, cid);
                    string stats = pb != null ? $"Lv.{pb.level}  HP {pb.hp}/{pb.max_hp}" : "";
                    list.Add($"{cname,-14}  {stats}");
                }
                _optionsText.text = FormatOptions(list.ToArray());
                break;
            }

            case UiState.ConfirmChallenger:
                _titleText.text = "Confirm Entry (5,000 Potch)";
                _bodyText.text = $"\"{_challengerName} will fight alone. Are you prepared?\"";
                _optionsText.text = FormatOptions(new[] { "I am ready!", "Choose someone else" });
                break;

            case UiState.BetweenRounds:
            {
                var roster = RankRosters[_currentRank];
                var nextOp = roster[_currentFight];
                string line;
                if (_currentRank == 5 && _currentFight == 0)
                    line = "\"At last, the Final Rank! Whatever happens to you, I won't hear a single complaint!\"";
                else if (_currentRank == 5 && _currentFight == roster.Length - 1)
                    line = "\"Only one battle left. Here comes the final enemy. Brace yourself!!\"";
                else if (_currentFight == roster.Length - 1)
                    line = "\"Win this one and you'll earn a prize!\"";
                else
                    line = "\"Keep it up! Next opponent!\"";

                var pb = FindPlayerBase(gameWork, _challengerCharaId);
                string hpStr = pb != null ? $"  |  {_challengerName} HP: {pb.hp}/{pb.max_hp}" : "";
                _titleText.text = $"Rank {_currentRank + 1} — Fight {_currentFight + 1}/{roster.Length}{hpStr}";
                _bodyText.text = $"{line}\n\nNext Opponent: {nextOp.Name} (Lv.{nextOp.Level}, HP {nextOp.Hp})";
                _optionsText.text = FormatOptions(new[] { "Begin Battle!" });
                break;
            }

            case UiState.RankCleared:
                _titleText.text = $"Rank {_currentRank + 1} Cleared!";
                _bodyText.text =
                    $"\"Well fought! You survived Rank {_currentRank + 1} alone!\n" +
                    $"Your prize this time is:  [ {_rolledPrizeName} ] .\n\nWhat will you do?\"";
                _optionsText.text = FormatOptions(new[]
                {
                    $"Claim {_rolledPrizeName} and exit",
                    $"Forfeit prize and advance to Rank {_currentRank + 2}"
                });
                break;

            case UiState.Rank6Blocked:
                _titleText.text = "Final Rank Locked";
                _bodyText.text =
                    "\"Now for the Final Rank... or so I'd like to say.\n" +
                    "Unfortunately, it's still too much for you right now.\n" +
                    "Go gain more real battle experience outside and challenge me again.\n" +
                    $"For now, take your Rank 5 prize:  [ {_rolledPrizeName} ] .\"";
                _optionsText.text = FormatOptions(new[] { $"Claim {_rolledPrizeName}" });
                break;

            case UiState.FinalVictory:
                _titleText.text = "Final Rank Conquered!";
                _bodyText.text =
                    "\"You triumphed through a long and grueling battle!\n" +
                    "You will be a reliable pillar for the Liberation Army.\n" +
                    "Never forget: pride invites defeat. Never underestimate a fight.\n" +
                    $"Now, I grant you one of the hidden rewards:  [ {_rolledPrizeName} ] !\"";
                _optionsText.text = FormatOptions(new[] { $"Claim {_rolledPrizeName}" });
                break;

            case UiState.MessageOnly:
                _titleText.text = _messageTitle;
                _bodyText.text = _messageBody;
                _optionsText.text = FormatOptions(new[] { "OK" });
                break;
        }

        _footerText.text = "Up/Down: Select   |   Enter / A: Confirm   |   Esc / B: Back";
    }

    private static string FormatOptions(string[] opts)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < opts.Length; i++)
        {
            if (i > 0) sb.Append('\n');
            if (i == _cursor)
                sb.Append($"<color=#FFD766>> {opts[i]}</color>");
            else
                sb.Append($"  {opts[i]}");
        }
        return sb.ToString();
    }

    private static void EnsureUi()
    {
        if (_canvasGo != null)
            return;

        _canvasGo = new GameObject("PKCore_S1ColosseumUI");
        UnityEngine.Object.DontDestroyOnLoad(_canvasGo);

        var canvas = _canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 25000;

        var scaler = _canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        // Semi-transparent backdrop
        var dimGo = new GameObject("Backdrop");
        dimGo.transform.SetParent(_canvasGo.transform, false);
        var dimImg = dimGo.AddComponent<Image>();
        dimImg.color = new Color(0f, 0f, 0f, 0.55f);
        var dimRt = dimGo.GetComponent<RectTransform>();
        dimRt.anchorMin = Vector2.zero;
        dimRt.anchorMax = Vector2.one;
        dimRt.offsetMin = Vector2.zero;
        dimRt.offsetMax = Vector2.zero;

        // Main panel
        var panelGo = new GameObject("Panel");
        panelGo.transform.SetParent(_canvasGo.transform, false);
        var panelImg = panelGo.AddComponent<Image>();
        panelImg.color = new Color(0.06f, 0.09f, 0.18f, 0.94f);
        var panelRt = panelGo.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0.5f, 0.5f);
        panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(1060f, 620f);

        _titleText = CreateLabel(panelGo.transform, "Title", new Vector2(0f, 245f), new Vector2(980f, 64f), 34f, FontStyles.Bold, new Color(1f, 0.86f, 0.42f));
        _bodyText = CreateLabel(panelGo.transform, "Body", new Vector2(0f, 80f), new Vector2(980f, 220f), 25f, FontStyles.Normal, Color.white);
        _optionsText = CreateLabel(panelGo.transform, "Options", new Vector2(0f, -135f), new Vector2(980f, 210f), 27f, FontStyles.Bold, new Color(0.92f, 0.95f, 1f));
        _footerText = CreateLabel(panelGo.transform, "Footer", new Vector2(0f, -270f), new Vector2(980f, 40f), 20f, FontStyles.Normal, new Color(0.7f, 0.76f, 0.88f));
    }

    private static TextMeshProUGUI CreateLabel(Transform parent, string name, Vector2 pos, Vector2 size, float fontSize, FontStyles style, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.TopLeft;
        tmp.enableWordWrapping = true;
        return tmp;
    }
}
