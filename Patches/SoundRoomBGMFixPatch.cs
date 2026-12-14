using HarmonyLib;

namespace PKCore.Patches;

/// <summary>
/// Fixes a vanilla bug in UISoundList01.Stop() where exiting the Gallery Sound Room
/// restores hardcoded "BGM1/SD_OGAWA" (ambient stream) instead of the actual launcher
/// title screen BGM ("GAME_START_ENV"), causing the title screen music (and BetterLauncherBGM)
/// to never return after visiting the Sound Room.
/// </summary>
[HarmonyPatch(typeof(UISoundList01), nameof(UISoundList01.Stop))]
public static class SoundRoomBGMFixPatch
{
    private const string TitleSelectBgmPath = "GAME_START_ENV";

    [HarmonyPrefix]
    public static bool UISoundList01_Stop_Prefix(UISoundList01 __instance)
    {
        if (__instance == null)
            return true;

        __instance.gameObject.SetActive(false);

        if (__instance.playobj != null)
        {
            __instance.playobj.SoundPlay(false);
            __instance.playobj = null;
        }

        if (!SoundManager.IsPlayBGM(TitleSelectBgmPath, -1))
        {
            for (int ch = 0; ch < 2; ch++)
            {
                if (SoundManager.IsBGMPlaying(ch))
                    SoundManager.StopBGM(ch, 0f);
            }

            __instance.CheckReleaseBGM();
            SoundManager.LoadBGM(TitleSelectBgmPath);
            SoundManager.PlayBGM(TitleSelectBgmPath, 0, -1, 0f, 0.5f, 0.5f, 0L);
        }

        return false;
    }
}
