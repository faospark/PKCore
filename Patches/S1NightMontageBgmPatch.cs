extern alias GSD1;

using HarmonyLib;

namespace PKCore.Patches
{
    /// <summary>
    /// Keeps the Suikoden 1 "Night Before the Final Battle" montage BGM playing continuously
    /// across all 9 vignettes (Humphrey/Mathiu -> Gen/Kamandol -> Cleo/Pahn -> Kimberly/Tai Ho/Yam Koo ->
    /// Tengaar/Hix -> Sanchez/Flik -> Krin -> Liukan/Fukien -> Viktor) instead of fading out and
    /// restarting on every sub-scene transition between vb5cg / vb5c4 / vb5c3.
    ///
    /// Applies in both normal Suikoden 1 gameplay and the Event Viewer.
    /// </summary>
    [HarmonyPatch]
    public static class S1NightMontageBgmPatch
    {
        private static bool IsInNightBeforeFinalBattleMontage()
        {
            if (Plugin.Config?.EnableS1AdditionalEventEffects?.Value != true)
                return false;

            try
            {
                var flags = GSD1::OldSrcBase.game_work?.tmpEventFlagS;
                if (flags == null || flags.Length <= 32)
                    return false;

                // Montage starts right as Vignette #1 (Humphrey/Mathiu) sets flag[30] |= 0x20
                // (after Gremio's Revival set flag[32] |= 0x20) and ends when Vignette #9 (Viktor)
                // sets flag[31] |= 0x20.
                return (flags[32] & 0x20) != 0 && (flags[30] & 0x20) != 0 && (flags[31] & 0x20) == 0;
            }
            catch
            {
                return false;
            }
        }

        [HarmonyPatch(typeof(GSD1::sd_calls_c), nameof(GSD1::sd_calls_c.sd_seq_down))]
        [HarmonyPrefix]
        private static bool SdSeqDown_Prefix() => !IsInNightBeforeFinalBattleMontage();

        [HarmonyPatch(typeof(GSD1::sd_calls_c), nameof(GSD1::sd_calls_c.sd_seq_stop))]
        [HarmonyPrefix]
        private static bool SdSeqStop_Prefix() => !IsInNightBeforeFinalBattleMontage();

        [HarmonyPatch(typeof(GSD1::sd_calls_c), nameof(GSD1::sd_calls_c.sd_pre_seq_stop))]
        [HarmonyPrefix]
        private static bool SdPreSeqStop_Prefix() => !IsInNightBeforeFinalBattleMontage();

        [HarmonyPatch(typeof(GSD1::Eventsnd_c), nameof(GSD1::Eventsnd_c.vfe_sound_stop))]
        [HarmonyPrefix]
        private static bool VfeSoundStop_Prefix() => !IsInNightBeforeFinalBattleMontage();

        [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.StopBGM), new[] { typeof(int), typeof(float) })]
        [HarmonyPrefix]
        private static bool StopBGM_Prefix() => !IsInNightBeforeFinalBattleMontage();

        [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.PauseBGM), new[] { typeof(int), typeof(float) })]
        [HarmonyPrefix]
        private static bool PauseBGM_Prefix() => !IsInNightBeforeFinalBattleMontage();

        [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.SetVolumeBGM), new[] { typeof(float), typeof(int), typeof(float) })]
        [HarmonyPrefix]
        private static bool SetVolumeBGM_Prefix(float volume)
        {
            if (IsInNightBeforeFinalBattleMontage() && volume < 0.5f)
                return false;
            return true;
        }

        [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.PlayBGM), new[] { typeof(string), typeof(int), typeof(int), typeof(float), typeof(float), typeof(float), typeof(long) })]
        [HarmonyPrefix]
        private static bool PlayBGM_Prefix(string file, ref int __result)
        {
            if (IsInNightBeforeFinalBattleMontage() && !string.IsNullOrEmpty(file))
            {
                int ch = SoundManager.GetPlayBGMChannel(file);
                if (ch >= 0 && SoundManager.IsBGMPlaying(ch))
                {
                    __result = ch;
                    return false; // Already playing this exact track — keep it seamless without restarting
                }
            }
            return true;
        }
    }
}
