using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace PKCore.Patches;

/// <summary>
/// Native D3D11 IDXGISwapChain::Present post-processing hook implementing the exact
/// Project Kyaro Colors ReShade preset via runtime-compiled HLSL (d3dcompiler_47.dll):
///   1. Clarity.fx  (Radius=3, Offset=2, Hard Light, BlendIf 50..205, Strength=0.4, Dark=0.4, Light=0.0)
///   2. Curves.fx   (Luma, Simplified Catmull-Rom (0,0,1,1), Contrast=0.650)
///   3. Vibrance.fx (Vibrance=-0.183, RGB Balance=1,1,1)
/// Runs independently of Unity's ColorGrading, per-area LUTs, and DisableLUT on all screens.
/// </summary>
public static unsafe class ProjectKyaroColorsPatch
{
    private static bool _initialized = false;
    private static bool _hookFailed = false;

    private static IntPtr _origPresentPtr;
    private static IntPtr _origResizePtr;
    private static volatile bool _enabledCached = false;

    // D3D11 resources
    private static IntPtr _device = IntPtr.Zero;
    private static IntPtr _context = IntPtr.Zero;
    private static IntPtr _rtv = IntPtr.Zero;
    private static IntPtr _copyTex = IntPtr.Zero;
    private static IntPtr _copySrv = IntPtr.Zero;
    private static IntPtr _vs = IntPtr.Zero;
    private static IntPtr _ps = IntPtr.Zero;
    private static IntPtr _sampler = IntPtr.Zero;
    private static IntPtr _cb = IntPtr.Zero;
    private static IntPtr _blendState = IntPtr.Zero;
    private static IntPtr _rastState = IntPtr.Zero;
    private static IntPtr _dsState = IntPtr.Zero;

    private static uint _width = 0;
    private static uint _height = 0;
    private static uint _format = 0;
    private static bool _shadersReady = false;
    private static bool _shadersFailed = false;

    // Pending post-processed backbuffer screenshot capture (set from main thread, fulfilled on render thread)
    private static readonly object _captureLock = new();
    private static volatile bool _captureRequested = false;
    private static byte[] _capturedRgba;
    private static int _capturedWidth;
    private static int _capturedHeight;
    private static volatile bool _captureReady = false;

    public static bool IsHookActive => _initialized && !_hookFailed && !_shadersFailed && _enabledCached;

    public static bool RequestBackBufferCapture()
    {
        if (!IsHookActive)
            return false;

        lock (_captureLock)
        {
            _captureReady = false;
            _capturedRgba = null;
            _captureRequested = true;
        }
        return true;
    }

    public static bool TryConsumeCapturedBackBuffer(out byte[] rgba, out int width, out int height)
    {
        if (!_captureReady)
        {
            rgba = null;
            width = 0;
            height = 0;
            return false;
        }

        lock (_captureLock)
        {
            if (!_captureReady || _capturedRgba == null)
            {
                rgba = null;
                width = 0;
                height = 0;
                return false;
            }

            rgba = _capturedRgba;
            width = _capturedWidth;
            height = _capturedHeight;
            _capturedRgba = null;
            _captureReady = false;
            return true;
        }
    }

