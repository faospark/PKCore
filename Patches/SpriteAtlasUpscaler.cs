using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Pure C# runtime pixel-art upscaler for Unity sprite atlas textures.
/// Implements:
///   - MMPX (full Morgan McGuire 2x rules, 2-pass -> 4x)
///   - Scale2x / EPX (exact 2x rules, 2-pass -> 4x)
///   - HQ2x (YUV-threshold 8-neighbor pattern rules, 2-pass -> 4x)
///   - xBRZ (Zenju-style perceptual YCbCr 5x5 edge-directed native 4x single-pass)
/// </summary>
public static class SpriteAtlasUpscaler
{
    private readonly struct CacheKey : IEquatable<CacheKey>
    {
        public readonly int InstanceId;
        public readonly SpriteUpscalerMode Mode;

        public CacheKey(int instanceId, SpriteUpscalerMode mode)
        {
            InstanceId = instanceId;
            Mode = mode;
        }

        public bool Equals(CacheKey other) => InstanceId == other.InstanceId && Mode == other.Mode;
        public override bool Equals(object obj) => obj is CacheKey other && Equals(other);
        public override int GetHashCode() => (InstanceId * 397) ^ (int)Mode;
    }

    private static readonly Dictionary<CacheKey, Texture2D> _cache = new();
    private static readonly HashSet<int> _generatedIds = new();
    private static readonly HashSet<int> _skippedIds = new();

    public static void ApplyUpscalerModeLive(SpriteUpscalerMode mode)
    {
        Plugin.Config.SpriteUpscaler.Value = mode;
        try
        {
            Plugin.Config.SpriteUpscaler.ConfigFile.Save();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SpriteUpscaler] Failed to save config: {ex.Message}");
        }

        // Turn PK Sprite (Smooth) off automatically when any upscaler is selected.
        if (mode != SpriteUpscalerMode.Off && Plugin.Config.SpriteMode != null)
        {
            Plugin.Config.SpriteMode.Value = SpriteRenderMode.Pixel;
            try
            {
                Plugin.Config.SpriteMode.ConfigFile.Save();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[SpriteUpscaler] Failed to save SpriteMode config: {ex.Message}");
            }
        }

        SpriteFilteringPatch.RefreshLive();
        SMAAPatch.RefreshLive();
        GRSpriteRendererPatch.RefreshSpriteModeLive();

