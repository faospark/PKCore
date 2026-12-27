extern alias GSD2;

using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PKCore.Patches
{
    /// <summary>
    /// Enables the DebugMenu2 object which is normally disabled in the game,
    /// and provides an on-demand hotkey (F9) to spawn/toggle native Dbg + DebugMenuRoot.
    /// </summary>
    public class EnableDebugMenu2
    {
        private static bool _initialized = false;
        private static bool _panelOpen = false;
        private static GameObject _runnerObject = null;

        public static void Initialize()
        {
            if (_initialized)
                return;

            // Use SceneManager.sceneLoaded event instead of patching Internal_ActiveSceneChanged
            // This avoids interfering with BepInEx's chainloader initialization
            // Use Action wrapper for IL2CPP compatibility
            SceneManager.sceneLoaded += (System.Action<Scene, LoadSceneMode>)OnSceneLoaded;

            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<DebugMenuHotkeyRunner>();
                _runnerObject = new GameObject("PKCore_DebugMenu2Runner");
                UnityEngine.Object.DontDestroyOnLoad(_runnerObject);
                _runnerObject.hideFlags = HideFlags.HideAndDontSave;
                _runnerObject.AddComponent<DebugMenuHotkeyRunner>();
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[EnableDebugMenu2] Failed to register hotkey runner: {ex.Message}");
            }

            _initialized = true;
            try
            {
                var harmony = new Harmony("faospark.pkcore.debugmenu2");
                harmony.PatchAll(typeof(EventHistoryFeedPatch));
                Plugin.Log.LogInfo("[EnableDebugMenu2] Patched GSD2 EVENTCON.ECommandLineEnd -> DebugMenuEventHistoryPanel");
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[EnableDebugMenu2] Failed to patch EventHistory feed: {ex.Message}");
            }
            Plugin.Log.LogInfo("[EnableDebugMenu2] Initialized scene listener + F9 hotkey runner");
        }

        public static void ToggleNativeDebugMenu()
        {
            _panelOpen = !_panelOpen;
            var scene = SceneManager.GetActiveScene();
            Plugin.Log.LogInfo($"[EnableDebugMenu2] F9 toggled native debug menu -> {(_panelOpen ? "ON" : "OFF")} in '{scene.name}'");

            try
            {
                Dbg.isDispMenu = _panelOpen;

                var dbgInstance = UnityEngine.Object.FindObjectOfType<Dbg>(true);
                if (dbgInstance == null && _panelOpen)
                {
                    var dbgGo = new GameObject("PKCore_Dbg");
                    UnityEngine.Object.DontDestroyOnLoad(dbgGo);
                    dbgInstance = dbgGo.AddComponent<Dbg>();
                    Plugin.Log.LogInfo("[EnableDebugMenu2] Created Dbg GameObject on demand");
                }

                if (dbgInstance != null)
                {
                    var debugState = dbgInstance.debugMenu;
                    if (debugState != null)
                        debugState.gameObject.SetActive(_panelOpen);
                    Plugin.Log.LogInfo($"[EnableDebugMenu2] Dbg.debugMenu -> {(debugState != null ? debugState.name : "null")} (active={_panelOpen})");
                }

                var debugRoot = UnityEngine.Object.FindObjectOfType<DebugMenuRoot>(true);
                if (debugRoot == null && _panelOpen)
                {
                    var rootGo = new GameObject("PKCore_DebugMenuRoot");
                    UnityEngine.Object.DontDestroyOnLoad(rootGo);
                    debugRoot = rootGo.AddComponent<DebugMenuRoot>();
                    Plugin.Log.LogInfo("[EnableDebugMenu2] Created DebugMenuRoot GameObject on demand");
                }

                if (debugRoot != null)
                {
                    debugRoot.SetDebugInfoEnable(_panelOpen);
                    debugRoot.SetDebugEventHistoryEnable(_panelOpen);
                    debugRoot.SetActive(_panelOpen);
                    Plugin.Log.LogInfo($"[EnableDebugMenu2] DebugMenuRoot.SetActive({_panelOpen}) complete");
                }

                var historyPanel = UnityEngine.Object.FindObjectOfType<DebugMenuEventHistoryPanel>(true);
                if (historyPanel != null)
                {
                    historyPanel.isEnable = _panelOpen;
                    historyPanel.gameObject.SetActive(_panelOpen);
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[EnableDebugMenu2] Error toggling native debug menu: {ex}");
            }
        }

        public class DebugMenuHotkeyRunner : MonoBehaviour
        {
            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern short GetAsyncKeyState(int vKey);

            private const int VK_F9 = 0x78;
            private bool _f9WasDown = false;

            public DebugMenuHotkeyRunner(System.IntPtr ptr) : base(ptr) { }

            private void Update()
            {
                if (!Plugin.Config.EnableDebugMenu2.Value)
                    return;

                bool f9Down = (GetAsyncKeyState(VK_F9) & 0x8000) != 0;
                if (f9Down && !_f9WasDown)
                {
                    ToggleNativeDebugMenu();
                }
                _f9WasDown = f9Down;
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!Plugin.Config.EnableDebugMenu2.Value)
                return;

            // Only enable in GSD1 or GSD2 scenes
            if (!scene.name.StartsWith("GSD1") && !scene.name.StartsWith("GSD2"))
                return;

            try
            {
                // 1. Trigger lazy Addressables instantiation of DebugMenu1 (S1) / DebugMenu2 (S2) via Dbg.debugMenu
                Dbg.isDispMenu = true;
                var dbgInstance = UnityEngine.Object.FindObjectOfType<Dbg>(true);
                Plugin.Log.LogInfo($"[EnableDebugMenu2] Scene '{scene.name}': dbgInstance={(dbgInstance != null ? dbgInstance.name : "null")}");

                var debugState = dbgInstance != null ? dbgInstance.debugMenu : null;
                Plugin.Log.LogInfo($"[EnableDebugMenu2] Scene '{scene.name}': debugState={(debugState != null ? debugState.name : "null")}");

                // 2. Enable native DebugMenuRoot if present
                var debugRoot = UnityEngine.Object.FindObjectOfType<DebugMenuRoot>(true);
                Plugin.Log.LogInfo($"[EnableDebugMenu2] Scene '{scene.name}': debugRoot={(debugRoot != null ? debugRoot.name : "null")}");
                if (debugRoot != null)
                {
                    debugRoot.SetActive(true);
                    debugRoot.SetDebugInfoEnable(true);
                    debugRoot.SetDebugEventHistoryEnable(true);
                    _panelOpen = true;
                    Plugin.Log.LogInfo($"[EnableDebugMenu2] Enabled native DebugMenuRoot + InfoPanel + EventHistory in {scene.name}");
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[EnableDebugMenu2] Could not activate native DebugMenuRoot: {ex}");
            }

            // 3. Also activate DebugMenu2 GameObject under UI_Root / UI_Canvas_Root if present
            GameObject[] rootObjects = scene.GetRootGameObjects();
            foreach (GameObject rootObj in rootObjects)
            {
                if (rootObj.name.Contains("UI_Root") || rootObj.name.Contains("UI_Canvas_Root"))
                {
                    Transform debugMenu2 = FindInChildren(rootObj.transform, "DebugMenu2");
                    if (debugMenu2 != null)
                    {
                        bool wasActive = debugMenu2.gameObject.activeSelf;
                        debugMenu2.gameObject.SetActive(true);
                        Plugin.Log.LogInfo($"[EnableDebugMenu2] Enabled DebugMenu2 in {scene.name} (was active: {wasActive})");
                        return;
                    }
                }
            }
            Plugin.Log.LogInfo($"[EnableDebugMenu2] DebugMenu2 GameObject not found under UI_Root/UI_Canvas_Root in {scene.name}");
        }

        private static Transform FindInChildren(Transform parent, string name)
        {
            // IL2CPP-safe iteration
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name.Contains(name))
                    return child;

                Transform found = FindInChildren(child, name);
                if (found != null)
                    return found;
            }
            return null;
        }

        [HarmonyPatch(typeof(GSD2::EVENTCON), "ECommandLineEnd")]
        private static class EventHistoryFeedPatch
        {
            private static DebugMenuEventHistoryPanel _cachedPanel;

            [HarmonyPrefix]
            private static void Prefix(GSD2::EVENTCON __instance, int cno)
            {
                if (!Plugin.Config.EnableDebugMenu2.Value || __instance == null)
                    return;

                try
                {
                    if (_cachedPanel == null)
                        _cachedPanel = UnityEngine.Object.FindObjectOfType<DebugMenuEventHistoryPanel>(true);

                    if (_cachedPanel == null || !_cachedPanel.isEnable)
                        return;

                    var coml = __instance.coml;
                    if (coml == null || cno < 0 || cno >= coml.Length)
                        return;

                    var cmd = coml[cno];
                    if (cmd == null)
                        return;

                    string areaName = !string.IsNullOrEmpty(MACHICON_OnMapInitPatch.CurrentMapId)
                        ? MACHICON_OnMapInitPatch.CurrentMapId
                        : (__instance.mdat != null ? __instance.mdat.name : "gsd2");

                    int initCmd = (cmd.command != null && cmd.command.Length > 0) ? cmd.command[0] : -1;

                    var eld = new DebugMenuEventHistoryPanel.EventLogData
                    {
                        areaName = areaName,
                        mapNo = 0,
                        eventObjNo = $"cno:{cno}",
                        id = $"{areaName}:cno{cno}:p{cmd.pno}:op{initCmd}",
                        catrgory = cmd.flg,
                        posx = 0,
                        posy = 0,
                        initCmd = initCmd,
                        currentIdx = cmd.cmdIdx,
                        ano = cmd.pno,
                        isEnd = true,
                        isWalk = false
                    };

                    _cachedPanel.currentAreaName = areaName;
                    _cachedPanel.EventLog_Insert(eld, null, false);
                    _cachedPanel.isChanged = true;
                }
                catch (System.Exception ex)
                {
                    Plugin.Log.LogWarning($"[EnableDebugMenu2] EventHistory feed error: {ex.Message}");
                }
            }
        }
    }
}
