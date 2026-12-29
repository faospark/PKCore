using System;
using System.Collections.Generic;
using CriWare;
using CriWare.CriMana;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches;

/// <summary>
/// Real-time video frame interpolation (frame blending) for CriWare CriMana movies.
/// Smooths low-fps FMVs toward 60+ fps by capturing decoded RGB frames into two
/// identical RenderTextures and cross-fading PrevRT (alpha 1) -> CurrRT (alpha t)
/// across two matched sibling RawImages above the movie target.
/// Controlled live via ModConfiguration.VideoFrameInterpolation.
/// </summary>
public static class VideoFrameInterpolationPatch
{
    private sealed class ControllerState
    {
        public CriManaMovieControllerForUI Controller;
        public Graphic Target;
        public GameObject PrevObj;
        public RawImage PrevImage;
        public GameObject CurrObj;
        public RawImage CurrImage;
        public RenderTexture PrevRT;
        public RenderTexture CurrRT;
        public int Width;
        public int Height;
        public int LastFrameNo = -1;
        public int CapturedFrames;
        public bool HasFrame;
        public bool LoggedStart;
        public bool LoggedBail;
        public float FrameElapsed;
        public float SourceFrameDuration = 1f / 30f;
        public bool IsPaused;
    }

    private static readonly Dictionary<IntPtr, ControllerState> ActiveStates = new();
    private static readonly List<IntPtr> StaleKeys = new();
    private static bool _lastEnabled;

    public static void Update()
    {
        if (Plugin.Config?.VideoFrameInterpolation == null)
            return;

        bool enabled = Plugin.Config.VideoFrameInterpolation.Value;
        if (enabled != _lastEnabled)
        {
            _lastEnabled = enabled;
            RefreshLive();
        }

        if (!enabled || ActiveStates.Count == 0)
            return;

        float dt = Time.unscaledDeltaTime;
        StaleKeys.Clear();

        foreach (var kvp in ActiveStates)
        {
            var state = kvp.Value;
            if (state.Controller == null || state.Target == null)
            {
                StaleKeys.Add(kvp.Key);
                continue;
            }

            if (state.PrevObj == null || state.CurrObj == null || state.PrevImage == null || state.CurrImage == null)
                continue;

            var player = state.Controller.player;
            if (player == null || player.status != Player.Status.Playing || state.IsPaused || !state.HasFrame)
            {
                SetOverlaysActive(state, false);
                continue;
            }

            SetOverlaysActive(state, true);
            SyncOverlayRects(state);

            state.FrameElapsed += dt;
            float duration = state.SourceFrameDuration > 0.001f ? state.SourceFrameDuration : (1f / 30f);
            float t = Mathf.Clamp01(state.FrameElapsed / duration);

            state.PrevImage.color = Color.white;
            state.CurrImage.color = new Color(1f, 1f, 1f, t);
        }

        if (StaleKeys.Count > 0)
        {
            foreach (var key in StaleKeys)
                CleanupState(key);
            StaleKeys.Clear();
        }
    }

    public static void RefreshLive()
    {
        bool enabled = Plugin.Config?.VideoFrameInterpolation?.Value ?? false;
        _lastEnabled = enabled;

        foreach (var kvp in ActiveStates)
        {
            var state = kvp.Value;
            if (!enabled)
                SetOverlaysActive(state, false);

            state.HasFrame = false;
            state.LastFrameNo = -1;
        }
    }

