extern alias GSD1;

using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PKCore.Patches;

/// <summary>
/// Restores access to Suikoden I's unused WarDebugBootMenu (9-battle launcher with live HD/Classic toggle).
/// Press F9 while in Suikoden I to toggle the menu on/off.
/// When a battle is confirmed in the native menu, transitions directly to ChapterManager.ChapterType.War.
/// Sets WarChapter.war_syouhai_tusin_flag = 1 so finishing a debug-launched fight exits cleanly
/// to the Title screen instead of soft-locking on a missing post-war story cutscene trigger.
/// Also translates the native Japanese menu UI into English.
/// </summary>
[HarmonyPatch]
public static class WarDebugBootMenuPatch
{
    private static readonly string[] EnglishWarTitles =
    {
        "Battle of Pannu Yakuta Castle",
        "Capture of Garan's Fortress",
        "Battle of Scarleticia Castle 1",
        "Battle of Scarleticia Castle 2",
        "Battle Against Teo 1",
        "Battle Against Teo 2",
        "Capture of the Northern Checkpoint",
        "Battle of Floating Fortress Shasarazade",
        "The Final Battle"
    };

    private static GameObject _menuObject;
    private static GSD1::WarDebugBootMenu _menuComponent;
    private static bool _launched;
    private static bool _activeFromDebugMenu;

    public static void Update()
    {
        if (Plugin.Config?.EnableS1WarDebugBootMenu?.Value != true)
        {
            if (_menuObject != null)
                CloseMenu();
            return;
        }

        if (GameDetection.GetCurrentGame() != "GSD1")
        {
            if (_menuObject != null)
                CloseMenu();
            return;
        }

        if (Keyboard.current?.f9Key?.wasPressedThisFrame == true)
        {
            if (_menuObject == null)
                OpenMenu();
            else
                CloseMenu();
            return;
        }

        if (_menuObject == null || _menuComponent == null || _launched)
            return;

        if (_menuComponent.isClick)
        {
            _launched = true;
            int selectedIndex = _menuComponent.index;
            bool hdMode = _menuComponent.is_hd_mode;
            CloseMenu();
            LaunchWarChapter(selectedIndex, hdMode);
        }
    }

    private static void OpenMenu()
    {
        try
        {
            _launched = false;
            _menuObject = new GameObject("PKCore_WarDebugBootMenu");
            UnityEngine.Object.DontDestroyOnLoad(_menuObject);
            _menuComponent = _menuObject.AddComponent<GSD1::WarDebugBootMenu>();
            _menuComponent.WarTitles = new Il2CppStringArray(EnglishWarTitles);
            Plugin.Log.LogInfo("[WarDebugBootMenuPatch] Opened native WarDebugBootMenu (Up/Down: select, Left/Right: HD/Classic, Confirm: launch, F9: close).");
        }
        catch (System.Exception ex)
        {
            Plugin.Log.LogError($"[WarDebugBootMenuPatch] Failed to open WarDebugBootMenu: {ex.Message}");
            CloseMenu();
        }
    }

    private static void CloseMenu()
    {
        if (_menuObject != null)
        {
            UnityEngine.Object.Destroy(_menuObject);
            _menuObject = null;
        }
        _menuComponent = null;
        _launched = false;
    }

    private static void LaunchWarChapter(int battleIndex, bool hdMode)
    {
        try
        {
            var cm = GSD1::ChapterManager.GR1Instance;
            if (cm == null)
            {
                Plugin.Log.LogWarning($"[WarDebugBootMenuPatch] ChapterManager.GR1Instance is null; cannot launch war battle #{battleIndex} (HD={hdMode}).");
                return;
            }

            Plugin.Log.LogInfo($"[WarDebugBootMenuPatch] Launching S1 War Battle #{battleIndex} (HD={hdMode}) via ChapterManager.CheckNextChapter(War).");
            _activeFromDebugMenu = true;
            cm.CheckNextChapter((int)GSD1::ChapterManager.ChapterType.War);
        }
        catch (System.Exception ex)
        {
            _activeFromDebugMenu = false;
            Plugin.Log.LogError($"[WarDebugBootMenuPatch] Failed to launch WarChapter: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(GSD1::WarDebugBootMenu), "OnGUI")]
    [HarmonyPrefix]
    public static bool WarDebugBootMenu_OnGUI_Prefix(GSD1::WarDebugBootMenu __instance)
    {
        if (__instance == null || __instance.isClick)
            return false;

        if (__instance.bStyle == null)
        {
            var style = new GUIStyle(GUI.skin.box);
            style.fontSize = 60;
            __instance.bStyle = style;
        }
        else
        {
            GUI.color = Color.yellow;
        }

        float width = Screen.width - 20f;
        GUI.Box(
            new Rect(10f, 10f, width, 100f),
            "Up/Down: Select Battle   Left/Right: Switch HD / Classic   (F9: Close)",
            __instance.bStyle);

        string modePrefix = __instance.is_hd_mode ? "[HD] " : "[Classic] ";
        var titles = __instance.WarTitles;
        if (titles == null)
            return false;

        float y = 120f;
        for (int i = 0; i < titles.Length; i++)
        {
            GUI.color = (i == __instance.index) ? Color.green : Color.white;
            GUI.Box(new Rect(10f, y, width, 100f), modePrefix + titles[i], __instance.bStyle);
            y += 110f;
        }

        return false;
    }

    [HarmonyPatch(typeof(GSD1::WarChapter), nameof(GSD1::WarChapter.G1_w_foock))]
    [HarmonyPrefix]
    public static void WarChapter_G1_w_foock_Prefix(GSD1::WarChapter __instance)
    {
        if (!_activeFromDebugMenu || __instance == null)
            return;

        // Sets next_step_no = 0x63 (Title) on exit instead of jumping back with post-war step 2.
        __instance.war_syouhai_tusin_flag = 1;
    }

    [HarmonyPatch(typeof(GSD1::WarChapter), nameof(GSD1::WarChapter.G1_w_foock))]
    [HarmonyPostfix]
    public static void WarChapter_G1_w_foock_Postfix(int __result)
    {
        if (_activeFromDebugMenu && __result == 0)
        {
            _activeFromDebugMenu = false;
            Plugin.Log.LogInfo("[WarDebugBootMenuPatch] Debug war battle finished; returning cleanly to Title screen (next_step_no=0x63).");
        }
    }
}
