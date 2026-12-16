using BepInEx.Configuration;

namespace PKCore;

public enum CookOffCooldownMode
{
    Off,
    Instant,
    MenuBoard
}

public sealed class ModConfiguration
{
    private ConfigFile _config;

    // Sprite Filtering Settings
    public ConfigEntry<bool> SpriteFilteringEnabled { get; private set; }

    // Display Settings
    public ConfigEntry<float> ResolutionScale { get; private set; }

    // Visual Settings
    public ConfigEntry<bool> DisableSpritePostProcessing { get; private set; }
    public ConfigEntry<bool> DisablePortraitDialogMask { get; private set; }

    // Display Settings
    public ConfigEntry<bool> EnableBorderlessWindow { get; private set; }
    public ConfigEntry<bool> ShowMouseCursor { get; private set; }

    // Custom Texture Settings
    public HiddenConfigEntry<bool> EnableCustomTextures { get; private set; }
    public ConfigEntry<bool> DetailedLogs { get; private set; }
    public ConfigEntry<bool> LoadLauncherUITextures { get; private set; }
    public ConfigEntry<bool> EnableProjectKyaroSprites { get; private set; }
    public ConfigEntry<bool> MinimalUI { get; private set; }

    // NPC Portrait & Asset Settings
    public ConfigEntry<bool> LogTextIDs { get; private set; }
    public ConfigEntry<bool> DumpTextDatabase { get; private set; }
    public ConfigEntry<bool> DumpJsonAssets { get; private set; }
    public ConfigEntry<bool> EnableJsonOverrides { get; private set; }
    public ConfigEntry<bool> EnablePortraitSystem { get; private set; }

    // Save Point Settings
    public ConfigEntry<string> SavePointColor { get; private set; }
    public ConfigEntry<string> TirRunTexture { get; private set; }
    public ConfigEntry<bool> DisableSavePointGlow { get; private set; }

    // Suikoden 2 Classic UI Settings
    public ConfigEntry<bool> ClassicSaveWindow { get; private set; }
    public ConfigEntry<bool> ClassicDefaultWindow { get; private set; }
    public ConfigEntry<bool> ShowSaveSlotPartyPortraits { get; private set; }
    public ConfigEntry<bool> ShowSaveSlotScreenshots { get; private set; }
    public ConfigEntry<bool> ShowStatsMenuUniteInfo { get; private set; }
    public ConfigEntry<string> MercFortFence { get; private set; }
    public ConfigEntry<bool> ColoredIntroAndFlashbacks { get; private set; }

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
    public ConfigEntry<bool> EnableS2CustomObjectInsertion { get; private set; }
    public ConfigEntry<bool> EnableS1NewGamePlus { get; private set; }
    public ConfigEntry<int> S1NewGamePlusSourceSlot { get; private set; }
    public ConfigEntry<bool> EnableS2NewGamePlus { get; private set; }
    public ConfigEntry<int> S2NewGamePlusSourceSlot { get; private set; }

    // Battle HUD, QoL & Balance (reabsorbed from PKBattlePatch)
    public ConfigEntry<bool> ShowBattleMaxHP { get; private set; }
    public ConfigEntry<bool> ShowEnemyLevelInBattle { get; private set; }
    public ConfigEntry<bool> ShowEnemyHpInBattle { get; private set; }
    public ConfigEntry<bool> EnableMemoryAutoBattle { get; private set; }
    public ConfigEntry<bool> EnableSmartHealing { get; private set; }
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
    public ConfigEntry<bool> EnableMedicineRuneDragonIncense { get; private set; }
    public ConfigEntry<bool> EnhanceLowTierStatGrowth { get; private set; }
    public ConfigEntry<bool> EnhanceFemaleCombatants { get; private set; }
    public ConfigEntry<bool> UnlockHeroRuneSpells { get; private set; }
    public ConfigEntry<bool> EnableKyaroDebugRunes { get; private set; }

    // Suikoden 2 War Battle Replay Sidequest (Archived in forlater/WarBattleReplay)
    // public ConfigEntry<bool> EnableWarReplaySidequest { get; private set; }
    // public ConfigEntry<bool> UnlockAllWarReplays { get; private set; }


    // World Map Settings
    public ConfigEntry<bool> DisableWorldMapClouds { get; private set; }
    public ConfigEntry<bool> DisableWorldMapSunrays { get; private set; }
    public ConfigEntry<bool> DisableLUT { get; private set; }