        Plugin.Log.LogInfo($"[SpriteUpscaler] Switched live to: {mode} (IsSmoothSprites={Plugin.Config.IsSmoothSprites}, cached={_cache.Count})");
    }

    private static bool IsEligibleAtlasTexture(Texture2D source)
    {
        string name = source.name;
        if (string.IsNullOrEmpty(name))
            return false;

        // Only target sprite atlases; skip normal maps, masks, shadows, UI fonts, save thumbnails, etc.
        if (name.IndexOf("normal", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("_nrm", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("mask", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("shadow", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("font", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("sdf", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("savethumb", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("thumb", StringComparison.OrdinalIgnoreCase) >= 0)
            return false;

        return name.IndexOf("sactx", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("atlas", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static Texture2D GetOrUpscale(Texture2D source, SpriteUpscalerMode mode)
    {
        if (source == null || mode == SpriteUpscalerMode.Off)
            return source;

        int id = source.GetInstanceID();
        if (_generatedIds.Contains(id) || _skippedIds.Contains(id))
            return source;

        var key = new CacheKey(id, mode);
        if (_cache.TryGetValue(key, out var cached) && cached != null)
            return cached;

        if (!IsEligibleAtlasTexture(source) ||
            source.width <= 0 || source.height <= 0 ||
            source.width > 2048 || source.height > 2048)
        {
            _skippedIds.Add(id);
            return source;
        }

        try
        {
            Color32[] srcPixels = ReadPixels(source, out int w, out int h);
            if (srcPixels == null || srcPixels.Length != w * h)
                return source;

            Color32[] dstPixels;
            int outW, outH;

            if (mode == SpriteUpscalerMode.xBRZ)
            {
                // Real xBRZ runs natively at 4x in a single pass when output fits within 2048x2048,
                // otherwise falls back to native 2x.
                if (w * 4 <= 2048 && h * 4 <= 2048)
                {
                    dstPixels = UpscaleXBRZ4x(srcPixels, w, h);
                    outW = w * 4;
                    outH = h * 4;
                }
                else
                {
                    dstPixels = UpscaleXBRZ2x(srcPixels, w, h);
                    outW = w * 2;
                    outH = h * 2;
                }
            }
            else if (mode == SpriteUpscalerMode.SuperEagle)
            {
                // Classic Kreed SuperEagle: ultra-fast integer pixel-art smoothing (2-pass -> 4x when <= 2048).
                Color32[] pass1 = UpscaleSuperEagle2x(srcPixels, w, h);
                outW = w * 2;
                outH = h * 2;
                dstPixels = pass1;

                if (outW * 2 <= 2048 && outH * 2 <= 2048)
                {
                    dstPixels = UpscaleSuperEagle2x(pass1, outW, outH);
                    outW *= 2;
                    outH *= 2;
                }
            }
            else if (mode == SpriteUpscalerMode.SuperXBR)
            {
                // Hyllian Super-xBR: gentle 2-pass -> 4x (first pass edge-directed,
                // second pass pure smooth refinement without negative sharpening so
                // 1px facial details like eyes stay crisp instead of pinching into slits).
                Color32[] pass1 = UpscaleSuperXBR2x(srcPixels, w, h, isSecondPass: false);
                outW = w * 2;
                outH = h * 2;
                dstPixels = pass1;

                if (outW * 2 <= 2048 && outH * 2 <= 2048)
                {
                    dstPixels = UpscaleSuperXBR2x(pass1, outW, outH, isSecondPass: true);
                    outW *= 2;
                    outH *= 2;
                }
            }
            else if (mode == SpriteUpscalerMode.HQ2x)
            {
                // Native single-pass HQ4x when output fits within 2048x2048,
                // otherwise falls back to HQ2x.
                if (w * 4 <= 2048 && h * 4 <= 2048)
                {
                    dstPixels = UpscaleHQ4x(srcPixels, w, h);
                    outW = w * 4;
                    outH = h * 4;
                }
                else
                {
                    dstPixels = UpscaleHQ2x(srcPixels, w, h);
                    outW = w * 2;
                    outH = h * 2;
                }
            }
            else
            {
                Color32[] pass1 = Run2xPass(srcPixels, w, h, mode);
                if (pass1 == null)
                    return source;

                outW = w * 2;
                outH = h * 2;
                dstPixels = pass1;

                if (outW * 2 <= 2048 && outH * 2 <= 2048)
                {
                    Color32[] pass2 = Run2xPass(pass1, outW, outH, mode);
                    if (pass2 != null)
                    {
                        dstPixels = pass2;
                        outW *= 2;
                        outH *= 2;
                    }
                }
            }

            if (dstPixels == null)
                return source;

            var upscaled = new Texture2D(outW, outH, TextureFormat.RGBA32, false)
            {
                name = source.name,
                filterMode = FilterMode.Point,
                wrapMode = source.wrapMode,
                anisoLevel = 0,
                mipMapBias = 0f
            };
            upscaled.SetPixels32(dstPixels);
            upscaled.Apply(false, true);

            _cache[key] = upscaled;
            _generatedIds.Add(upscaled.GetInstanceID());
            Plugin.Log.LogInfo($"[SpriteUpscaler] Upscaled atlas '{source.name}' ({w}x{h} -> {outW}x{outH}) with {mode}");
            return upscaled;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SpriteUpscaler] Failed to upscale '{source.name}' with {mode}: {ex.Message}");
            return source;
        }
    }

    private static Color32[] Run2xPass(Color32[] pixels, int w, int h, SpriteUpscalerMode mode) =>
        mode switch
        {
            SpriteUpscalerMode.MMPX => UpscaleMMPX(pixels, w, h),
            SpriteUpscalerMode.Scale2x => UpscaleScale2x(pixels, w, h),
            SpriteUpscalerMode.HQ2x => UpscaleHQ2x(pixels, w, h),
            SpriteUpscalerMode.Eagle2x => UpscaleEagle2x(pixels, w, h),
            SpriteUpscalerMode.xBR => UpscaleXBR2x(pixels, w, h),
            _ => null
        };

    private static Color32[] ReadPixels(Texture2D source, out int width, out int height)
    {
        width = source.width;
        height = source.height;

        RenderTexture prev = RenderTexture.active;
        RenderTexture rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
        Texture2D readable = null;
        try
        {
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            readable = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            readable.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            readable.Apply(false, false);
            return readable.GetPixels32();
        }
        finally
        {
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            if (readable != null)
                UnityEngine.Object.Destroy(readable);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // Shared color helpers
    // ─────────────────────────────────────────────────────────────────────────────

    private static Color32 Sample(Color32[] src, int w, int h, int x, int y)
    {
        if (x < 0) x = 0;
        else if (x >= w) x = w - 1;
        if (y < 0) y = 0;
        else if (y >= h) y = h - 1;
        return src[y * w + x];
    }

    private static uint ToUInt(Color32 c) =>
        ((uint)c.a << 24) | ((uint)c.r << 16) | ((uint)c.g << 8) | c.b;

    private static Color32 FromUInt(uint p) =>
        new Color32((byte)(p >> 16), (byte)(p >> 8), (byte)p, (byte)(p >> 24));

    private static int Luma(uint c)
    {
        int r = (int)((c >> 16) & 0xFF);
        int g = (int)((c >> 8) & 0xFF);
        int b = (int)(c & 0xFF);
        int a = (int)((c >> 24) & 0xFF);
        return (r + g + b) * (a + 1) / 256;
    }

    /// <summary>
    /// Alpha-preserving weighted blend: dst = (dst * (M - N) + src * N) / M.
    /// Matches Zenju's xBRZ AlphaBlend semantics so transparent borders never bleed dark halos.
    /// </summary>
    private static uint AlphaBlend(uint dst, uint src, int n, int m)
    {
        int aSrc = (int)((src >> 24) & 0xFF);
        int aDst = (int)((dst >> 24) & 0xFF);

        if (aSrc == 0 && aDst == 0)
            return 0;

        int wSrc = n * aSrc;
        int wDst = (m - n) * aDst;
        int wTot = wSrc + wDst;
        if (wTot == 0)
            return 0;

        int r = (((int)((dst >> 16) & 0xFF) * wDst) + ((int)((src >> 16) & 0xFF) * wSrc)) / wTot;
        int g = (((int)((dst >> 8) & 0xFF) * wDst) + ((int)((src >> 8) & 0xFF) * wSrc)) / wTot;
        int b = (((int)(dst & 0xFF) * wDst) + ((int)(src & 0xFF) * wSrc)) / wTot;
        int a = (aDst * (m - n) + aSrc * n) / m;

        return ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // 1. Scale2x / EPX (exact reference)
    // ─────────────────────────────────────────────────────────────────────────────

    private static Color32[] UpscaleScale2x(Color32[] src, int w, int h)
    {
        int dw = w * 2;
        var dst = new Color32[dw * h * 2];

        Parallel.For(0, h, y =>
        {
            int dy = y * 2 * dw;
            for (int x = 0; x < w; x++)
            {
                uint p = ToUInt(src[y * w + x]);
                uint a = ToUInt(Sample(src, w, h, x, y - 1));
                uint b = ToUInt(Sample(src, w, h, x + 1, y));
                uint c = ToUInt(Sample(src, w, h, x - 1, y));
                uint d = ToUInt(Sample(src, w, h, x, y + 1));

                uint p1 = p, p2 = p, p3 = p, p4 = p;
                if (a != d && c != b)
                {
                    if (c == a) p1 = c;
                    if (a == b) p2 = b;
                    if (c == d) p3 = c;
                    if (d == b) p4 = b;
                }

                int dx = x * 2;
                dst[dy + dx] = FromUInt(p1);
                dst[dy + dx + 1] = FromUInt(p2);
                dst[dy + dw + dx] = FromUInt(p3);
                dst[dy + dw + dx + 1] = FromUInt(p4);
            }
        });
        return dst;
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // 2. MMPX (Morgan McGuire full reference 2x rules)
    // ─────────────────────────────────────────────────────────────────────────────

    private static bool AnyEq(uint v, uint a, uint b) => v == a || v == b;
    private static bool AllEq2(uint v, uint a, uint b) => v == a && v == b;
    private static bool AllEq3(uint v, uint a, uint b, uint c) => v == a && v == b && v == c;
    private static bool NoneEq2(uint v, uint a, uint b) => v != a && v != b;
    private static bool NoneEq4(uint v, uint a, uint b, uint c, uint d) => v != a && v != b && v != c && v != d;

    private static Color32[] UpscaleMMPX(Color32[] src, int w, int h)
    {
        int dw = w * 2;
        var dst = new Color32[dw * h * 2];

        for (int y = 0; y < h; y++)
        {
            int dy = y * 2 * dw;
            for (int x = 0; x < w; x++)
            {
                uint E = ToUInt(src[y * w + x]);
                uint A = ToUInt(Sample(src, w, h, x - 1, y - 1));
                uint B = ToUInt(Sample(src, w, h, x, y - 1));
                uint C = ToUInt(Sample(src, w, h, x + 1, y - 1));
                uint D = ToUInt(Sample(src, w, h, x - 1, y));
                uint F = ToUInt(Sample(src, w, h, x + 1, y));
                uint G = ToUInt(Sample(src, w, h, x - 1, y + 1));
                uint H = ToUInt(Sample(src, w, h, x, y + 1));
                uint I = ToUInt(Sample(src, w, h, x + 1, y + 1));

                uint J = E, K = E, L = E, M = E;

                if (A != E || B != E || C != E || D != E || F != E || G != E || H != E || I != E)
                {
                    int Bl = Luma(B), Dl = Luma(D), El = Luma(E), Fl = Luma(F), Hl = Luma(H);

                    uint P = ToUInt(Sample(src, w, h, x, y - 2));
                    uint Q = ToUInt(Sample(src, w, h, x - 2, y));
                    uint R = ToUInt(Sample(src, w, h, x + 2, y));
                    uint S = ToUInt(Sample(src, w, h, x, y + 2));

                    // 1:1 slope rules (exact Morgan McGuire MMPX reference)
                    if ((D == B && D != H && D != F) && (El >= Dl || E == A) && AnyEq(E, A, C) && ((El < Dl) || A != D || E != P || E != Q)) J = D;
                    if ((B == F && B != D && B != H) && (El >= Bl || E == C) && AnyEq(E, A, I) && ((El < Bl) || C != B || E != P || E != R)) K = B;
                    if ((H == D && H != F && H != B) && (El >= Hl || E == G) && AnyEq(E, A, I) && ((El < Hl) || G != H || E != S || E != Q)) L = H;
                    if ((F == H && F != B && F != D) && (El >= Fl || E == I) && AnyEq(E, C, G) && ((El < Fl) || I != H || E != R || E != S)) M = F;

                    // Intersection rules (exact Morgan McGuire MMPX reference)
                    if ((E != F && AllEq3(E, C, I, D) && E == Q && AllEq2(F, B, H)) && !AllEq2(E, A, G)) K = M = F;
                    if ((E != D && AllEq3(E, A, G, F) && E == R && AllEq2(D, B, H)) && !AllEq2(E, C, I)) J = L = D;
                    if ((E != H && AllEq3(E, G, I, B) && E == P && AllEq2(H, D, F)) && !AllEq2(E, A, C)) L = M = H;
                    if ((E != B && AllEq3(E, A, C, H) && E == S && AllEq2(B, D, F)) && !AllEq2(E, G, I)) J = K = B;

                    // 2:1 slope rules (exact Morgan McGuire MMPX reference)
                    if (B != E && D != E && H != E && F != E)
                    {
                        if (Bl < El && AllEq2(E, G, H) && NoneEq2(B, A, C) && B == F && B != D) K = B;
                        if (Bl < El && AllEq2(E, I, H) && NoneEq2(B, A, C) && B == D && B != F) J = B;
                        if (Hl < El && AllEq2(E, A, B) && NoneEq2(H, G, I) && H == F && H != D) M = H;
                        if (Hl < El && AllEq2(E, C, B) && NoneEq2(H, G, I) && H == D && H != F) L = H;
                    }
                }

                int dx = x * 2;
                dst[dy + dx] = FromUInt(J);
                dst[dy + dx + 1] = FromUInt(K);
                dst[dy + dw + dx] = FromUInt(L);
                dst[dy + dw + dx + 1] = FromUInt(M);
            }
        }
        return dst;
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // 3. HQ2x (YUV-threshold 8-neighbor pattern matching)
    // ─────────────────────────────────────────────────────────────────────────────

    private static bool YuvDiff(uint c1, uint c2)
    {
        int a1 = (int)((c1 >> 24) & 0xFF);
        int a2 = (int)((c2 >> 24) & 0xFF);
        if (Math.Abs(a1 - a2) > 48) return true;

        int r1 = (int)((c1 >> 16) & 0xFF), g1 = (int)((c1 >> 8) & 0xFF), b1 = (int)(c1 & 0xFF);
        int r2 = (int)((c2 >> 16) & 0xFF), g2 = (int)((c2 >> 8) & 0xFF), b2 = (int)(c2 & 0xFF);

        int y1 = (r1 * 299 + g1 * 587 + b1 * 114) / 1000;
        int y2 = (r2 * 299 + g2 * 587 + b2 * 114) / 1000;
        if (Math.Abs(y1 - y2) > 48) return true;

        int u1 = ((b1 - y1) * 492) / 1000;
        int u2 = ((b2 - y2) * 492) / 1000;
        if (Math.Abs(u1 - u2) > 7) return true;

        int v1 = ((r1 - y1) * 877) / 1000;
        int v2 = ((r2 - y2) * 877) / 1000;
        return Math.Abs(v1 - v2) > 6;
    }

    private static uint Hq2xCorner(uint c, uint n, uint s, uint side, uint opp, uint diag, uint oppDiag,
        bool eqN, bool eqS, bool eqSide, bool eqOpp, bool eqDiag, bool eqOppDiag)
    {
        // Classic HQ2x corner blend rules based on 3x3 YUV difference pattern
        if (eqN && eqSide)
        {
            if (eqDiag) return c;
            return AlphaBlend(AlphaBlend(c, n, 1, 4), side, 1, 4);
        }
        if (!eqN && !eqSide)
        {
            if (!YuvDiff(n, side))
            {
                if (eqOpp && eqS) return AlphaBlend(c, n, 1, 4);
                return AlphaBlend(AlphaBlend(c, n, 3, 8), side, 3, 8);
            }
            return c;
        }
        if (!eqN && eqSide && !eqOpp && eqOppDiag && !YuvDiff(n, oppDiag))
            return AlphaBlend(c, n, 1, 4);
        if (eqN && !eqSide && !eqS && eqOppDiag && !YuvDiff(side, oppDiag))
            return AlphaBlend(c, side, 1, 4);
        return c;
    }

    /// <summary>
    /// Native single-pass HQ4x for one quadrant (2x2 output block inside the 4x4 cell).
    /// Evaluates the exact 3x3 YUV difference pattern without re-thresholding a prior pass.
    /// </summary>
    private static void WriteHq4xQuadrant(
        Color32[] dst, int dw, int dx, int dy, int qx, int qy,
        uint c, uint n, uint s, uint side, uint opp, uint diag, uint oppDiag,
        bool eqN, bool eqS, bool eqSide, bool eqOpp, bool eqDiag, bool eqOppDiag,
        bool sameNSide)
    {
        // Sub-pixel offsets oriented from the outer corner (0,0) inward to center (1,1)
        int oxOuter = qx == 0 ? 0 : 3;
        int oxInner = qx == 0 ? 1 : 2;
        int oyOuter = qy == 0 ? 0 : 3;
        int oyInner = qy == 0 ? 1 : 2;

        uint pOuter = c, pSide = c, pVert = c, pInner = c;

        if (!eqN && !eqSide && sameNSide)
        {
            // Diagonal edge between n and side: full HQ4x anti-aliased bevel
            if (eqOpp && eqS)
            {
                // Soft inner transition against solid interior
                pOuter = AlphaBlend(AlphaBlend(c, n, 1, 2), side, 1, 2);
                pSide = AlphaBlend(c, side, 1, 4);
                pVert = AlphaBlend(c, n, 1, 4);
            }
            else if (eqDiag)
            {
                pOuter = AlphaBlend(AlphaBlend(c, n, 3, 8), side, 3, 8);
                pSide = AlphaBlend(c, side, 3, 8);
                pVert = AlphaBlend(c, n, 3, 8);
                pInner = AlphaBlend(AlphaBlend(c, n, 1, 8), side, 1, 8);
            }
            else
            {
                pOuter = AlphaBlend(AlphaBlend(c, n, 5, 16), side, 5, 16);
                pSide = AlphaBlend(c, side, 1, 4);
                pVert = AlphaBlend(c, n, 1, 4);
            }
        }
        else if (eqN && eqSide && !eqDiag)
        {
            // Rounded convex corner notch
            pOuter = AlphaBlend(AlphaBlend(c, n, 1, 8), side, 1, 8);
        }
        else if (!eqN && eqSide && !eqOpp && eqOppDiag && !YuvDiff(n, oppDiag))
        {
            // 2:1 shallow horizontal slope
            pOuter = AlphaBlend(c, n, 1, 2);
            pVert = AlphaBlend(c, n, 1, 4);
        }
        else if (eqN && !eqSide && !eqS && eqOppDiag && !YuvDiff(side, oppDiag))
        {
            // 2:1 steep vertical slope
            pOuter = AlphaBlend(c, side, 1, 2);
            pSide = AlphaBlend(c, side, 1, 4);
        }
        else if (!eqN && eqSide && !eqDiag && !YuvDiff(n, diag))
        {
            pOuter = AlphaBlend(c, n, 1, 4);
        }
        else if (eqN && !eqSide && !eqDiag && !YuvDiff(side, diag))
        {
            pOuter = AlphaBlend(c, side, 1, 4);
        }

        dst[(dy + oyOuter) * dw + (dx + oxOuter)] = FromUInt(pOuter);
        dst[(dy + oyOuter) * dw + (dx + oxInner)] = FromUInt(pVert);
        dst[(dy + oyInner) * dw + (dx + oxOuter)] = FromUInt(pSide);
        dst[(dy + oyInner) * dw + (dx + oxInner)] = FromUInt(pInner);
    }

    private static Color32[] UpscaleHQ4x(Color32[] src, int w, int h)
    {
        int dw = w * 4;
        var dst = new Color32[dw * h * 4];

        Parallel.For(0, h, y =>
        {
            int dy = y * 4;
            for (int x = 0; x < w; x++)
            {
                int dx = x * 4;

                uint w1 = ToUInt(Sample(src, w, h, x - 1, y - 1));
                uint w2 = ToUInt(Sample(src, w, h, x, y - 1));
                uint w3 = ToUInt(Sample(src, w, h, x + 1, y - 1));
                uint w4 = ToUInt(Sample(src, w, h, x - 1, y));
                uint w5 = ToUInt(src[y * w + x]);
                uint w6 = ToUInt(Sample(src, w, h, x + 1, y));
                uint w7 = ToUInt(Sample(src, w, h, x - 1, y + 1));
                uint w8 = ToUInt(Sample(src, w, h, x, y + 1));
                uint w9 = ToUInt(Sample(src, w, h, x + 1, y + 1));

                bool e1 = !YuvDiff(w5, w1);
                bool e2 = !YuvDiff(w5, w2);
                bool e3 = !YuvDiff(w5, w3);
                bool e4 = !YuvDiff(w5, w4);
                bool e6 = !YuvDiff(w5, w6);
                bool e7 = !YuvDiff(w5, w7);
                bool e8 = !YuvDiff(w5, w8);
                bool e9 = !YuvDiff(w5, w9);

                WriteHq4xQuadrant(dst, dw, dx, dy, 0, 0, w5, w2, w8, w4, w6, w1, w9, e2, e8, e4, e6, e1, e9, !YuvDiff(w2, w4));
                WriteHq4xQuadrant(dst, dw, dx, dy, 1, 0, w5, w2, w8, w6, w4, w3, w7, e2, e8, e6, e4, e3, e7, !YuvDiff(w2, w6));
                WriteHq4xQuadrant(dst, dw, dx, dy, 0, 1, w5, w8, w2, w4, w6, w7, w3, e8, e2, e4, e6, e7, e3, !YuvDiff(w8, w4));
                WriteHq4xQuadrant(dst, dw, dx, dy, 1, 1, w5, w8, w2, w6, w4, w9, w1, e8, e2, e6, e4, e9, e1, !YuvDiff(w8, w6));
            }
        });
        return dst;
    }

    private static Color32[] UpscaleHQ2x(Color32[] src, int w, int h)
    {
        int dw = w * 2;
        var dst = new Color32[dw * h * 2];

        for (int y = 0; y < h; y++)
        {
            int dy = y * 2 * dw;
            for (int x = 0; x < w; x++)
            {
                uint w1 = ToUInt(Sample(src, w, h, x - 1, y - 1));
                uint w2 = ToUInt(Sample(src, w, h, x, y - 1));
                uint w3 = ToUInt(Sample(src, w, h, x + 1, y - 1));
                uint w4 = ToUInt(Sample(src, w, h, x - 1, y));
                uint w5 = ToUInt(src[y * w + x]);
                uint w6 = ToUInt(Sample(src, w, h, x + 1, y));
                uint w7 = ToUInt(Sample(src, w, h, x - 1, y + 1));
                uint w8 = ToUInt(Sample(src, w, h, x, y + 1));
                uint w9 = ToUInt(Sample(src, w, h, x + 1, y + 1));

                bool e1 = !YuvDiff(w5, w1);
                bool e2 = !YuvDiff(w5, w2);
                bool e3 = !YuvDiff(w5, w3);
                bool e4 = !YuvDiff(w5, w4);
                bool e6 = !YuvDiff(w5, w6);
                bool e7 = !YuvDiff(w5, w7);
                bool e8 = !YuvDiff(w5, w8);
                bool e9 = !YuvDiff(w5, w9);

                uint p0 = Hq2xCorner(w5, w2, w8, w4, w6, w1, w9, e2, e8, e4, e6, e1, e9);
                uint p1 = Hq2xCorner(w5, w2, w8, w6, w4, w3, w7, e2, e8, e6, e4, e3, e7);
                uint p2 = Hq2xCorner(w5, w8, w2, w4, w6, w7, w3, e8, e2, e4, e6, e7, e3);
                uint p3 = Hq2xCorner(w5, w8, w2, w6, w4, w9, w1, e8, e2, e6, e4, e9, e1);

                int dx = x * 2;
                dst[dy + dx] = FromUInt(p0);
                dst[dy + dx + 1] = FromUInt(p1);
                dst[dy + dw + dx] = FromUInt(p2);
                dst[dy + dw + dx + 1] = FromUInt(p3);
            }
        }
        return dst;
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // 4. xBRZ (Zenju perceptual YCbCr 5x5 edge-directed native 4x / 2x)
    // ─────────────────────────────────────────────────────────────────────────────

    private const double XbrzLuminanceWeight = 1.0;
    private const double XbrzEqColorTol = 30.0;
    private const double XbrzDominantDirThreshold = 3.6;
    private const double XbrzSteepDirThreshold = 2.2;

    private static double XbrzColorDist(uint pix1, uint pix2)
    {
        if (pix1 == pix2) return 0.0;

        int r1 = (int)((pix1 >> 16) & 0xFF), g1 = (int)((pix1 >> 8) & 0xFF), b1 = (int)(pix1 & 0xFF), a1 = (int)((pix1 >> 24) & 0xFF);
        int r2 = (int)((pix2 >> 16) & 0xFF), g2 = (int)((pix2 >> 8) & 0xFF), b2 = (int)(pix2 & 0xFF), a2 = (int)((pix2 >> 24) & 0xFF);

        // BT.709 YCbCr perceptual distance (matches Zenju xBRZ)
        double rDiff = r1 - r2;
        double gDiff = g1 - g2;
        double bDiff = b1 - b2;

        const double kB = 0.0593;
        const double kR = 0.2627;
        const double kG = 1.0 - kB - kR;
        const double scaleB = 0.5 / (1.0 - kB);
        const double scaleR = 0.5 / (1.0 - kR);

        double y = kR * rDiff + kG * gDiff + kB * bDiff;
        double cB = scaleB * (bDiff - y);
        double cR = scaleR * (rDiff - y);

        double rgbDist = Math.Sqrt((XbrzLuminanceWeight * y) * (XbrzLuminanceWeight * y) + cB * cB + cR * cR);
        double aDiff = Math.Abs(a1 - a2);

        return rgbDist + aDiff;
    }

    private static bool XbrzEqColor(uint c1, uint c2) => XbrzColorDist(c1, c2) < XbrzEqColorTol;

    /// <summary>
    /// Computes blend type (0 = none, 1 = normal, 2 = dominant) for the bottom-right corner
    /// of center pixel e inside the 3x3 neighborhood (a..i).
    /// Matches the exact orientation expected by ScalePixel4x / WriteRotated4.
    /// </summary>
    private static byte ComputeCornerBlend(
        uint a, uint b, uint c,
        uint d, uint e, uint f,
        uint g, uint h, uint i)
    {
        // If e equals both f and h, or equals neither is irrelevant — skip flat diagonal blocks
        if (e == f && e == h)
            return 0;
        if (e == f && h == i)
            return 0;
        if (e == h && f == i)
            return 0;

        // Cost of cutting off the bottom-right corner along edge f--h (separating e from i)
        double cutBR =
            XbrzColorDist(e, c) +
            XbrzColorDist(e, g) +
            XbrzColorDist(i, f) +
            XbrzColorDist(i, h) +
            4.0 * XbrzColorDist(f, h);

        // Cost of keeping diagonal e--i connected (separating f from h)
        double keepEI =
            XbrzColorDist(f, b) +
            XbrzColorDist(f, c) +
            XbrzColorDist(h, d) +
            XbrzColorDist(h, g) +
            4.0 * XbrzColorDist(e, i);

        if (cutBR >= keepEI)
            return 0;

        // Avoid blending into a fully matching edge pair that would break outlines
        if (XbrzEqColor(e, f) && XbrzEqColor(e, h))
            return 0;

        bool dominant = XbrzDominantDirThreshold * cutBR < keepEI;
        return (byte)(dominant ? 2 : 1);
    }

    private static void WriteRotated4(Color32[] dst, int dw, int dx, int dy, int rot, int rx, int ry, uint color)
    {
        int x, y;
        switch (rot)
        {
            case 0: x = rx; y = ry; break;
            case 1: x = ry; y = 3 - rx; break;
            case 2: x = 3 - rx; y = 3 - ry; break;
            default: x = 3 - ry; y = rx; break;
        }
        dst[(dy + y) * dw + (dx + x)] = FromUInt(color);
    }

    private static uint ReadRotated4(Color32[] dst, int dw, int dx, int dy, int rot, int rx, int ry)
    {
        int x, y;
        switch (rot)
        {
            case 0: x = rx; y = ry; break;
            case 1: x = ry; y = 3 - rx; break;
            case 2: x = 3 - rx; y = 3 - ry; break;
            default: x = 3 - ry; y = rx; break;
        }
        return ToUInt(dst[(dy + y) * dw + (dx + x)]);
    }

    private static void BlendPixel4(Color32[] dst, int dw, int dx, int dy, int rot, int rx, int ry, uint col, int n, int m)
    {
        uint cur = ReadRotated4(dst, dw, dx, dy, rot, rx, ry);
        WriteRotated4(dst, dw, dx, dy, rot, rx, ry, AlphaBlend(cur, col, n, m));
    }

    private static void ScalePixel4x(
        Color32[] dst, int dw, int dx, int dy, int rot, byte blendType,
        uint a, uint b, uint c,
        uint d, uint e, uint f,
        uint g, uint h, uint i,
        uint i4, uint f4, uint i5, uint h5)
    {
        if (blendType == 0)
            return;

        bool doLineBlend;
        if (blendType == 2) // dominant
        {
            doLineBlend = true;
        }
        else
        {
            if (XbrzColorDist(e, g) > 0 && XbrzColorDist(e, c) > 0 &&
                XbrzEqColor(e, f) && XbrzEqColor(e, h))
                doLineBlend = false;
            else if (XbrzEqColor(g, h) && XbrzEqColor(h, i) && XbrzEqColor(i, f) && XbrzEqColor(f, c) && !XbrzEqColor(e, i))
                doLineBlend = false;
            else
                doLineBlend = true;
        }

        uint px = XbrzColorDist(e, f) <= XbrzColorDist(e, h) ? f : h;

        if (doLineBlend)
        {
            double fg = XbrzColorDist(f, g);
            double hc = XbrzColorDist(h, c);

            bool haveShallowLine = XbrzSteepDirThreshold * fg <= hc && e != g && d != g;
            bool haveSteepLine = XbrzSteepDirThreshold * hc <= fg && e != c && b != c;

            if (haveShallowLine)
            {
                if (haveSteepLine)
                {
                    // blendLineSteepAndShallow (4x)
                    BlendPixel4(dst, dw, dx, dy, rot, 0, 3, px, 1, 4);
                    BlendPixel4(dst, dw, dx, dy, rot, 2, 1, px, 1, 4);
                    BlendPixel4(dst, dw, dx, dy, rot, 1, 3, px, 3, 4);
                    BlendPixel4(dst, dw, dx, dy, rot, 3, 1, px, 3, 4);
                    BlendPixel4(dst, dw, dx, dy, rot, 2, 3, px, 1, 1);
                    BlendPixel4(dst, dw, dx, dy, rot, 3, 2, px, 1, 1);
                    BlendPixel4(dst, dw, dx, dy, rot, 3, 3, px, 1, 1);
                    BlendPixel4(dst, dw, dx, dy, rot, 2, 2, px, 1, 3);
                }
                else
                {
                    // blendLineShallow (4x)
                    BlendPixel4(dst, dw, dx, dy, rot, 0, 3, px, 1, 4);
                    BlendPixel4(dst, dw, dx, dy, rot, 2, 2, px, 1, 4);
                    BlendPixel4(dst, dw, dx, dy, rot, 1, 3, px, 3, 4);
                    BlendPixel4(dst, dw, dx, dy, rot, 3, 2, px, 3, 4);
                    BlendPixel4(dst, dw, dx, dy, rot, 2, 3, px, 1, 1);
                    BlendPixel4(dst, dw, dx, dy, rot, 3, 3, px, 1, 1);
                }
            }
            else if (haveSteepLine)
            {
                // blendLineSteep (4x)
                BlendPixel4(dst, dw, dx, dy, rot, 3, 0, px, 1, 4);
                BlendPixel4(dst, dw, dx, dy, rot, 2, 2, px, 1, 4);
                BlendPixel4(dst, dw, dx, dy, rot, 3, 1, px, 3, 4);
                BlendPixel4(dst, dw, dx, dy, rot, 2, 3, px, 3, 4);
                BlendPixel4(dst, dw, dx, dy, rot, 3, 2, px, 1, 1);
                BlendPixel4(dst, dw, dx, dy, rot, 3, 3, px, 1, 1);
            }
            else
            {
                // blendLineDiagonal (4x)
                BlendPixel4(dst, dw, dx, dy, rot, 2, 3, px, 1, 2);
                BlendPixel4(dst, dw, dx, dy, rot, 3, 2, px, 1, 2);
                BlendPixel4(dst, dw, dx, dy, rot, 3, 3, px, 1, 1);
            }
        }
        else
        {
            // blendCorner (4x)
            BlendPixel4(dst, dw, dx, dy, rot, 3, 3, px, 21, 100);
        }
    }

    private static Color32[] UpscaleXBRZ4x(Color32[] src, int w, int h)
    {
        int dw = w * 4;
        var dst = new Color32[dw * h * 4];

        Parallel.For(0, h, y =>
        {
            int dy = y * 4;
            for (int x = 0; x < w; x++)
            {
                int dx = x * 4;

                uint e = ToUInt(src[y * w + x]);
                Color32 ec = FromUInt(e);
                for (int ry = 0; ry < 4; ry++)
                {
                    int row = (dy + ry) * dw + dx;
                    dst[row] = ec;
                    dst[row + 1] = ec;
                    dst[row + 2] = ec;
                    dst[row + 3] = ec;
                }

                uint a = ToUInt(Sample(src, w, h, x - 1, y - 1));
                uint b = ToUInt(Sample(src, w, h, x, y - 1));
                uint c = ToUInt(Sample(src, w, h, x + 1, y - 1));
                uint d = ToUInt(Sample(src, w, h, x - 1, y));
                uint f = ToUInt(Sample(src, w, h, x + 1, y));
                uint g = ToUInt(Sample(src, w, h, x - 1, y + 1));
                uint h0 = ToUInt(Sample(src, w, h, x, y + 1));
                uint i = ToUInt(Sample(src, w, h, x + 1, y + 1));

                uint f4 = ToUInt(Sample(src, w, h, x + 2, y));
                uint i4 = ToUInt(Sample(src, w, h, x + 2, y + 1));
                uint h5 = ToUInt(Sample(src, w, h, x, y + 2));
                uint i5 = ToUInt(Sample(src, w, h, x + 1, y + 2));
                uint d0 = ToUInt(Sample(src, w, h, x - 2, y));
                uint a0 = ToUInt(Sample(src, w, h, x - 2, y - 1));
                uint g0 = ToUInt(Sample(src, w, h, x - 2, y + 1));
                uint b1 = ToUInt(Sample(src, w, h, x, y - 2));
                uint a1 = ToUInt(Sample(src, w, h, x - 1, y - 2));
                uint c1 = ToUInt(Sample(src, w, h, x + 1, y - 2));
                uint c4 = ToUInt(Sample(src, w, h, x + 2, y - 1));
                uint g5 = ToUInt(Sample(src, w, h, x - 1, y + 2));

                // Rotation 0 (bottom-right corner)
                byte b0 = ComputeCornerBlend(a, b, c, d, e, f, g, h0, i);
                ScalePixel4x(dst, dw, dx, dy, 0, b0, a, b, c, d, e, f, g, h0, i, i4, f4, i5, h5);
                // Rotation 1 (top-right corner)
                byte b1r = ComputeCornerBlend(g, d, a, h0, e, b, i, f, c);
                ScalePixel4x(dst, dw, dx, dy, 1, b1r, g, d, a, h0, e, b, i, f, c, c4, b1, c1, f4);
                // Rotation 2 (top-left corner)
                byte b2 = ComputeCornerBlend(i, h0, g, f, e, d, c, b, a);
                ScalePixel4x(dst, dw, dx, dy, 2, b2, i, h0, g, f, e, d, c, b, a, a0, d0, a1, b1);
                // Rotation 3 (bottom-left corner)
                byte b3 = ComputeCornerBlend(c, f, i, b, e, h0, a, d, g);
                ScalePixel4x(dst, dw, dx, dy, 3, b3, c, f, i, b, e, h0, a, d, g, g5, h5, g0, d0);
            }
        });
        return dst;
    }

    private static Color32[] UpscaleXBRZ2x(Color32[] src, int w, int h)
    {
        int dw = w * 2;
        var dst = new Color32[dw * h * 2];

        for (int y = 0; y < h; y++)
        {
            int dy = y * 2 * dw;
            for (int x = 0; x < w; x++)
            {
                uint e = ToUInt(src[y * w + x]);
                uint a = ToUInt(Sample(src, w, h, x - 1, y - 1));
                uint b = ToUInt(Sample(src, w, h, x, y - 1));
                uint c = ToUInt(Sample(src, w, h, x + 1, y - 1));
                uint d = ToUInt(Sample(src, w, h, x - 1, y));
                uint f = ToUInt(Sample(src, w, h, x + 1, y));
                uint g = ToUInt(Sample(src, w, h, x - 1, y + 1));
                uint h0 = ToUInt(Sample(src, w, h, x, y + 1));
                uint i = ToUInt(Sample(src, w, h, x + 1, y + 1));

                uint p0 = e, p1 = e, p2 = e, p3 = e;
                if (ComputeCornerBlend(a, b, c, d, e, f, g, h0, i) != 0)
                    p3 = AlphaBlend(p3, XbrzColorDist(e, f) <= XbrzColorDist(e, h0) ? f : h0, 1, 2);
                if (ComputeCornerBlend(g, d, a, h0, e, b, i, f, c) != 0)
                    p1 = AlphaBlend(p1, XbrzColorDist(e, b) <= XbrzColorDist(e, f) ? b : f, 1, 2);
                if (ComputeCornerBlend(i, h0, g, f, e, d, c, b, a) != 0)
                    p0 = AlphaBlend(p0, XbrzColorDist(e, d) <= XbrzColorDist(e, b) ? d : b, 1, 2);
                if (ComputeCornerBlend(c, f, i, b, e, h0, a, d, g) != 0)
                    p2 = AlphaBlend(p2, XbrzColorDist(e, h0) <= XbrzColorDist(e, d) ? h0 : d, 1, 2);

                int dx = x * 2;
                dst[dy + dx] = FromUInt(p0);
                dst[dy + dx + 1] = FromUInt(p1);
                dst[dy + dw + dx] = FromUInt(p2);
                dst[dy + dw + dx + 1] = FromUInt(p3);
            }
        }
        return dst;
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // 5. SuperEagle (Kreed classic fast integer pixel-art scaler, 2x)
    // ─────────────────────────────────────────────────────────────────────────────

    private static int EagleResult(uint a, uint b, uint c, uint d)
    {
        int x = 0, y = 0, r = 0;
        if (a == c) x += 1;
        else if (b == c) y += 1;
        if (a == d) x += 1;
        else if (b == d) y += 1;
        if (x <= 1) r += 1;
        if (y <= 1) r -= 1;
        return r;
    }

    private static uint EagleBlend2(uint a, uint b) => AlphaBlend(a, b, 1, 2);

    private static uint EagleBlend4(uint a, uint b, uint c, uint d) =>
        AlphaBlend(AlphaBlend(a, b, 1, 2), AlphaBlend(c, d, 1, 2), 1, 2);

    private static uint SuperEagleCorner(
        uint e, uint v, uint s, uint diag, uint ov, uint os, uint od1, uint od2)
    {
        // Classic Kreed SuperEagle tuned for crisp faces:
        // blend true diagonal corners smoothly, but keep straight edges and
        // 1px interior details (eyes, mouths, outlines) unblurred.
        if (v == s && e != v)
        {
            if (e != diag)
            {
                // Solid diagonal corner vs thin diagonal stroke
                return (v == diag) ? AlphaBlend(v, e, 1, 4) : EagleBlend2(e, v);
            }

            // Checkerboard / crossing diagonal tie-breaker
            int r = EagleResult(e, v, ov, od1) + EagleResult(e, v, os, od2);
            if (r < 0)
                return EagleBlend2(e, v);
        }

        // Only continue genuine matching diagonals (no 4-way blur, no step-edge bevel)
        if (e != v && e != s)
        {
            if (v == diag && v != ov) return AlphaBlend(e, v, 1, 4);
            if (s == diag && s != os) return AlphaBlend(e, s, 1, 4);
        }

        return e;
    }

    private static Color32[] UpscaleSuperEagle2x(Color32[] src, int w, int h)
    {
        int dw = w * 2;
        var dst = new Color32[dw * h * 2];

        Parallel.For(0, h, y =>
        {
            int dy = y * 2 * dw;
            for (int x = 0; x < w; x++)
            {
                // Fully symmetric 3x3 neighborhood around center pixel e = (x, y)
                uint a = ToUInt(Sample(src, w, h, x - 1, y - 1));
                uint b = ToUInt(Sample(src, w, h, x, y - 1));
                uint c = ToUInt(Sample(src, w, h, x + 1, y - 1));
                uint d = ToUInt(Sample(src, w, h, x - 1, y));
                uint e = ToUInt(src[y * w + x]);
                uint f = ToUInt(Sample(src, w, h, x + 1, y));
                uint g = ToUInt(Sample(src, w, h, x - 1, y + 1));
                uint h0 = ToUInt(Sample(src, w, h, x, y + 1));
                uint i = ToUInt(Sample(src, w, h, x + 1, y + 1));

                uint p1 = SuperEagleCorner(e, b, d, a, h0, f, c, g);
                uint p2 = SuperEagleCorner(e, b, f, c, h0, d, a, i);
                uint p3 = SuperEagleCorner(e, h0, d, g, b, f, i, a);
                uint p4 = SuperEagleCorner(e, h0, f, i, b, d, g, c);

                int dx = x * 2;
                dst[dy + dx] = FromUInt(p1);
                dst[dy + dx + 1] = FromUInt(p2);
                dst[dy + dw + dx] = FromUInt(p3);
                dst[dy + dw + dx + 1] = FromUInt(p4);
            }
        });
        return dst;
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // 6. Super-xBR (Hyllian perceptual edge-directed 2-pass 2x)
    // ─────────────────────────────────────────────────────────────────────────────

    private static double SuperXbrDiff(Color32 a, Color32 b)
    {
        int dr = a.r - b.r;
        int dg = a.g - b.g;
        int db = a.b - b.b;
        int da = a.a - b.a;
        if ((dr | dg | db | da) == 0) return 0.0;

        // YCbCr perceptual difference so isoluminant color edges are detected accurately
        double dy = 0.299 * dr + 0.587 * dg + 0.114 * db;
        double dcb = -0.168736 * dr - 0.331264 * dg + 0.5 * db;
        double dcr = 0.5 * dr - 0.418688 * dg - 0.081312 * db;

        return Math.Abs(dy) + 0.6 * (Math.Abs(dcb) + Math.Abs(dcr)) + 1.5 * Math.Abs(da);
    }

    private static Color32 SuperXbrMix(Color32 c0, Color32 c1, Color32 c2, Color32 c3,
        double w0, double w1, double w2, double w3)
    {
        // Do not let transparent outer taps apply negative sharpening weights to opaque outlines.
        if (w2 < 0 && c2.a == 0) { w0 += w2 * 0.5; w1 += w2 * 0.5; w2 = 0; }
        if (w3 < 0 && c3.a == 0) { w0 += w3 * 0.5; w1 += w3 * 0.5; w3 = 0; }

        double aTot = w0 * c0.a + w1 * c1.a + w2 * c2.a + w3 * c3.a;
        double wSum = w0 + w1 + w2 + w3;
        if (Math.Abs(wSum) < 1e-4) return c0;

        int a = (int)Math.Clamp(Math.Round(aTot / wSum), 0, 255);
        if (a == 0) return new Color32(0, 0, 0, 0);

        double aw0 = w0 * c0.a, aw1 = w1 * c1.a, aw2 = w2 * c2.a, aw3 = w3 * c3.a;
        double awSum = aw0 + aw1 + aw2 + aw3;
        if (Math.Abs(awSum) < 1e-4) return new Color32(0, 0, 0, 0);

        int r = (int)Math.Clamp(Math.Round((aw0 * c0.r + aw1 * c1.r + aw2 * c2.r + aw3 * c3.r) / awSum), 0, 255);
        int g = (int)Math.Clamp(Math.Round((aw0 * c0.g + aw1 * c1.g + aw2 * c2.g + aw3 * c3.g) / awSum), 0, 255);
        int b = (int)Math.Clamp(Math.Round((aw0 * c0.b + aw1 * c1.b + aw2 * c2.b + aw3 * c3.b) / awSum), 0, 255);
        return new Color32((byte)r, (byte)g, (byte)b, (byte)a);
    }

    private static Color32 SuperXbrMix2(Color32 a, Color32 b, double wa)
    {
        double wb = 1.0 - wa;
        int alpha = (int)Math.Clamp(Math.Round(wa * a.a + wb * b.a), 0, 255);
        if (alpha == 0) return new Color32(0, 0, 0, 0);

        double awa = wa * a.a;
        double awb = wb * b.a;
        double awSum = awa + awb;
        if (awSum < 1e-4) return new Color32(0, 0, 0, 0);

        int r = (int)Math.Clamp(Math.Round((awa * a.r + awb * b.r) / awSum), 0, 255);
        int g = (int)Math.Clamp(Math.Round((awa * a.g + awb * b.g) / awSum), 0, 255);
        int bl = (int)Math.Clamp(Math.Round((awa * a.b + awb * b.b) / awSum), 0, 255);
        return new Color32((byte)r, (byte)g, (byte)bl, (byte)alpha);
    }

    private static Color32[] UpscaleSuperXBR2x(Color32[] src, int w, int h, bool isSecondPass = false)
    {
        int dw = w * 2;
        int dh = h * 2;
        var dst = new Color32[dw * dh];

        // Copy original pixels to even coordinates
        Parallel.For(0, h, y =>
        {
            int dstRow = (y * 2) * dw;
            int srcRow = y * w;
            for (int x = 0; x < w; x++)
                dst[dstRow + (x * 2)] = src[srcRow + x];
        });

        // Pass 1: Diagonal (2x+1, 2y+1) using Hyllian directional smoothness weights
        //   p0(-1,-1) p1(0,-1) p2(+1,-1) p3(+2,-1)
        //   p4(-1, 0) p5(0, 0) p6(+1, 0) p7(+2, 0)
        //   p8(-1,+1) p9(0,+1) pa(+1,+1) pb(+2,+1)
        //   pc(-1,+2) pd(0,+2) pe(+1,+2) pf(+2,+2)
        const double wp1 = 2.0, wp2 = 1.0, wp4 = 4.0, wp5 = 1.0, wp6 = 1.0;
        double weight1 = isSecondPass ? 0.04 : 0.08;
        double weight2 = isSecondPass ? 0.05 : 0.10;
        double dirBias = isSecondPass ? 1.6 : 2.0;

        Parallel.For(0, h, y =>
        {
            int dy = (y * 2 + 1) * dw;
            for (int x = 0; x < w; x++)
            {
                Color32 p0 = Sample(src, w, h, x - 1, y - 1);
                Color32 p1 = Sample(src, w, h, x, y - 1);
                Color32 p2 = Sample(src, w, h, x + 1, y - 1);
                Color32 p3 = Sample(src, w, h, x + 2, y - 1);
                Color32 p4 = Sample(src, w, h, x - 1, y);
                Color32 p5 = Sample(src, w, h, x, y);
                Color32 p6 = Sample(src, w, h, x + 1, y);
                Color32 p7 = Sample(src, w, h, x + 2, y);
                Color32 p8 = Sample(src, w, h, x - 1, y + 1);
                Color32 p9 = Sample(src, w, h, x, y + 1);
                Color32 pa = Sample(src, w, h, x + 1, y + 1);
                Color32 pb = Sample(src, w, h, x + 2, y + 1);
                Color32 pc = Sample(src, w, h, x - 1, y + 2);
                Color32 pd = Sample(src, w, h, x, y + 2);
                Color32 pe = Sample(src, w, h, x + 1, y + 2);
                Color32 pf = Sample(src, w, h, x + 2, y + 2);

                // Smoothness cost along each diagonal (LOW cost = continuous/smooth edge)
                // d1: '\' direction (p5--pa)
                double d1 =
                    wp1 * (SuperXbrDiff(p1, p6) + SuperXbrDiff(p6, pb) + SuperXbrDiff(p4, p9) + SuperXbrDiff(p9, pe)) +
                    wp2 * (SuperXbrDiff(p5, p0) + SuperXbrDiff(pa, pf)) +
                    wp4 * SuperXbrDiff(p5, pa) +
                    wp5 * SuperXbrDiff(p0, pf) +
                    wp6 * (SuperXbrDiff(p2, p7) + SuperXbrDiff(p8, pd));

                // d2: '/' direction (p6--p9)
                double d2 =
                    wp1 * (SuperXbrDiff(p2, p5) + SuperXbrDiff(p5, p8) + SuperXbrDiff(p7, pa) + SuperXbrDiff(pa, pd)) +
                    wp2 * (SuperXbrDiff(p6, p3) + SuperXbrDiff(p9, pc)) +
                    wp4 * SuperXbrDiff(p6, p9) +
                    wp5 * SuperXbrDiff(p3, pc) +
                    wp6 * (SuperXbrDiff(p1, p4) + SuperXbrDiff(pb, pe));

                // cA interpolates along '\' (p5--pa), cB interpolates along '/' (p6--p9)
                Color32 cA = SuperXbrMix(p5, pa, p0, pf, 0.5 + weight1, 0.5 + weight1, -weight1, -weight1);
                Color32 cB = SuperXbrMix(p6, p9, p3, pc, 0.5 + weight1, 0.5 + weight1, -weight1, -weight1);

                // Balanced directional bias: locks cleanly onto clear diagonals without
                // slamming ambiguous 1px eyes into slits or bilinearly blurring them.
                double ratio = (d2 - d1) / (d1 + d2 + 1e-4);
                Color32 res;
                if (Math.Abs(ratio) < 0.12)
                {
                    // Ambiguous / fine detail (e.g. eyes): preserve crisp anchor pixel
                    // instead of bilinearly averaging all 4 neighbors into blur.
                    res = p5;
                }
                else
                {
                    double wA = Math.Clamp(0.5 + ratio * dirBias, 0.0, 1.0);
                    res = SuperXbrMix2(cA, cB, wA);
                }

                // Anti-ringing clamp to 2x2 center quad
                int minR = Math.Min(Math.Min(p5.r, p6.r), Math.Min(p9.r, pa.r));
                int maxR = Math.Max(Math.Max(p5.r, p6.r), Math.Max(p9.r, pa.r));
                int minG = Math.Min(Math.Min(p5.g, p6.g), Math.Min(p9.g, pa.g));
                int maxG = Math.Max(Math.Max(p5.g, p6.g), Math.Max(p9.g, pa.g));
                int minB = Math.Min(Math.Min(p5.b, p6.b), Math.Min(p9.b, pa.b));
                int maxB = Math.Max(Math.Max(p5.b, p6.b), Math.Max(p9.b, pa.b));
                int minA = Math.Min(Math.Min(p5.a, p6.a), Math.Min(p9.a, pa.a));
                int maxA = Math.Max(Math.Max(p5.a, p6.a), Math.Max(p9.a, pa.a));

                dst[dy + (x * 2 + 1)] = new Color32(
                    (byte)Math.Clamp((int)res.r, minR, maxR),
                    (byte)Math.Clamp((int)res.g, minG, maxG),
                    (byte)Math.Clamp((int)res.b, minB, maxB),
                    (byte)Math.Clamp((int)res.a, minA, maxA));
            }
        });

        // Pass 2: Axial (2x+1, 2y) and (2x, 2y+1) using diamond-neighborhood directional weights
        Parallel.For(0, dh, dy =>
        {
            int ym1 = Math.Max(0, dy - 1) * dw;
            int yp1 = Math.Min(dh - 1, dy + 1) * dw;
            int ym3 = Math.Max(0, dy - 3) * dw;
            int yp3 = Math.Min(dh - 1, dy + 3) * dw;
            int row = dy * dw;

            for (int dx = (dy & 1) ^ 1; dx < dw; dx += 2)
            {
                int xm1 = Math.Max(0, dx - 1);
                int xp1 = Math.Min(dw - 1, dx + 1);
                int xm3 = Math.Max(0, dx - 3);
                int xp3 = Math.Min(dw - 1, dx + 3);

                Color32 t = dst[ym1 + dx];
                Color32 b = dst[yp1 + dx];
                Color32 l = dst[row + xm1];
                Color32 r = dst[row + xp1];

                Color32 tl = dst[ym1 + xm1];
                Color32 tr = dst[ym1 + xp1];
                Color32 bl = dst[yp1 + xm1];
                Color32 br = dst[yp1 + xp1];

                Color32 t2 = dst[ym3 + dx];
                Color32 b2 = dst[yp3 + dx];
                Color32 l2 = dst[row + xm3];
                Color32 r2 = dst[row + xp3];

                // Directional smoothness cost: LOW cost = continuous edge in that axis
                double dV =
                    2.0 * (SuperXbrDiff(tl, bl) + SuperXbrDiff(tr, br)) +
                    4.0 * SuperXbrDiff(t, b) +
                    SuperXbrDiff(t, t2) + SuperXbrDiff(b, b2);

                double dH =
                    2.0 * (SuperXbrDiff(tl, tr) + SuperXbrDiff(bl, br)) +
                    4.0 * SuperXbrDiff(l, r) +
                    SuperXbrDiff(l, l2) + SuperXbrDiff(r, r2);

                Color32 vMix = SuperXbrMix(t, b, t2, b2, 0.5 + weight2, 0.5 + weight2, -weight2, -weight2);
                Color32 hMix = SuperXbrMix(l, r, l2, r2, 0.5 + weight2, 0.5 + weight2, -weight2, -weight2);

                double ratio = (dH - dV) / (dV + dH + 1e-4);
                Color32 res;
                if (Math.Abs(ratio) < 0.12)
                {
                    // Keep ambiguous straight/detail pixels crisp instead of blurring
                    res = (dx & 1) == 0 ? t : l;
                }
                else
                {
                    double wV = Math.Clamp(0.5 + ratio * dirBias, 0.0, 1.0);
                    res = SuperXbrMix2(vMix, hMix, wV);
                }

                int minR = Math.Min(Math.Min(t.r, b.r), Math.Min(l.r, r.r));
                int maxR = Math.Max(Math.Max(t.r, b.r), Math.Max(l.r, r.r));
                int minG = Math.Min(Math.Min(t.g, b.g), Math.Min(l.g, r.g));
                int maxG = Math.Max(Math.Max(t.g, b.g), Math.Max(l.g, r.g));
                int minB = Math.Min(Math.Min(t.b, b.b), Math.Min(l.b, r.b));
                int maxB = Math.Max(Math.Max(t.b, b.b), Math.Max(l.b, r.b));
                int minA = Math.Min(Math.Min(t.a, b.a), Math.Min(l.a, r.a));
                int maxA = Math.Max(Math.Max(t.a, b.a), Math.Max(l.a, r.a));

                dst[row + dx] = new Color32(
                    (byte)Math.Clamp((int)res.r, minR, maxR),
                    (byte)Math.Clamp((int)res.g, minG, maxG),
                    (byte)Math.Clamp((int)res.b, minB, maxB),
                    (byte)Math.Clamp((int)res.a, minA, maxA));
            }
        });

        return dst;
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // 7. Eagle2x (ultra-fast crisp diagonal fill, zero blending)
    // ─────────────────────────────────────────────────────────────────────────────

    private static Color32[] UpscaleEagle2x(Color32[] src, int w, int h)
    {
        int dw = w * 2;
        var dst = new Color32[dw * h * 2];

        for (int y = 0; y < h; y++)
        {
            int dy = y * 2 * dw;
            for (int x = 0; x < w; x++)
            {
                uint c = ToUInt(src[y * w + x]);
                uint nw = ToUInt(Sample(src, w, h, x - 1, y - 1));
                uint n = ToUInt(Sample(src, w, h, x, y - 1));
                uint ne = ToUInt(Sample(src, w, h, x + 1, y - 1));
                uint wt = ToUInt(Sample(src, w, h, x - 1, y));
                uint e = ToUInt(Sample(src, w, h, x + 1, y));
                uint sw = ToUInt(Sample(src, w, h, x - 1, y + 1));
                uint s = ToUInt(Sample(src, w, h, x, y + 1));
                uint se = ToUInt(Sample(src, w, h, x + 1, y + 1));

                uint p1 = (nw == n && nw == wt) ? nw : c;
                uint p2 = (ne == n && ne == e) ? ne : c;
                uint p3 = (sw == s && sw == wt) ? sw : c;
                uint p4 = (se == s && se == e) ? se : c;

                int dx = x * 2;
                dst[dy + dx] = FromUInt(p1);
                dst[dy + dx + 1] = FromUInt(p2);
                dst[dy + dw + dx] = FromUInt(p3);
                dst[dy + dw + dx + 1] = FromUInt(p4);
            }
        }
        return dst;
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // 9. xBR (Hyllian LV2 YUV edge-directed scaler, 2x)
    // ─────────────────────────────────────────────────────────────────────────────

    private static int XbrYuvDist(uint a, uint b)
    {
        if (a == b) return 0;
        int ra = (int)((a >> 16) & 0xFF), ga = (int)((a >> 8) & 0xFF), ba = (int)(a & 0xFF), aa = (int)((a >> 24) & 0xFF);
        int rb = (int)((b >> 16) & 0xFF), gb = (int)((b >> 8) & 0xFF), bb = (int)(b & 0xFF), ab = (int)((b >> 24) & 0xFF);

        int r = ra - rb, g = ga - gb, bl = ba - bb;
        int y = Math.Abs(299 * r + 587 * g + 114 * bl) * 48;
        int u = Math.Abs(-169 * r - 331 * g + 500 * bl) * 7;
        int v = Math.Abs(500 * r - 419 * g - 81 * bl) * 6;
        return y + u + v + Math.Abs(aa - ab) * 48000;
    }

    private static uint XbrCorner2x(
        uint e, uint b, uint f, uint h, uint d, uint a, uint c, uint g, uint i,
        uint f4, uint i4, uint h5, uint i5)
    {
        double eVal =
            XbrYuvDist(e, c) + XbrYuvDist(e, g) +
            XbrYuvDist(i, h5) + XbrYuvDist(i, f4) +
            4.0 * XbrYuvDist(h, f);

        double iVal =
            XbrYuvDist(h, d) + XbrYuvDist(h, i5) +
            XbrYuvDist(f, b) + XbrYuvDist(f, i4) +
            4.0 * XbrYuvDist(e, i);

        if (eVal >= iVal || e == f || e == h)
            return e;

        uint px = XbrYuvDist(e, f) <= XbrYuvDist(e, h) ? f : h;
        double fg = XbrYuvDist(f, g);
        double hc = XbrYuvDist(h, c);

        if (fg * 2.0 <= hc && e != g && d != g)
            return AlphaBlend(e, px, 3, 4);
        if (hc * 2.0 <= fg && e != c && b != c)
            return AlphaBlend(e, px, 3, 4);
        return AlphaBlend(e, px, 1, 2);
    }

    private static Color32[] UpscaleXBR2x(Color32[] src, int w, int h)
    {
        int dw = w * 2;
        var dst = new Color32[dw * h * 2];

        Parallel.For(0, h, y =>
        {
            int dy = y * 2 * dw;
            for (int x = 0; x < w; x++)
            {
                uint e = ToUInt(src[y * w + x]);
                uint a = ToUInt(Sample(src, w, h, x - 1, y - 1));
                uint b = ToUInt(Sample(src, w, h, x, y - 1));
                uint c = ToUInt(Sample(src, w, h, x + 1, y - 1));
                uint d = ToUInt(Sample(src, w, h, x - 1, y));
                uint f = ToUInt(Sample(src, w, h, x + 1, y));
                uint g = ToUInt(Sample(src, w, h, x - 1, y + 1));
                uint h0 = ToUInt(Sample(src, w, h, x, y + 1));
                uint i = ToUInt(Sample(src, w, h, x + 1, y + 1));

                uint f4 = ToUInt(Sample(src, w, h, x + 2, y));
                uint i4 = ToUInt(Sample(src, w, h, x + 2, y + 1));
                uint h5 = ToUInt(Sample(src, w, h, x, y + 2));
                uint i5 = ToUInt(Sample(src, w, h, x + 1, y + 2));
                uint d0 = ToUInt(Sample(src, w, h, x - 2, y));
                uint a0 = ToUInt(Sample(src, w, h, x - 2, y - 1));
                uint g0 = ToUInt(Sample(src, w, h, x - 2, y + 1));
                uint b1 = ToUInt(Sample(src, w, h, x, y - 2));
                uint a1 = ToUInt(Sample(src, w, h, x - 1, y - 2));
                uint c1 = ToUInt(Sample(src, w, h, x + 1, y - 2));
                uint c4 = ToUInt(Sample(src, w, h, x + 2, y - 1));
                uint g5 = ToUInt(Sample(src, w, h, x - 1, y + 2));

                uint p0 = XbrCorner2x(e, h0, d, b, f, i, g, c, a, d0, a0, b1, a1);
                uint p1 = XbrCorner2x(e, d, b, f, h0, g, a, i, c, b1, c1, f4, c4);
                uint p2 = XbrCorner2x(e, f, h0, d, b, c, i, a, g, h5, g5, d0, g0);
                uint p3 = XbrCorner2x(e, b, f, h0, d, a, c, g, i, f4, i4, h5, i5);

                int dx = x * 2;
                dst[dy + dx] = FromUInt(p0);
                dst[dy + dx + 1] = FromUInt(p1);
                dst[dy + dw + dx] = FromUInt(p2);
                dst[dy + dw + dx + 1] = FromUInt(p3);
            }
        });
        return dst;
    }
}
