using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches;

/// <summary>
/// Reusable, lightweight top-right uGUI toast notification system for PKCore.
/// Any patch (screenshots, hotkeys, Cook-Off cooldown ready, Richmond investigation, etc.)
/// can call ToastNotification.Show("message").
/// </summary>
public static class ToastNotification
{
    private const float DefaultHoldSeconds = 2.0f;
    private const float FadeSeconds = 0.4f;

    private static GameObject _canvasGo;
    private static CanvasGroup _group;
    private static TextMeshProUGUI _text;
    private static float _timer;
    private static int _delayFrames;
    private static float _pendingHoldSeconds;

    public static void Show(string message, float holdSeconds = DefaultHoldSeconds, int delayFrames = 0)
    {
        if (string.IsNullOrEmpty(message))
            return;

        try
        {
            EnsureUi();
            _text.text = message;
            _pendingHoldSeconds = holdSeconds;

            if (delayFrames > 0)
            {
                _group.alpha = 0f;
                _canvasGo.SetActive(false);
                _delayFrames = delayFrames;
            }
            else
            {
                _delayFrames = 0;
                _group.alpha = 1f;
                _timer = holdSeconds + FadeSeconds;
                _canvasGo.SetActive(true);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Toast] Failed to show notification: {ex.Message}");
        }
    }

    public static void HideImmediate()
    {
        _delayFrames = 0;
        _timer = 0f;
        if (_group != null)
            _group.alpha = 0f;
        if (_canvasGo != null)
            _canvasGo.SetActive(false);
    }

    public static void Update()
    {
        if (_delayFrames > 0)
        {
            _delayFrames--;
            if (_delayFrames == 0 && _canvasGo != null && _group != null)
            {
                _group.alpha = 1f;
                _timer = _pendingHoldSeconds + FadeSeconds;
                _canvasGo.SetActive(true);
            }
            return;
        }

        if (_timer <= 0f || _canvasGo == null || _group == null)
            return;

        _timer -= Time.unscaledDeltaTime;
        if (_timer <= 0f)
        {
            HideImmediate();
            return;
        }

        _group.alpha = _timer < FadeSeconds ? Mathf.Clamp01(_timer / FadeSeconds) : 1f;
    }

    private static void EnsureUi()
    {
        if (_canvasGo != null && _group != null && _text != null)
            return;

        _canvasGo = new GameObject("PKCore_ToastNotificationCanvas");
        UnityEngine.Object.DontDestroyOnLoad(_canvasGo);

        var canvas = _canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32760;

        var scaler = _canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        var panelGo = new GameObject("ToastPanel");
        panelGo.transform.SetParent(_canvasGo.transform, false);

        var panelRect = panelGo.AddComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(1f, 1f);
        panelRect.anchorMax = new Vector2(1f, 1f);
        panelRect.pivot = new Vector2(1f, 1f);
        panelRect.anchoredPosition = new Vector2(-24f, -24f);

        var bg = panelGo.AddComponent<Image>();
        bg.color = new Color(0.06f, 0.06f, 0.08f, 0.85f);
        bg.raycastTarget = false;

        var layout = panelGo.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(18, 18, 10, 10);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        var fitter = panelGo.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        _group = panelGo.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        _group.interactable = false;

        var textGo = new GameObject("ToastText");
        textGo.transform.SetParent(panelGo.transform, false);

        _text = textGo.AddComponent<TextMeshProUGUI>();
        var existingTmp = UnityEngine.Object.FindObjectOfType<TextMeshProUGUI>();
        if (existingTmp != null && existingTmp.font != null)
            _text.font = existingTmp.font;
        _text.fontSize = 16f;
        _text.alignment = TextAlignmentOptions.Center;
        _text.color = Color.white;
        _text.raycastTarget = false;
        _text.enableWordWrapping = false;

        _canvasGo.SetActive(false);
    }
}