    // Suikoden 1 UI Settings
    public ConfigEntry<bool> S1ScaledDownWorldMap { get; private set; }

    // UI Settings
    public ConfigEntry<bool> ScaleDownDialogBox { get; private set; }
    public ConfigEntry<string> ScaledDownMenu { get; private set; }
    public ConfigEntry<string> SMAAQuality { get; private set; }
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
    public ConfigEntry<bool> EnableTavernDiagnostics { get; private set; }
    public ConfigEntry<bool> LogBattlePositions { get; private set; }
    public ConfigEntry<bool> LogBattleUnitWindow { get; private set; }
    public ConfigEntry<bool> EnableGuardianDeityDiagnostics { get; private set; }


    public ModConfiguration(ConfigFile config)
    {
        _config = config;
    }

    public void Init()
    {


        EnableProjectKyaroSprites = _config.Bind(
            "01 Project Kyaro Sprites",
            "EnableProjectKyaroSprites",
            true,
            "Enable Project Kyaro sprite textures from PKS1 and PKS2 folders. Set to false to use original Pixel Based Sprites"
        );

        DisableSpritePostProcessing = _config.Bind(
            "01 Project Kyaro Sprites",
            "DisableSpritePostProcessing",
            true,
            "Prevent post-processing effects (bloom, vignette, depth of field, etc.) from affecting sprites and Prevents white outlines on edges and exposing sprite seams"
        );

        SpriteFilteringEnabled = _config.Bind(
            "01 Project Kyaro Sprites",
            "SpriteFilteringEnabled",
            true,
            "Enable texture filtering for sprites. false = to retain the Point Filtering, true = Enabled (Bilinear + 2x Aniso). Turn this off if you want to retain the original pixelated look of the game"
        );

        SMAAQuality = _config.Bind(
            "01 Project Kyaro Sprites",
            "SMAAQuality",
            "Low",
            "SMAA anti-aliasing quality for sprites. Options: Off, Low, Medium, High. NOTE: 'Low' is recommended. While this mod can be techincally under general. this feature is best used the project Kyaro sprites options. this also wont effect the game UI"
        );


        LoadLauncherUITextures = _config.Bind(
            "02 User Interface",
            "LoadLauncherUITextures",
            true,
            "Load custom textures from Textures/launcher folder. Set to false to use original launcher UI. This is based of the unused assets from the game files"
        );

        MinimalUI = _config.Bind(
            "02 User Interface",
            "MinimalUI",
            true,
            "Enable minimal UI texture variants. When false, any custom texture whose path contains 'minimal' will be skipped."
        );

        ClassicSaveWindow = _config.Bind(
            "02 User Interface",
            "ClassicSaveWindow",
            true,
            "Mimics the feel of the PSX version of Save/Load window for Both Games giving the save/load window a more nostalgic feel instead of the very generic looking window"
        );

        ClassicDefaultWindow = _config.Bind(
            "02 User Interface",
            "ClassicDefaultWindow",
            true,
            "Restores each game's classic PS1 default window set non-destructively (Suikoden I: gold/green frame + dark green background; Suikoden II: wooden rounded frame). Does not modify save data."
        );


        ShowSaveSlotPartyPortraits = _config.Bind(
            "02 User Interface",
            "ShowSaveSlotPartyPortraits",
            true,
            "Displays mini party member portraits next to save slots in the Save/Load window for Suikoden II."
        );

        ShowSaveSlotScreenshots = _config.Bind(
            "02 User Interface",
            "ShowSaveSlotScreenshots",
            true,
            "Displays Suikoden II Templeton World Map area thumbnails inside each save slot in the Save/Load window based on the save's location."
        );

        ShowStatsMenuUniteInfo = _config.Bind(
            "02 User Interface",
            "ShowStatsMenuUniteInfo",
            true,
            "Displays a native-styled Unite panel below the party list on the Stats menu (Suikoden I & II) listing the selected character's Unite attacks and combatants using built-in game text."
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

        ScaledDownMenu = _config.Bind(
            "02 User Interface",
            "ScaledDownMenu",
            "true",
            "Main menu layout preset. false = Normal , true: scaled down 80% with adjusted position)."
        );

        PSPLauncher = _config.Bind(
            "02 User Interface",
            "PSPLauncher",
            false,
            "Enable the PSP inspired Launcher. Off by default."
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
            "Save point orb color. Options: black, blue, cyan, green, navy, pink, purple, red, white, yellow, default, random. 'random' picks a new color each room/scene entry.Note some Save Points are hardcoded by the game and will not change."
        );

        DisableSavePointGlow = _config.Bind(
            "03 General",
            "DisableSavePointGlow",
            true,
            "Disable the glow effect on save point orbs as it can actualy wash out the color of the orb. Set to false to keep the original glow."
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
            "Texture variant for Tir running animation. Options: default, alt, pixel. 'alt' is for Smooth Sprite variant and looks for '..._alt.png'. 'pixel' is for Pixel Sprite variant and looks for '..._pixel.png'. Now supports with Project Kyaro Sprites off"
        );

        EnableS1NewGamePlus = _config.Bind(
            "04 Game : Suikoden 1",
            "EnableS1NewGamePlus",
            true,
            "Enables New Game+ on the Suikoden 1 Title Screen whenever a cleared Suikoden 1 save exists. Selecting New Game+ opens the save slot picker to carry over Potch, Storage items, and Character levels/stats/weapon levels/runes/gear (excluding the story-granted Soul Eater Rune)."
        );

        S1NewGamePlusSourceSlot = _config.Bind(
            "04 Game : Suikoden 1",
            "S1NewGamePlusSourceSlot",
            -1,
            "Save slot number to import for Suikoden 1 New Game+ (e.g. 0 = Data0). Set to -1 to automatically use the most recently modified Suikoden 1 save."
        );

        EnableS1CustomObjectInsertion = _config.Bind(
            "04 Game : Suikoden 1",
            "EnableS1CustomObjectInsertion",
            false,
            "Enables Suikoden 1 custom graphical object insertion from PKCore/Config/S1CustomObjectTexture.json."
        );

        EnableS1ApplePartySwitch = _config.Bind(
            "04 Game : Suikoden 1",
            "EnableS1ApplePartySwitch",
            true,
            "Allows Apple in Toran Castle HQ to open the native party-switching menu after her dialogue finishes (in addition to Mathiu and Sanchez)."
        );

        // Game Specific
        EnablePortraitSystem = _config.Bind(
            "05 Game : Suikoden 2",
            "EnablePortraitSystem",
            true,
            "Enable custom NPC portrait injection. Place PNG files in PKCore/Textures/NPCPortraits/ named after the NPC (e.g., Ace.png, Yuri.png). Use GSD1/ or GSD2/ subfolders for game-specific portraits. Case-insensitive. Supports both Suikoden I and II."
        );

        MercFortFence = _config.Bind(
            "05 Game : Suikoden 2",
            "MercFortFence",
            "default",
            "Mercenary Fortress Fence texture variant. Enter any suffix (e.g. 'bamboo', 'green', 'custom'). Looks for suffix '_<value>'."
        );

        ColoredIntroAndFlashbacks = _config.Bind(
            "05 Game : Suikoden 2",
            "ColoredIntroAndFlashbacks",
            true,
            "Enable colored intro and flashback sequences for Suikoden 2. When enabled, disables the CustomPostEffect component to restore color to these scenes."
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
            false,
            "Enables Suikoden 2 custom graphical object insertion from PKCore/Config/S2CustomObjectTexture.json (falls back to CustomObjectTexture.json)."
        );

        // 06 Battle & Combat (HUD, QoL & Balance)
        ShowBattleMaxHP = _config.Bind(
            "06 Battle & Combat",
            "ShowBattleMaxHP",
            true,
            "Displays both current and maximum HP (e.g. 587/587) in the battle party window for Suikoden 1 & 2."
        );

        ShowEnemyLevelInBattle = _config.Bind(
            "06 Battle & Combat",
            "ShowEnemyLevelInBattle",
            true,
            "Displays enemy level in battle target selection window for Suikoden 1 & 2 (e.g. 'Bonapart Lv.25')."
        );

        ShowEnemyHpInBattle = _config.Bind(
            "06 Battle & Combat",
            "ShowEnemyHpInBattle",
            true,
            "Displays enemy current and maximum HP on a new line in the battle target selection window for Suikoden 1 & 2 (e.g. 'HP 120/120')."
        );

        EnableMemoryAutoBattle = _config.Bind(
            "06 Battle & Combat",
            "EnableMemoryAutoBattle",
            true,
            "Remember the last manually chosen action (Attack vs Rune/Magic) and replay it during Auto-Battle (Omakase). Persists across battles. Falls back to Attack if MP is depleted or character is silenced."
        );

        EnableSmartHealing = _config.Bind(
            "06 Battle & Combat",
            "EnableSmartHealing",
            true,
            "Master toggle for after-battle automatic party recovery. Automatically revives fallen allies with Sacrificial Jizo, cures Poison with Antitoxin, and heals wounds using Medicine, Mega Medicine, and Healing Wind scrolls."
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

        EnableS2NewGamePlus = _config.Bind(
            "05 Game : Suikoden 2",
            "EnableS2NewGamePlus",
            true,
            "Enables New Game+ on the Suikoden 2 Title Screen whenever a cleared Suikoden 2 save exists. Selecting New Game+ opens the save slot picker to carry over Potch, Warehouse items, Character levels/stats/weapon levels/runes/gear (excluding the story-granted Bright Shield Rune), and unlocked Recipes (detached from story events)."
        );

        S2NewGamePlusSourceSlot = _config.Bind(
            "05 Game : Suikoden 2",
            "S2NewGamePlusSourceSlot",
            -1,
            "Save slot number to import for Suikoden 2 New Game+ (e.g. 0 = Data0, 173 = Data173). Set to -1 to automatically use the most recently modified Suikoden 2 save."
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
            "Utilty",
            "ShowMouseCursor",
            false,
            "Show mouse cursor when hovering over the game window. Useful for debugging with Unity Explorer or accessing overlays."
        );

        EnableBorderlessWindow = _config.Bind(
            "Utilty",
            "EnableBorderlessWindow",
            false,
            "Enable borderless floating window mode. Strips title bars and borders while remaining in windowed mode, allowing arbitrary or lower resolutions in compact borderless windows."
        );

        // Diagnostics section - all logging and debugging settings
        LogTextIDs = _config.Bind(
            "zz - Diagnostics",
            "LogTextIDs",
            false,
            "Log all text ID lookups to the console. Enable this to find the ID of dialog lines you want to replace. WARNING: Creates a lot of log output."
        );

        DumpTextDatabase = _config.Bind(
            "zz - Diagnostics",
            "DumpTextDatabase",
            false,
            "Accumulate all text IDs and content seen at runtime and save them to PKCore/Debug/TextDB_GSD1.json and TextDB_GSD2.json. Files are additive across sessions and use the same format as DialogOverrides.json."
        );

        DumpJsonAssets = _config.Bind(
            "zz - Diagnostics",
            "DumpJsonAssets",
            true,
            "Dump all loaded AssetBundle TextAsset and JSON files (e.g. vd01.json, event data, map data) to PKCore/Debug/JsonDumps/ when loaded by the game."
        );

        EnableJsonOverrides = _config.Bind(
            "zz - Diagnostics",
            "EnableJsonOverrides",
            true,
            "Enable loading custom JSON asset overrides from PKCore/JsonOverrides/. Allows custom JSON files to replace game AssetBundle TextAssets."
        );

        DetailedLogs = _config.Bind(
            "zz - Diagnostics",
            "DetailedLogs",
            false,
            "Enable detailed texture logging (replacement confirmations and full texture list on startup). Disable for silent operation (only errors will be logged)."
        );

        LogReplaceableTextures = _config.Bind(
            "zz - Diagnostics",
            "LogReplaceableTextures",
            false,
            "Log all replaceable texture names discovered during gameplay. Useful for identifying texture names to create custom replacements. Independent of DetailedLogs setting."
        );

        EnableTavernDiagnostics = _config.Bind(
            "zz - Diagnostics",
            "EnableTavernDiagnostics",
            false,
            "Enable forensic diagnostic logging for Dunan Castle Tavern (vk08) event flags, flag checks, dialogue, and party-change triggers."
        );

        LogBattlePositions = _config.Bind(
            "zz - Diagnostics",
            "LogBattlePositions",
            false,
            "Log party member coordinates and battle position adjustments to the console on battle start. Useful for diagnosing formation spacing."
        );

        LogBattleUnitWindow = _config.Bind(
            "zz - Diagnostics",
            "LogBattleUnitWindow",
            false,
            "Log the battle party window layout (HP/MP text elements, max HP visibility, slot hierarchy) once per slot per battle. Works for both games."
        );

        EnableGuardianDeityDiagnostics = _config.Bind(
            "zz - Diagnostics",
            "EnableGuardianDeityDiagnostics",
            false,
            "Enable detailed diagnostics logging for Guardian Deity state transitions and event triggers."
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

    }
}
