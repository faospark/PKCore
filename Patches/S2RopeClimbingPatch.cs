extern alias GSD2;

using System;
using System.Collections.Generic;
using HarmonyLib;
using GSD2::EventOverlayClass;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace PKCore.Patches;

/// <summary>
/// Suikoden 2 Rope Climbing (Kikori) minigame enhancements:
/// 1. S2RopeClimbingHoldR1RollSix: Holding R1 while throwing or landing the player's die always rolls a 6 (visual + logical).
/// 2. S2RopeClimbingWinnerTakesAll: Finishing in 1st place awards all three league prizes (1st, 2nd, and 3rd place) in sequence.
/// </summary>
public static class S2RopeClimbingPatch
{
    private static bool _playerTurnActive;
    private static bool _r1HeldForRoll;
    private static bool _inProbe;
    private static SVECTOR? _cachedSixOrientation;

    private static readonly (short vx, short vy, short vz)[] CubeOrientations =
    {
        (0, 0, 0),
        (1024, 0, 0),
        (2048, 0, 0),
        (3072, 0, 0),
        (0, 1024, 0),
        (0, 3072, 0),
    };

    private static readonly Queue<(byte itemNo, byte useCnt)> _extraPrizes = new();
    private static bool _drainingExtraPrizes;

    private static void ResetState()
    {
        _playerTurnActive = false;
        _r1HeldForRoll = false;
        _extraPrizes.Clear();
        _drainingExtraPrizes = false;
    }

    private static bool IsR1Held()
    {
        try
        {
            return GRInputManager.IsPress(GRInputManager.Type.R1);
        }
        catch
        {
            return false;
        }
    }

    [HarmonyPatch(typeof(k_main), nameof(k_main.KikoriInit))]
    [HarmonyPrefix]
    private static void KikoriInit_Prefix()
    {
        ResetState();
    }

    [HarmonyPatch(typeof(k_phase), nameof(k_phase.KikoriPhasePlayer))]
    [HarmonyPostfix]
    private static void KikoriPhasePlayer_Postfix(kikori_h.KIKORI_WORK kikori)
    {
        if (!GameDetection.IsGSD2() || kikori == null)
            return;

        _playerTurnActive = true;

        // Steps 2 (waiting to throw) and 3 (die in flight / settling)
        byte step = kikori.kikori_step;
        if (step == 2 || step == 3)
        {
            if (IsR1Held())
                _r1HeldForRoll = true;
        }
        else
        {
            _r1HeldForRoll = false;
        }
    }

    [HarmonyPatch(typeof(k_phase), nameof(k_phase.KikoriPhaseEnemy))]
    [HarmonyPrefix]
    private static void KikoriPhaseEnemy_Prefix()
    {
        _playerTurnActive = false;
        _r1HeldForRoll = false;
    }

    [HarmonyPatch(typeof(k_phase), nameof(k_phase.KikoriPhaseComp))]
    [HarmonyPrefix]
    private static void KikoriPhaseComp_Prefix()
    {
        _playerTurnActive = false;
        _r1HeldForRoll = false;
    }

    [HarmonyPatch(typeof(k_phase), nameof(k_phase.KikoriPhaseGoal))]
    [HarmonyPrefix]
    private static void KikoriPhaseGoal_Prefix()
    {
        _playerTurnActive = false;
        _r1HeldForRoll = false;
    }

    [HarmonyPatch(typeof(k_phase), nameof(k_phase.KikoriPhaseEnd))]
    [HarmonyPrefix]
    private static void KikoriPhaseEnd_Prefix()
    {
        _playerTurnActive = false;
        _r1HeldForRoll = false;
    }

