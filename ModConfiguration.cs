using BepInEx.Configuration;

namespace PKCore;

public enum CookOffCooldownMode
{
    Off,
    Instant,
    MenuBoard
}

public enum SpriteRenderMode
{
    Smooth,
    Pixel
}

public enum SpriteUpscalerMode
{
    Off,
    // Exact-equality / EPX family
    Scale2x,
    MMPX,
    Eagle2x,
    // Kreed blended family
    SuperEagle,
    // YUV pattern-matching family
    HQ2x,
    // xBR edge-directed family
    xBR,
    xBRZ,
    SuperXBR
}

public enum SavePointGlowMode
{
    Off,
    Vanilla,
    Enhanced
}

public enum CRTFilterMode
{
    Off,
    Subtle,
    Classic,
    Heavy
}

public enum S2LargeEncounterMode
{
    Normal,
    Increased,
    Highest
}

public sealed class ModConfiguration
{
    private ConfigFile _config;

    // Project Kyaro Sprite Mode (unified live setting: Smooth vs Pixel)
    public ConfigEntry<SpriteRenderMode> SpriteMode { get; private set; }
    public ConfigEntry<SpriteUpscalerMode> SpriteUpscaler { get; private set; }
    public bool IsSmoothSprites =>
        SpriteMode != null &&
        SpriteMode.Value == SpriteRenderMode.Smooth &&
        (SpriteUpscaler == null || SpriteUpscaler.Value == SpriteUpscalerMode.Off);

    // Display Settings
    public ConfigEntry<float> ResolutionScale { get; private set; }

    // Visual Settings
    public ConfigEntry<bool> DisablePortraitDialogMask { get; private set; }

    // Display Settings
    public ConfigEntry<bool> EnableBorderlessWindow { get; private set; }
    public ConfigEntry<bool> ShowMouseCursor { get; private set; }

    // Custom Texture Settings
    public HiddenConfigEntry<bool> EnableCustomTextures { get; private set; }
    public ConfigEntry<bool> DetailedLogs { get; private set; }
    public ConfigEntry<bool> BetaLauncher { get; private set; }
    public ConfigEntry<bool> MinimalUI { get; private set; }
    public ConfigEntry<bool> EnableScreenshotHotkey { get; private set; }

    // NPC Portrait & Text Settings
    public ConfigEntry<bool> LogTextIDs { get; private set; }
    public ConfigEntry<bool> DumpAllLanguageTexts { get; private set; }
    public ConfigEntry<string> CustomLanguagePack { get; private set; }
    public ConfigEntry<bool> EnablePortraitSystem { get; private set; }

    // Save Point Settings
    public ConfigEntry<string> SavePointColor { get; private set; }
    public ConfigEntry<string> TirRunTexture { get; private set; }
    public ConfigEntry<SavePointGlowMode> SavePointGlow { get; private set; }

    // Suikoden 2 Classic UI Settings
    public ConfigEntry<bool> EnhancedSaveWindow { get; private set; }
    public ConfigEntry<bool> ClassicDefaultWindow { get; private set; }
    public ConfigEntry<bool> ShowStatsMenuUniteInfo { get; private set; }
    public ConfigEntry<bool> ShowRuneAffinitiesInMenu { get; private set; }
    public ConfigEntry<string> MercFortFence { get; private set; }
    public ConfigEntry<bool> ColoredIntro { get; private set; }
    public ConfigEntry<bool> ColoredFlashbacks { get; private set; }

    // War Ability Mod
    public ConfigEntry<bool> EnableWarAbilityMod { get; private set; }

    // Suikoden 2 Cook-Off Settings
    public ConfigEntry<bool> LoopCookOffMatches { get; private set; }
    public ConfigEntry<CookOffCooldownMode> ReduceCookOffCooldown { get; private set; }
    public ConfigEntry<bool> ShowCookOffScoreHelper { get; private set; }

    // Suikoden 2 Rope Climbing Settings
    public ConfigEntry<bool> S2RopeClimbingHoldR1RollSix { get; private set; }
    public ConfigEntry<bool> S2RopeClimbingWinnerTakesAll { get; private set; }

    // Suikoden 2 Castle Bathhouse Settings
    public ConfigEntry<bool> EnableIndependentBathUpgrade { get; private set; }

    // Suikoden 2 Replay, Post-Game & Guardian Blessing (reabsorbed from PKReplayPlus)
    public ConfigEntry<bool> LoopCliveQuest { get; private set; }
    public ConfigEntry<bool> LoopFinalBossGauntlet { get; private set; }
    public ConfigEntry<bool> ResetGauntletOnNextEntry { get; private set; }
    public ConfigEntry<bool> ReplayHighlandGuards { get; private set; }
    public ConfigEntry<bool> ReplayHanCunningham { get; private set; }
    public ConfigEntry<bool> ReplayLucia { get; private set; }
    public ConfigEntry<bool> ReplaySeedAndCulgan { get; private set; }
    public ConfigEntry<bool> ReplayBeastRune { get; private set; }
    public ConfigEntry<bool> EnableLeonaPostFinalBoss { get; private set; }
    public ConfigEntry<bool> EnableCastleMinigamesPostFinalBoss { get; private set; }
    public ConfigEntry<bool> EnableRepeatStatueRewards { get; private set; }
    public ConfigEntry<bool> AlwaysKeepStatueAssembled { get; private set; }
    public ConfigEntry<bool> EnableSaveKiba { get; private set; }
    public ConfigEntry<bool> EnableSquirrelSquadEndingCards { get; private set; }
    public ConfigEntry<bool> EnableHaiYoAllSeasonings { get; private set; }
    public ConfigEntry<bool> EnableS1CustomObjectInsertion { get; private set; }
    public ConfigEntry<bool> EnableS1ApplePartySwitch { get; private set; }
    public ConfigEntry<bool> EnableS1ExtraEventViewer { get; private set; }
    public ConfigEntry<bool> EnableS1AdditionalEventEffects { get; private set; }
    public ConfigEntry<bool> EnableS2CustomObjectInsertion { get; private set; }
    public ConfigEntry<bool> EnableNewGamePlus { get; private set; }
    public ConfigEntry<bool> Enable3DTitleBackground { get; private set; }
    public ConfigEntry<bool> EnableKyaroDebugRunes { get; private set; }

