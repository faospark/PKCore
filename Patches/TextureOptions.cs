using System;
using System.IO;

namespace PKCore.Patches;

/// <summary>
/// Texture category filtering options - separate file for easy customization
/// Add your texture folder filters here without modifying CustomTexturePatch.cs
/// </summary>
public static class TextureOptions
{
    /// <summary>
    /// Check if a texture should be loaded based on its folder path
    /// Returns false to skip loading the texture
    /// </summary>
    public static bool ShouldLoadTexture(string filePath)
    {
        string normalizedPath = filePath.Replace('\\', '/');

        // Beta & PSP launcher assets (00-Mods/Launcher-Mod, Textures/BetaLauncher, Textures/PSPLauncher)
        // are loaded directly by BetaLauncherPatch and PSPLauncherPatch so Default <-> Beta <-> PSP
        // can switch live cleanly. Never block Textures/Launcher/ (used by PSPGalleryEnhanced & shared UI).
        if (normalizedPath.Contains("Launcher-Mod", StringComparison.OrdinalIgnoreCase) ||
            normalizedPath.Contains("/BetaLauncher/", StringComparison.OrdinalIgnoreCase) ||
            normalizedPath.EndsWith("/BetaLauncher", StringComparison.OrdinalIgnoreCase) ||
            normalizedPath.Contains("/PSPLauncher/", StringComparison.OrdinalIgnoreCase) ||
            normalizedPath.EndsWith("/PSPLauncher", StringComparison.OrdinalIgnoreCase))
            return false;

        // Disable Project Kyaro textures
        if (!Plugin.Config.IsSmoothSprites && 
            (normalizedPath.Contains("PKS1", StringComparison.OrdinalIgnoreCase) ||
             normalizedPath.Contains("PKS2", StringComparison.OrdinalIgnoreCase)))
            return false;

        // Disable minimal UI textures
        if (!Plugin.Config.MinimalUI.Value && 
            normalizedPath.Contains("minimal", StringComparison.OrdinalIgnoreCase))
            return false;

        // Add more filters here as needed:
        // if (normalizedPath.Contains("/yourfolder/", StringComparison.OrdinalIgnoreCase))
        //     return false;

        return true; // Load the texture
    }

    /// <summary>
    /// Get the texture name with variant suffix applied (e.g., color variants for save points)
    /// Returns the variant name if it exists in the index, otherwise returns the original name
    /// </summary>
    public static string GetTextureNameWithVariant(string textureName)
    {
        // Save Point Orb colors
        if (textureName == "t_obj_savePoint_ball")
        {
            string colorSuffix = CustomTexturePatch.GetActiveSavePointColorVariant();
            
            if (colorSuffix == "default" || colorSuffix == "random" || colorSuffix == "continuous")
                return textureName;

            if (!string.IsNullOrEmpty(colorSuffix))
            {
                string colorVariant = $"{textureName}_{colorSuffix}";
                if (CustomTexturePatch.texturePathIndex.ContainsKey(colorVariant))
                {
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[SavePoint Color] Using color variant: {colorVariant}");
                    return colorVariant;
                }
                else if (Plugin.Config.DetailedLogs.Value)
                {
                    Plugin.Log.LogWarning($"[SavePoint Color] Color variant '{colorVariant}' not found, using default");
                }
            }
        }

        // Tir Run Animation (shu_field_01_atlas)
        if (textureName == "sactx-0-256x256-Uncompressed-shu_field_01_atlas-959a6bf2" || 
            textureName == "shu_field_01_atlas")
        {
             if (!IsTirAlternativeRunEnabled())
                 return textureName;

             string suffix = Plugin.Config.IsSmoothSprites ? "_alt" : "_pixel";
             string variantName = $"{textureName}{suffix}";
             if (CustomTexturePatch.texturePathIndex.ContainsKey(variantName))
             {
                 if (Plugin.Config.DetailedLogs.Value)
                     Plugin.Log.LogInfo($"[TirRun] Using {(Plugin.Config.IsSmoothSprites ? "Smooth" : "Pixel")} alternative run variant: {variantName}");
                 return variantName;
             }
             else if (Plugin.Config.DetailedLogs.Value)
             {
                 Plugin.Log.LogWarning($"[TirRun] Alternative run variant '{variantName}' not found, using default");
             }
        }

        // Mercenary Fortress Fence
        if (textureName == "t_vb02_00_obj_fence01" ||
            textureName == "t_vb02_00_obj_fence00" ||
            textureName == "t_vb02_00_obj_fence03" ||
            textureName == "t_vb02_00_obj_fence04")
        {
             // Check if user wants a variant
             string fenceVariant = Plugin.Config.MercFortFence.Value?.Trim().ToLowerInvariant() ?? "default";
             
             if (fenceVariant == "default" || string.IsNullOrEmpty(fenceVariant))
                 return textureName;

             // Try to use the configured value as a suffix
             string variantName = $"{textureName}_{fenceVariant}";
             if (CustomTexturePatch.texturePathIndex.ContainsKey(variantName))
             {
                 if (Plugin.Config.DetailedLogs.Value)
                     Plugin.Log.LogInfo($"[MercFortFence] Using variant: {variantName}");
                 return variantName;
             }
             else if (Plugin.Config.DetailedLogs.Value)
             {
                 Plugin.Log.LogWarning($"[MercFortFence] Variant '{variantName}' not found, using default");
             }
        }

        // Add more variant types here as needed
        
        return textureName; // Return original name if no variant
    }

    public static bool IsTirAlternativeRunEnabled()
    {
        string tirVariant = Plugin.Config?.TirRunTexture?.Value?.Trim().ToLowerInvariant();
        return !string.IsNullOrEmpty(tirVariant) &&
               tirVariant != "default" &&
               tirVariant != "off" &&
               tirVariant != "false";
    }
}