    private static readonly Guid IID_ID3D11Device = new("db6f6ddb-ac77-4e88-8253-819df9bbf140");
    private static readonly Guid IID_ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    private const string HlslSource = @"
Texture2D BackBufferTex : register(t0);
SamplerState LinearSampler : register(s0);

cbuffer Params : register(b0)
{
    float2 TexelSize;
    float2 Pad;
};

struct VSOut
{
    float4 Pos : SV_Position;
    float2 UV  : TEXCOORD0;
};

VSOut VSMain(uint id : SV_VertexID)
{
    VSOut o;
    float2 uv = float2((id << 1) & 2, id & 2);
    o.UV = uv;
    o.Pos = float4(uv * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
    return o;
}

float GetLuma(float3 c)
{
    return dot(c, float3(0.2126, 0.7152, 0.0722));
}

float3 PSMain(VSOut input) : SV_Target
{
    float2 uv = input.UV;
    float3 orig = BackBufferTex.Sample(LinearSampler, uv).rgb;

    // 1. Clarity.fx (Radius=3, Offset=2.0, Hard Light, BlendIfDark=50, BlendIfLight=205,
    //    Strength=0.400, DarkIntensity=0.400, LightIntensity=0.000)
    float3 blur = 0.0;
    float totalWeight = 0.0;
    const float offset = 2.0;
    [unroll]
    for (int y = -3; y <= 3; y++)
    {
        [unroll]
        for (int x = -3; x <= 3; x++)
        {
            float d2 = (float)(x * x + y * y);
            float w = exp(-d2 * 0.18);
            blur += BackBufferTex.Sample(LinearSampler, uv + float2(x, y) * TexelSize * offset).rgb * w;
            totalWeight += w;
        }
    }
    blur /= totalWeight;

    float3 sharp = orig - blur;
    float lumaOrig = GetLuma(orig);

    // BlendIf mask: 50/255 .. 205/255 targeting midtones
    float darkMask = smoothstep(30.0 / 255.0, 50.0 / 255.0, lumaOrig);
    float lightMask = 1.0 - smoothstep(205.0 / 255.0, 225.0 / 255.0, lumaOrig);
    float blendIfMask = darkMask * lightMask;

    // DarkIntensity = 0.400, LightIntensity = 0.000 (only darken micro-contrast, never brighten)
    float3 sharpAdj = min(sharp, 0.0) * 0.400;

    // Hard Light blend
    float3 hlInput = saturate(0.5 + sharpAdj);
    float3 hardLight = (hlInput < 0.5)
        ? (2.0 * orig * hlInput)
        : (1.0 - 2.0 * (1.0 - orig) * (1.0 - hlInput));

    float3 color = lerp(orig, hardLight, 0.400 * blendIfMask);

    // 2. Curves.fx (Luma, Simplified Catmull-Rom (0,0,1,1), Contrast=0.650)
    float luma = GetLuma(color);
    float3 chroma = color - luma;
    float curvedLuma = luma * luma * (3.0 - 2.0 * luma);
    color = saturate(lerp(luma, curvedLuma, 0.650) + chroma);

    // 3. Vibrance.fx (Vibrance=-0.183, RGB Balance=(1,1,1))
    float vLuma = dot(color, float3(0.212656, 0.715158, 0.072186));
    float maxC = max(color.r, max(color.g, color.b));
    float minC = min(color.r, min(color.g, color.b));
    float sat = maxC - minC;
    const float vibrance = -0.183;
    float vFactor = 1.0 + vibrance * (1.0 - (-1.0) * sat);
    color = saturate(lerp(vLuma.xxx, color, vFactor));

    return color;
}
";

    public static void Initialize()
    {
        // Defer D3D11 Present/ResizeBuffers hook installation until the first Unity Update()
        // when ProjectKyaroColors is actually enabled. Installing INativeDetour during Plugin.Load()
        // runs before PKDev's native MinHook DX11 overlay, causing a Dobby-under-MinHook trampoline
        // crash in coreclr.dll when ReShade's dxgi.dll proxy is not present.
    }

    private static void EnsureHookInstalled()
    {
        if (_initialized || _hookFailed)
            return;

        _initialized = true;

        try
        {
            IntPtr dummyHwnd = CreateWindowExW(0, "STATIC", "PKCoreDummyD3D11", 0, 0, 0, 1, 1,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

            if (dummyHwnd == IntPtr.Zero)
            {
                _hookFailed = true;
                Plugin.Log.LogWarning("[ProjectKyaroColors] Failed to create dummy window for D3D11 hook.");
                return;
            }

            try
            {
                var desc = new DXGI_SWAP_CHAIN_DESC
                {
                    BufferDesc = new DXGI_MODE_DESC
                    {
                        Width = 1,
                        Height = 1,
                        Format = 28 // DXGI_FORMAT_R8G8B8A8_UNORM
                    },
                    SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                    BufferUsage = 0x20, // DXGI_USAGE_RENDER_TARGET_OUTPUT
                    BufferCount = 1,
                    OutputWindow = dummyHwnd,
                    Windowed = 1,
                    SwapEffect = 0, // DXGI_SWAP_EFFECT_DISCARD
                    Flags = 0
                };

                int hr = D3D11CreateDeviceAndSwapChain(
                    IntPtr.Zero,
                    1, // D3D_DRIVER_TYPE_HARDWARE
                    IntPtr.Zero,
                    0,
                    IntPtr.Zero,
                    0,
                    7, // D3D11_SDK_VERSION
                    ref desc,
                    out IntPtr dummySwapChain,
                    out IntPtr dummyDevice,
                    out _,
                    out IntPtr dummyContext);

                if (hr < 0 || dummySwapChain == IntPtr.Zero)
                {
                    _hookFailed = true;
                    Plugin.Log.LogWarning($"[ProjectKyaroColors] D3D11CreateDeviceAndSwapChain failed: 0x{hr:X8}");
                    return;
                }

                IntPtr* vtable = *(IntPtr**)dummySwapChain;
                _origPresentPtr = vtable[8];
                _origResizePtr = vtable[13];

                ReleaseCom(ref dummySwapChain);
                ReleaseCom(ref dummyContext);
                ReleaseCom(ref dummyDevice);

                IntPtr hookedPresent = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)&PresentHook;
                IntPtr hookedResize = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, uint, int>)&ResizeBuffersHook;

                // Patch the COM vtable slots directly instead of inline-detouring dxgi.dll!Present,
                // avoiding Dobby-vs-MinHook trampoline corruption when ReShade is not installed.
                if (!PatchVtableSlot(vtable, 8, hookedPresent) || !PatchVtableSlot(vtable, 13, hookedResize))
                {
                    _hookFailed = true;
                    Plugin.Log.LogWarning("[ProjectKyaroColors] Failed to patch IDXGISwapChain vtable.");
                    return;
                }

                Plugin.Log.LogInfo("[ProjectKyaroColors] D3D11 Present/ResizeBuffers vtable hooks installed (UnmanagedCallersOnly).");
            }
            finally
            {
                DestroyWindow(dummyHwnd);
            }
        }
        catch (Exception ex)
        {
            _hookFailed = true;
            Plugin.Log.LogWarning($"[ProjectKyaroColors] Failed to initialize D3D11 hook: {ex.Message}");
        }
    }

    public static void Update()
    {
        bool enabled = Plugin.Config?.ProjectKyaroColors?.Value == true;
        _enabledCached = enabled;
        if (!_initialized && !_hookFailed && enabled)
        {
            EnsureHookInstalled();
        }
    }

    public static void RefreshLive()
    {
        _enabledCached = Plugin.Config?.ProjectKyaroColors?.Value == true;
    }