    // Battle HUD, QoL & Balance (reabsorbed from PKBattlePatch)
    public ConfigEntry<bool> ShowBattleMaxHP { get; private set; }
    public ConfigEntry<bool> ShowEnemyLevelInBattle { get; private set; }
    public ConfigEntry<bool> ShowEnemyHpInBattle { get; private set; }
    public ConfigEntry<bool> EnableMemoryAutoBattle { get; private set; }
    public ConfigEntry<bool> EnableSmartHealing { get; private set; }
    public ConfigEntry<S2LargeEncounterMode> S2LargeEncounterMode { get; private set; }
    public ConfigEntry<bool> EnableBattlePositionAdjustments { get; private set; }
    public ConfigEntry<string> S2BattlePositionPreset { get; private set; }
    public ConfigEntry<bool> EnableBattleCameraZoom { get; private set; }
    public ConfigEntry<float> S1BattleCameraFovPercent { get; private set; }
    public ConfigEntry<float> S2BattleCameraFovPercent { get; private set; }
    public ConfigEntry<bool> RemoveCommandRuneUseLimit { get; private set; }
    public ConfigEntry<bool> AlwaysAvailableAngryDragon { get; private set; }
    public ConfigEntry<bool> RemoveCommandRuneSelfUnbalance { get; private set; }
    public ConfigEntry<bool> EnableCharacterRangeOverrides { get; private set; }
    public ConfigEntry<string> S2CharacterRangeOverrides { get; private set; }
    public ConfigEntry<bool> EnhanceBrightShieldRune { get; private set; }
    public ConfigEntry<bool> EnhanceAlertRune { get; private set; }
    public ConfigEntry<bool> EnableMedicineRuneDragonIncense { get; private set; }
    public ConfigEntry<bool> EnhanceLowTierStatGrowth { get; private set; }
    public ConfigEntry<bool> EnhanceFemaleCombatants { get; private set; }
    public ConfigEntry<bool> UnlockHeroRuneSpells { get; private set; }
    public ConfigEntry<bool> EnableS1SaturnItems { get; private set; }
    public ConfigEntry<bool> EnableS1Colosseum { get; private set; }
    public ConfigEntry<bool> EnableS1SaturnCat { get; private set; }
    public ConfigEntry<bool> S1ColosseumUnifiedArena { get; private set; }

    // Suikoden 2 War Battle Replay Sidequest (Archived in forlater/WarBattleReplay)
    // public ConfigEntry<bool> EnableWarReplaySidequest { get; private set; }
    // public ConfigEntry<bool> UnlockAllWarReplays { get; private set; }


    // World Map Settings
    public ConfigEntry<bool> DisableWorldMapClouds { get; private set; }
    public ConfigEntry<bool> DisableWorldMapSunrays { get; private set; }
    public ConfigEntry<bool> DisableLUT { get; private set; }
    public ConfigEntry<CRTFilterMode> CRTFilter { get; private set; }
    public ConfigEntry<bool> ProjectKyaroColors { get; private set; }
    public ConfigEntry<bool> VideoFrameInterpolation { get; private set; }

    // Suikoden 1 UI Settings
    public ConfigEntry<bool> S1ScaledDownWorldMap { get; private set; }

    // UI Settings
    public ConfigEntry<bool> ScaleDownDialogBox { get; private set; }
    public ConfigEntry<string> ScaledDownMenu { get; private set; }
    public ConfigEntry<bool> PSPLauncher { get; private set; }
    public ConfigEntry<bool> EnhancedGallery { get; private set; }
    public ConfigEntry<bool> DisableUITips { get; private set; }
    public ConfigEntry<bool> EnableButtonPrompts { get; private set; }
    public ConfigEntry<string> ControllerPromptType { get; private set; }

    // Sound Settings
    public HiddenConfigEntry<bool> EnableSoundRedirect { get; private set; }
    public ConfigEntry<bool> BetterLauncherBGM { get; private set; }

    // Performance Settings
    public ConfigEntry<bool> EnableTextureManifestCache { get; private set; }
    public ConfigEntry<bool> EnableMemoryCaching { get; private set; }

    // EXPERIMENTAL FEATURES (at end of config file)
    public ConfigEntry<bool> EnableDebugMenu2 { get; private set; }
    public ConfigEntry<bool> EnableS1WarDebugBootMenu { get; private set; }
    public ConfigEntry<bool> EnableLiveMiniMap { get; private set; }
    public ConfigEntry<bool> ShowLiveMiniMap { get; private set; }

    // Hidden internal settings - not exposed in config file at all
    // These are hardcoded to false and cannot be changed by users
    // If you need to enable them for development, uncomment the bindings in Init()
    public class HiddenConfigEntry<T>
    {
        private T _value;
        public T Value => _value;
        public HiddenConfigEntry(T defaultValue) { _value = defaultValue; }
    }


    public HiddenConfigEntry<bool> EnableDialogOverrides { get; private set; }
    public HiddenConfigEntry<float> SpriteMipmapBias { get; private set; }
    public ConfigEntry<bool> LogReplaceableTextures { get; private set; }
    public HiddenConfigEntry<bool> EnableTavernDiagnostics { get; private set; }
    public HiddenConfigEntry<bool> LogBattleUnitWindow { get; private set; }


    public ModConfiguration(ConfigFile config)
    {
        _config = config;
    }