    [HarmonyPatch(typeof(dice), nameof(dice.eval_dice))]
    [HarmonyPrefix]
    private static bool Dice_EvalDice_Prefix(dice.DICE d, int kinsi, ref int __result)
    {
        if (_inProbe || d == null)
            return true;

        if (!GameDetection.IsGSD2())
            return true;

        if (Plugin.Config == null || !Plugin.Config.S2RopeClimbingHoldR1RollSix.Value)
            return true;

        if (!_playerTurnActive)
            return true;

        if (!_r1HeldForRoll && !IsR1Held())
            return true;

        _r1HeldForRoll = false;

        try
        {
            if (_cachedSixOrientation.HasValue)
            {
                d.rpy = _cachedSixOrientation.Value;
                return true;
            }

            _inProbe = true;
            try
            {
                foreach (var (vx, vy, vz) in CubeOrientations)
                {
                    var candidate = new SVECTOR
                    {
                        vx = vx,
                        vy = vy,
                        vz = vz,
                        pad = 0
                    };
                    d.rpy = candidate;
                    int evaluated = dice.eval_dice(d, kinsi);
                    if (evaluated == 6)
                    {
                        _cachedSixOrientation = candidate;
                        __result = 6;
                        return false;
                    }
                }
            }
            finally
            {
                _inProbe = false;
            }

            // Fallback if no orientation matched (should never happen on a standard 1-6 die)
            __result = 6;
            return false;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"[S2RopeClimbing] Error forcing dice roll to 6: {ex.Message}");
            return true;
        }
    }

    [HarmonyPatch(typeof(k_get), nameof(k_get.KikoriItemGet))]
    [HarmonyPrefix]
    private static void KikoriItemGet_Prefix(kikori_h.KIKORI_WORK kikori)
    {
        if (_drainingExtraPrizes || kikori == null)
            return;

        if (!GameDetection.IsGSD2())
            return;

        if (Plugin.Config == null || !Plugin.Config.S2RopeClimbingWinnerTakesAll.Value)
            return;

        _extraPrizes.Clear();

        // juni_no == 0 means 1st place
        if (kikori.juni_no != 0)
            return;

        try
        {
            Il2CppReferenceArray<GSD2::PARTY_ITEM> leaguePrizes = kikori.enter_lank switch
            {
                1000 => kikori.lank1_prize,
                5000 => kikori.lank2_prize,
                10000 => kikori.lank3_prize,
                _ => null
            };

            if (leaguePrizes == null || leaguePrizes.Length < 3)
                return;

            // Queue 2nd place (index 1) and 3rd place (index 2) prizes after 1st place finishes
            for (int i = 1; i <= 2; i++)
            {
                var prize = leaguePrizes[i];
                if (prize != null && prize.item_no != 0)
                {
                    _extraPrizes.Enqueue((prize.item_no, prize.use_cnt));
                }
            }

            if (Plugin.Config.DetailedLogs.Value && _extraPrizes.Count > 0)
            {
                Plugin.Log?.LogInfo($"[S2RopeClimbing] 1st place in {kikori.enter_lank} potch league — queued {_extraPrizes.Count} additional prize(s) (2nd & 3rd place).");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"[S2RopeClimbing] Error queueing extra league prizes: {ex.Message}");
            _extraPrizes.Clear();
        }
    }

    [HarmonyPatch(typeof(k_get), nameof(k_get.KikoriItemGetLoop))]
    [HarmonyPostfix]
    private static void KikoriItemGetLoop_Postfix(kikori_h.KIKORI_WORK kikori, ref int __result)
    {
        if (__result != 1 || _extraPrizes.Count == 0 || kikori == null)
            return;

        if (!GameDetection.IsGSD2())
        {
            _extraPrizes.Clear();
            return;
        }

        try
        {
            var (itemNo, useCnt) = _extraPrizes.Dequeue();
            var targetPrize = kikori.get_prize;
            if (targetPrize == null)
            {
                _extraPrizes.Clear();
                return;
            }

            targetPrize.item_no = itemNo;
            targetPrize.use_cnt = useCnt;

            _drainingExtraPrizes = true;
            try
            {
                k_get.KikoriItemGet(kikori);
            }
            finally
            {
                _drainingExtraPrizes = false;
            }

            // Keep KikoriMain in the item-get phase so the next native "Got <Item>!" popup plays
            __result = 0;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"[S2RopeClimbing] Error awarding queued prize: {ex.Message}");
            _extraPrizes.Clear();
        }
    }
}
