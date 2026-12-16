extern alias GSD1;

using System;
using HarmonyLib;

namespace PKCore.Patches;

/// <summary>
/// Suikoden I: Allows Apple in Toran Castle HQ to open the native party-switching menu
/// (Teventf4_c.member_main) immediately after her normal dialogue finishes, in addition
/// to Mathiu and Sanchez.
/// </summary>
public static class S1ApplePartySwitchPatch
{
    private const short AppleCharacterId = (short)GSD1::CHARACTER_ID.FP_APP; // 60

    private static bool _isManualTalkEvent;
    private static bool _appleSpoke;
    private static bool _otherCharacterSpoke;

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(S1AppleChkMapEventPatch));
        harmony.PatchAll(typeof(S1AppleFaceMatterChkPatch));
        harmony.PatchAll(typeof(S1AppleEventRoopPatch));
    }

    private static void ResetState()
    {
        _isManualTalkEvent = false;
        _appleSpoke = false;
        _otherCharacterSpoke = false;
    }

    /// <summary>
    /// Tracks when a map event begins via Event_c.chk_map_event (both OldPlayerMove and
    /// CheckArrivedEvent pass mode == 0; solo-Apple + Castle HQ + no-transition guards
    /// ensure story cutscenes are never hijacked).
    /// </summary>
    [HarmonyPatch(typeof(GSD1::Event_c), "chk_map_event")]
    internal static class S1AppleChkMapEventPatch
    {
        [HarmonyPostfix]
        public static void Postfix(int mode, int __result)
        {
            if (Plugin.Config == null || !Plugin.Config.EnableS1ApplePartySwitch.Value)
                return;

            if (__result == 0)
                return;

            _isManualTalkEvent = true;
            _appleSpoke = false;
            _otherCharacterSpoke = false;
        }
    }

    /// <summary>
    /// Detects which character portrait is resolved during an active manual talk event.
    /// Runs in both Classic and HD Remaster UI modes (unlike Ws_face_c.FaceTrance, which is Classic-only).
    /// </summary>
    [HarmonyPatch(typeof(GSD1::Event_c), "face_matter_chk")]
    internal static class S1AppleFaceMatterChkPatch
    {
        [HarmonyPostfix]
        public static void Postfix(short __result)
        {
            if (!_isManualTalkEvent)
                return;

            if (Plugin.Config == null || !Plugin.Config.EnableS1ApplePartySwitch.Value)
                return;

            var gw = GSD1::OldSrcBase.global_work;
            if (gw?.eventdat_c == null || gw.eventdat_c.eventDoingF == 0)
                return;

            if (__result == AppleCharacterId)
            {
                _appleSpoke = true;
            }
            else if (__result >= 0)
            {
                _otherCharacterSpoke = true;
            }
        }
    }

    /// <summary>
    /// When the manual talk event with Apple finishes (eventDoingF transitions to 0),
    /// launches the native party-switching UI (Teventf4_c.member_main) if we are inside
    /// Toran Castle HQ and no other event/transition is active.
    /// </summary>
    [HarmonyPatch(typeof(GSD1::Event_c), "eventRoop")]
    internal static class S1AppleEventRoopPatch
    {
        [HarmonyPostfix]
        public static void Postfix(GSD1::Event_c __instance)
        {
            if (!_isManualTalkEvent)
                return;

            if (Plugin.Config == null || !Plugin.Config.EnableS1ApplePartySwitch.Value)
            {
                ResetState();
                return;
            }

            try
            {
                var gw = GSD1::OldSrcBase.global_work;
                if (gw?.eventdat_c == null)
                {
                    ResetState();
                    return;
                }

                // Wait until the dialogue event has completely finished
                if (gw.eventdat_c.eventDoingF != 0)
                    return;

                bool shouldOpenParty = _appleSpoke && !_otherCharacterSpoke;
                ResetState();

                if (!shouldOpenParty)
                    return;

                var gameWork = gw.game_work;
                if (gameWork == null || gameWork.shiro_data == null || gameWork.shiro_data.level <= 0)
                    return;

                // Ensure Apple is actually recruited (once recruited, Apple only appears as an NPC in Toran Castle HQ)
                var memberFlags = gameWork.member_flag;
                if (memberFlags == null || memberFlags.Length <= AppleCharacterId || (memberFlags[AppleCharacterId] & 0x08) == 0)
                {
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[S1 Apple Party Switch] Skipped: Apple member_flag={memberFlags?[AppleCharacterId]}");
                    return;
                }

                var vWork = __instance?.v_work;
                if (vWork == null || vWork.event_func != null || vWork.eventMapChangeFlag != 0 || vWork.exit_flag != 0)
                    return;

                int funcIdx = GSD1::G1_area_func_c.GetG1FunctionIndex("member_main");
                if (funcIdx < 0)
                    return;

                var overlayObj = GSD1::G1_area_func_c.g1_GetOverlayFunction(funcIdx, "VILLAGE_WORK::event_func");
                var memberMainDel = overlayObj?.TryCast<GSD1::AREA_FUNC_DELEGATE_VL>();
                if (memberMainDel == null)
                    return;

                Plugin.Log.LogInfo("[S1 Apple Party Switch] Apple dialogue finished — scheduling native member_main via v_work.event_func.");

                vWork.event_func = memberMainDel;
            }
            catch (Exception ex)
            {
                ResetState();
                Plugin.Log.LogError($"[S1 Apple Party Switch] Error launching party switch menu: {ex}");
            }
        }
    }
}
