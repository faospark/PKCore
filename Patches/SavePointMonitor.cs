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
    private GameObject _auraObj;
    private SpriteRenderer _auraSr;
    private Color _currentAuraColor = new(0.40f, 0.78f, 1.0f, 1f);
    private bool _auraColorInitialized;
    private float _baseAuraScale = 1f;
    private static bool hasLoggedGlowMode;
    private static Sprite _radialAuraSprite;
    private static Material _additiveSpriteMat;
    private static bool _triedAdditiveMat;
    private float _auraDim = 1f;
    private float _proximityBlend = 0f;

    private static Sprite GetRadialAuraSprite()
    {
        if (_radialAuraSprite != null)
            return _radialAuraSprite;

        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            float dy = (y - half) / half;
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1.0f - r);
                // Smooth glowing core + soft outer halo ring (same formula as Leknaat's Gate Rune aura)
                float glow = a * a * (1.2f - 0.2f * r) + 0.35f * Mathf.Exp(-Mathf.Pow((r - 0.58f) / 0.14f, 2f));
                byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(glow * 255f), 0, 255);
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.hideFlags = HideFlags.HideAndDontSave;

        _radialAuraSprite = Sprite.Create(
            tex,
            new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f),
            100f
        );
        _radialAuraSprite.hideFlags = HideFlags.HideAndDontSave;
        return _radialAuraSprite;
    }

    private static Material GetAdditiveSpriteMaterial()
    {
        if (_additiveSpriteMat != null)
            return _additiveSpriteMat;
        if (_triedAdditiveMat)
            return null;
        _triedAdditiveMat = true;

        try
        {
            Shader sh = Shader.Find("Legacy Shaders/Particles/Additive")
                     ?? Shader.Find("Particles/Additive")
                     ?? Shader.Find("Mobile/Particles/Additive")
                     ?? Shader.Find("UI/Additive");
            if (sh != null)
            {
                _additiveSpriteMat = new Material(sh);
                _additiveSpriteMat.hideFlags = HideFlags.HideAndDontSave;
            }
        }
        catch { }

        return _additiveSpriteMat;
    }

    private static Color GetAuraColorForVariant(string variant)
    {
        if (string.IsNullOrEmpty(variant))
            return new Color(0.40f, 0.78f, 1.0f, 1f);

        return variant.ToLowerInvariant() switch
        {
            "black" or "dark" => new Color(0.42f, 0.36f, 0.65f, 1f),
            "blue" => new Color(0.28f, 0.58f, 1.0f, 1f),
            "cyan" => new Color(0.30f, 0.92f, 1.0f, 1f),
            "green" => new Color(0.28f, 0.95f, 0.48f, 1f),
            "navy" => new Color(0.22f, 0.36f, 0.88f, 1f),
            "pink" => new Color(1.0f, 0.44f, 0.78f, 1f),
            "purple" => new Color(0.76f, 0.38f, 1.0f, 1f),
            "red" => new Color(1.0f, 0.28f, 0.28f, 1f),
            "white" => new Color(0.95f, 0.97f, 1.0f, 1f),
            "yellow" => new Color(1.0f, 0.88f, 0.30f, 1f),
            _ => new Color(0.40f, 0.78f, 1.0f, 1f)
        };
    }

    private static SavePointGlowMode GetGlowMode()
    {
        return Plugin.Config?.SavePointGlow?.Value ?? SavePointGlowMode.Enhanced;
    }

    private void EnsureEnhancedAura()
    {
        if (spriteRenderer == null)
            return;

        if (_auraObj == null || _auraSr == null)
        {
            Transform existing = transform.Find("PKCore_SavePointAura");
            if (existing != null)
            {
                _auraObj = existing.gameObject;
                _auraSr = _auraObj.GetComponent<SpriteRenderer>();
            }
        }

        if (_auraObj == null)
        {
            _auraObj = new GameObject("PKCore_SavePointAura");
            _auraObj.layer = gameObject.layer;
            _auraObj.transform.SetParent(transform, false);
            _auraSr = _auraObj.AddComponent<SpriteRenderer>();
            _auraSr.sprite = GetRadialAuraSprite();
            var mat = GetAdditiveSpriteMaterial();
            if (mat != null)
                _auraSr.sharedMaterial = mat;
        }

        if (_auraSr == null)
            return;

        if (spriteRenderer.sortingLayerID != 0)
            _auraSr.sortingLayerID = spriteRenderer.sortingLayerID;
        _auraSr.sortingOrder = spriteRenderer.sortingOrder - 1;

        var spr = spriteRenderer.sprite;
        if (spr != null)
        {
            var b = spr.bounds;
            _auraObj.transform.localPosition = new Vector3(b.center.x, b.center.y, 0.05f);
            float dim = Mathf.Max(b.size.x, b.size.y);
            if (dim > 0.01f)
            {
                _auraDim = dim;
                // Radial aura sprite is 128px at 100 PPU = 1.28 units wide
                _baseAuraScale = (dim * 2.15f) / 1.28f;
            }
        }
    }

    private static Transform GetActivePlayerTransform()
    {
        try
        {
            if (GameDetection.IsGSD2())
            {
                var machicon = MACHICON_OnMapInitPatch.CurrentMachicon;
                var econ = machicon?.econ;
                if (econ != null && econ.ehuman != null && econ.ehuman.Count > 0)
                {
                    var opd = econ.ehuman[0]?.anime?.opdSprite;
                    if (opd != null)
                        return opd.transform;
                }
            }
            else if (GameDetection.IsGSD1())
            {
                var village = LiveMiniMapPatch.CurrentS1Village;
                if (village != null && village.Pointer != IntPtr.Zero)
                {
                    var opd = village.player?.anime_sprite?.opd_sprite;
                    if (opd != null)
                        return opd.transform;
                }
            }
        }
        catch { }

        return null;
    }

    private float ComputeTargetProximityBlend()
    {
        // Keep full bloom while actively interacting with the Save/Load menu
        if ((UISaveLoad1.Inst != null && UISaveLoad1.Inst.gameObject.activeInHierarchy) ||
            (UISaveLoad2.Inst != null && UISaveLoad2.Inst.gameObject.activeInHierarchy))
        {
            return 1f;
        }

        Transform playerTr = GetActivePlayerTransform();
        if (playerTr == null || _auraObj == null)
            return 0f;

        Vector3 auraPos = _auraObj.transform.position;
        Vector3 playerPos = playerTr.position;
        float dx = playerPos.x - auraPos.x;
        float dy = playerPos.y - auraPos.y;
        float dist = Mathf.Sqrt(dx * dx + dy * dy);

        // Scale-invariant thresholds based on the save point orb's world size
        float worldScale = Mathf.Max(0.1f, Mathf.Abs(transform.lossyScale.x));
        float refSize = Mathf.Max(0.25f, _auraDim * worldScale);
        float nearDist = refSize * 1.4f;
        float farDist = refSize * 3.0f;

        float t = 1f - Mathf.Clamp01((dist - nearDist) / Math.Max(0.01f, farDist - nearDist));
        return t * t * (3f - 2f * t);
    }

    private void UpdateEnhancedAuraVisual(string activeVariant, bool snapColor = false)
    {
        if (_auraObj == null || _auraSr == null || !_auraObj.activeSelf)
            return;

        Color targetColor = GetAuraColorForVariant(activeVariant);
        if (snapColor || !_auraColorInitialized)
        {
            _currentAuraColor = targetColor;
            _auraColorInitialized = true;
            _proximityBlend = ComputeTargetProximityBlend();
        }
        else
        {
            _currentAuraColor = Color.Lerp(_currentAuraColor, targetColor, Time.unscaledDeltaTime * 5f);
            float targetBlend = ComputeTargetProximityBlend();
            _proximityBlend = Mathf.Lerp(_proximityBlend, targetBlend, Time.unscaledDeltaTime * 6f);
        }

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.8f + (GetInstanceID() & 0xFF) * 0.1f);
        // Smaller, subtler ambient glow when not near/interacting; full radiant bloom when close/interacting
        float sizeMult = Mathf.Lerp(0.58f, 1.08f, _proximityBlend);
        float pulseAmp = Mathf.Lerp(0.08f, 0.16f, _proximityBlend);
        float scale = _baseAuraScale * sizeMult * (0.94f + pulseAmp * pulse);
        _auraObj.transform.localScale = new Vector3(scale, scale, 1f);

        float baseAlpha = Mathf.Lerp(0.28f, 0.52f, _proximityBlend);
        float alphaPulse = Mathf.Lerp(0.12f, 0.24f, _proximityBlend);
        _auraSr.color = new Color(
            _currentAuraColor.r,
            _currentAuraColor.g,
            _currentAuraColor.b,
            baseAlpha + alphaPulse * pulse
        );
    }

    private string GetCurrentTargetVariantForAura()
    {
        if (CustomTexturePatch.IsSavePointDefaultMode())
            return "default";

        if (CustomTexturePatch.IsSavePointContinuousMode())
        {
            List<string> variants = CustomTexturePatch.GetAvailableSavePointVariants(spectrumOrder: true);
            if (variants.Count > 0)
                return variants[_continuousVariantIndex % variants.Count];
        }

        return CustomTexturePatch.GetActiveSavePointColorVariant();
    }

    private void ApplyGlowForThisMonitor(SavePointGlowMode mode, bool snapColor = false)
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();

        bool enableVanillaGlow = (mode == SavePointGlowMode.Vanilla);
        ApplyGlowState(transform, !enableVanillaGlow);

        if (mode == SavePointGlowMode.Enhanced)
        {
            EnsureEnhancedAura();
            if (_auraObj != null && !_auraObj.activeSelf)
                _auraObj.SetActive(true);
            UpdateEnhancedAuraVisual(GetCurrentTargetVariantForAura(), snapColor);
            enabled = true;
        }
        else
        {
            if (_auraObj != null && _auraObj.activeSelf)
                _auraObj.SetActive(false);

            if (CustomTexturePatch.IsSavePointDefaultMode())
                enabled = false;
        }
    }

    void OnDestroy()
    {
        if (_auraObj != null)
        {
            UnityEngine.Object.Destroy(_auraObj);
            _auraObj = null;
            _auraSr = null;
        }
    }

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

        SavePointGlowMode glowMode = GetGlowMode();
        ApplyGlowForThisMonitor(glowMode, snapColor: true);
        if (!hasLoggedGlowMode)
        {
            Plugin.Log.LogInfo($"[SavePoint] Applied save point glow mode: {glowMode}");
            hasLoggedGlowMode = true;
        }

        if (CustomTexturePatch.IsSavePointDefaultMode() && glowMode != SavePointGlowMode.Enhanced)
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
        SavePointGlowMode glowMode = GetGlowMode();

        if (CustomTexturePatch.IsSavePointDefaultMode())
        {
            if (spriteRenderer != null &&
                _lastVanillaSprite != null &&
                CustomTexturePatch.IsCustomSavePointSprite(spriteRenderer.sprite))
            {
                spriteRenderer.sprite = _lastVanillaSprite;
            }

            ApplyGlowForThisMonitor(glowMode, snapColor: true);
            enabled = (glowMode == SavePointGlowMode.Enhanced);
            return;
        }

        if (CustomTexturePatch.IsSavePointContinuousMode())
        {
            _continuousVariantIndex = 0;
        }

        ApplyGlowForThisMonitor(glowMode, snapColor: true);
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
    /// Immediately applies the current SavePointGlow setting to all save points in the current scene.
    /// </summary>
    public static void ApplyGlowLive()
    {
        try
        {
            SavePointGlowMode mode = GetGlowMode();
            var monitors = UnityEngine.Object.FindObjectsOfType<SavePointSpriteMonitor>(true);
            if (monitors != null)
            {
                for (int i = 0; i < monitors.Length; i++)
                {
                    if (monitors[i] != null)
                        monitors[i].ApplyGlowForThisMonitor(mode, snapColor: true);
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SavePoint Monitor] Failed to apply live glow mode: {ex.Message}");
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

        SavePointGlowMode glowMode = GetGlowMode();

        if (CustomTexturePatch.IsSavePointDefaultMode())
        {
            if (_lastVanillaSprite != null && CustomTexturePatch.IsCustomSavePointSprite(spriteRenderer.sprite))
            {
                spriteRenderer.sprite = _lastVanillaSprite;
            }

            if (glowMode == SavePointGlowMode.Enhanced)
            {
                UpdateEnhancedAuraVisual("default");
            }
            else
            {
                enabled = false;
            }
            return;
        }

        Sprite currentSprite = spriteRenderer.sprite;
        if (!CustomTexturePatch.IsCustomSavePointSprite(currentSprite))
        {
            _lastVanillaSprite = currentSprite;
        }

        if (!TryParseSavePointFrame(currentSprite.name, out int frameNum))
        {
            if (glowMode == SavePointGlowMode.Enhanced)
                UpdateEnhancedAuraVisual(GetCurrentTargetVariantForAura());
            return;
        }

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

        if (glowMode == SavePointGlowMode.Enhanced)
        {
            UpdateEnhancedAuraVisual(targetVariant);
        }
    }
}