    public void Init()
    {


        SpriteMode = _config.Bind(
            "01 Project Kyaro Sprites",
            "SpriteMode",
            SpriteRenderMode.Smooth,
            "Unified sprite rendering mode (live-switchable in Settings). Smooth = Project Kyaro HD sprites + Bilinear/2x Aniso filtering + SMAA (Low) + Sprite Post-Processing disabled. Pixel = Original pixel sprites + Point filtering + SMAA Off + vanilla sprite post-processing."
        );

        SpriteUpscaler = _config.Bind(
            "01 Project Kyaro Sprites",
            "SpriteUpscaler",
            SpriteUpscalerMode.Off,
            "Runtime 4x C# upscaler for sprite atlases (Off, Scale2x, MMPX, Eagle2x, SuperEagle, HQ2x, xBR, xBRZ, SuperXBR). Automatically disables PK Sprite when active."
        );


        BetaLauncher = _config.Bind(
            "02 User Interface",
            "BetaLauncher",
            false,
            "Load beta launcher sprites from PKCore/Textures/BetaLauncher/ (or 00-Mods/Launcher-Mod/results/). Off by default (PSP Launcher is default). Does NOT affect PSP Launcher or Gallery textures."
        );

        MinimalUI = _config.Bind(
            "02 User Interface",
            "MinimalUI",
            true,
            "Enable minimal UI texture variants. When false, any custom texture whose path contains 'minimal' will be skipped. Also toggleable live in Settings."
        );

        EnableScreenshotHotkey = _config.Bind(
            "02 User Interface",
            "EnableScreenshotHotkey",
            false,
            "Enables taking a native PNG screenshot with the Numpad Minus (-) key, saved to Screenshots/. Also toggleable live in Settings."
        );

        EnhancedSaveWindow = _config.Bind(
            "02 User Interface",
            "EnhancedSaveWindow",
            true,
            "Enables the enhanced Save/Load window for both Suikoden I & II (classic PSX-style fullscreen layout, party member mini portraits, and area screenshots on save slots). Also toggleable live in Settings."
        );

        ClassicDefaultWindow = _config.Bind(
            "02 User Interface",
            "ClassicDefaultWindow",
            true,
            "Restores each game's classic PS1 default window set non-destructively (Suikoden I: gold/green frame + dark green background; Suikoden II: wooden rounded frame). Does not modify save data."
        );

        ShowStatsMenuUniteInfo = _config.Bind(
            "02 User Interface",
            "ShowStatsMenuUniteInfo",
            true,
            "Displays a native-styled Unite panel below the party list on the Stats menu (Suikoden I & II) listing the selected character's Unite attacks and combatants using built-in game text."
        );

        ShowRuneAffinitiesInMenu = _config.Bind(
            "02 User Interface",
            "ShowRuneAffinitiesInMenu",
            true,
            "Displays an Elemental Rune Affinities panel below the equipped runes box on the Suikoden II Runes menu showing rank letters for all 8 elements."
        );

        DisablePortraitDialogMask = _config.Bind(
            "02 User Interface",
            "DisablePortraitDialogMask",
            false,
            "Disable the Face_Mask_01 texture overlay on character portraits in dialog windows. This removes the mask effect that appears on portrait displays during conversations."
        );

        ScaleDownDialogBox = _config.Bind(
            "02 User Interface",
            "ScaleDownDialogBox",
            true,
            "Compact dialog box. false = Normal, true = 80% size with adjusted position"
        );

        CustomLanguagePack = _config.Bind(
            "02 User Interface",
            "CustomLanguagePack",
            "",
            "Optional custom language pack folder name under PKCore/Languages/ (e.g. 'pt-BR', 'id', 'th'). Leave blank to use the game's built-in launcher language. Overlays text_gsd1.json, text_gsd2.json, text_add.json, and optional custom .ttf/.otf font."
        );

        ScaledDownMenu = _config.Bind(
            "02 User Interface",
            "ScaledDownMenu",
            "true",
            "Main menu layout preset. false = Normal , true: scaled down 80% with adjusted position)."
        );

        PSPLauncher = _config.Bind(
            "02 User Interface",
            "PSPLauncher",
            true,
            "Enable the PSP inspired Launcher. On by default."
        );

        EnableNewGamePlus = _config.Bind(
            "02 User Interface",
            "EnableNewGamePlus",
            true,
            "Enables New Game+ on the Suikoden I & II Title Screens whenever a cleared save exists, carrying over Potch, Storage/Warehouse items, and Character levels/stats/weapon levels/runes/gear (excluding story-granted hero runes). Also toggleable live in Title Screen Settings 2."
        );

        Enable3DTitleBackground = _config.Bind(
            "02 User Interface",
            "Enable3DTitleBackground",
            true,
            "Replaces the Suikoden II title screen cloud shader layers with a seamless looping 3D parallax cloud scene."
        );

        EnhancedGallery = _config.Bind(
            "02 User Interface",
            "EnhancedGallery",
            true,
            "Enable enhanced gallery backgrounds. Replaces Movies, Events, and Sounds gallery backgrounds with custom textures Inspired by the PSP version."
        );

        DisableUITips = _config.Bind(
            "02 User Interface",
            "DisableUITips",
            false,
            "Disable the UITips control/button tips overlay during battles in Suikoden 1 and 2."
        );

        EnableButtonPrompts = _config.Bind(
            "02 User Interface",
            "EnableButtonPrompts",
            true,
            "Enable controller button prompt overrides across the game."
        );

        ControllerPromptType = _config.Bind(
            "02 User Interface",
            "ControllerPromptType",
            "PlayStation",
            new ConfigDescription(
                "Override controller button prompts across the game. Options:\n" +
                "- 'PlayStation': DualShock 4 prompts (_01)\n" +
                "- 'PlayStation 5': DualSense prompts (_02)\n" +
                "- 'Xbox': Xbox 360/One prompts (_03)\n" +
                "- 'Switch': Nintendo Switch prompts (_04)\n" +
                "- 'Custom': Custom button prompts (_05)\n" +
                "- 'Generic': Default Xbox/PC prompts (_00)",
                new AcceptableValueList<string>("PlayStation", "PlayStation 5", "Xbox", "Switch", "Custom", "Generic")
            )
        );

        SavePointColor = _config.Bind(
            "03 General",
            "SavePointColor",
            "default",
            "Save point orb color. Options: black, blue, cyan, green, navy, pink, purple, red, white, yellow, default, random, continuous. 'random' picks a new color each room/area entry; 'continuous' cycles through all color variants after each animation loop. Note some Save Points are hardcoded by the game and will not change."
        );

        SavePointGlow = _config.Bind(
            "03 General",
            "SavePointGlow",
            SavePointGlowMode.Enhanced,
            "Save point orb glow mode (live-switchable in Settings). Enhanced = pulsing radial halo aura matched to SavePointColor (styled after Leknaat's Gate Rune aura). Vanilla = original white glow. Off = no glow."
        );

        DisableWorldMapClouds = _config.Bind(
            "03 General",
            "DisableWorldMapClouds",
            true,
            "Disable cloud effects on the world map for Suikoden 1 and 2. Set to false to keep the original cloud effects."
        );

        DisableWorldMapSunrays = _config.Bind(
            "03 General",
            "DisableWorldMapSunrays",
            true,
            "Disable sunray glow effects on the world map for Suikoden 1 and 2. Set to false to keep the original sunray glow effects."
        );

        DisableLUT = _config.Bind(
            "03 General",
            "DisableLUT",
            false,
            "Disable Unity Post-Processing Color Grading (LUT / tone-mapping) in Suikoden 1 and 2 for raw, ungraded colors. Set to false to keep the original LUT."
        );

        CRTFilter = _config.Bind(
            "03 General",
            "CRTFilter",
            CRTFilterMode.Off,
            "Procedural CRT overlay filter (scanlines, subtle RGB aperture grille, and corner vignette). Options: Off, Subtle, Classic, Heavy."
        );

        ProjectKyaroColors = _config.Bind(
            "03 General",
            "ProjectKyaroColors",
            false,
            "Applies the Project Kyaro Colors profile (S-curve contrast 0.650 + saturation -18.3) via Unity Post-Processing without overriding the game's per-area LUTs."
        );

        VideoFrameInterpolation = _config.Bind(
            "03 General",
            "VideoFrameInterpolation",
            false,
            "Smooths CriWare FMV video playback toward 60 FPS using real-time frame blending (live-switchable in Settings)."
        );
        
        EnablePortraitSystem = _config.Bind(
            "03 General",
            "EnablePortraitSystem",
            true,
            "Enable custom NPC portrait injection. Place PNG files in PKCore/Textures/NPCPortraits/ named after the NPC (e.g., Ace.png, Yuri.png). Use GSD1/ or GSD2/ subfolders for game-specific portraits. Case-insensitive. Supports both Suikoden I and II."
        );

        BetterLauncherBGM = _config.Bind(
            "03 General",
            "BetterLauncherBGM",
            true,
            "Enable Better Launcher BGM mod. Loads sound files from PKCore/00-Mods/Better-Launcher-BGM-Mod/Sound/ to replace the launcher music. Requires EnableSoundRedirect to be true."
        );        
        
        // Game Specific
        S1ScaledDownWorldMap = _config.Bind(
            "04 Game : Suikoden 1",
            "S1ScaledDownWorldMap",
            true,
            "Scale down the Suikoden 1 world map UI to 80% with adjusted positioning for better visibility. When enabled, applies scale (0.8, 0.8, 1) and position (652.0001, -355.3, 0) to the smap element."
        );

        TirRunTexture = _config.Bind(
            "04 Game : Suikoden 1",
            "TirRunTexture",
            "default",
            "Texture variant for Tir running animation (also toggleable live in Suikoden 1 Settings). Options: default (vanilla run), alt (alternative run — automatically uses '_alt' in Smooth sprite mode and '_pixel' in Pixel sprite mode)."
        );

        EnableS1CustomObjectInsertion = _config.Bind(
            "04 Game : Suikoden 1",
            "EnableS1CustomObjectInsertion",
            true,
            "Enables Suikoden 1 custom graphical object insertion from PKCore/Config/S1CustomObjectTexture.json."
        );

        EnableS1ApplePartySwitch = _config.Bind(
            "04 Game : Suikoden 1",
            "EnableS1ApplePartySwitch",
            true,
            "Allows Apple in Toran Castle HQ to open the native party-switching menu after her dialogue finishes (in addition to Mathiu and Sanchez). Also toggleable live in Suikoden 1 Settings."
        );

        EnableS1ExtraEventViewer = _config.Bind(
            "04 Game : Suikoden 1",
            "EnableS1ExtraEventViewer",
            true,
            "Adds 8 additional Suikoden 1 story scenes to the Gallery Event Viewer at slots #4-#11. Also toggleable live in Suikoden 1 Settings."
        );

        EnableS1AdditionalEventEffects = _config.Bind(
            "04 Game : Suikoden 1",
            "EnableS1AdditionalEventEffects",
            true,
            "Enables enhanced Suikoden 1 story cutscene effects (Gregminster pre-finale banishment VFX and Night Before the Final Battle continuous montage BGM). Also toggleable live in Suikoden 1 Settings."
        );

        // Game Specific
        MercFortFence = _config.Bind(
            "05 Game : Suikoden 2",
            "MercFortFence",
            "default",
            "Mercenary Fortress Fence texture variant. Enter any suffix (e.g. 'bamboo', 'green', 'custom'). Looks for suffix '_<value>'."
        );

        ColoredIntro = _config.Bind(
            "05 Game : Suikoden 2",
            "ColoredIntro",
            true,
            "Unlock the native 108-battle Colored Intro for Suikoden 2 (sets event_flag[2] |= 0x80 on va04/va13 without modifying shaders)."
        );

        ColoredFlashbacks = _config.Bind(
            "05 Game : Suikoden 2",
            "ColoredFlashbacks",
            true,
            "Disable sepia and monotone post-processing filters on Suikoden 2 flashback cutscenes (excludes the opening intro on va04/va13)."
        );

        EnableWarAbilityMod = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableWarAbilityMod",
            true,
            "Enable war battle ability modification. Allows you to customize character abilities in Suikoden 2's war battles. Wont appear on the game menu of Apple but will have an effect on battle. Base is already boosted but can be further configures in PKCore/Config/S2WarAbilities.json"
        );

