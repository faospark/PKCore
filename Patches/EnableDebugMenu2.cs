using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PKCore.Patches
{
    /// <summary>
    /// Enables the DebugMenu2 object which is normally disabled in the game
    /// </summary>
    public class EnableDebugMenu2
    {
        private static bool _initialized = false;

        public static void Initialize()
        {
            if (_initialized)
                return;

            // Use SceneManager.sceneLoaded event instead of patching Internal_ActiveSceneChanged
            // This avoids interfering with BepInEx's chainloader initialization
            // Use Action wrapper for IL2CPP compatibility
            SceneManager.sceneLoaded += (System.Action<Scene, LoadSceneMode>)OnSceneLoaded;
            _initialized = true;
            
            Plugin.Log.LogInfo("[EnableDebugMenu2] Initialized scene listener");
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
                // 1. Toggle native Dbg.isDispMenu flag and DebugMenuRoot if present
                Dbg.isDispMenu = true;
                var debugRoot = UnityEngine.Object.FindObjectOfType<DebugMenuRoot>(true);
                if (debugRoot != null)
                {
                    debugRoot.SetActive(true);
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[EnableDebugMenu2] Enabled native DebugMenuRoot + Dbg.isDispMenu in {scene.name}");
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[EnableDebugMenu2] Could not activate native DebugMenuRoot: {ex.Message}");
            }

            // 2. Also activate DebugMenu2 GameObject under UI_Root / UI_Canvas_Root if present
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
                        if (Plugin.Config.DetailedLogs.Value)
                            Plugin.Log.LogInfo($"[EnableDebugMenu2] Enabled DebugMenu2 in {scene.name} (was active: {wasActive})");
                        return;
                    }
                }
            }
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
    }
}
