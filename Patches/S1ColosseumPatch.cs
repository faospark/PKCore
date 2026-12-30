extern alias GSD1;

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Share.UI.Window;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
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
    private const string UnifiedArenaSceneName = "battle020"; // Pannu Yakuta stone hall + HD Saturn floor overlay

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
            new ColosseumEnemy("Zombie Dragon", false, 1, 24, "vb5g", 30, 3700, 60, 2700, 450, 100, 100,  65, 800,  40, 1,0,0,0,0,1, 0x4005),
            new ColosseumEnemy("Crystal Core",  false, 5,  1, "vf2",  60, 5000, 70, 5000, 350,  70, 170,  65, 325,  80, 2,1,1,2,2,3, 0x4000),
        },
    };

    private enum UiState
    {
        None,
        IntroPrompt,
        MainMenu,
        SelectChallenger,
        ConfirmChallenger,
        RankCleared,
        MessageSequence,
    }

    private readonly struct DialogPage
    {
        public readonly string Speaker;
        public readonly bool ShowEikeiFace;
        public readonly string Text;

        public DialogPage(string speaker, bool showEikeiFace, string text)
        {
            Speaker = speaker;
            ShowEikeiFace = showEikeiFace;
            Text = text;
        }
    }

    private static readonly string[] RulesPages =
    {
        // [0008..0016] Authentic Saturn TOGI.BIN rules explanation
        "First, choose just one member from your party who wishes to test their strength.",
        "The entry fee is 5,000 Potch.\nThink of it as helping with the upkeep of this place.",
        "All you have to do is defeat the summoned monsters, one by one.",
        "Once they take a certain amount of damage, they will return to their own world.",
        "Win one-on-one matches in succession, and you'll earn a prize based on how many victories you achieve.",
        "At each milestone, I will call out to you.\nThat's when you must choose: take the prize offered and leave, or press on for even greater heights.",
        "Falling in battle is, of course, defeat.\nFurthermore, fleeing is not permitted.\nIf you lack confidence, don't push yourself — bowing out early is the wiser choice.",
        "Also, you cannot earn Potch from battles in this Colosseum, nor do we provide any aftercare such as healing wounds or restoring magic.",
        "Healing yourself during battle is permitted, though you must cover all expenses out of your own pocket.\nThat is all.",
    };

    private static readonly string[] BetweenRoundTaunts =
    {
        // [0032..0034]
        "Keep it up!",
        "Can you win this next one?",
        "Next!",
    };

    // Eikei talk-event detection (same pattern as S1ApplePartySwitchPatch)
    private static bool _isManualTalkEvent;
    private static bool _eikeiSpoke;
    private static bool _otherCharacterSpoke;
    private static Sprite _lastTalkFaceSprite;
    private static Sprite _eikeiFaceSprite;

    // Active Colosseum session state
    private static UiState _uiState = UiState.None;
    private static int _cursor;
    private static string[] _currentChoices = Array.Empty<string>();
    private static string _currentSpeaker = "";
    private static bool _currentShowFace;
    private static string _currentBody = "";
    private static bool _showPotchBox;
    private static bool _showBackdrop;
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

    // Dialogue page sequence state
    private static readonly Queue<DialogPage> _messageQueue = new();
    private static Action _afterMessageAction;
    private static short[] _challengerSlotIds = Array.Empty<short>();

    // Keep managed roots to cloned battle ScriptableObjects during active fight
    private static GSD1::VIL_BATTLE_SO _activeBattleSo;
    private static GSD1::MONSTER_DATA_SO _activeMonsterSo;
    private static GSD1::MONSTER_PARTY_DATA_SO _activePartySo;

    // Unified 3D HD Colosseum floor overlay
    private static Texture2D _hdFloorTex;
    private static Texture2D _hdOuterTileTex;
    private static bool _hdFloorTexAttempted;
    private static GameObject _arenaFloorGo;
    private static bool _arenaFloorSpawned;

    // Native-styled Colosseum uGUI overlay + HD Gateway Backdrop (all on one ScreenSpaceOverlay Canvas)
    private static Texture2D _hdBackdropTex;
    private static bool _hdBackdropTexAttempted;
    private static GameObject _canvasGo;
    private static RawImage _backdropImage;
    private static GameObject _potchPanelGo;
    private static TextMeshProUGUI _potchText;
    private static GameObject _choicePanelGo;
    private static RectTransform _choicePanelRt;
    private static TextMeshProUGUI _choiceText;
    private static Image _portraitImage;
    private static GameObject _portraitSlotGo;
    private static TextMeshProUGUI _speakerText;
    private static TextMeshProUGUI _bodyText;
    private static GameObject _nextArrowGo;

    private static int _currentRank;  // 0..5 (Rank 1..6)
    private static int _currentFight; // 0..N-1
    private static short _challengerCharaId;
    private static string _challengerName = "";
    private static ushort _rolledPrizeId;
    private static string _rolledPrizeName = "";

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

    private static bool IsEnabled => GameDetection.IsGSD1() && Plugin.Config?.EnableS1Colosseum?.Value == true;

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(EikeiChkMapEventPatch));
        harmony.PatchAll(typeof(EikeiFaceMatterChkPatch));
        harmony.PatchAll(typeof(EikeiFaceCapturePatch));
        harmony.PatchAll(typeof(EikeiEventRoopPatch));
        harmony.PatchAll(typeof(ColosseumPadBlockPatch));
        harmony.PatchAll(typeof(ColosseumBattleEndingPatch));
        harmony.PatchAll(typeof(ColosseumCheckNextChapterPatch));
        harmony.PatchAll(typeof(ColosseumCrystalCoreOpdPatch));
        harmony.PatchAll(typeof(ColosseumHellhoundOpdPatch));
    }

    private static void ResetTalkState()
    {
        _isManualTalkEvent = false;
        _eikeiSpoke = false;
        _otherCharacterSpoke = false;
        _lastTalkFaceSprite = null;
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

    [HarmonyPatch(typeof(UIMessageWindow), nameof(UIMessageWindow.SetCharacterFace))]
    internal static class EikeiFaceCapturePatch
    {
        [HarmonyPostfix]
        public static void Postfix(Sprite sprite)
        {
            if (sprite == null)
                return;

            bool isEikeiSprite = sprite.name != null &&
                sprite.name.IndexOf("fp_gsd1_054", StringComparison.OrdinalIgnoreCase) >= 0;

            if ((isEikeiSprite || (_isManualTalkEvent && _eikeiSpoke)) && _eikeiFaceSprite == null)
                _eikeiFaceSprite = ClonePersistentSprite(sprite);

            if (_isManualTalkEvent)
                _lastTalkFaceSprite = sprite;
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
                if (shouldOpen && _lastTalkFaceSprite != null && _eikeiFaceSprite == null)
                    _eikeiFaceSprite = ClonePersistentSprite(_lastTalkFaceSprite);
                if (shouldOpen && _eikeiFaceSprite == null)
                    _eikeiFaceSprite = ResolveEikeiPortrait();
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

                StartColosseumIntro();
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
                CleanupArenaFloor();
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

    [HarmonyPatch(typeof(GSD1::mf_cry_c), "get_mp_cry")]
    internal static class ColosseumCrystalCoreOpdPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(int num, ref OPD_DATA __result)
        {
            if (!_inSession || !_inBattle || _activeBattleSo?.monster_data == null)
                return true;
            if (num >= 0 && num < _activeBattleSo.monster_data.Length)
            {
                __result = _activeBattleSo.monster_data[num]?.opd_data;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(GSD1::mf_kel_c), "get_mp_kel")]
    internal static class ColosseumHellhoundOpdPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(ref OPD_DATA __result)
        {
            if (!_inSession || !_inBattle || _activeMonsterSo == null)
                return true;
            __result = _activeMonsterSo.opd_data;
            return false;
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

        // Spawn HD Saturn Colosseum floor decal once the unified 3D arena scene is loaded
        if (_inBattle && !_arenaFloorSpawned && Plugin.Config?.S1ColosseumUnifiedArena?.Value != false)
        {
            TrySpawnArenaFloorOverlay();
        }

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
        if (move != 0 && _currentChoices.Length > 1)
        {
            _cursor = (_cursor + move + _currentChoices.Length) % _currentChoices.Length;
            _inputCooldown = 0.15f;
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
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.zKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame))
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
    // 4. Colosseum Dialogue & Choice State Machine (Saturn TOGI.BIN Flow)
    // -----------------------------------------------------------------------

    private static void StartColosseumIntro()
    {
        // Right after Eikei's vanilla HQ line finishes, go straight into the Colosseum
        // with the HD Gateway backdrop visible: TOGI [0001] -> [0002..0004]
        _inputCooldown = 0.25f;
        _showPotchBox = false;
        _showBackdrop = true;
        ShowEikeiSequence(
            new[]
            {
                "This is the Colosseum — an arena built to put your strength to the test.",
            },
            OpenIntroPrompt);
    }

    private static void OpenIntroPrompt()
    {
        _showPotchBox = false;
        _showBackdrop = true;
        // TOGI [0002..0004]
        OpenChoiceScreen(
            "Eikei",
            true,
            "Is there anyone fearless enough to test their might?",
            new[] { "Yes", "No" },
            UiState.IntroPrompt,
            defaultCursor: 0);
    }

    private static void OpenMainMenu()
    {
        _showPotchBox = true;
        _showBackdrop = true;
        // TOGI [0031] + [0000] Potch + [0005..0007]
        OpenChoiceScreen(
            "Eikei",
            true,
            "How will you proceed?",
            new[]
            {
                "Choose a challenger.",
                "Hear the rules.",
                "Never mind.",
            },
            UiState.MainMenu,
            defaultCursor: 0);
    }

    private static void OpenChallengerSelection(GSD1::GAME_WORK gameWork)
    {
        _showPotchBox = true;
        int count = Math.Clamp((int)(gameWork?.party_data?.player_kazu ?? 0), 0, 6);
        _challengerSlotIds = new short[count];
        var choices = new string[count + 1];

        for (int i = 0; i < count; i++)
        {
            short cid = gameWork.party_data.chara_code[i];
            _challengerSlotIds[i] = cid;
            var pb = FindPlayerBase(gameWork, cid);
            string cname = GetCharacterDisplayName(gameWork, cid);
            string stats = pb != null ? $"  (Lv.{pb.level}  HP {pb.hp}/{pb.max_hp})" : "";
            choices[i] = $"{cname}{stats}";
        }
        choices[count] = "Back";

        // TOGI [0017]
        OpenChoiceScreen(
            "Eikei",
            true,
            "Now then, who shall enter?",
            choices,
            UiState.SelectChallenger,
            defaultCursor: 0);
    }

    private static void OpenBetweenRounds()
    {
        _showPotchBox = false;
        _showBackdrop = true;
        var gameWork = GSD1::OldSrcBase.global_work?.game_work;
        var roster = RankRosters[_currentRank];
        var nextOp = roster[_currentFight];

        string line;
        if (_currentRank == 5 && _currentFight == 0)
            line = "At last, you challenge the Final Rank.\nWhatever happens to you, I won't hear a single complaint!"; // [0039]
        else if (_currentRank == 5 && _currentFight == roster.Length - 1)
            line = "Only one battle remains.\nHere comes the final enemy. Brace yourself!!"; // [0040]
        else if (_currentFight == roster.Length - 1)
            line = "Win this one and you'll earn a prize!"; // [0035]
        else
            line = BetweenRoundTaunts[(_currentRank + _currentFight) % BetweenRoundTaunts.Length]; // [0032..0034]

        var pb = FindPlayerBase(gameWork, _challengerCharaId);
        string status = pb != null
            ? $"\n<color=#FFE680>[Rank {_currentRank + 1} — Fight {_currentFight + 1}/{roster.Length}: {nextOp.Name}  |  {_challengerName} HP {pb.hp}/{pb.max_hp}]</color>"
            : $"\n<color=#FFE680>[Rank {_currentRank + 1} — Fight {_currentFight + 1}/{roster.Length}: {nextOp.Name}]</color>";

        ShowEikeiSequence(new[] { line + status }, LaunchNextColosseumBattle);
    }

    private static void OpenRankCleared()
    {
        _showPotchBox = false;
        _showBackdrop = true;
        // TOGI [0022..0024] — default (top) option advances to next Rank per user request
        OpenChoiceScreen(
            "Eikei",
            true,
            $"Well done fighting through Rank {_currentRank + 1} all alone!\nYour prize this time is <color=#FFE680>{_rolledPrizeName}</color>.",
            new[]
            {
                $"Forfeit it and aim even higher (Rank {_currentRank + 2}).",
                $"Take {_rolledPrizeName} and leave.",
            },
            UiState.RankCleared,
            defaultCursor: 0);
    }

    private static void OpenRank6Blocked(GSD1::GAME_WORK gameWork)
    {
        _showPotchBox = false;
        // TOGI [0037] (3 pages) -> award Rank 5 prize
        ShowEikeiSequence(
            new[]
            {
                "At last, you challenge the Final Rank...",
                "...or so I'd like to say, but unfortunately, it's still beyond you right now.\nGo out into the world, gain more real battle experience, and challenge me again.",
                "For now, I'll hand over the prize you've earned so far.",
            },
            () => DeliverPrizeAndExit(gameWork));
    }

    private static void OpenFinalVictory(GSD1::GAME_WORK gameWork)
    {
        _showPotchBox = false;
        _showBackdrop = true;
        // TOGI [0038] (3 pages) -> award Rank 6 hidden prize
        ShowEikeiSequence(
            new[]
            {
                "You have triumphed through a long and grueling battle!\nYou will be a reliable pillar for the Liberation Army.",
                "However, never forget: the true battle still lies ahead.\nDefeat always walks beside the proud. Never underestimate a fight.",
                "Now, I grant you one of the hidden rewards.",
            },
            () => DeliverPrizeAndExit(gameWork));
    }

    private static void DeliverPrizeAndExit(GSD1::GAME_WORK gameWork)
    {
        _showPotchBox = false;
        bool sentToStorage = AwardPrizeItem(gameWork, _challengerCharaId, _rolledPrizeId);
        RestoreFullParty(gameWork);
        _inSession = false;

        var pages = new List<DialogPage>
        {
            // TOGI [0025]
            new("", false, $"Obtained <color=#FFE680>{_rolledPrizeName}</color>."),
        };

        if (sentToStorage)
        {
            // TOGI [0030]
            pages.Add(new DialogPage("Eikei", true,
                "Looks like you can't carry any more items.\nI'll send it to the Warehouse for you."));
        }

        // TOGI [0026]
        pages.Add(new DialogPage("Eikei", true,
            "Keep training and strive for even greater heights.\nThe gates are always open to you."));

        ShowPageSequence(pages, CloseUi);
    }

    private static void HandleConfirm()
    {
        var gameWork = GSD1::OldSrcBase.global_work?.game_work;

        switch (_uiState)
        {
            case UiState.MessageSequence:
                AdvanceMessageSequence();
                break;

            case UiState.IntroPrompt:
                if (_cursor == 0)
                {
                    OpenMainMenu();
                }
                else
                {
                    // TOGI [0028]
                    ShowEikeiSequence(
                        new[] { "Quitting already?\nThere's no need to force yourself." },
                        CloseUi);
                }
                break;

            case UiState.MainMenu:
                if (gameWork == null)
                {
                    AbortAndRestore();
                    return;
                }
                if (_cursor == 0)
                {
                    if (gameWork.party_data.mochi_kin < EntryFeePotch)
                    {
                        // TOGI [0029]
                        ShowEikeiSequence(
                            new[]
                            {
                                "What's this? You don't have enough Potch.\nAnyone who can't even earn the 5,000 Potch entry fee has no business standing in this Colosseum.",
                            },
                            OpenMainMenu);
                        return;
                    }
                    OpenChallengerSelection(gameWork);
                }
                else if (_cursor == 1)
                {
                    _showPotchBox = false;
                    ShowEikeiSequence(RulesPages, OpenMainMenu);
                }
                else
                {
                    _showPotchBox = false;
                    // TOGI [0028]
                    ShowEikeiSequence(
                        new[] { "Quitting already?\nThere's no need to force yourself." },
                        CloseUi);
                }
                break;

            case UiState.SelectChallenger:
                if (gameWork == null)
                {
                    AbortAndRestore();
                    return;
                }
                if (_cursor < 0 || _cursor >= _challengerSlotIds.Length)
                {
                    OpenMainMenu();
                    return;
                }
                _challengerCharaId = _challengerSlotIds[_cursor];
                _challengerName = GetCharacterDisplayName(gameWork, _challengerCharaId);

                // TOGI [0018..0020]
                OpenChoiceScreen(
                    "Eikei",
                    true,
                    $"So {_challengerName} will fight alone. Are you sure?  (Entry Fee: 5,000 Potch)",
                    new[] { "I am ready.", "No, wait." },
                    UiState.ConfirmChallenger,
                    defaultCursor: 0);
                break;

            case UiState.ConfirmChallenger:
                if (gameWork == null)
                {
                    AbortAndRestore();
                    return;
                }
                if (_cursor == 0)
                {
                    _showPotchBox = false;
                    // TOGI [0021]
                    ShowEikeiSequence(
                        new[] { "Then fight to your heart's content!!" },
                        () => StartColosseumGauntlet(gameWork));
                }
                else
                {
                    OpenChallengerSelection(gameWork);
                }
                break;

            case UiState.RankCleared:
                if (gameWork == null)
                {
                    AbortAndRestore();
                    return;
                }
                if (_cursor == 0)
                {
                    // Choice 0 (default): Forfeit prize & advance to next rank
                    if (_currentRank == 4) // Rank 5 -> Rank 6 story gate check
                    {
                        bool gateOpen = gameWork.tmpEventFlagS != null
                            && gameWork.tmpEventFlagS.Length > Rank6GateFlagIndex
                            && (gameWork.tmpEventFlagS[Rank6GateFlagIndex] & Rank6GateFlagMask) != 0;

                        if (!gateOpen)
                        {
                            OpenRank6Blocked(gameWork);
                            return;
                        }
                    }

                    _currentRank++;
                    _currentFight = 0;
                    OpenBetweenRounds();
                }
                else
                {
                    // Choice 1: Claim prize & exit
                    DeliverPrizeAndExit(gameWork);
                }
                break;
        }
    }

    private static void HandleCancel()
    {
        var gameWork = GSD1::OldSrcBase.global_work?.game_work;
        switch (_uiState)
        {
            case UiState.MessageSequence:
                AdvanceMessageSequence();
                break;
            case UiState.IntroPrompt:
            case UiState.MainMenu:
                _showPotchBox = false;
                ShowEikeiSequence(
                    new[] { "Quitting already?\nThere's no need to force yourself." },
                    CloseUi);
                break;
            case UiState.SelectChallenger:
                OpenMainMenu();
                break;
            case UiState.ConfirmChallenger:
                if (gameWork != null) OpenChallengerSelection(gameWork);
                else OpenMainMenu();
                break;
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

            // Clone VIL_BATTLE_SO and ALL MONSTER_DATA_SO entries (preserving full array length so multi-form
            // bosses like Crystal Core's mf_cry_c.cry_henkei_func / InitUde never hit IndexOutOfRangeException!)
            var matchedMon = sourceBattleSo.monster_data[targetMonsterIdx];
            Plugin.Log.LogInfo($"[S1 Colosseum] Matched {op.Name} -> SO[{targetMonsterIdx}] id='{matchedMon?.id}' nameId={matchedMon?.monster_name ?? -1} (vanilla Lv={matchedMon?.level}, HP={matchedMon?.hp}, totalSO={sourceBattleSo.monster_data.Length}).");
            _activeBattleSo = UnityEngine.Object.Instantiate(sourceBattleSo);

            int monCount = sourceBattleSo.monster_data.Length;
            var mArr = new Il2CppReferenceArray<GSD1::MONSTER_DATA_SO>(monCount);
            for (int mi = 0; mi < monCount; mi++)
            {
                var srcM = sourceBattleSo.monster_data[mi];
                if (srcM == null) continue;
                var cloned = UnityEngine.Object.Instantiate(srcM);
                cloned.mochi_kin = 0;
                if (cloned.item != null)
                {
                    for (int k = 0; k < cloned.item.Length; k++)
                        cloned.item[k] = 0;
                }
                if (mi == targetMonsterIdx)
                {
                    cloned.level = op.Level;
                    cloned.hp = op.Hp;
                    if (cloned.noryoku != null && cloned.noryoku.Length >= 6)
                    {
                        for (int i = 0; i < 6; i++)
                            cloned.noryoku[i] = op.Noryoku[i];
                    }
                    if (cloned.aisyo != null && cloned.aisyo.Length >= 6)
                    {
                        for (int i = 0; i < 6; i++)
                            cloned.aisyo[i] = op.Aisyo[i];
                    }
                    cloned.seishitsu_flg = op.Seishitsu;
                    _activeMonsterSo = cloned;
                }
                mArr[mi] = cloned;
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
            codes[0] = (byte)(targetMonsterIdx + 1); // 1-based index into full monster_data array
            _activePartySo.monster_code = codes;

            _activeBattleSo.monster_data = mArr;

            var pArr = new Il2CppReferenceArray<GSD1::MONSTER_PARTY_DATA_SO>(1);
            pArr[0] = _activePartySo;
            _activeBattleSo.monster_party = pArr;

            if (Plugin.Config?.S1ColosseumUnifiedArena?.Value != false)
            {
                _activeBattleSo.hd_scene_name = UnifiedArenaSceneName;
            }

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

        CleanupArenaFloor();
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
            _showPotchBox = false;
            _showBackdrop = true;
            // TOGI [0027]
            ShowEikeiSequence(new[] { "You still need more training!" }, CloseUi);
            return;
        }

        var roster = RankRosters[_currentRank];
        _currentFight++;

        if (_currentFight < roster.Length)
        {
            // More fights left in this Rank
            OpenBetweenRounds();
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
            OpenFinalVictory(gameWork);
        }
        else
        {
            OpenRankCleared();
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
        CleanupArenaFloor();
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

    // -----------------------------------------------------------------------
    // 5b. Unified 3D Arena HD Saturn Floor Overlay
    // -----------------------------------------------------------------------

    private static Texture2D LoadHdArenaFloorTexture()
    {
        if (_hdFloorTex != null)
            return _hdFloorTex;
        if (_hdFloorTexAttempted)
            return null;
        _hdFloorTexAttempted = true;

        try
        {
            byte[] bytes = null;

            // Optional disk override in PKCore/Textures/S1ColosseumFloorHD.png
            string diskPath = Path.Combine(BepInEx.Paths.PluginPath, "PKCore", "Textures", "S1ColosseumFloorHD.png");
            if (File.Exists(diskPath))
            {
                bytes = File.ReadAllBytes(diskPath);
            }
            else
            {
                var asm = Assembly.GetExecutingAssembly();
                using var stream = asm.GetManifestResourceStream("PKCore.Assets.S1ColosseumFloorHD.png");
                if (stream != null)
                {
                    using var ms = new MemoryStream();
                    stream.CopyTo(ms);
                    bytes = ms.ToArray();
                }
            }

            if (bytes == null || bytes.Length == 0)
            {
                Plugin.Log.LogWarning("[S1 Colosseum] Could not load S1ColosseumFloorHD.png (embedded or disk).");
                return null;
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!ImageConversion.LoadImage(tex, bytes, false))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 16;
            tex.mipMapBias = -0.5f;
            tex.hideFlags = HideFlags.HideAndDontSave;
            _hdFloorTex = tex;

            // Build a seamless 2x2-tile (170x170) outer cobblestone texture from the pure grey outer ring
            // of S1ColosseumFloorHD.png (row 0, cols 2..4 = x:171..341, y:0..85, mirrored into 2 rows)
            try
            {
                int tileW = 170;
                int tileH = 85;
                if (tex.width >= 342 && tex.height >= 86)
                {
                    var outer = new Texture2D(tileW, tileW, TextureFormat.RGBA32, true);
                    var strip = tex.GetPixels(171, tex.height - tileH, tileW, tileH);
                    outer.SetPixels(0, tileH, tileW, tileH, strip);
                    // Second row shifted by half a tile (85px) for natural staggered masonry
                    var shifted = new Color[tileW * tileH];
                    for (int py = 0; py < tileH; py++)
                    {
                        for (int px = 0; px < tileW; px++)
                        {
                            int sx = (px + 85) % tileW;
                            shifted[py * tileW + px] = strip[(tileH - 1 - py) * tileW + sx];
                        }
                    }
                    outer.SetPixels(0, 0, tileW, tileH, shifted);
                    outer.Apply(true, false);
                    outer.wrapMode = TextureWrapMode.Repeat;
                    outer.filterMode = FilterMode.Trilinear;
                    outer.anisoLevel = 16;
                    outer.mipMapBias = -0.5f;
                    outer.hideFlags = HideFlags.HideAndDontSave;
                    _hdOuterTileTex = outer;
                }
            }
            catch (Exception ex2)
            {
                Plugin.Log.LogWarning($"[S1 Colosseum] Could not build outer cobblestone tile: {ex2.Message}");
            }

            Plugin.Log.LogInfo($"[S1 Colosseum] Loaded HD Saturn Colosseum floor texture ({tex.width}x{tex.height}).");
            return _hdFloorTex;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1 Colosseum] Failed to load HD arena floor texture: {ex}");
            return null;
        }
    }

    private static void TrySpawnArenaFloorOverlay()
    {
        try
        {
            var scene = SceneManager.GetSceneByName(UnifiedArenaSceneName);
            if (!scene.IsValid() || !scene.isLoaded)
                return;

            var tex = LoadHdArenaFloorTexture();
            if (tex == null)
            {
                _arenaFloorSpawned = true;
                return;
            }

            // Detect the floor Y height & layer from the loaded 3D battle scene and hide battle020's original geometry
            // so its balustrade/walls never poke through the Colosseum arena floor.
            float floorY = 0.03f;
            int floorLayer = 0;
            bool foundFloor = false;
            var roots = scene.GetRootGameObjects();
            if (roots != null)
            {
                for (int r = 0; r < roots.Length; r++)
                {
                    var renderers = roots[r].GetComponentsInChildren<MeshRenderer>(true);
                    if (renderers == null) continue;
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        var mr = renderers[i];
                        if (mr == null) continue;
                        if (!foundFloor)
                        {
                            var b = mr.bounds;
                            if (b.size.x >= 4f && b.size.z >= 4f && b.size.y <= 1.5f)
                            {
                                floorY = b.max.y - 0.02f;
                                floorLayer = mr.gameObject.layer;
                                foundFloor = true;
                            }
                        }
                        mr.enabled = false;
                    }
                }
            }

            // Keep the HD Colosseum floor on layer 0 (Default — NOT battle020's layer 10, which is blurred by DoF)
            // using Sprites/Default (ZWrite Off) in the Background render queue (1000/1005) so:
            //   1. The 1024x1024 HD floor renders 100% razor-sharp with zero Depth-of-Field blur.
            //   2. Every character sprite, shadow, and black selection swirl draws cleanly ON TOP of the floor.
            var shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                _arenaFloorSpawned = true;
                return;
            }

            var rootGo = new GameObject("PKCore_S1ColosseumArenaHD");
            rootGo.layer = 0;
            rootGo.transform.position = Vector3.zero;
            rootGo.transform.rotation = Quaternion.identity;

            // 1. Center Colosseum pit (9.5 x 9.5 = 12x12 stone tiles, golden brick border + white hexagram)
            var centerMat = new Material(shader);
            centerMat.renderQueue = 1005;
            var tint = new Color(0.84f, 0.82f, 0.79f, 1f);
            centerMat.mainTexture = tex;
            if (centerMat.HasProperty("_BaseMap")) centerMat.SetTexture("_BaseMap", tex);
            if (centerMat.HasProperty("_Color")) centerMat.SetColor("_Color", tint);
            if (centerMat.HasProperty("_BaseColor")) centerMat.SetColor("_BaseColor", tint);

            var centerQuad = CreateFloorQuad("ColosseumPit", centerMat, 1f, 9.5f, floorY);
            centerQuad.layer = 0;
            centerQuad.transform.SetParent(rootGo.transform, false);

            // 2. Seamless surrounding cobblestone floor (47.5 x 47.5 = 60x60 matching tiles, UV repeat 30x30)
            //    Covers all camera angles, corners, and attack/magic pans with zero void or clipping.
            if (_hdOuterTileTex != null)
            {
                var outerMat = new Material(shader);
                outerMat.renderQueue = 1000;
                outerMat.mainTexture = _hdOuterTileTex;
                if (outerMat.HasProperty("_BaseMap")) outerMat.SetTexture("_BaseMap", _hdOuterTileTex);
                if (outerMat.HasProperty("_Color")) outerMat.SetColor("_Color", tint);
                if (outerMat.HasProperty("_BaseColor")) outerMat.SetColor("_BaseColor", tint);

                var outerQuad = CreateFloorQuad("ColosseumSurround", outerMat, 30f, 47.5f, floorY - 0.015f);
                outerQuad.layer = 0;
                outerQuad.transform.SetParent(rootGo.transform, false);
            }

            SceneManager.MoveGameObjectToScene(rootGo, scene);
            _arenaFloorGo = rootGo;
            _arenaFloorSpawned = true;
            Plugin.Log.LogInfo($"[S1 Colosseum] Spawned HD Colosseum arena (pit 9.5 + surround 47.5, layer=0, bgLayer={floorLayer}) in '{UnifiedArenaSceneName}' at y={floorY:F3} (shader='{shader.name}', q=1000/1005).");
        }
        catch (Exception ex)
        {
            _arenaFloorSpawned = true;
            Plugin.Log.LogError($"[S1 Colosseum] TrySpawnArenaFloorOverlay failed: {ex}");
        }
    }

    private static GameObject CreateFloorQuad(string name, Material mat, float uvScale, float worldSize, float yPos)
    {
        var go = new GameObject(name);
        var mf = go.AddComponent<MeshFilter>();
        var mesh = new Mesh();
        mesh.vertices = new Il2CppStructArray<Vector3>(new[]
        {
            new Vector3(-0.5f, 0f, -0.5f),
            new Vector3( 0.5f, 0f, -0.5f),
            new Vector3( 0.5f, 0f,  0.5f),
            new Vector3(-0.5f, 0f,  0.5f),
        });
        mesh.uv = new Il2CppStructArray<Vector2>(new[]
        {
            new Vector2(0f, 0f),
            new Vector2(uvScale, 0f),
            new Vector2(uvScale, uvScale),
            new Vector2(0f, uvScale),
        });
        mesh.normals = new Il2CppStructArray<Vector3>(new[]
        {
            Vector3.up, Vector3.up, Vector3.up, Vector3.up
        });
        mesh.triangles = new Il2CppStructArray<int>(new[] { 0, 2, 1, 0, 3, 2 });
        mesh.RecalculateBounds();
        mf.sharedMesh = mesh;

        go.transform.position = new Vector3(0f, yPos, 0f);
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = new Vector3(worldSize, 1f, worldSize);

        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = true;
        return go;
    }

    private static void CleanupArenaFloor()
    {
        if (_arenaFloorGo != null)
        {
            UnityEngine.Object.Destroy(_arenaFloorGo);
            _arenaFloorGo = null;
        }
        _arenaFloorSpawned = false;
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
    // 6. Native-Styled Remaster Colosseum UI + HD Gateway Backdrop
    // -----------------------------------------------------------------------

    private static void ShowEikeiSequence(string[] lines, Action onComplete)
    {
        var pages = new List<DialogPage>(lines.Length);
        for (int i = 0; i < lines.Length; i++)
            pages.Add(new DialogPage("Eikei", true, lines[i]));
        ShowPageSequence(pages, onComplete);
    }

    private static void ShowPageSequence(IEnumerable<DialogPage> pages, Action onComplete)
    {
        _messageQueue.Clear();
        foreach (var p in pages)
            _messageQueue.Enqueue(p);
        _afterMessageAction = onComplete;
        AdvanceMessageSequence();
    }

    private static void AdvanceMessageSequence()
    {
        if (_messageQueue.Count == 0)
        {
            var next = _afterMessageAction;
            _afterMessageAction = null;
            if (next != null)
                next();
            else
                CloseUi();
            return;
        }

        var page = _messageQueue.Dequeue();
        _uiState = UiState.MessageSequence;
        _currentSpeaker = page.Speaker ?? "";
        _currentShowFace = page.ShowEikeiFace;
        _currentBody = page.Text ?? "";
        _currentChoices = Array.Empty<string>();
        _cursor = 0;
        RefreshUi();
    }

    private static void OpenChoiceScreen(string speaker, bool showEikeiFace, string prompt, string[] choices, UiState state, int defaultCursor)
    {
        _uiState = state;
        _currentSpeaker = speaker ?? "";
        _currentShowFace = showEikeiFace;
        _currentBody = prompt ?? "";
        _currentChoices = choices ?? Array.Empty<string>();
        _cursor = Math.Clamp(defaultCursor, 0, Math.Max(0, _currentChoices.Length - 1));
        RefreshUi();
    }

    private static void CloseUi()
    {
        if (_uiState != UiState.None)
            _padBlockTimer = 0.30f;

        _uiState = UiState.None;
        _messageQueue.Clear();
        _afterMessageAction = null;
        _currentChoices = Array.Empty<string>();

        if (_canvasGo != null)
            _canvasGo.SetActive(false);
    }

    private static void RefreshUi()
    {
        EnsureUi();
        _canvasGo.SetActive(true);

        var gameWork = GSD1::OldSrcBase.global_work?.game_work;
        int potch = gameWork?.party_data?.mochi_kin ?? 0;

        // Toggle fullscreen HD Colosseum Gateway backdrop (hidden during HQ intro, shown once inside Colosseum)
        if (_backdropImage != null)
            _backdropImage.gameObject.SetActive(_showBackdrop);

        // Top-right Potch box
        if (_potchPanelGo != null)
        {
            _potchPanelGo.SetActive(_showPotchBox);
            if (_showPotchBox && _potchText != null)
                _potchText.text = $"<color=#D8C87A>Potch</color>\n{potch:N0}";
        }

        // Eikei HD portrait on left side of dialogue window
        if (_currentShowFace && _eikeiFaceSprite == null)
            _eikeiFaceSprite = ResolveEikeiPortrait();
        bool hasFace = _currentShowFace && _eikeiFaceSprite != null;
        if (_portraitSlotGo != null)
            _portraitSlotGo.SetActive(hasFace);
        if (hasFace && _portraitImage != null)
            _portraitImage.sprite = _eikeiFaceSprite;

        // Adjust speaker/body left margin — always reserve the left portrait column when Eikei is speaking
        float textLeft = _currentShowFace ? 248f : 42f;
        if (_speakerText != null)
        {
            var rt = _speakerText.rectTransform;
            rt.offsetMin = new Vector2(textLeft, rt.offsetMin.y);
            _speakerText.text = _currentSpeaker;
            _speakerText.gameObject.SetActive(!string.IsNullOrEmpty(_currentSpeaker));
        }
        if (_bodyText != null)
        {
            var rt = _bodyText.rectTransform;
            rt.offsetMin = new Vector2(textLeft, rt.offsetMin.y);
            rt.offsetMax = new Vector2(-42f, string.IsNullOrEmpty(_currentSpeaker) ? -28f : -66f);
            _bodyText.text = _currentBody;
        }

        // Choice box above the dialogue window (right-aligned, Remaster/Saturn style)
        bool hasChoices = _currentChoices.Length > 0;
        if (_choicePanelGo != null)
        {
            _choicePanelGo.SetActive(hasChoices);
            if (hasChoices)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < _currentChoices.Length; i++)
                {
                    if (i > 0) sb.Append('\n');
                    if (i == _cursor)
                        sb.Append($"<color=#FFE680>▸ {_currentChoices[i]}</color>");
                    else
                        sb.Append($"   {_currentChoices[i]}");
                }
                _choiceText.text = sb.ToString();
                _choicePanelRt.sizeDelta = new Vector2(800f, 300f);
                _choiceText.ForceMeshUpdate();
                float height = Math.Max(110f, _choiceText.preferredHeight + 54f);
                _choicePanelRt.sizeDelta = new Vector2(800f, height);
            }
        }

        if (_nextArrowGo != null)
            _nextArrowGo.SetActive(!hasChoices);
    }

    private static Sprite ClonePersistentSprite(Sprite src)
    {
        if (src == null || src.texture == null)
            return src;
        try
        {
            var srcTex = src.texture;
            var rect = src.textureRect;
            int w = Math.Max(1, Mathf.RoundToInt(rect.width));
            int h = Math.Max(1, Mathf.RoundToInt(rect.height));

            var rt = RenderTexture.GetTemporary(srcTex.width, srcTex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            var prev = RenderTexture.active;
            Graphics.Blit(srcTex, rt);
            RenderTexture.active = rt;

            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            // ReadPixels y=0 is bottom-left in Unity, matching Sprite.textureRect
            copy.ReadPixels(new Rect(rect.x, rect.y, w, h), 0, 0);
            copy.Apply(false, false);
            copy.wrapMode = TextureWrapMode.Clamp;
            copy.filterMode = FilterMode.Bilinear;
            copy.hideFlags = HideFlags.HideAndDontSave;

            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            var persistent = Sprite.Create(copy, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), src.pixelsPerUnit > 0 ? src.pixelsPerUnit : 100f);
            persistent.hideFlags = HideFlags.HideAndDontSave;
            Plugin.Log.LogInfo($"[S1 Colosseum] Cached persistent Eikei portrait ({w}x{h}) from '{src.name}'.");
            return persistent;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[S1 Colosseum] ClonePersistentSprite fallback: {ex.Message}");
            return src;
        }
    }

    private static Sprite ResolveEikeiPortrait()
    {
        try
        {
            var imgFace = GSD1::WindowManager.Instance?.hdMessageWindow?.transform
                ?.Find("UI_Set/All_Select/Img_BG/Command_Layout/Face_Pos/Img_Face")
                ?.GetComponent<Image>();
            if (imgFace != null && imgFace.sprite != null &&
                imgFace.sprite.name != null &&
                imgFace.sprite.name.IndexOf("fp_gsd1_054", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ClonePersistentSprite(imgFace.sprite);
            }

            var loaded = Resources.Load<Sprite>("fp_gsd1_054");
            if (loaded != null)
                return ClonePersistentSprite(loaded);

            var allSprites = Resources.FindObjectsOfTypeAll<Sprite>();
            if (allSprites != null)
            {
                for (int i = 0; i < allSprites.Length; i++)
                {
                    var s = allSprites[i];
                    if (s != null && s.name != null &&
                        s.name.IndexOf("fp_gsd1_054", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return ClonePersistentSprite(s);
                    }
                }
            }

            if (imgFace != null && imgFace.sprite != null)
                return ClonePersistentSprite(imgFace.sprite);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[S1 Colosseum] ResolveEikeiPortrait error: {ex.Message}");
        }
        return null;
    }

    private static Texture2D LoadHdBackdropTexture()
    {
        if (_hdBackdropTex != null)
            return _hdBackdropTex;
        if (_hdBackdropTexAttempted)
            return null;
        _hdBackdropTexAttempted = true;

        try
        {
            byte[] bytes = null;
            string diskPath = Path.Combine(BepInEx.Paths.PluginPath, "PKCore", "Textures", "S1ColosseumGatewayHD.png");
            if (File.Exists(diskPath))
            {
                bytes = File.ReadAllBytes(diskPath);
            }
            else
            {
                var asm = Assembly.GetExecutingAssembly();
                using var stream = asm.GetManifestResourceStream("PKCore.Assets.S1ColosseumGatewayHD.png");
                if (stream != null)
                {
                    using var ms = new MemoryStream();
                    stream.CopyTo(ms);
                    bytes = ms.ToArray();
                }
            }

            if (bytes == null || bytes.Length == 0)
            {
                Plugin.Log.LogWarning("[S1 Colosseum] Could not load S1ColosseumGatewayHD.png (embedded or disk).");
                return null;
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(tex, bytes, false))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.HideAndDontSave;
            _hdBackdropTex = tex;
            Plugin.Log.LogInfo($"[S1 Colosseum] Loaded HD Colosseum gateway backdrop ({tex.width}x{tex.height}).");
            return _hdBackdropTex;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1 Colosseum] Failed to load HD gateway backdrop: {ex}");
            return null;
        }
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
        scaler.matchWidthOrHeight = 0.5f;

        // 1. Fullscreen HD Colosseum Gateway Backdrop
        var bgGo = new GameObject("GatewayBackdrop");
        bgGo.transform.SetParent(_canvasGo.transform, false);
        _backdropImage = bgGo.AddComponent<RawImage>();
        var bgTex = LoadHdBackdropTexture();
        if (bgTex != null)
        {
            _backdropImage.texture = bgTex;
            _backdropImage.color = Color.white;
        }
        else
        {
            _backdropImage.color = new Color(0.04f, 0.06f, 0.08f, 0.92f);
        }
        var bgRt = bgGo.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;

        // 2. Top-Right Potch Window (Saturn TOGI [0000] / Remaster dark-green + gold frame)
        _potchPanelGo = CreateRemasterWindow(_canvasGo.transform, "PotchWindow",
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-120f, -64f), new Vector2(300f, 112f), out var potchInner);
        _potchText = CreateStretchLabel(potchInner, "PotchText", 22f, 14f, 22f, 14f, 28f, FontStyles.Bold, Color.white, TextAlignmentOptions.Right);

        // 3. Right-Aligned Choice Window above the dialogue box
        _choicePanelGo = CreateRemasterWindow(_canvasGo.transform, "ChoiceWindow",
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-120f, 342f), new Vector2(680f, 220f), out var choiceInner);
        _choicePanelRt = _choicePanelGo.GetComponent<RectTransform>();
        _choiceText = CreateStretchLabel(choiceInner, "ChoiceText", 28f, 20f, 28f, 20f, 30f, FontStyles.Bold, Color.white, TextAlignmentOptions.TopLeft);
        _choiceText.lineSpacing = 12f;

        // 4. Bottom Native-Style Dialogue Window (1680 x 268)
        var dialogGo = CreateRemasterWindow(_canvasGo.transform, "DialogWindow",
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 52f), new Vector2(1680f, 268f), out var dialogInner);

        // Left Portrait Slot (Eikei's captured HD portrait)
        _portraitSlotGo = new GameObject("PortraitSlot");
        _portraitSlotGo.transform.SetParent(dialogInner, false);
        var pRt = _portraitSlotGo.AddComponent<RectTransform>();
        pRt.anchorMin = new Vector2(0f, 0.5f);
        pRt.anchorMax = new Vector2(0f, 0.5f);
        pRt.pivot = new Vector2(0f, 0.5f);
        pRt.anchoredPosition = new Vector2(24f, 0f);
        pRt.sizeDelta = new Vector2(188f, 220f);
        _portraitImage = _portraitSlotGo.AddComponent<Image>();
        _portraitImage.preserveAspect = true;
        _portraitImage.color = Color.white;

        // Speaker Name ("Eikei" in Remaster cyan)
        _speakerText = CreateStretchLabel(dialogInner, "SpeakerName", 235f, 18f, 42f, 200f, 28f, FontStyles.Bold, new Color(0.48f, 0.85f, 0.92f, 1f), TextAlignmentOptions.TopLeft);

        // Body Dialogue Text
        _bodyText = CreateStretchLabel(dialogInner, "BodyText", 235f, 66f, 42f, 22f, 31f, FontStyles.Normal, Color.white, TextAlignmentOptions.TopLeft);
        _bodyText.lineSpacing = 10f;

        // Bottom-right advance indicator (▼)
        _nextArrowGo = new GameObject("NextArrow");
        _nextArrowGo.transform.SetParent(dialogInner, false);
        var arrowRt = _nextArrowGo.AddComponent<RectTransform>();
        arrowRt.anchorMin = new Vector2(1f, 0f);
        arrowRt.anchorMax = new Vector2(1f, 0f);
        arrowRt.pivot = new Vector2(1f, 0f);
        arrowRt.anchoredPosition = new Vector2(-24f, 14f);
        arrowRt.sizeDelta = new Vector2(36f, 36f);
        var arrowTmp = _nextArrowGo.AddComponent<TextMeshProUGUI>();
        arrowTmp.text = "▼";
        arrowTmp.fontSize = 24f;
        arrowTmp.color = Color.white;
        arrowTmp.alignment = TextAlignmentOptions.Center;

        _canvasGo.SetActive(false);
    }

    private static GameObject CreateRemasterWindow(
        Transform parent, string name,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
        Vector2 anchoredPos, Vector2 size,
        out Transform innerTransform)
    {
        var outer = new GameObject(name);
        outer.transform.SetParent(parent, false);
        var outerRt = outer.AddComponent<RectTransform>();
        outerRt.anchorMin = anchorMin;
        outerRt.anchorMax = anchorMax;
        outerRt.pivot = pivot;
        outerRt.anchoredPosition = anchoredPos;
        outerRt.sizeDelta = size;

        // Try native Remaster window panel + frame sprites from WindowManager; fall back to gold/green styling
        Sprite panelSprite = null;
        Sprite frameSprite = null;
        Color bgColor = new Color(0.03f, 0.14f, 0.06f, 0.92f);
        try
        {
            var wm = GSD1::WindowManager.Instance;
            if (wm != null)
            {
                panelSprite = wm.GetWindowPanelSprite(0);
                frameSprite = wm.GetWindowFrameSprite(0);
            }
        }
        catch { }

        // Background fill (GetWindowPanelSprite is a white mask tinted with the Remaster dark-green BG color)
        var bgImg = outer.AddComponent<Image>();
        if (panelSprite != null)
        {
            bgImg.sprite = panelSprite;
            bgImg.type = Image.Type.Sliced;
        }
        bgImg.color = bgColor;

        // Frame border overlay
        var frameGo = new GameObject("Frame");
        frameGo.transform.SetParent(outer.transform, false);
        var frameRt = frameGo.AddComponent<RectTransform>();
        frameRt.anchorMin = Vector2.zero;
        frameRt.anchorMax = Vector2.one;
        frameRt.offsetMin = Vector2.zero;
        frameRt.offsetMax = Vector2.zero;
        if (frameSprite != null)
        {
            var frameImg = frameGo.AddComponent<Image>();
            frameImg.sprite = frameSprite;
            frameImg.type = Image.Type.Sliced;
            frameImg.color = Color.white;
        }
        else
        {
            var outline = outer.AddComponent<Outline>();
            outline.effectColor = new Color(0.80f, 0.72f, 0.36f, 0.96f);
            outline.effectDistance = new Vector2(3f, -3f);
        }

        // Content container
        var inner = new GameObject("Inner");
        inner.transform.SetParent(outer.transform, false);
        var innerRt = inner.AddComponent<RectTransform>();
        innerRt.anchorMin = Vector2.zero;
        innerRt.anchorMax = Vector2.one;
        innerRt.offsetMin = new Vector2(6f, 6f);
        innerRt.offsetMax = new Vector2(-6f, -6f);

        innerTransform = inner.transform;
        return outer;
    }

    private static TMP_FontAsset GetNativeRemasterFont()
    {
        try
        {
            var msg = GSD1::WindowManager.Instance?.hdMessageWindow;
            if (msg != null)
            {
                var tmp = msg.GetComponentInChildren<TextMeshProUGUI>(true);
                if (tmp != null && tmp.font != null)
                    return tmp.font;
            }
        }
        catch { }
        return null;
    }

    private static TextMeshProUGUI CreateStretchLabel(
        Transform parent, string name,
        float left, float top, float right, float bottom,
        float fontSize, FontStyles style, Color color, TextAlignmentOptions align)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);

        var tmp = go.AddComponent<TextMeshProUGUI>();
        var nativeFont = GetNativeRemasterFont();
        if (nativeFont != null)
            tmp.font = nativeFont;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = align;
        tmp.enableWordWrapping = true;
        return tmp;
    }
}
