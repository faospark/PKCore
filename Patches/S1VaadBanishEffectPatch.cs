extern alias GSD1;

using BepInEx;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PKCore.Patches
{
    /// <summary>
    /// Enhances the Suikoden 1 pre-finale Gregminster cutscene (vaad, maps 0 & 1) where Leknaat
    /// and Joshua banish Windy's summoned monsters, using the game's native OPDSprite shader/material
    /// capabilities plus floating True Rune emblems:
    ///
    ///   - vaad map[1] (Liberation Army side):
    ///       * Stage 1 (tmpEventFlagS[33] bit 0): Leknaat (chara_no=118) emits a pulsing cyan-white
    ///         Gate Rune aura and manifests the glowing Gate Rune emblem (rune_gate.png).
    ///       * Stage 2 (tmpEventFlagS[33] bit 2): Joshua (chara_no=77) emits a pulsing golden-amber
    ///         Dragon Rune aura and manifests the glowing Dragon Rune emblem (rune_dragon.png)
    ///         resonating alongside Leknaat's Gate Rune.
    ///
    ///   - vaad map[0] (Imperial Army / Monster side):
    ///       * Wave 1 (tmpEventFlagS[33] bit 1): The 5 targeted monsters (NPCs 11, 12, 14, 17, 10;
    ///         strictly filtered to summoned monster sprites chara_no 180..186) pulse with a
    ///         cyan-white Gate Rune glow a few at a time, then dissolve upward into light.
    ///       * Wave 2 (tmpEventFlagS[33] bit 3): All remaining summoned monsters (chara_no 180..186)
    ///         ignite in a surging golden-cyan Dragon+Gate Rune glow and dissolve across the field.
    ///
    /// Applies in both normal Suikoden 1 gameplay and the Event Viewer.
    /// </summary>
    [HarmonyPatch]
    public static class S1VaadBanishEffectPatch
    {
        private const int VAAD_AREA = 0;
        private const int VAAD_VIL = 11;
        private const int VAAD_MAP_MONSTERS = 0;
        private const int VAAD_MAP_CASTERS = 1;

        private const int MONSTER_CHARA_MIN = 180;
        private const int MONSTER_CHARA_MAX = 186;

        private const int CHARA_LEKNAAT = 118;
        private const int CHARA_JOSHUA = 77;

        // In vaad.json, eventDat has leading script-only entries (4 on map[0], 7 on map[1])
        // before the flag1==3 NPC entries that populate Village_c.map_human[0..N-1]:
        //   map[0]: map_human[9..33]  == eventDat[13..37] (image 180..186 = 25 summoned monsters)
        //   map[1]: map_human[4]      == eventDat[11]     (image 118 = Leknaat)
        //   map[1]: map_human[5]      == eventDat[12]     (image 77  = Joshua)
        private const int MAP0_SCRIPT_OFFSET = 4;
        private const int MAP1_SCRIPT_OFFSET = 7;
        private const int MAP1_NPC_LEKNAAT = 4;
        private const int MAP1_NPC_JOSHUA = 5;

        // Exact Wave 1 banish NPC indices (0-based in map_human / EVENTCOUT) from vaad.json map[0] ev[2]
        private static readonly int[] Wave1Targets = { 11, 12, 14, 17, 10 };

        private sealed class DissolveState
        {
            public OPDSprite Sprite;
            public float Elapsed;
            public float Delay;
            public float Duration;
            public Color GlowColor;
            public Vector2 BaseScale;
            public bool Finished;
        }

        private sealed class CasterAuraVisual
        {
            public OPDSprite CasterSprite;
            public Renderer CasterRenderer;
            public GameObject AuraObj;
            public SpriteRenderer AuraRenderer;
            public GameObject RuneObj;
            public SpriteRenderer RuneRenderer;
            public float Elapsed;
            public Color AuraColor;
            public Color RuneColor;
            public bool PrimedMaterial;
            public float CharHeight;
        }

        private static int _currentVaadMap = -1; // -1 = not on vaad, 0 = monsters, 1 = casters
        private static int _activeWave;          // 0 = none, 1 = Leknaat, 2 = Joshua + Leknaat
        private static float _waveElapsed;

        // Monster tracking (map 0)
        private static readonly Dictionary<IntPtr, int> _trackedMonsterSprites = new();
        private static readonly Dictionary<int, OPDSprite> _monsterSpritesById = new();
        private static readonly Dictionary<IntPtr, DissolveState> _dissolving = new();
        private static readonly HashSet<IntPtr> _glowPrimed = new();
        private static bool _suppressSetDrawIntercept;

        // Caster aura & rune visuals (map 1)
        private static CasterAuraVisual _leknaatVisual;
        private static CasterAuraVisual _joshuaVisual;

        // Cached sprites (persisted across scene loads)
        private static Sprite _gateRuneSprite;
        private static Sprite _dragonRuneSprite;
        private static Sprite _radialAuraSprite;
        private static bool _triedLoadGateRune;
        private static bool _triedLoadDragonRune;

        private static string GetEventViewerDir()
        {
            // 1. Primary: {GameRoot}\PKCore\EventViewer
            string pkcoreDir = Path.Combine(Paths.GameRootPath, "PKCore", "EventViewer");
            if (Directory.Exists(pkcoreDir))
                return pkcoreDir;

            string asmPath = typeof(Plugin).Assembly.Location;
            try
            {
                if (!string.IsNullOrEmpty(asmPath))
                {
                    var linkTarget = File.ResolveLinkTarget(asmPath, true);
                    if (linkTarget != null)
                    {
                        string targetDir = Path.GetDirectoryName(linkTarget.FullName);
                        if (!string.IsNullOrEmpty(targetDir))
                        {
                            string besideTarget = Path.Combine(targetDir, "EventViewer");
                            if (Directory.Exists(besideTarget))
                                return besideTarget;
                        }
                    }
                }
            }
            catch { }

            string asmDir = Path.GetDirectoryName(asmPath) ?? Paths.PluginPath;
            string besideDll = Path.Combine(asmDir, "EventViewer");
            if (Directory.Exists(besideDll))
                return besideDll;

            return Path.Combine(Paths.PluginPath, "PKCore", "EventViewer");
        }

        private static Sprite LoadRuneSprite(string filename, ref Sprite cache, ref bool tried)
        {
            if (cache != null)
                return cache;
            if (tried)
                return null;
            tried = true;

            try
            {
                string dir = GetEventViewerDir();
                string baseName = Path.GetFileNameWithoutExtension(filename);
                string ddsPath = Path.Combine(dir, baseName + ".dds");
                string pngPath = Path.Combine(dir, baseName + ".png");

                Texture2D tex = null;
                string loadedPath = null;

                if (File.Exists(ddsPath))
                {
                    tex = DDSLoader.LoadDDS(ddsPath);
                    loadedPath = ddsPath;
                }
                else if (File.Exists(pngPath))
                {
                    byte[] bytes = File.ReadAllBytes(pngPath);
                    tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(tex, bytes, false))
                    {
                        UnityEngine.Object.Destroy(tex);
                        tex = null;
                    }
                    else
                    {
                        loadedPath = pngPath;
                    }
                }

                if (tex == null)
                    return null;

                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.hideFlags = HideFlags.HideAndDontSave;

                cache = Sprite.Create(
                    tex,
                    new Rect(0, 0, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f),
                    100f
                );
                cache.hideFlags = HideFlags.HideAndDontSave;
                Plugin.Log?.LogInfo($"[S1VaadBanishEffect] Loaded True Rune emblem: {loadedPath} ({tex.width}x{tex.height})");
                return cache;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1VaadBanishEffect] Failed to load rune '{filename}': {ex}");
                return null;
            }
        }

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
                    // Smooth glowing core + soft outer halo ring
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

        private static int GetCurrentVaadMap()
        {
            var p = GSD1::OldSrcBase.game_work?.party_data;
            if (p == null || p.area_no != VAAD_AREA || p.vil_no != VAAD_VIL)
                return -1;
            if (p.map_no == VAAD_MAP_MONSTERS || p.map_no == VAAD_MAP_CASTERS)
                return p.map_no;
            return -1;
        }

        private static void CleanupCasterVisual(ref CasterAuraVisual vis)
        {
            if (vis == null)
                return;

            try
            {
                if (vis.CasterSprite != null && vis.PrimedMaterial)
                {
                    vis.CasterSprite.SetMaterial(OPDSprite.MaterialType.Normal);
                    vis.CasterSprite.SetWhite(0f);
                    vis.CasterSprite.SetColor(Color.white);
                }
            }
            catch { }

            try { if (vis.AuraObj != null) UnityEngine.Object.Destroy(vis.AuraObj); } catch { }
            try { if (vis.RuneObj != null) UnityEngine.Object.Destroy(vis.RuneObj); } catch { }
            vis = null;
        }

        private static void ResetState()
        {
            // Restore any modified monster OPDSprites cleanly before clearing
            foreach (var opd in _monsterSpritesById.Values)
            {
                if (opd == null) continue;
                try
                {
                    if (_glowPrimed.Contains(opd.Pointer) || _dissolving.ContainsKey(opd.Pointer))
                    {
                        opd.SetMaterial(OPDSprite.MaterialType.Normal);
                        opd.SetWhite(0f);
                        opd.SetColor(Color.white);
                    }
                }
                catch { }
            }

            CleanupCasterVisual(ref _leknaatVisual);
            CleanupCasterVisual(ref _joshuaVisual);

            _currentVaadMap = -1;
            _activeWave = 0;
            _waveElapsed = 0f;
            _trackedMonsterSprites.Clear();
            _monsterSpritesById.Clear();
            _dissolving.Clear();
            _glowPrimed.Clear();
        }

        private static int GetNpcEventImage(GSD1::Village_c village, int mapNo, int mapHumanIdx)
        {
            if (village == null || mapHumanIdx < 0)
                return -1;

            try
            {
                var edArr = village.vil?.eventData;
                if (edArr != null && mapNo >= 0 && mapNo < edArr.Length)
                {
                    var evList = edArr[mapNo]?.eventDat;
                    int offset = mapNo == VAAD_MAP_MONSTERS ? MAP0_SCRIPT_OFFSET : MAP1_SCRIPT_OFFSET;
                    int evIdx = mapHumanIdx + offset;
                    if (evList != null && evIdx >= 0 && evIdx < evList.Count)
                    {
                        var ev = evList[evIdx];
                        if (ev != null)
                            return ev.image;
                    }
                }
            }
            catch { }

            return -1;
        }

        private static readonly string[] MonsterAtlasPrefixes =
        {
            "vaad_map_00_01_atlas",
            "vaad_map_00_02_atlas",
            "vaad_map_00_03_atlas",
            "vaad_map_00_04_atlas",
            "vaad_map_00_05_atlas",
            "vaad_map_00_09_atlas",
            "vaad_map_00_10_atlas"
        };

        private static bool HasMonsterAtlasTexture(OPDSprite opd)
        {
            if (opd == null)
                return false;

            try
            {
                var r = opd.GetComponentInChildren<Renderer>(true);
                var tex = r?.sharedMaterial?.mainTexture;
                string texName = tex?.name;
                if (string.IsNullOrEmpty(texName))
                    return false;

                for (int i = 0; i < MonsterAtlasPrefixes.Length; i++)
                {
                    if (texName.IndexOf(MonsterAtlasPrefixes[i], StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            catch { }

            return false;
        }

        private static bool IsSummonedMonster(GSD1::Village_c village, int mapHumanIdx, OPDSprite opd)
        {
            if (HasMonsterAtlasTexture(opd))
                return true;

            var humans = village?.map_human;
            if (humans == null || humans.Count < 30)
                return false;

            int img = GetNpcEventImage(village, VAAD_MAP_MONSTERS, mapHumanIdx);
            return img >= MONSTER_CHARA_MIN && img <= MONSTER_CHARA_MAX;
        }

        private static void CacheMonsterSprites(GSD1::Village_c village)
        {
            var humans = village?.map_human;
            if (humans == null || humans.Count < 30)
                return;

            int added = 0;
            for (int id = 0; id < humans.Count; id++)
            {
                var h = humans[id];
                var opd = h?.anime_sprite?.opd_sprite;
                if (opd == null)
                    continue;

                if (_monsterSpritesById.TryGetValue(id, out var existing) && existing != null && existing.Pointer == opd.Pointer)
                    continue;

                if (!IsSummonedMonster(village, id, opd))
                    continue;

                _monsterSpritesById[id] = opd;
                _trackedMonsterSprites[opd.Pointer] = id;
                added++;
            }

            if (added > 0)
                Plugin.Log?.LogInfo($"[S1VaadBanishEffect] Cached {added} summoned monster sprites on vaad map[0] (total={_monsterSpritesById.Count}).");
        }

        private static OPDSprite FindCasterSprite(GSD1::Village_c village, int targetNpcIdx, int expectedImageId)
        {
            var humans = village?.map_human;
            if (humans == null)
                return null;

            if (targetNpcIdx >= 0 && targetNpcIdx < humans.Count)
            {
                int img = GetNpcEventImage(village, VAAD_MAP_CASTERS, targetNpcIdx);
                if (img == expectedImageId || img == -1)
                    return humans[targetNpcIdx]?.anime_sprite?.opd_sprite;
            }

            return null;
        }

        private static Material _additiveSpriteMat;
        private static bool _triedAdditiveMat;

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
                    Plugin.Log?.LogInfo($"[S1VaadBanishEffect] Using additive shader '{sh.name}' for ethereal rune/aura glow.");
                }
            }
            catch { }

            return _additiveSpriteMat;
        }

        private static bool TryGetCasterWorldBounds(OPDSprite opd, ref Renderer cachedRenderer, out Vector3 worldCenter, out float worldTopY, out float charHeight)
        {
            worldCenter = Vector3.zero;
            worldTopY = 0f;
            charHeight = 48f;

            if (opd == null)
                return false;

            try
            {
                if (cachedRenderer == null)
                    cachedRenderer = opd.GetComponentInChildren<Renderer>(true);

                if (cachedRenderer != null)
                {
                    var b = cachedRenderer.bounds;
                    if (b.size.y > 0.01f)
                    {
                        worldCenter = b.center;
                        worldTopY = b.max.y;
                        charHeight = b.size.y;
                        return true;
                    }
                }

                // Fallback: transform position + local bounds
                var tr = opd.transform;
                var lb = opd.GetBounds();
                if (tr != null)
                {
                    worldCenter = tr.TransformPoint(lb.center);
                    charHeight = lb.size.y > 0.01f ? lb.size.y : 48f;
                    worldTopY = worldCenter.y + charHeight * 0.5f;
                    return true;
                }
            }
            catch { }

            return false;
        }

        private static CasterAuraVisual EnsureCasterVisual(
            GSD1::Village_c village,
            int npcIdx,
            int expectedImageId,
            Sprite runeSprite,
            Color auraColor,
            Color runeColor,
            ref CasterAuraVisual vis)
        {
            if (vis != null && vis.CasterSprite != null)
                return vis;

            var opd = FindCasterSprite(village, npcIdx, expectedImageId);
            if (opd == null)
                return null;

            var tr = opd.transform;
            if (tr == null)
                return null;

            Renderer casterMr = null;
            TryGetCasterWorldBounds(opd, ref casterMr, out var worldCenter, out float worldTopY, out float charHeight);

            int baseOrder = opd.sortingOrder;
            int layer = casterMr != null ? casterMr.gameObject.layer : tr.gameObject.layer;
            int sortingLayerId = casterMr != null ? casterMr.sortingLayerID : 0;
            if (casterMr != null && casterMr.sortingOrder != 0)
                baseOrder = casterMr.sortingOrder;

            Material addMat = GetAdditiveSpriteMaterial();

            // Create pulsing translucent radial aura halo centered on the caster
            var auraObj = new GameObject($"PKCore_Aura_{expectedImageId}");
            auraObj.layer = layer;
            auraObj.transform.position = new Vector3(worldCenter.x, worldCenter.y, worldCenter.z + 0.05f);
            var auraSr = auraObj.AddComponent<SpriteRenderer>();
            auraSr.sprite = GetRadialAuraSprite();
            if (addMat != null) auraSr.sharedMaterial = addMat;
            if (sortingLayerId != 0) auraSr.sortingLayerID = sortingLayerId;
            auraSr.sortingOrder = baseOrder - 1;
            auraSr.color = new Color(auraColor.r, auraColor.g, auraColor.b, 0f);

            // Create floating translucent True Rune emblem directly above the caster's head
            GameObject runeObj = null;
            SpriteRenderer runeSr = null;
            if (runeSprite != null)
            {
                runeObj = new GameObject($"PKCore_Rune_{expectedImageId}");
                runeObj.layer = layer;
                runeObj.transform.position = new Vector3(worldCenter.x, worldTopY + charHeight * 0.30f, worldCenter.z - 0.1f);
                runeSr = runeObj.AddComponent<SpriteRenderer>();
                runeSr.sprite = runeSprite;
                if (addMat != null) runeSr.sharedMaterial = addMat;
                if (sortingLayerId != 0) runeSr.sortingLayerID = sortingLayerId;
                runeSr.sortingOrder = 5000;
                runeSr.color = new Color(runeColor.r, runeColor.g, runeColor.b, 0f);
                runeSr.enabled = false;
            }

            auraSr.enabled = false;

            // Do NOT touch opd's material/white/color on vaad map[1] — casters keep natural sprite colors
            // with only their dedicated aura + rune, and no Allied soldier can ever glow.
            Plugin.Log?.LogInfo($"[S1VaadBanishEffect] Attached aura & rune to npc={npcIdx} (img={expectedImageId}, charHeight={charHeight:F2}, worldCenter={worldCenter}, topY={worldTopY:F2}, sortOrder={baseOrder})");

            vis = new CasterAuraVisual
            {
                CasterSprite = opd,
                CasterRenderer = casterMr,
                AuraObj = auraObj,
                AuraRenderer = auraSr,
                RuneObj = runeObj,
                RuneRenderer = runeSr,
                Elapsed = 0f,
                AuraColor = auraColor,
                RuneColor = runeColor,
                PrimedMaterial = false,
                CharHeight = charHeight
            };
            return vis;
        }

        private static bool IsWorldPointInCamera(Vector3 worldPos)
        {
            try
            {
                Camera cam = Camera.main;
                if (cam == null && Camera.allCamerasCount > 0)
                    cam = Camera.allCameras[0];
                if (cam == null)
                    return true;

                Vector3 vp = cam.WorldToViewportPoint(worldPos);
                return vp.z > 0f && vp.x >= -0.02f && vp.x <= 1.02f && vp.y >= -0.02f && vp.y <= 1.02f;
            }
            catch
            {
                return true;
            }
        }

        private static void UpdateCasterVisual(CasterAuraVisual vis, float dt, float phaseOffset, bool resonantBoost)
        {
            if (vis == null || vis.CasterSprite == null)
                return;

            // Live world bounds from the actual rendered MeshRenderer — stays centered on Leknaat and follows Joshua as he walks
            TryGetCasterWorldBounds(vis.CasterSprite, ref vis.CasterRenderer, out var worldCenter, out float worldTopY, out float charHeight);
            vis.CharHeight = charHeight;

            bool visible = vis.CasterSprite.drawCheck
                && vis.CasterSprite.gameObject.activeInHierarchy
                && (vis.CasterRenderer == null || (vis.CasterRenderer.enabled && vis.CasterRenderer.gameObject.activeInHierarchy))
                && IsWorldPointInCamera(worldCenter);
            if (!visible)
            {
                if (vis.AuraRenderer != null) vis.AuraRenderer.enabled = false;
                if (vis.RuneRenderer != null) vis.RuneRenderer.enabled = false;
                return;
            }

            if (vis.AuraRenderer != null) vis.AuraRenderer.enabled = true;
            if (vis.RuneRenderer != null) vis.RuneRenderer.enabled = true;

            vis.Elapsed += dt;
            float fadeIn = Mathf.Clamp01(vis.Elapsed / 0.85f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(vis.Elapsed * (resonantBoost ? 6.5f : 4.5f) + phaseOffset);

            int curSortOrder = vis.CasterRenderer != null && vis.CasterRenderer.sortingOrder != 0
                ? vis.CasterRenderer.sortingOrder
                : vis.CasterSprite.sortingOrder;

            // Translucent radial aura halo pulsing around the caster (128px @ 100 PPU = 1.28 units base)
            if (vis.AuraRenderer != null && vis.AuraObj != null)
            {
                float auraAlpha = fadeIn * (resonantBoost ? (0.42f + 0.22f * pulse) : (0.32f + 0.18f * pulse));
                var ac = vis.AuraColor;
                ac.a = auraAlpha;
                vis.AuraRenderer.color = ac;
                vis.AuraRenderer.sortingOrder = curSortOrder - 1;

                vis.AuraObj.transform.position = new Vector3(worldCenter.x, worldCenter.y, worldCenter.z + 0.05f);
                float desiredDia = charHeight * ((resonantBoost ? 1.55f : 1.40f) + 0.15f * pulse);
                float auraScale = desiredDia / 1.28f;
                vis.AuraObj.transform.localScale = new Vector3(auraScale, auraScale, 1f);
            }

            // Floating see-through True Rune emblem directly above the caster's head (no rotation/sway)
            if (vis.RuneRenderer != null && vis.RuneObj != null)
            {
                float runeFade = Mathf.Clamp01((vis.Elapsed - 0.15f) / 0.80f);
                // See-through ethereal transparency (0.48..0.64) so the background shows softly through the rune
                var rc = vis.RuneColor;
                rc.a = runeFade * (resonantBoost ? (0.54f + 0.14f * pulse) : (0.48f + 0.14f * pulse));
                vis.RuneRenderer.color = rc;

                float floatBob = charHeight * 0.04f * Mathf.Sin(vis.Elapsed * 2.2f + phaseOffset);
                vis.RuneObj.transform.position = new Vector3(worldCenter.x, worldTopY + charHeight * 0.30f + floatBob, worldCenter.z - 0.1f);

                // 512px @ 100 PPU = 5.12 units base -> ~0.65x..0.72x character height
                float desiredSize = charHeight * Mathf.Lerp(0.45f, resonantBoost ? 0.72f : 0.65f, runeFade) * (1.0f + 0.03f * pulse);
                float runeScale = desiredSize / 5.12f;
                vis.RuneObj.transform.localScale = new Vector3(runeScale, runeScale, 1f);
                vis.RuneObj.transform.localRotation = Quaternion.identity;
            }
        }

        private static void BeginDissolve(OPDSprite opd, int npcId, int wave)
        {
            if (opd == null || _dissolving.ContainsKey(opd.Pointer))
                return;

            // Wave 1 (Leknaat): ethereal cyan-white Gate Rune light
            // Wave 2 (Joshua + Leknaat): radiant golden-amber + cyan Dragon/Gate Rune surge
            Color glowColor = wave == 1
                ? new Color(0.55f, 0.92f, 1.0f, 1.0f)
                : ((npcId % 2 == 0)
                    ? new Color(1.0f, 0.82f, 0.35f, 1.0f)
                    : new Color(0.65f, 0.95f, 1.0f, 1.0f));

            // Slight stagger on Wave 2 so the 25 monsters ripple across the battlefield
            float delay = wave == 2 ? (Mathf.Max(0, npcId - 9) * 0.03f) : 0f;
            float duration = wave == 2 ? 0.85f : 0.65f;

            Vector2 baseScale = Vector2.one;
            try
            {
                var tr = opd.transform;
                if (tr != null)
                    baseScale = new Vector2(tr.localScale.x, tr.localScale.y);
            }
            catch { }

            try
            {
                opd.SetMaterial(OPDSprite.MaterialType.Add);
                opd.SetWhite(0.85f);
                opd.SetColor(glowColor);
            }
            catch { }

            _dissolving[opd.Pointer] = new DissolveState
            {
                Sprite = opd,
                Elapsed = 0f,
                Delay = delay,
                Duration = duration,
                GlowColor = glowColor,
                BaseScale = baseScale,
                Finished = false
            };
        }

        // =====================================================================
        // 1. Reset on village_init / village_exit
        // =====================================================================

        [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.village_init))]
        [HarmonyPrefix]
        private static void Village_c_village_init_Prefix(int step_level)
        {
            if (step_level == 0)
                ResetState();
        }

        [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.village_exit))]
        [HarmonyPrefix]
        private static void Village_c_village_exit_Prefix()
        {
            if (_currentVaadMap >= 0)
                ResetState();
        }

        // =====================================================================
        // 2. Intercept OPDSprite.SetDraw(false) when EVENTCOUT hides a monster
        // =====================================================================

        [HarmonyPatch(typeof(OPDSprite), nameof(OPDSprite.SetDraw))]
        [HarmonyPrefix]
        private static bool OPDSprite_SetDraw_Prefix(OPDSprite __instance, bool flag)
        {
            if (_suppressSetDrawIntercept || _currentVaadMap != VAAD_MAP_MONSTERS || _activeWave == 0 || flag || __instance == null)
                return true;

            IntPtr ptr = __instance.Pointer;
            if (!_trackedMonsterSprites.TryGetValue(ptr, out int npcId))
                return true;

            if (_dissolving.TryGetValue(ptr, out var st))
            {
                return st.Finished;
            }

            BeginDissolve(__instance, npcId, _activeWave);
            return false;
        }

        // =====================================================================
        // 3. Per-frame animation in Village_c.village_main
        // =====================================================================

        [HarmonyPatch(typeof(GSD1::Village_c), nameof(GSD1::Village_c.village_main))]
        [HarmonyPostfix]
        private static void Village_c_village_main_Postfix(GSD1::Village_c __instance)
        {
            if (__instance == null)
                return;

            int vaadMap = GetCurrentVaadMap();
            if (vaadMap < 0)
            {
                if (_currentVaadMap >= 0)
                    ResetState();
                return;
            }

            // During sub-map transitions, party_data.map_no flips before the old map finishes fading out.
            // Keep running the old map's visuals until the new map's NPCs are actually loaded.
            int effectiveMap = vaadMap;
            var curHumans = __instance.map_human;
            if (vaadMap == VAAD_MAP_MONSTERS && _currentVaadMap == VAAD_MAP_CASTERS && curHumans != null && curHumans.Count > 0 && curHumans.Count < 25)
            {
                effectiveMap = VAAD_MAP_CASTERS;
            }
            else if (vaadMap == VAAD_MAP_CASTERS && _currentVaadMap == VAAD_MAP_MONSTERS && curHumans != null && curHumans.Count >= 30)
            {
                effectiveMap = VAAD_MAP_MONSTERS;
            }

            if (effectiveMap != _currentVaadMap)
            {
                ResetState();
                _currentVaadMap = effectiveMap;
            }

            try
            {
                var flags = GSD1::OldSrcBase.game_work?.tmpEventFlagS;
                if (flags == null || flags.Length <= 33)
                    return;

                byte f33 = flags[33];
                float dt = Time.deltaTime;
                if (dt <= 0f || dt > 0.1f)
                    dt = 1f / 60f;

                if (effectiveMap == VAAD_MAP_CASTERS)
                {
                    UpdateCastersMap(__instance, f33, dt);
                }
                else if (effectiveMap == VAAD_MAP_MONSTERS)
                {
                    UpdateMonstersMap(__instance, f33, dt);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[S1VaadBanishEffect] Update error: {ex}");
            }
        }

        private static void UpdateCastersMap(GSD1::Village_c village, byte f33, float dt)
        {
            // Wait until map[1] (15 Allied NPCs) is actually loaded
            var humans = village?.map_human;
            if (humans == null || humans.Count == 0 || humans.Count >= 25)
                return;

            // Keep Leknaat's and Joshua's auras/runes alive through the screen fade-out
            // even after bits 2 or 8 flip right before transitioning to map[0].
            bool leknaatCasting = (f33 & 1) != 0;
            bool joshuaCasting = (f33 & 4) != 0;

            if (leknaatCasting)
            {
                var gateSprite = LoadRuneSprite("rune_gate.dds", ref _gateRuneSprite, ref _triedLoadGateRune);
                EnsureCasterVisual(
                    village,
                    MAP1_NPC_LEKNAAT,
                    CHARA_LEKNAAT,
                    gateSprite,
                    new Color(0.45f, 0.88f, 1.0f, 1.0f),
                    new Color(0.82f, 0.96f, 1.0f, 1.0f),
                    ref _leknaatVisual);
                UpdateCasterVisual(_leknaatVisual, dt, 0f, joshuaCasting);
            }
            else if (_leknaatVisual != null)
            {
                CleanupCasterVisual(ref _leknaatVisual);
            }

            if (joshuaCasting)
            {
                var dragonSprite = LoadRuneSprite("rune_dragon.dds", ref _dragonRuneSprite, ref _triedLoadDragonRune);
                EnsureCasterVisual(
                    village,
                    MAP1_NPC_JOSHUA,
                    CHARA_JOSHUA,
                    dragonSprite,
                    new Color(1.0f, 0.78f, 0.25f, 1.0f),
                    new Color(1.0f, 0.92f, 0.72f, 1.0f),
                    ref _joshuaVisual);
                UpdateCasterVisual(_joshuaVisual, dt, 1.57f, true);
            }
            else if (_joshuaVisual != null)
            {
                CleanupCasterVisual(ref _joshuaVisual);
            }
        }

        private static void UpdateMonstersMap(GSD1::Village_c village, byte f33, float dt)
        {
            // Wait until map[0] (34 Imperial/Monster NPCs) is actually loaded — NEVER touch map[1]'s Allied soldiers
            var humans = village?.map_human;
            if (humans == null || humans.Count < 30)
                return;

            int wave = 0;
            if ((f33 & 8) != 0 && (f33 & 16) == 0)
                wave = 2; // Joshua + Leknaat wave
            else if ((f33 & 2) != 0 && (f33 & 4) == 0)
                wave = 1; // Leknaat wave

            if (wave != _activeWave)
            {
                _activeWave = wave;
                _waveElapsed = 0f;
                _glowPrimed.Clear();
            }

            if (_activeWave == 0 && _dissolving.Count == 0)
                return;

            CacheMonsterSprites(village);
            _waveElapsed += dt;

            // Pre-banish pulsing glow on targeted summoned monsters ONLY (chara_no 180..186)
            if (_activeWave == 1)
            {
                for (int i = 0; i < Wave1Targets.Length; i++)
                {
                    int id = Wave1Targets[i];
                    if (!_monsterSpritesById.TryGetValue(id, out var opd) || opd == null)
                        continue;
                    if (_dissolving.ContainsKey(opd.Pointer))
                        continue;

                    float startDelay = i * 0.22f;
                    if (_waveElapsed < startDelay)
                        continue;

                    float t = _waveElapsed - startDelay;
                    if (_glowPrimed.Add(opd.Pointer))
                        opd.SetMaterial(OPDSprite.MaterialType.ColorAddEffect);

                    float pulse = 0.35f + 0.45f * (0.5f + 0.5f * Mathf.Sin(t * 9.0f));
                    opd.SetWhite(pulse);
                    opd.SetColor(new Color(0.65f, 0.94f, 1.0f, 1.0f));
                }
            }
            else if (_activeWave == 2)
            {
                foreach (var kv in _monsterSpritesById)
                {
                    int id = kv.Key;
                    var opd = kv.Value;
                    if (opd == null || _dissolving.ContainsKey(opd.Pointer))
                        continue;

                    if (_glowPrimed.Add(opd.Pointer))
                        opd.SetMaterial(OPDSprite.MaterialType.ColorAddEffect);

                    float pulse = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(_waveElapsed * 12.0f + id * 0.4f));
                    opd.SetWhite(pulse);
                    opd.SetColor((id % 2 == 0)
                        ? new Color(1.0f, 0.85f, 0.4f, 1.0f)
                        : new Color(0.65f, 0.95f, 1.0f, 1.0f));
                }
            }

            // Update active dissolve animations
            if (_dissolving.Count > 0)
            {
                List<IntPtr> toRemove = null;
                foreach (var kv in _dissolving)
                {
                    var st = kv.Value;
                    if (st.Sprite == null)
                    {
                        toRemove ??= new List<IntPtr>();
                        toRemove.Add(kv.Key);
                        continue;
                    }

                    st.Elapsed += dt;
                    if (st.Elapsed < st.Delay)
                    {
                        float pre = 0.65f + 0.35f * Mathf.Sin(st.Elapsed * 18.0f);
                        st.Sprite.SetWhite(pre);
                        continue;
                    }

                    float progress = Mathf.Clamp01((st.Elapsed - st.Delay) / st.Duration);
                    float ease = progress * progress;

                    st.Sprite.SetWhite(1.0f);
                    var c = st.GlowColor;
                    c.a = 1.0f - ease;
                    st.Sprite.SetColor(c);

                    float sx = st.BaseScale.x * Mathf.Lerp(1.0f, 0.45f, ease);
                    float sy = st.BaseScale.y * Mathf.Lerp(1.0f, 1.65f, ease);
                    st.Sprite.SetScale(new Vector2(sx, sy));

                    if (progress >= 1.0f)
                    {
                        st.Finished = true;
                        _suppressSetDrawIntercept = true;
                        try
                        {
                            st.Sprite.SetDraw(false);
                            st.Sprite.SetScale(st.BaseScale);
                        }
                        finally
                        {
                            _suppressSetDrawIntercept = false;
                        }

                        toRemove ??= new List<IntPtr>();
                        toRemove.Add(kv.Key);
                    }
                }

                if (toRemove != null)
                {
                    for (int i = 0; i < toRemove.Count; i++)
                        _dissolving.Remove(toRemove[i]);
                }
            }
        }
    }
}