        LoopCookOffMatches = _config.Bind(
            "05 Game : Suikoden 2",
            "LoopCookOffMatches",
            true,
            "Automatically restarts cook-off battles from Chef Antonio after defeating the final chef and viewing the post-contest celebration. All recipes and seasonings are preserved."
        );

        ReduceCookOffCooldown = _config.Bind(
            "05 Game : Suikoden 2",
            "ReduceCookOffCooldown",
            CookOffCooldownMode.MenuBoard,
            "Controls how the 30-60 minute active gameplay cooldown between cook-off matches is bypassed. Off: vanilla cooldown. Instant: primes the next challenger automatically on room transitions. MenuBoard: primes the next challenger only when interacting with the 'Today's Special' menu board in Hai Yo's restaurant (vk06_01)."
        );

        ShowCookOffScoreHelper = _config.Bind(
            "05 Game : Suikoden 2",
            "ShowCookOffScoreHelper",
            true,
            "Displays real-time scoring predictions and optimal menu recommendations on screen during Suikoden 2 cook-off minigame battles."
        );

        S2RopeClimbingHoldR1RollSix = _config.Bind(
            "05 Game : Suikoden 2",
            "S2RopeClimbingHoldR1RollSix",
            true,
            "In Suikoden 2's rope climbing minigame, holding R1 while throwing or landing the player's die always rolls a 6 (CPU climbers are unaffected)."
        );

