using System;
using System.Collections.Generic;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// MonoBehaviour that monitors a save point SpriteRenderer and ensures custom sprites are applied.
/// Handles fixed colors, per-room Random colors, Continuous animation-cycle color rotation, and live Settings changes.
/// </summary>
public class SavePointSpriteMonitor : MonoBehaviour
{
    private const string SavePointFramePrefix = "t_obj_savePoint_ball_";

    private SpriteRenderer spriteRenderer;
    private Sprite _lastVanillaSprite;
    private int _lastFrameNum = -1;
    private int _continuousVariantIndex = 0;
    private static bool hasLoggedGlowDisable = false; // Track if we've logged glow disable

    void OnEnable()
    {
        _lastFrameNum = -1;

        // Re-roll Random color whenever a save point becomes active in a newly entered/re-entered room
        if (CustomTexturePatch.IsSavePointRandomMode())
        {
            CustomTexturePatch.NotifySavePointRoomEntered(gameObject != null ? gameObject.name : "SavePoint");
        }
    }

    void Start()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
        {
            Plugin.Log.LogWarning("[SavePoint Monitor] No SpriteRenderer found on GameObject!");
            enabled = false;
            return;
        }

        if (spriteRenderer.sprite != null && !CustomTexturePatch.IsCustomSavePointSprite(spriteRenderer.sprite))
        {
            _lastVanillaSprite = spriteRenderer.sprite;
        }

        // Disable glow effect if configured
        if (Plugin.Config.DisableSavePointGlow.Value)
        {
            if (ApplyGlowState(transform, true) && !hasLoggedGlowDisable)
            {
                Plugin.Log.LogInfo("[SavePoint] ✓ Disabled save point glow effect");
                hasLoggedGlowDisable = true;
            }
        }

        if (CustomTexturePatch.IsSavePointDefaultMode())
        {
            enabled = false;
        }
    }

    /// <summary>
    /// Called when the user changes SavePointColor in the in-game Settings menu.
    /// </summary>
    public void OnSavePointColorSettingChanged()
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();

        _lastFrameNum = -1;

        if (CustomTexturePatch.IsSavePointDefaultMode())
        {
            if (spriteRenderer != null &&
                _lastVanillaSprite != null &&
                CustomTexturePatch.IsCustomSavePointSprite(spriteRenderer.sprite))
            {
                spriteRenderer.sprite = _lastVanillaSprite;
            }

            enabled = false;
            return;
        }

        if (CustomTexturePatch.IsSavePointContinuousMode())
        {
            _continuousVariantIndex = 0;
        }

        enabled = true;
    }

    private static bool ApplyGlowState(Transform origin, bool disableGlow)
    {
        if (origin == null)
            return false;

        // Navigate up to find the save point root, then find Glow_add
        Transform current = origin;
        while (current != null && !current.name.Contains("savePoint"))
        {
            current = current.parent;
        }

        if (current == null)
            return false;

        Transform glowTransform = current.Find("Fire_add/Glow_add") ?? current.Find("Particle_add/Glow_add");
        if (glowTransform == null)
            return false;

        bool targetActive = !disableGlow;
        if (glowTransform.gameObject.activeSelf != targetActive)
            glowTransform.gameObject.SetActive(targetActive);

        return true;
    }

    /// <summary>
    /// Immediately applies the current DisableSavePointGlow setting to all save points in the current scene.
    /// </summary>
    public static void ApplyGlowLive()
    {
        try
        {
            bool disableGlow = Plugin.Config.DisableSavePointGlow.Value;
            var monitors = UnityEngine.Object.FindObjectsOfType<SavePointSpriteMonitor>(true);
            if (monitors != null)
            {
                for (int i = 0; i < monitors.Length; i++)
                {
                    if (monitors[i] != null)
                        ApplyGlowState(monitors[i].transform, disableGlow);
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SavePoint Monitor] Failed to apply live glow toggle: {ex.Message}");
        }
    }

    private static bool TryParseSavePointFrame(string spriteName, out int frameNum)
    {
        frameNum = 0;
        if (string.IsNullOrEmpty(spriteName) || !spriteName.StartsWith(SavePointFramePrefix, StringComparison.Ordinal))
            return false;

        int start = SavePointFramePrefix.Length;
        if (start >= spriteName.Length)
            return false;

        int value = 0;
        for (int i = start; i < spriteName.Length; i++)
        {
            char c = spriteName[i];
            if (c < '0' || c > '9')
                return false;
            value = (value * 10) + (c - '0');
        }

        frameNum = value;
        return true;
    }

    void LateUpdate()
    {
        // Must check EVERY frame to fight the Animator
        // Flickering happens if we skip frames (Animator wins on skipped frames)
        if (spriteRenderer == null || spriteRenderer.sprite == null)
            return;

        if (CustomTexturePatch.IsSavePointDefaultMode())
        {
            if (_lastVanillaSprite != null && CustomTexturePatch.IsCustomSavePointSprite(spriteRenderer.sprite))
            {
                spriteRenderer.sprite = _lastVanillaSprite;
            }
            enabled = false;
            return;
        }

        Sprite currentSprite = spriteRenderer.sprite;
        if (!CustomTexturePatch.IsCustomSavePointSprite(currentSprite))
        {
            _lastVanillaSprite = currentSprite;
        }

        if (!TryParseSavePointFrame(currentSprite.name, out int frameNum))
            return;

        string targetVariant;
        if (CustomTexturePatch.IsSavePointContinuousMode())
        {
            List<string> variants = CustomTexturePatch.GetAvailableSavePointVariants(spectrumOrder: true);
            if (variants.Count == 0)
                return;

            // Advance to the next color variant whenever the animation finishes a full cycle and wraps around
            if (_lastFrameNum >= 0 && frameNum < _lastFrameNum)
            {
                _continuousVariantIndex = (_continuousVariantIndex + 1) % variants.Count;
            }

            _lastFrameNum = frameNum;
            targetVariant = variants[_continuousVariantIndex % variants.Count];
        }
        else
        {
            _lastFrameNum = frameNum;
            targetVariant = CustomTexturePatch.GetActiveSavePointColorVariant();
        }

        Sprite desiredSprite = CustomTexturePatch.GetSavePointSpriteForVariant(
            targetVariant,
            frameNum,
            _lastVanillaSprite != null ? _lastVanillaSprite : currentSprite
        );

        if (desiredSprite != null && spriteRenderer.sprite != desiredSprite)
        {
            spriteRenderer.sprite = desiredSprite;
        }
    }
}