    [HarmonyPatch(typeof(CriManaMovieControllerForUI), nameof(CriManaMovieControllerForUI.RenderTargetManualSetup))]
    [HarmonyPostfix]
    private static void RenderTargetManualSetup_Postfix(CriManaMovieControllerForUI __instance, bool __result)
    {
        if (!__result || __instance == null)
            return;

        try
        {
            RegisterController(__instance);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[VideoInterpolation] Setup failed: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(CriManaMovieControllerForUI), nameof(CriManaMovieControllerForUI.OnMaterialAvailableChanged))]
    [HarmonyPostfix]
    private static void OnMaterialAvailableChanged_Postfix(CriManaMovieControllerForUI __instance)
    {
        if (__instance == null)
            return;

        try
        {
            if (__instance.isMaterialAvailable)
                RegisterController(__instance);
            else
                CleanupState(__instance.Pointer);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[VideoInterpolation] OnMaterialAvailableChanged failed: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(CriManaMovieControllerForUI), nameof(CriManaMovieControllerForUI.CriInternalUpdate))]
    [HarmonyPostfix]
    private static void CriInternalUpdate_Postfix(CriManaMovieControllerForUI __instance)
    {
        if (__instance == null)
            return;

        if (Plugin.Config?.VideoFrameInterpolation == null || !Plugin.Config.VideoFrameInterpolation.Value)
            return;

        try
        {
            if (!ActiveStates.TryGetValue(__instance.Pointer, out var state))
            {
                RegisterController(__instance);
                if (!ActiveStates.TryGetValue(__instance.Pointer, out state))
                    return;
            }

            ProcessFrameUpdate(state);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[VideoInterpolation] Frame update failed: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(CriManaMovieControllerForUI), nameof(CriManaMovieControllerForUI.RenderTargetManualFinalize))]
    [HarmonyPrefix]
    private static void RenderTargetManualFinalize_Prefix(CriManaMovieControllerForUI __instance)
    {
        if (__instance == null)
            return;

        try
        {
            CleanupState(__instance.Pointer);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[VideoInterpolation] Finalize cleanup failed: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.PlayMovieImplementation))]
    [HarmonyPostfix]
    private static void PlayMovieImplementation_Postfix(string path)
    {
        Plugin.Log.LogInfo($"[VideoInterpolation] PlayMovie: {path} (enabled={Plugin.Config?.VideoFrameInterpolation?.Value ?? false})");
    }

    [HarmonyPatch(typeof(SoundManager), nameof(SoundManager.ReleaseMovie))]
    [HarmonyPrefix]
    private static void ReleaseMovie_Prefix()
    {
        try
        {
            CleanupAll();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[VideoInterpolation] ReleaseMovie cleanup failed: {ex.Message}");
        }
    }

    private static void RegisterController(CriManaMovieControllerForUI controller)
    {
        var key = controller.Pointer;
        var target = controller.target;
        if (target == null)
        {
            Plugin.Log.LogWarning($"[VideoInterpolation] RegisterController: target is null on '{controller.name}'");
            return;
        }

        bool isNew = false;
        if (!ActiveStates.TryGetValue(key, out var state))
        {
            state = new ControllerState();
            ActiveStates[key] = state;
            isNew = true;
        }

        state.Controller = controller;
        state.Target = target;

        if (isNew)
        {
            string shaderName = controller.material != null && controller.material.shader != null
                ? controller.material.shader.name
                : "<none>";
            Plugin.Log.LogInfo($"[VideoInterpolation] Registered controller '{controller.name}' target='{target.name}' ({target.GetType().Name}) shader='{shaderName}' matAvail={controller.isMaterialAvailable}");
        }
    }

    private static void ProcessFrameUpdate(ControllerState state)
    {
        var controller = state.Controller;
        var player = controller.player;
        var mat = controller.material;

        if (player == null || mat == null || !controller.isMaterialAvailable || !player.isFrameAvailable)
        {
            if (!state.LoggedBail)
            {
                state.LoggedBail = true;
                Plugin.Log.LogInfo($"[VideoInterpolation] Waiting: player={player != null} mat={mat != null} matAvail={controller.isMaterialAvailable} frameAvail={player?.isFrameAvailable} status={player?.status}");
            }
            return;
        }

        if (player.status != Player.Status.Playing)
        {
            SetOverlaysActive(state, false);
            return;
        }

        var movieInfo = player.movieInfo;
        var frameInfo = player.frameInfo;
        if (movieInfo == null || frameInfo == null)
        {
            if (!state.LoggedBail)
            {
                state.LoggedBail = true;
                Plugin.Log.LogInfo($"[VideoInterpolation] Waiting: movieInfo={movieInfo != null} frameInfo={frameInfo != null}");
            }
            return;
        }

        int width = (int)movieInfo.dispWidth;
        int height = (int)movieInfo.dispHeight;
        if (width <= 0 || height <= 0)
            return;

        if (!EnsureResources(state, width, height))
            return;

        int frameNo = frameInfo.frameNo;
        if (frameNo == state.LastFrameNo)
            return;

        // Compute source frame duration from movie framerate (e.g., 29970/1000 or 30000/1001)
        float fps = 30f;
        if (movieInfo.framerateN > 0 && movieInfo.framerateD > 0)
            fps = (float)movieInfo.framerateN / movieInfo.framerateD;
        else if (frameInfo.framerateN > 0 && frameInfo.framerateD > 0)
            fps = (float)frameInfo.framerateN / frameInfo.framerateD;

        if (fps < 1f || fps > 120f)
            fps = 30f;

        state.SourceFrameDuration = 1f / fps;

        bool sequential = state.HasFrame && frameNo == state.LastFrameNo + 1;
        var previousActive = RenderTexture.active;
        try
        {
            if (sequential)
            {
                // Swap so PrevRT holds the previous decoded frame with zero extra copy
                var temp = state.PrevRT;
                state.PrevRT = state.CurrRT;
                state.CurrRT = temp;

                Graphics.Blit(Texture2D.whiteTexture, state.CurrRT, mat);
            }
            else
            {
                // First frame or seek/loop jump: capture into both to avoid ghosting across cuts
                Graphics.Blit(Texture2D.whiteTexture, state.CurrRT, mat);
                Graphics.Blit(state.CurrRT, state.PrevRT);
            }
        }
        finally
        {
            RenderTexture.active = previousActive;
        }

        state.PrevImage.texture = state.PrevRT;
        state.CurrImage.texture = state.CurrRT;
        state.PrevImage.color = Color.white;
        state.CurrImage.color = new Color(1f, 1f, 1f, sequential ? 0f : 1f);
        SetOverlaysActive(state, true);

        state.LastFrameNo = frameNo;
        state.HasFrame = true;
        state.FrameElapsed = 0f;
        state.CapturedFrames++;

        if (!state.LoggedStart)
        {
            state.LoggedStart = true;
            var canvas = state.Target.canvas;
            Plugin.Log.LogInfo(
                $"[VideoInterpolation] Active! disp={width}x{height} buf={movieInfo.width}x{movieInfo.height} " +
                $"source={fps:F2}fps (frameNo={frameNo}) shader='{mat.shader?.name}' " +
                $"layer={state.PrevObj.layer} active={state.PrevObj.activeInHierarchy} " +
                $"canvasMode={canvas?.renderMode} rect={state.PrevImage.rectTransform.rect.size}"
            );
        }
    }

    private static bool EnsureResources(ControllerState state, int width, int height)
    {
        if (state.Target == null || state.Target.transform.parent == null)
            return false;

        if (state.PrevRT == null || state.CurrRT == null || state.Width != width || state.Height != height)
        {
            ReleaseRenderTextures(state);
            state.PrevRT = CreateRT(width, height, "PKCore_VideoPrevRT");
            state.CurrRT = CreateRT(width, height, "PKCore_VideoCurrRT");
            state.Width = width;
            state.Height = height;
            state.HasFrame = false;
            state.LastFrameNo = -1;
        }

        if (state.PrevObj == null || state.PrevImage == null)
        {
            state.PrevObj = CreateOverlayImage(state.Target, "PKCore_VideoPrevOverlay", out state.PrevImage);
        }

        if (state.CurrObj == null || state.CurrImage == null)
        {
            state.CurrObj = CreateOverlayImage(state.Target, "PKCore_VideoCurrOverlay", out state.CurrImage);
        }

        SyncOverlayRects(state);
        return state.PrevRT != null && state.CurrRT != null && state.PrevImage != null && state.CurrImage != null;
    }

    private static GameObject CreateOverlayImage(Graphic target, string name, out RawImage img)
    {
        var go = new GameObject(name);
        go.layer = target.gameObject.layer;
        go.transform.SetParent(target.transform.parent, false);

        var rect = go.AddComponent<RectTransform>();
        var layout = go.AddComponent<LayoutElement>();
        layout.ignoreLayout = true;

        img = go.AddComponent<RawImage>();
        img.raycastTarget = false;
        img.color = Color.white;
        img.uvRect = new Rect(0f, 0f, 1f, 1f);

        go.SetActive(false);
        return go;
    }

    private static void SetOverlaysActive(ControllerState state, bool active)
    {
        if (state.PrevObj != null && state.PrevObj.activeSelf != active)
            state.PrevObj.SetActive(active);
        if (state.CurrObj != null && state.CurrObj.activeSelf != active)
            state.CurrObj.SetActive(active);
    }

    private static void SyncOverlayRects(ControllerState state)
    {
        if (state.Target == null)
            return;

        var src = state.Target.rectTransform;
        if (src == null)
            return;

        int baseIdx = state.Target.transform.GetSiblingIndex();

        if (state.PrevImage != null && state.PrevObj != null)
        {
            CopyRect(src, state.PrevImage.rectTransform);
            int wantPrev = baseIdx + 1;
            if (state.PrevObj.transform.GetSiblingIndex() != wantPrev)
                state.PrevObj.transform.SetSiblingIndex(wantPrev);
        }

        if (state.CurrImage != null && state.CurrObj != null)
        {
            CopyRect(src, state.CurrImage.rectTransform);
            int wantCurr = baseIdx + 2;
            if (state.CurrObj.transform.GetSiblingIndex() != wantCurr)
                state.CurrObj.transform.SetSiblingIndex(wantCurr);
        }
    }

    private static void CopyRect(RectTransform src, RectTransform dst)
    {
        if (dst == null)
            return;

        dst.anchorMin = src.anchorMin;
        dst.anchorMax = src.anchorMax;
        dst.pivot = src.pivot;
        dst.anchoredPosition = src.anchoredPosition;
        dst.sizeDelta = src.sizeDelta;
        dst.localScale = src.localScale;
        dst.localRotation = src.localRotation;
    }

    private static RenderTexture CreateRT(int width, int height, string name)
    {
        var rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
        {
            name = name,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false
        };
        rt.Create();
        return rt;
    }

    private static void ReleaseRenderTextures(ControllerState state)
    {
        if (state.PrevRT != null)
        {
            state.PrevRT.Release();
            UnityEngine.Object.Destroy(state.PrevRT);
            state.PrevRT = null;
        }

        if (state.CurrRT != null)
        {
            state.CurrRT.Release();
            UnityEngine.Object.Destroy(state.CurrRT);
            state.CurrRT = null;
        }
    }

    private static void CleanupState(IntPtr key)
    {
        if (!ActiveStates.TryGetValue(key, out var state))
            return;

        if (state.CapturedFrames > 0)
            Plugin.Log.LogInfo($"[VideoInterpolation] Cleanup: captured {state.CapturedFrames} source frames.");

        ReleaseRenderTextures(state);

        if (state.PrevObj != null)
        {
            UnityEngine.Object.Destroy(state.PrevObj);
            state.PrevObj = null;
            state.PrevImage = null;
        }

        if (state.CurrObj != null)
        {
            UnityEngine.Object.Destroy(state.CurrObj);
            state.CurrObj = null;
            state.CurrImage = null;
        }

        ActiveStates.Remove(key);
    }

    private static void CleanupAll()
    {
        var keys = new List<IntPtr>(ActiveStates.Keys);
        foreach (var key in keys)
            CleanupState(key);
    }
}