        S2RopeClimbingWinnerTakesAll = _config.Bind(
            "05 Game : Suikoden 2",
            "S2RopeClimbingWinnerTakesAll",
            true,
            "In Suikoden 2's rope climbing minigame, finishing in 1st place awards all three league prizes (1st, 2nd, and 3rd place) in sequence."
        );

        EnableIndependentBathUpgrade = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableIndependentBathUpgrade",
            true,
            "Unlocks Suikoden 2 Castle Bathhouse remodel tiers (Levels 1-4, plus the 21-visit 5th bath unlock) independently of Castle HQ level by counting all recruited characters including non-Stars (monsters, flying squirrels, McDohl, etc.; thresholds: 32 / 63 / 101)."
        );

        // Suikoden 2 Replay, Post-Game & Guardian Blessing
        LoopCliveQuest = _config.Bind(
            "05 Game : Suikoden 2",
            "LoopCliveQuest",
            true,
            "Automatically resets Clive's pursuit quest back to Lakewest upon entering Lakewest with the Sajah Village finale completed. Allows replaying the complete questline from Lakewest to Sajah indefinitely in the late game."
        );

        LoopFinalBossGauntlet = _config.Bind(
            "05 Game : Suikoden 2",
            "LoopFinalBossGauntlet",
            true,
            "Automatically resets enabled L'Renouille encounters upon entering L'Renouille outer gates (vj01) when the final boss has been defeated. Use the individual Replay* toggles below to choose which encounters reset."
        );

        ResetGauntletOnNextEntry = _config.Bind(
            "05 Game : Suikoden 2",
            "ResetGauntletOnNextEntry",
            false,
            "When true, forces a reset of all enabled L'Renouille encounters the next time any L'Renouille map is entered, even if the final boss has not yet been defeated. Automatically resets back to false after performing the reset."
        );

        ReplayHighlandGuards = _config.Bind(
            "05 Game : Suikoden 2",
            "ReplayHighlandGuards",
            false,
            "Include the castle-wide Highland Soldier guard ambushes and outer gate assault segments when resetting L'Renouille."
        );

        ReplayHanCunningham = _config.Bind(
            "05 Game : Suikoden 2",
            "ReplayHanCunningham",
            true,
            "Include the General Han Cunningham 1v1 duel at the Outer Fortress Gates (vj01) when resetting L'Renouille."
        );

        ReplayLucia = _config.Bind(
            "05 Game : Suikoden 2",
            "ReplayLucia",
            true,
            "Include the Lucia 6v6 boss battle in the 2F Keep (vj02) when resetting L'Renouille."
        );

        ReplaySeedAndCulgan = _config.Bind(
            "05 Game : Suikoden 2",
            "ReplaySeedAndCulgan",
            true,
            "Include the Generals Seed & Culgan 6v2 boss battle in the Sanctum Hallway (vj07) when resetting L'Renouille."
        );

        ReplayBeastRune = _config.Bind(
            "05 Game : Suikoden 2",
            "ReplayBeastRune",
            true,
            "Include the Silver Beast Rune final boss battle in the Inner Sanctum (vj08) when resetting L'Renouille."
        );

        EnableLeonaPostFinalBoss = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableLeonaPostFinalBoss",
            true,
            "Restores Leona at Dunan Castle Tavern (vk08) after the final boss battle (or whenever party changing is locked by the epilogue), replacing the substitute maid ('Leona went to restock on spirits') and fully re-enabling the party change menu."
        );

        EnableHaiYoAllSeasonings = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableHaiYoAllSeasonings",
            true,
            "Unlocks all 5 Hai Yo's Kitchen seasonings (Mayonnaise, Red Pepper, Sugar, Soy Sauce, Salt) in memory while using Hai Yo's restaurant without needing the trade items in any inventory."
        );

        EnableCastleMinigamesPostFinalBoss = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableCastleMinigamesPostFinalBoss",
            true,
            "Restores Dunan Castle minigames (such as vk18 Laundry & Gardens) during the post-final-boss epilogue by temporarily clearing epilogue lockout flags while on the map."
        );

        EnableRepeatStatueRewards = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableRepeatStatueRewards",
            true,
            "When enabled, re-arms the Guardian Deity blessing reward whenever the statue design is rebuilt or altered at Jude's workshop."
        );

        AlwaysKeepStatueAssembled = _config.Bind(
            "05 Game : Suikoden 2",
            "AlwaysKeepStatueAssembled",
            true,
            "Ensures the Guardian Deity statue maintains its assembled 3D model (parts_no[3] = 1) instead of reverting to plain stone."
        );

        EnableSaveKiba = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableSaveKiba",
            true,
            "Allows General Kiba to survive the Mercenary Fortress battle in Suikoden 2 when all 108 Stars of Destiny are recruited (Forgiver Sign unlocked), restoring him to Dunan Castle HQ, updating his epilogue card, and deploying him as a standalone general unit in the Conquest of L'Renouille war battle."
        );

        EnableSquirrelSquadEndingCards = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableSquirrelSquadEndingCards",
            true,
            "Adds ending epilogue cards right after Mukumuku for recruited bonus Squirrel Squad members (Makumaku, Mikumiku, Mekumeku, Mokumoku) in Suikoden 2, with the Star of Destiny badge hidden."
        );

        EnableS2CustomObjectInsertion = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableS2CustomObjectInsertion",
            true,
            "Enables Suikoden 2 custom graphical object insertion from PKCore/Config/S2CustomObjectTexture.json (falls back to CustomObjectTexture.json)."
        );

        // 06 Battle & Combat (HUD, QoL & Balance)
        ShowBattleMaxHP = _config.Bind(
            "06 Battle & Combat",
            "ShowBattleMaxHP",
            true,
            "Displays both current and maximum HP (e.g. 587/587) in the battle party window for Suikoden 1 & 2. Also toggleable live in Settings."
        );

        ShowEnemyLevelInBattle = _config.Bind(
            "06 Battle & Combat",
            "ShowEnemyLevelInBattle",
            true,
            "Displays enemy level in battle target selection window for Suikoden 1 & 2 (e.g. 'Bonapart Lv.25'). Also toggleable live in Settings."
        );

        ShowEnemyHpInBattle = _config.Bind(
            "06 Battle & Combat",
            "ShowEnemyHpInBattle",
            true,
            "Displays enemy current and maximum HP on a new line in the battle target selection window for Suikoden 1 & 2 (e.g. 'HP 120/120'). Also toggleable live in Settings."
        );

        EnableMemoryAutoBattle = _config.Bind(
            "06 Battle & Combat",
            "EnableMemoryAutoBattle",
            true,
            "Remember the last manually chosen action (Attack vs Rune/Magic) and replay it during Auto-Battle (Omakase) in Suikoden 1 & 2. Persists across battles. Falls back to Attack if MP is depleted or character is silenced. Also toggleable live in Settings."
        );

        EnableSmartHealing = _config.Bind(
            "06 Battle & Combat",
            "EnableSmartHealing",
            true,
            "Master toggle for after-battle automatic party recovery in Suikoden 1 & 2. Automatically cures Poison with Antitoxin and heals wounds using Medicine, Mega Medicine, and (in S2) Fried Tacos / Kindness / Healing Wind scrolls without consuming Sacrificial Jizos. Also toggleable live in Settings."
        );

        S2LargeEncounterMode = _config.Bind(
            "06 Battle & Combat",
            "S2LargeEncounterMode",
            PKCore.S2LargeEncounterMode.Normal,
            "Controls random encounter formation size in Suikoden 1 & 2: Normal (vanilla), Increased (75% chance for 5-6 enemy formations when available), or Highest (always picks the largest enemy formation available in the area). Scripted/boss battles are untouched. Also toggleable live in Settings."
        );

        EnableBattlePositionAdjustments = _config.Bind(
            "06 Battle & Combat",
            "EnableBattlePositionAdjustments",
            true,
            "Adjust the 6 character battle positions in Suikoden 2 so back row characters do not block front row characters."
        );

        S2BattlePositionPreset = _config.Bind(
            "06 Battle & Combat",
            "S2BattlePositionPreset",
            "wide",
            "Battle position preset for Suikoden 2. Options: 'default' (vanilla), 'wide' (moderate spacing, front row shifted left), 'widest' (large spacing, high visibility)."
        );

        EnableBattleCameraZoom = _config.Bind(
            "06 Battle & Combat",
            "EnableBattleCameraZoom",
            true,
            "Zoom out the battle camera in Suikoden 1 & 2 for a wider field of view during combat."
        );

        S1BattleCameraFovPercent = _config.Bind(
            "06 Battle & Combat",
            "S1BattleCameraFovPercent",
            125f,
            "Battle camera FOV / zoom-out percentage in Suikoden 1 (100 = vanilla -1100.0 distance, 125 = 125% zoomed out at -1375.0 distance)."
        );

        S2BattleCameraFovPercent = _config.Bind(
            "06 Battle & Combat",
            "S2BattleCameraFovPercent",
            125f,
            "Battle camera FOV / zoom-out percentage in Suikoden 2 (100 = vanilla 15.0 FOV / 1.2 OrthoSize, 125 = 125% zoomed out at 18.75 FOV / 1.5 OrthoSize)."
        );

        RemoveCommandRuneUseLimit = _config.Bind(
            "06 Battle & Combat",
            "RemoveCommandRuneUseLimit",
            true,
            "Removes the 1-time-per-battle use limit on certain command runes in Suikoden 2 (Meg Trick Rune, Millie Groundhog Rune, Shin Spider Slay Rune, Oulan Angry Dragon)."
        );

        AlwaysAvailableAngryDragon = _config.Bind(
            "06 Battle & Combat",
            "AlwaysAvailableAngryDragon",
            true,
            "Allow Oulan Angry Dragon Rune to always be available/usable in battle without requiring initial damage or losing Fury."
        );

        RemoveCommandRuneSelfUnbalance = _config.Bind(
            "06 Battle & Combat",
            "RemoveCommandRuneSelfUnbalance",
            true,
            "Removes the mandatory self-unbalance penalty when using certain physical ability command runes in Suikoden 2 (Swallow, Fire Breath, Mayfly, White Tiger, Blue Drop, Twin Ring, Gozu, Trick), while preserving enemy and Unite attack unbalance."
        );

        EnableCharacterRangeOverrides = _config.Bind(
            "06 Battle & Combat",
            "EnableCharacterRangeOverrides",
            true,
            "Enable custom character battle range overrides for Suikoden 2 (e.g. Medium range Kasumi, Luc, Mazus, Viki, Gantetsu, Badeaux, Sierra, Freed Y, Chuchara)."
        );

        S2CharacterRangeOverrides = _config.Bind(
            "06 Battle & Combat",
            "S2CharacterRangeOverrides",
            "Kasumi:M, Luc:M, Mazus:M, Viki:M, Gantetsu:M, Badeaux:M, Sierra:M, Freed Y:M, Chuchara:M",
            "Comma-separated list of character range overrides for Suikoden 2 in 'Character:Range' format (e.g. 'Kasumi:M, Luc:M, Mazus:M, Viki:M, Gantetsu:M, Badeaux:M, Sierra:M, Freed Y:M, Chuchara:M'). Range values: S (Short), M (Medium), L (Long)."
        );

        EnhanceBrightShieldRune = _config.Bind(
            "06 Battle & Combat",
            "EnhanceBrightShieldRune",
            true,
            "Enhances the Suikoden 2 Bright Shield Rune: promotes Riou's Bright Shield affinity to Rank A (+40%), Great Blessing also applies Clay Guardian (1.5x DEF), Shining Light doubles base damage and adds 2x your current recruit count, and Battle Oath also has a 50% chance to apply Awakened (Magic Boost) alongside Anger."
        );

        EnhanceAlertRune = _config.Bind(
            "06 Battle & Combat",
            "EnhanceAlertRune",
            true,
            "Makes the Suikoden 2 Alert Rune work like the Fury Rune: grants permanent Awakened (Magic Boost) from Turn 1 for the entire battle. When both Fury Rune and Alert Rune are equipped, both Berserk and Awakened remain active simultaneously with a purple aura glow."
        );

        EnableMedicineRuneDragonIncense = _config.Bind(
            "06 Battle & Combat",
            "EnableMedicineRuneDragonIncense",
            true,
            "Allows the Medicine Rune in Suikoden 2 to automatically trigger an equipped Dragon Incense / Dragon Censer (prioritized over Mega Medicine and Medicine) without consuming it."
        );

        EnhanceFemaleCombatants = _config.Bind(
            "06 Battle & Combat",
            "EnhanceFemaleCombatants",
            true,
            "Suikoden 2: brings Nanami's POW/HP growth on par with Riou, gives all female combatants (including Mikumiku and Rulodia) +1 HP growth type and at least average (type 4) DEF growth, and self-corrects already-recruited women on existing saves (raises stats/max HP below the new curve's expected values for their level, never lowers)."
        );

        EnhanceLowTierStatGrowth = _config.Bind(
            "06 Battle & Combat",
            "EnhanceLowTierStatGrowth",
            true,
            "Improves stat and HP growth curves for Suikoden 2's 10 weakest combat characters (Chuchara, Tuta, Mukumuku, Makumaku, Mikumiku, Mekumeku, Mokumoku, Hai Yo, Hoi, and Gabocha), fixes the vanilla Lv 80+ Type-14 growth index bug, and automatically recalculates and self-heals already-recruited characters on save load."
        );

        UnlockHeroRuneSpells = _config.Bind(
            "06 Battle & Combat",
            "UnlockHeroRuneSpells",
            false,
            "[GameShark Cheat] Unlocks Tir's Soul Eater Lv2-4 spells in Suikoden 1 and Riou's Bright Shield Lv4 spell (Forgiver Sign) in Suikoden 2 without requiring story progression flags. Respects natural MP and does not modify save files. Off by default."
        );

        EnableS1SaturnItems = _config.Bind(
            "04 Game : Suikoden 1",
            "EnableS1SaturnItems",
            true,
            "Restores the Sega Saturn-exclusive Silver Armor (DEF +70, +20 HP/turn in battle, sold at Toran Castle Armor Shop) and Darkness Rune (with Stealer of Souls Lv2 HP-drain spell, sold at Jeane's Rune Store) at their authentic 170,000 Potch price."
        );

        EnableS1Colosseum = _config.Bind(
            "04 Game : Suikoden 1",
            "EnableS1Colosseum",
            true,
            "Restores the Sega Saturn-exclusive Eikei's Colosseum / Battle Arena in Toran Castle HQ (speak to Eikei once recruited). Authentic 5,000 Potch entry, solo 1-on-1 gauntlet across Ranks 1-6 (25 fights), Rank 6 story gate, and original Saturn prize tables including Darkness Rune and Silver Armor."
        );

        EnableS1SaturnCat = _config.Bind(
            "04 Game : Suikoden 1",
            "EnableS1SaturnCat",
            true,
            "Restores the Sega Saturn-exclusive pet cat feature: adopt the hidden kitten in Kouan or Great Forest Village (once Toran Castle is acquired), then raise and interact with it (Pet/Feed/Play/Status) inside Toran Castle HQ."
        );

        S1ColosseumUnifiedArena = _config.Bind(
            "04 Game : Suikoden 1",
            "S1ColosseumUnifiedArena",
            true,
            "When true (default), all 25 Colosseum battles use a unified 3D stone castle arena (battle020) overlaid with an HD remaster of the original Sega Saturn Colosseum floor (stone border + hexagram ring). When false, each opponent uses its native Suikoden I dungeon/field battle map."
        );

        EnableKyaroDebugRunes = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableKyaroDebugRunes",
            false,
            "[Joke Patch] Restores the unused Kyaro Town (va12) developer debug overlay (Overlay_A12_Debug), allowing Object [19] to trigger Event [19] and grant Bright Shield & Black Sword rune orbs. Off by default."
        );

        // Archived in forlater/WarBattleReplay
        // EnableWarReplaySidequest = _config.Bind(
        //     "05 Game : Suikoden 2",
        //     "EnableWarReplaySidequest",
        //     true,
        //     "Adds a War Battle Replay / Tactical Simulation option when speaking to Klaus in Dunan Castle's War Room. Safely snapshots and restores all characters, story flags, and unit formations."
        // );
        //
        // UnlockAllWarReplays = _config.Bind(
        //     "05 Game : Suikoden 2",
        //     "UnlockAllWarReplays",
        //     false,
        //     "When true, makes all 16 War Battles selectable in Klaus's War Replay menu regardless of story progress (Note: War 14 is an instant-end cutscene battle)."
        // );

        // Performance section - all performance related settings
        EnableTextureManifestCache = _config.Bind(
            "Performance",
            "EnableTextureManifestCache",
            false,
            "Enable texture manifest caching for faster startup. Caches the texture index to skip re-scanning the Textures folder on every launch. Disable if you're actively adding/removing textures and want changes detected immediately."
        );

        EnableMemoryCaching = _config.Bind(
            "Performance",
            "EnableMemoryCaching",
            true,
            "Enable intelligent texture memory caching. Automatically clears textures from memory when transitioning between areas to free up RAM. Textures are rebuilt when you enter new scenes. Keeps persistent UI textures in memory. Recommended for performance optimization on lower-end systems. Never turn this off"
        );

        ResolutionScale = _config.Bind(
            "Performance",
            "ResolutionScale",
            1.0f,
            new ConfigDescription(
                "World render scale multiplier (0.5 to 2.0). Scales world camera rendering independently while keeping UI at 100% native resolution. 1.0 = off / native, 0.5 = half world resolution for performance, 1.5-2.0 = world supersampling for quality.",
                new AcceptableValueRange<float>(0.5f, 2.0f)
            )
        );

        ShowMouseCursor = _config.Bind(
            "Utility",
            "ShowMouseCursor",
            false,
            "Show mouse cursor when hovering over the game window. Useful for debugging with Unity Explorer or accessing overlays."
        );

        EnableBorderlessWindow = _config.Bind(
            "Utility",
            "EnableBorderlessWindow",
            false,
            "Enable borderless floating window mode. Strips title bars and borders while remaining in windowed mode, allowing arbitrary or lower resolutions in compact borderless windows."
        );

        // Diagnostics section - all logging and debugging settings
        DetailedLogs = _config.Bind(
            "zz - Diagnostics",
            "DetailedLogs",
            false,
            "Enable verbose diagnostic logging across PKCore patches (textures, battle positions, Guardian Deity, caching, etc.). Disable for clean default output."
        );

        LogReplaceableTextures = _config.Bind(
            "zz - Diagnostics",
            "LogReplaceableTextures",
            false,
            "Log all replaceable texture names discovered during gameplay. Useful for identifying texture names to create custom replacements. Independent of DetailedLogs setting."
        );

        LogTextIDs = _config.Bind(
            "zz - Diagnostics",
            "LogTextIDs",
            false,
            "Log all text ID lookups to the console. Enable this to find the ID of dialog lines you want to replace. WARNING: Creates a lot of log output."
        );

        DumpAllLanguageTexts = _config.Bind(
            "zz - Diagnostics",
            "DumpAllLanguageTexts",
            false,
            "One-shot full text dumper: on next launch, exports all text tables for all built-in languages across S1, S2, and Shared into PKCore/Languages/dump/{s1,s2,shared}/<lang>/. Automatically resets to false when complete."
        );

        // ========================================
        // EXPERIMENTAL FEATURES
        // ========================================
        // These features are work-in-progress and may not function correctly.
        // Enable at your own risk for testing purposes.

        EnableDebugMenu2 = _config.Bind(
            "zz - Experimental",
            "EnableDebugMenu2",
            false,
            "[EXPERIMENTAL] Enable the DebugMenu2 object which is normally disabled in the game. This may provide access to developer debug features."
        );

        EnableS1WarDebugBootMenu = _config.Bind(
            "zz - Experimental",
            "EnableS1WarDebugBootMenu",
            false,
            "[EXPERIMENTAL] Restores access to Suikoden I's unused WarDebugBootMenu (9-battle launcher with live HD/Classic toggle). Press F9 in Suikoden I to toggle."
        );

        EnableLiveMiniMap = _config.Bind(
            "zz - Experimental",
            "EnableLiveMiniMap",
            true,
            "[EXPERIMENTAL] Enable the live circular corner minimap in towns and dungeons (both Suikoden I & II). When enabled, pressing Square toggles the live minimap on/off instead of opening the large static map."
        );

        ShowLiveMiniMap = _config.Bind(
            "zz - Experimental",
            "ShowLiveMiniMap",
            true,
            "[EXPERIMENTAL] Controls whether the live corner minimap is currently shown or hidden. Automatically updated when you press Square in-game."
        );

        // ========================================
        // HIDDEN SETTINGS (Internal Use Only)
        // ========================================
        // These settings are NOT written to the config file and are hardcoded to false
        // If you need to enable them for development, replace these with _config.Bind() calls
        EnableSoundRedirect = new HiddenConfigEntry<bool>(true);
        EnableDialogOverrides = new HiddenConfigEntry<bool>(true);
        SpriteMipmapBias = new HiddenConfigEntry<float>(-0.5f);
        EnableCustomTextures = new HiddenConfigEntry<bool>(true);
        EnableTavernDiagnostics = new HiddenConfigEntry<bool>(false);
        LogBattleUnitWindow = new HiddenConfigEntry<bool>(false);

    }
}