    private static bool PatchVtableSlot(IntPtr* vtable, int index, IntPtr newFn)
    {
        IntPtr slotAddr = (IntPtr)(vtable + index);
        if (!VirtualProtect(slotAddr, (UIntPtr)IntPtr.Size, 0x04 /* PAGE_READWRITE */, out uint oldProtect))
            return false;
        vtable[index] = newFn;
        VirtualProtect(slotAddr, (UIntPtr)IntPtr.Size, oldProtect, out _);
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int ResizeBuffersHook(IntPtr swapChain, uint bufferCount, uint width, uint height, uint newFormat, uint swapChainFlags)
    {
        try
        {
            ReleaseBackBufferResources();
        }
        catch
        {
            // Never let a managed exception escape an UnmanagedCallersOnly callback
        }
        return ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, uint, int>)_origResizePtr)(
            swapChain, bufferCount, width, height, newFormat, swapChainFlags);
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int PresentHook(IntPtr swapChain, uint syncInterval, uint flags)
    {
        if (!_shadersFailed && _enabledCached)
        {
            try
            {
                RenderPostProcess(swapChain);
            }
            catch
            {
                _shadersFailed = true;
            }
        }

        return ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)_origPresentPtr)(swapChain, syncInterval, flags);
    }

    private static void RenderPostProcess(IntPtr swapChain)
    {
        if (_device == IntPtr.Zero)
        {
            Guid devGuid = IID_ID3D11Device;
            int hr = GetSwapChainDevice(swapChain, ref devGuid, out _device);
            if (hr < 0 || _device == IntPtr.Zero)
            {
                _shadersFailed = true;
                return;
            }
            GetImmediateContext(_device, out _context);
            if (_context == IntPtr.Zero)
            {
                _shadersFailed = true;
                return;
            }
        }

        if (!_shadersReady)
        {
            if (!CreatePipelineObjects())
            {
                _shadersFailed = true;
                return;
            }
            _shadersReady = true;
        }

        Guid texGuid = IID_ID3D11Texture2D;
        int bufHr = GetSwapChainBuffer(swapChain, 0, ref texGuid, out IntPtr backBuffer);
        if (bufHr < 0 || backBuffer == IntPtr.Zero)
            return;

        try
        {
            GetTexture2DDesc(backBuffer, out D3D11_TEXTURE2D_DESC bbDesc);
            if (bbDesc.Width == 0 || bbDesc.Height == 0)
                return;

            if (_rtv == IntPtr.Zero || _copyTex == IntPtr.Zero || _copySrv == IntPtr.Zero ||
                _width != bbDesc.Width || _height != bbDesc.Height || _format != bbDesc.Format)
            {
                ReleaseBackBufferResources();
                _width = bbDesc.Width;
                _height = bbDesc.Height;
                _format = bbDesc.Format;

                if (CreateRenderTargetView(_device, backBuffer, IntPtr.Zero, out _rtv) < 0)
                    return;

                var copyDesc = bbDesc;
                copyDesc.MipLevels = 1;
                copyDesc.ArraySize = 1;
                copyDesc.SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 };
                copyDesc.Usage = 0; // D3D11_USAGE_DEFAULT
                copyDesc.BindFlags = 8; // D3D11_BIND_SHADER_RESOURCE
                copyDesc.CPUAccessFlags = 0;
                copyDesc.MiscFlags = 0;

                if (CreateTexture2D(_device, ref copyDesc, IntPtr.Zero, out _copyTex) < 0)
                    return;

                if (CreateShaderResourceView(_device, _copyTex, IntPtr.Zero, out _copySrv) < 0)
                    return;

                // Update constant buffer with TexelSize
                float* cbData = stackalloc float[4];
                cbData[0] = 1.0f / _width;
                cbData[1] = 1.0f / _height;
                cbData[2] = 0f;
                cbData[3] = 0f;
                UpdateSubresource(_context, _cb, 0, IntPtr.Zero, (IntPtr)cbData, 0, 0);
            }

            // Save minimal D3D11 state
            IntPtr prevRtv = IntPtr.Zero;
            IntPtr prevDsv = IntPtr.Zero;
            OMGetRenderTargets(_context, 1, &prevRtv, &prevDsv);

            uint vpCount = 1;
            D3D11_VIEWPORT prevVp = default;
            RSGetViewports(_context, &vpCount, &prevVp);

            IntPtr prevVs = IntPtr.Zero;
            IntPtr prevPs = IntPtr.Zero;
            VSGetShader(_context, &prevVs, IntPtr.Zero, IntPtr.Zero);
            PSGetShader(_context, &prevPs, IntPtr.Zero, IntPtr.Zero);

            IntPtr prevInputLayout = IntPtr.Zero;
            IAGetInputLayout(_context, &prevInputLayout);

            uint prevTopology = 0;
            IAGetPrimitiveTopology(_context, &prevTopology);

            IntPtr prevSrv = IntPtr.Zero;
            PSGetShaderResources(_context, 0, 1, &prevSrv);

            IntPtr prevSampler = IntPtr.Zero;
            PSGetSamplers(_context, 0, 1, &prevSampler);

            IntPtr prevCb = IntPtr.Zero;
            PSGetConstantBuffers(_context, 0, 1, &prevCb);

            IntPtr prevBlend = IntPtr.Zero;
            float* prevBlendFactor = stackalloc float[4];
            uint prevSampleMask = 0;
            OMGetBlendState(_context, &prevBlend, prevBlendFactor, &prevSampleMask);

            IntPtr prevDs = IntPtr.Zero;
            uint prevStencilRef = 0;
            OMGetDepthStencilState(_context, &prevDs, &prevStencilRef);

            IntPtr prevRast = IntPtr.Zero;
            RSGetState(_context, &prevRast);

            // Copy backbuffer -> SRV texture
            CopyResource(_context, _copyTex, backBuffer);

            // Bind our fullscreen pass
            IntPtr rtv = _rtv;
            OMSetRenderTargets(_context, 1, &rtv, IntPtr.Zero);

            var vp = new D3D11_VIEWPORT { TopLeftX = 0, TopLeftY = 0, Width = _width, Height = _height, MinDepth = 0f, MaxDepth = 1f };
            RSSetViewports(_context, 1, &vp);

            IASetInputLayout(_context, IntPtr.Zero);
            IASetPrimitiveTopology(_context, 4); // TRIANGLELIST
            VSSetShader(_context, _vs, IntPtr.Zero, 0);
            PSSetShader(_context, _ps, IntPtr.Zero, 0);

            IntPtr srv = _copySrv;
            PSSetShaderResources(_context, 0, 1, &srv);
            IntPtr samp = _sampler;
            PSSetSamplers(_context, 0, 1, &samp);
            IntPtr cb = _cb;
            PSSetConstantBuffers(_context, 0, 1, &cb);

            OMSetBlendState(_context, _blendState, null, 0xFFFFFFFF);
            OMSetDepthStencilState(_context, _dsState, 0);
            RSSetState(_context, _rastState);

            Draw(_context, 3, 0);

            // If a screenshot was requested, capture the post-processed backbuffer right after Draw
            if (_captureRequested)
            {
                _captureRequested = false;
                CaptureBackBufferToManaged(backBuffer, bbDesc);
            }

            // Unbind our SRV before restoring to avoid D3D11 hazard warnings
            IntPtr nullSrv = IntPtr.Zero;
            PSSetShaderResources(_context, 0, 1, &nullSrv);

            // Restore Unity's D3D11 state
            OMSetRenderTargets(_context, 1, &prevRtv, prevDsv);
            if (vpCount > 0)
                RSSetViewports(_context, vpCount, &prevVp);
            IASetInputLayout(_context, prevInputLayout);
            IASetPrimitiveTopology(_context, prevTopology);
            VSSetShader(_context, prevVs, IntPtr.Zero, 0);
            PSSetShader(_context, prevPs, IntPtr.Zero, 0);
            PSSetShaderResources(_context, 0, 1, &prevSrv);
            PSSetSamplers(_context, 0, 1, &prevSampler);
            PSSetConstantBuffers(_context, 0, 1, &prevCb);
            OMSetBlendState(_context, prevBlend, prevBlendFactor, prevSampleMask);
            OMSetDepthStencilState(_context, prevDs, prevStencilRef);
            RSSetState(_context, prevRast);

            // Release temporary Get* references
            ReleaseCom(ref prevRtv);
            ReleaseCom(ref prevDsv);
            ReleaseCom(ref prevVs);
            ReleaseCom(ref prevPs);
            ReleaseCom(ref prevInputLayout);
            ReleaseCom(ref prevSrv);
            ReleaseCom(ref prevSampler);
            ReleaseCom(ref prevCb);
            ReleaseCom(ref prevBlend);
            ReleaseCom(ref prevDs);
            ReleaseCom(ref prevRast);
        }
        finally
        {
            ReleaseCom(ref backBuffer);
        }
    }

    private static void CaptureBackBufferToManaged(IntPtr backBuffer, D3D11_TEXTURE2D_DESC bbDesc)
    {
        IntPtr staging = IntPtr.Zero;
        try
        {
            var stageDesc = bbDesc;
            stageDesc.MipLevels = 1;
            stageDesc.ArraySize = 1;
            stageDesc.SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 };
            stageDesc.Usage = 3; // D3D11_USAGE_STAGING
            stageDesc.BindFlags = 0;
            stageDesc.CPUAccessFlags = 0x20000; // D3D11_CPU_ACCESS_READ
            stageDesc.MiscFlags = 0;

            if (CreateTexture2D(_device, ref stageDesc, IntPtr.Zero, out staging) < 0 || staging == IntPtr.Zero)
                return;

            CopyResource(_context, staging, backBuffer);

            if (Map(_context, staging, 0, 1 /* D3D11_MAP_READ */, 0, out D3D11_MAPPED_SUBRESOURCE mapped) < 0 || mapped.pData == IntPtr.Zero)
                return;

            try
            {
                int w = (int)bbDesc.Width;
                int h = (int)bbDesc.Height;
                bool isBgra = bbDesc.Format == 87 || bbDesc.Format == 91; // B8G8R8A8_UNORM / _SRGB

                // Store top-down RGB24 with 1 leading PNG filter byte (0 = None) per scanline
                // so the background thread can deflate directly without another full-frame copy.
                int stride = 1 + w * 3;
                byte[] scanlines = new byte[h * stride];

                fixed (byte* dstBase = scanlines)
                {
                    for (int y = 0; y < h; y++)
                    {
                        byte* srcRow = (byte*)mapped.pData + (y * mapped.RowPitch);
                        byte* dstRow = dstBase + (y * stride);
                        dstRow[0] = 0; // PNG filter type: None
                        byte* dstPx = dstRow + 1;

                        if (isBgra)
                        {
                            for (int x = 0; x < w; x++)
                            {
                                int s = x * 4;
                                int d = x * 3;
                                dstPx[d + 0] = srcRow[s + 2];
                                dstPx[d + 1] = srcRow[s + 1];
                                dstPx[d + 2] = srcRow[s + 0];
                            }
                        }
                        else
                        {
                            for (int x = 0; x < w; x++)
                            {
                                int s = x * 4;
                                int d = x * 3;
                                dstPx[d + 0] = srcRow[s + 0];
                                dstPx[d + 1] = srcRow[s + 1];
                                dstPx[d + 2] = srcRow[s + 2];
                            }
                        }
                    }
                }

                lock (_captureLock)
                {
                    _capturedRgba = scanlines;
                    _capturedWidth = w;
                    _capturedHeight = h;
                    _captureReady = true;
                }
            }
            finally
            {
                Unmap(_context, staging, 0);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[ProjectKyaroColors] Backbuffer screenshot capture failed: {ex.Message}");
        }
        finally
        {
            ReleaseCom(ref staging);
        }
    }

    private static bool CreatePipelineObjects()
    {
        byte[] srcBytes = Encoding.ASCII.GetBytes(HlslSource);

        IntPtr vsBlob = IntPtr.Zero;
        IntPtr psBlob = IntPtr.Zero;
        IntPtr errBlob = IntPtr.Zero;

        try
        {
            fixed (byte* pSrc = srcBytes)
            {
                int hrVs = D3DCompile((IntPtr)pSrc, (UIntPtr)srcBytes.Length, "ProjectKyaroColors.hlsl",
                    IntPtr.Zero, IntPtr.Zero, "VSMain", "vs_5_0", 0, 0, out vsBlob, out errBlob);
                if (hrVs < 0 || vsBlob == IntPtr.Zero)
                {
                    LogBlobError("VS compile failed", errBlob, hrVs);
                    return false;
                }
                ReleaseCom(ref errBlob);

                int hrPs = D3DCompile((IntPtr)pSrc, (UIntPtr)srcBytes.Length, "ProjectKyaroColors.hlsl",
                    IntPtr.Zero, IntPtr.Zero, "PSMain", "ps_5_0", 0, 0, out psBlob, out errBlob);
                if (hrPs < 0 || psBlob == IntPtr.Zero)
                {
                    LogBlobError("PS compile failed", errBlob, hrPs);
                    return false;
                }
                ReleaseCom(ref errBlob);
            }

            if (CreateVertexShader(_device, GetBufferPointer(vsBlob), GetBufferSize(vsBlob), IntPtr.Zero, out _vs) < 0)
                return false;

            if (CreatePixelShader(_device, GetBufferPointer(psBlob), GetBufferSize(psBlob), IntPtr.Zero, out _ps) < 0)
                return false;

            var sampDesc = new D3D11_SAMPLER_DESC
            {
                Filter = 0x15, // D3D11_FILTER_MIN_MAG_MIP_LINEAR
                AddressU = 3,  // CLAMP
                AddressV = 3,
                AddressW = 3,
                ComparisonFunc = 1, // NEVER
                MinLOD = 0f,
                MaxLOD = float.MaxValue
            };
            if (CreateSamplerState(_device, ref sampDesc, out _sampler) < 0)
                return false;

            var cbDesc = new D3D11_BUFFER_DESC
            {
                ByteWidth = 16,
                Usage = 0,     // DEFAULT
                BindFlags = 4, // CONSTANT_BUFFER
                CPUAccessFlags = 0,
                MiscFlags = 0,
                StructureByteStride = 0
            };
            if (CreateBuffer(_device, ref cbDesc, IntPtr.Zero, out _cb) < 0)
                return false;

            var blendDesc = new D3D11_BLEND_DESC();
            blendDesc.RenderTarget0.RenderTargetWriteMask = 0x0F;
            if (CreateBlendState(_device, ref blendDesc, out _blendState) < 0)
                return false;

            var rastDesc = new D3D11_RASTERIZER_DESC
            {
                FillMode = 3, // SOLID
                CullMode = 1, // NONE
                DepthClipEnable = 1
            };
            if (CreateRasterizerState(_device, ref rastDesc, out _rastState) < 0)
                return false;

            var dsDesc = new D3D11_DEPTH_STENCIL_DESC
            {
                DepthEnable = 0,
                DepthWriteMask = 0,
                DepthFunc = 8 // ALWAYS
            };
            if (CreateDepthStencilState(_device, ref dsDesc, out _dsState) < 0)
                return false;

            Plugin.Log.LogInfo("[ProjectKyaroColors] HLSL shaders (Clarity + Curves + Vibrance) compiled successfully.");
            return true;
        }
        finally
        {
            ReleaseCom(ref vsBlob);
            ReleaseCom(ref psBlob);
            ReleaseCom(ref errBlob);
        }
    }

    private static void LogBlobError(string prefix, IntPtr errBlob, int hr)
    {
        if (errBlob != IntPtr.Zero)
        {
            IntPtr ptr = GetBufferPointer(errBlob);
            string msg = ptr != IntPtr.Zero ? Marshal.PtrToStringAnsi(ptr) : $"0x{hr:X8}";
            Plugin.Log.LogWarning($"[ProjectKyaroColors] {prefix}: {msg}");
        }
        else
        {
            Plugin.Log.LogWarning($"[ProjectKyaroColors] {prefix}: 0x{hr:X8}");
        }
    }

    private static void ReleaseBackBufferResources()
    {
        ReleaseCom(ref _rtv);
        ReleaseCom(ref _copySrv);
        ReleaseCom(ref _copyTex);
        _width = 0;
        _height = 0;
        _format = 0;
    }

    private static void ReleaseCom(ref IntPtr ptr)
    {
        if (ptr != IntPtr.Zero)
        {
            ((delegate* unmanaged[Stdcall]<IntPtr, uint>)(*(IntPtr**)ptr)[2])(ptr);
            ptr = IntPtr.Zero;
        }
    }

    // COM vtable helpers
    private static int GetSwapChainDevice(IntPtr sc, ref Guid riid, out IntPtr dev)
    {
        fixed (Guid* pGuid = &riid)
        fixed (IntPtr* pDev = &dev)
            return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)(*(IntPtr**)sc)[7])(sc, pGuid, pDev);
    }

    private static int GetSwapChainBuffer(IntPtr sc, uint index, ref Guid riid, out IntPtr surface)
    {
        fixed (Guid* pGuid = &riid)
        fixed (IntPtr* pSurf = &surface)
            return ((delegate* unmanaged[Stdcall]<IntPtr, uint, Guid*, IntPtr*, int>)(*(IntPtr**)sc)[9])(sc, index, pGuid, pSurf);
    }

    private static void GetImmediateContext(IntPtr dev, out IntPtr ctx)
    {
        fixed (IntPtr* pCtx = &ctx)
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, void>)(*(IntPtr**)dev)[40])(dev, pCtx);
    }

    private static void GetTexture2DDesc(IntPtr tex, out D3D11_TEXTURE2D_DESC desc)
    {
        fixed (D3D11_TEXTURE2D_DESC* pDesc = &desc)
            ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_TEXTURE2D_DESC*, void>)(*(IntPtr**)tex)[10])(tex, pDesc);
    }

    private static int CreateBuffer(IntPtr dev, ref D3D11_BUFFER_DESC desc, IntPtr initData, out IntPtr buf)
    {
        fixed (D3D11_BUFFER_DESC* pDesc = &desc)
        fixed (IntPtr* pBuf = &buf)
            return ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_BUFFER_DESC*, IntPtr, IntPtr*, int>)(*(IntPtr**)dev)[3])(dev, pDesc, initData, pBuf);
    }

    private static int CreateTexture2D(IntPtr dev, ref D3D11_TEXTURE2D_DESC desc, IntPtr initData, out IntPtr tex)
    {
        fixed (D3D11_TEXTURE2D_DESC* pDesc = &desc)
        fixed (IntPtr* pTex = &tex)
            return ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_TEXTURE2D_DESC*, IntPtr, IntPtr*, int>)(*(IntPtr**)dev)[5])(dev, pDesc, initData, pTex);
    }

    private static int CreateShaderResourceView(IntPtr dev, IntPtr res, IntPtr desc, out IntPtr srv)
    {
        fixed (IntPtr* pSrv = &srv)
            return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)(*(IntPtr**)dev)[7])(dev, res, desc, pSrv);
    }

    private static int CreateRenderTargetView(IntPtr dev, IntPtr res, IntPtr desc, out IntPtr rtv)
    {
        fixed (IntPtr* pRtv = &rtv)
            return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)(*(IntPtr**)dev)[9])(dev, res, desc, pRtv);
    }

    private static int CreateVertexShader(IntPtr dev, IntPtr bytecode, UIntPtr length, IntPtr linkage, out IntPtr vs)
    {
        fixed (IntPtr* pVs = &vs)
            return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, UIntPtr, IntPtr, IntPtr*, int>)(*(IntPtr**)dev)[12])(dev, bytecode, length, linkage, pVs);
    }

    private static int CreatePixelShader(IntPtr dev, IntPtr bytecode, UIntPtr length, IntPtr linkage, out IntPtr ps)
    {
        fixed (IntPtr* pPs = &ps)
            return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, UIntPtr, IntPtr, IntPtr*, int>)(*(IntPtr**)dev)[15])(dev, bytecode, length, linkage, pPs);
    }

    private static int CreateBlendState(IntPtr dev, ref D3D11_BLEND_DESC desc, out IntPtr state)
    {
        fixed (D3D11_BLEND_DESC* pDesc = &desc)
        fixed (IntPtr* pState = &state)
            return ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_BLEND_DESC*, IntPtr*, int>)(*(IntPtr**)dev)[20])(dev, pDesc, pState);
    }

    private static int CreateDepthStencilState(IntPtr dev, ref D3D11_DEPTH_STENCIL_DESC desc, out IntPtr state)
    {
        fixed (D3D11_DEPTH_STENCIL_DESC* pDesc = &desc)
        fixed (IntPtr* pState = &state)
            return ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_DEPTH_STENCIL_DESC*, IntPtr*, int>)(*(IntPtr**)dev)[21])(dev, pDesc, pState);
    }

    private static int CreateRasterizerState(IntPtr dev, ref D3D11_RASTERIZER_DESC desc, out IntPtr state)
    {
        fixed (D3D11_RASTERIZER_DESC* pDesc = &desc)
        fixed (IntPtr* pState = &state)
            return ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_RASTERIZER_DESC*, IntPtr*, int>)(*(IntPtr**)dev)[22])(dev, pDesc, pState);
    }

    private static int CreateSamplerState(IntPtr dev, ref D3D11_SAMPLER_DESC desc, out IntPtr state)
    {
        fixed (D3D11_SAMPLER_DESC* pDesc = &desc)
        fixed (IntPtr* pState = &state)
            return ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_SAMPLER_DESC*, IntPtr*, int>)(*(IntPtr**)dev)[23])(dev, pDesc, pState);
    }

    private static IntPtr GetBufferPointer(IntPtr blob) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)(*(IntPtr**)blob)[3])(blob);

    private static UIntPtr GetBufferSize(IntPtr blob) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, UIntPtr>)(*(IntPtr**)blob)[4])(blob);

    // ID3D11DeviceContext vtable helpers
    private static void PSSetConstantBuffers(IntPtr ctx, uint slot, uint num, IntPtr* bufs) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)(*(IntPtr**)ctx)[16])(ctx, slot, num, bufs);

    private static void PSSetShaderResources(IntPtr ctx, uint slot, uint num, IntPtr* srvs) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)(*(IntPtr**)ctx)[8])(ctx, slot, num, srvs);

    private static void PSSetShader(IntPtr ctx, IntPtr ps, IntPtr classes, uint numClasses) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)(*(IntPtr**)ctx)[9])(ctx, ps, classes, numClasses);

    private static void PSSetSamplers(IntPtr ctx, uint slot, uint num, IntPtr* samps) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)(*(IntPtr**)ctx)[10])(ctx, slot, num, samps);

    private static void VSSetShader(IntPtr ctx, IntPtr vs, IntPtr classes, uint numClasses) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)(*(IntPtr**)ctx)[11])(ctx, vs, classes, numClasses);

    private static void Draw(IntPtr ctx, uint vertexCount, uint startVertex) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, void>)(*(IntPtr**)ctx)[13])(ctx, vertexCount, startVertex);

    private static int Map(IntPtr ctx, IntPtr res, uint subresource, uint mapType, uint mapFlags, out D3D11_MAPPED_SUBRESOURCE mapped)
    {
        fixed (D3D11_MAPPED_SUBRESOURCE* pMapped = &mapped)
            return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, D3D11_MAPPED_SUBRESOURCE*, int>)(*(IntPtr**)ctx)[14])(ctx, res, subresource, mapType, mapFlags, pMapped);
    }

    private static void Unmap(IntPtr ctx, IntPtr res, uint subresource) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)(*(IntPtr**)ctx)[15])(ctx, res, subresource);

    private static void IASetInputLayout(IntPtr ctx, IntPtr layout) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)(*(IntPtr**)ctx)[17])(ctx, layout);

    private static void IASetPrimitiveTopology(IntPtr ctx, uint topology) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, void>)(*(IntPtr**)ctx)[24])(ctx, topology);

    private static void OMSetRenderTargets(IntPtr ctx, uint num, IntPtr* rtvs, IntPtr dsv) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>)(*(IntPtr**)ctx)[33])(ctx, num, rtvs, dsv);

    private static void OMSetBlendState(IntPtr ctx, IntPtr state, float* factor, uint mask) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, float*, uint, void>)(*(IntPtr**)ctx)[35])(ctx, state, factor, mask);

    private static void OMSetDepthStencilState(IntPtr ctx, IntPtr state, uint stencilRef) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)(*(IntPtr**)ctx)[36])(ctx, state, stencilRef);

    private static void RSSetState(IntPtr ctx, IntPtr state) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)(*(IntPtr**)ctx)[43])(ctx, state);

    private static void RSSetViewports(IntPtr ctx, uint num, D3D11_VIEWPORT* vps) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, D3D11_VIEWPORT*, void>)(*(IntPtr**)ctx)[44])(ctx, num, vps);

    private static void CopyResource(IntPtr ctx, IntPtr dst, IntPtr src) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)(*(IntPtr**)ctx)[47])(ctx, dst, src);

    private static void UpdateSubresource(IntPtr ctx, IntPtr dst, uint sub, IntPtr box, IntPtr srcData, uint rowPitch, uint depthPitch) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, IntPtr, uint, uint, void>)(*(IntPtr**)ctx)[48])(ctx, dst, sub, box, srcData, rowPitch, depthPitch);

    private static void PSGetShaderResources(IntPtr ctx, uint slot, uint num, IntPtr* srvs) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)(*(IntPtr**)ctx)[73])(ctx, slot, num, srvs);

    private static void PSGetShader(IntPtr ctx, IntPtr* ps, IntPtr classes, IntPtr numClasses) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, IntPtr, IntPtr, void>)(*(IntPtr**)ctx)[74])(ctx, ps, classes, numClasses);

    private static void PSGetSamplers(IntPtr ctx, uint slot, uint num, IntPtr* samps) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)(*(IntPtr**)ctx)[75])(ctx, slot, num, samps);

    private static void VSGetShader(IntPtr ctx, IntPtr* vs, IntPtr classes, IntPtr numClasses) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, IntPtr, IntPtr, void>)(*(IntPtr**)ctx)[76])(ctx, vs, classes, numClasses);

    private static void PSGetConstantBuffers(IntPtr ctx, uint slot, uint num, IntPtr* bufs) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)(*(IntPtr**)ctx)[77])(ctx, slot, num, bufs);

    private static void IAGetInputLayout(IntPtr ctx, IntPtr* layout) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, void>)(*(IntPtr**)ctx)[78])(ctx, layout);

    private static void IAGetPrimitiveTopology(IntPtr ctx, uint* topology) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint*, void>)(*(IntPtr**)ctx)[83])(ctx, topology);

    private static void OMGetRenderTargets(IntPtr ctx, uint num, IntPtr* rtvs, IntPtr* dsv) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr*, void>)(*(IntPtr**)ctx)[89])(ctx, num, rtvs, dsv);

    private static void OMGetBlendState(IntPtr ctx, IntPtr* state, float* factor, uint* mask) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, float*, uint*, void>)(*(IntPtr**)ctx)[91])(ctx, state, factor, mask);

    private static void OMGetDepthStencilState(IntPtr ctx, IntPtr* state, uint* stencilRef) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, uint*, void>)(*(IntPtr**)ctx)[92])(ctx, state, stencilRef);

    private static void RSGetState(IntPtr ctx, IntPtr* state) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, void>)(*(IntPtr**)ctx)[94])(ctx, state);

    private static void RSGetViewports(IntPtr ctx, uint* num, D3D11_VIEWPORT* vps) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint*, D3D11_VIEWPORT*, void>)(*(IntPtr**)ctx)[95])(ctx, num, vps);

    // Win32 / D3D11 P/Invoke
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtect(IntPtr lpAddress, UIntPtr dwSize, uint flNewProtect, out uint lpflOldProtect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDeviceAndSwapChain(
        IntPtr adapter, uint driverType, IntPtr software, uint flags,
        IntPtr featureLevels, uint featureLevelCount, uint sdkVersion,
        ref DXGI_SWAP_CHAIN_DESC swapChainDesc,
        out IntPtr swapChain, out IntPtr device, out uint featureLevel, out IntPtr immediateContext);

    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
    private static extern int D3DCompile(
        IntPtr srcData, UIntPtr srcDataSize, string sourceName,
        IntPtr defines, IntPtr include, string entryPoint, string target,
        uint flags1, uint flags2, out IntPtr code, out IntPtr errorMsgs);

    [StructLayout(LayoutKind.Sequential)]
    private struct DXGI_RATIONAL { public uint Numerator; public uint Denominator; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DXGI_MODE_DESC
    {
        public uint Width;
        public uint Height;
        public DXGI_RATIONAL RefreshRate;
        public uint Format;
        public uint ScanlineOrdering;
        public uint Scaling;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DXGI_SAMPLE_DESC { public uint Count; public uint Quality; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DXGI_SWAP_CHAIN_DESC
    {
        public DXGI_MODE_DESC BufferDesc;
        public DXGI_SAMPLE_DESC SampleDesc;
        public uint BufferUsage;
        public uint BufferCount;
        public IntPtr OutputWindow;
        public int Windowed;
        public uint SwapEffect;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_TEXTURE2D_DESC
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public uint Format;
        public DXGI_SAMPLE_DESC SampleDesc;
        public uint Usage;
        public uint BindFlags;
        public uint CPUAccessFlags;
        public uint MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_MAPPED_SUBRESOURCE
    {
        public IntPtr pData;
        public uint RowPitch;
        public uint DepthPitch;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_VIEWPORT
    {
        public float TopLeftX;
        public float TopLeftY;
        public float Width;
        public float Height;
        public float MinDepth;
        public float MaxDepth;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_BUFFER_DESC
    {
        public uint ByteWidth;
        public uint Usage;
        public uint BindFlags;
        public uint CPUAccessFlags;
        public uint MiscFlags;
        public uint StructureByteStride;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_SAMPLER_DESC
    {
        public uint Filter;
        public uint AddressU;
        public uint AddressV;
        public uint AddressW;
        public float MipLODBias;
        public uint MaxAnisotropy;
        public uint ComparisonFunc;
        public float BorderColor0, BorderColor1, BorderColor2, BorderColor3;
        public float MinLOD;
        public float MaxLOD;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_RENDER_TARGET_BLEND_DESC
    {
        public int BlendEnable;
        public uint SrcBlend;
        public uint DestBlend;
        public uint BlendOp;
        public uint SrcBlendAlpha;
        public uint DestBlendAlpha;
        public uint BlendOpAlpha;
        public byte RenderTargetWriteMask;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_BLEND_DESC
    {
        public int AlphaToCoverageEnable;
        public int IndependentBlendEnable;
        public D3D11_RENDER_TARGET_BLEND_DESC RenderTarget0;
        public D3D11_RENDER_TARGET_BLEND_DESC RenderTarget1;
        public D3D11_RENDER_TARGET_BLEND_DESC RenderTarget2;
        public D3D11_RENDER_TARGET_BLEND_DESC RenderTarget3;
        public D3D11_RENDER_TARGET_BLEND_DESC RenderTarget4;
        public D3D11_RENDER_TARGET_BLEND_DESC RenderTarget5;
        public D3D11_RENDER_TARGET_BLEND_DESC RenderTarget6;
        public D3D11_RENDER_TARGET_BLEND_DESC RenderTarget7;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_RASTERIZER_DESC
    {
        public uint FillMode;
        public uint CullMode;
        public int FrontCounterClockwise;
        public int DepthBias;
        public float DepthBiasClamp;
        public float SlopeScaledDepthBias;
        public int DepthClipEnable;
        public int ScissorEnable;
        public int MultisampleEnable;
        public int AntialiasedLineEnable;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_DEPTH_STENCILOP_DESC
    {
        public uint StencilFailOp;
        public uint StencilDepthFailOp;
        public uint StencilPassOp;
        public uint StencilFunc;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11_DEPTH_STENCIL_DESC
    {
        public int DepthEnable;
        public uint DepthWriteMask;
        public uint DepthFunc;
        public int StencilEnable;
        public byte StencilReadMask;
        public byte StencilWriteMask;
        public D3D11_DEPTH_STENCILOP_DESC FrontFace;
        public D3D11_DEPTH_STENCILOP_DESC BackFace;
    }
}
