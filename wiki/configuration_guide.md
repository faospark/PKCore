# PKCore Configuration Guide

This document outlines all user-facing configuration options for PKCore located in `BepInEx/config/faospark.pkcore.cfg`.

> Most visual, UI, battle, and S1/S2 gameplay options can also be toggled live inside the game's **Settings** menu (`InGameSettingsUiPatch`) or **Title Screen Settings 2** (`LauncherSettings2UiPatch`) without restarting.

---

## [01 Project Kyaro Sprites]

**Unified Sprite Rendering Mode**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **SpriteMode** | `enum` | `Smooth` | Unified live-switchable sprite rendering mode (`Smooth` / `Pixel`).<br>• `Smooth`: Project Kyaro HD sprites + Bilinear/2x Aniso filtering + SMAA (`Low`) + sprite post-processing disabled.<br>• `Pixel`: Original pixel sprites + Point filtering + SMAA `Off` + vanilla sprite post-processing. |

*(Replaces the older separate `EnableProjectKyaroSprites`, `DisableSpritePostProcessing`, `SpriteFilteringEnabled`, and `SMAAQuality` keys.)*

---

## [02 User Interface]

**UI, Launcher & Localization Settings**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **BetaLauncher** | `bool` | `false` | Load beta launcher sprites from `PKCore/Textures/BetaLauncher/` (or `00-Mods/Launcher-Mod/results/`). Does not affect PSP Launcher or Gallery textures. |
| **MinimalUI** | `bool` | `true` | Enable minimal UI texture variants. When `false`, custom textures with `minimal` in their path are skipped. |
| **EnableScreenshotHotkey** | `bool` | `false` | Enables taking a native PNG screenshot with the **Numpad `-`** key, saved to `Screenshots/`. |
| **EnhancedSaveWindow** | `bool` | `true` | Enables the enhanced Save/Load window for both Suikoden I & II (classic PSX-style layout, party member mini portraits, star counts, and area thumbnails). *(Consolidates `ClassicSaveWindow` and `ShowSaveSlotPartyPortraits`.)* |
| **ClassicDefaultWindow** | `bool` | `true` | Non-destructively restores each game's classic PS1 default window set (S1: gold/green frame + dark green background; S2: wooden rounded frame) without modifying save data. |
| **ShowStatsMenuUniteInfo** | `bool` | `true` | Displays a native-styled **Unite** panel below the party list on the Stats menu (S1 & S2) listing Unite attacks and partners using built-in game text. |
| **ShowRuneAffinitiesInMenu** | `bool` | `true` | Displays an **Elemental Rune Affinities** panel below the equipped runes box on the Suikoden II Runes menu showing rank letters for all 8 elements. |
| **DisablePortraitDialogMask** | `bool` | `false` | Disable the `Face_Mask_01` texture overlay on character portraits in dialog windows. |
| **ScaleDownDialogBox** | `bool` | `true` | Compact dialog box (`80%` size with adjusted positioning for improved scene visibility). |
| **CustomLanguagePack** | `string` | `""` | Optional custom language pack folder name under `PKCore/Languages/` (e.g. `pt-BR`, `id`, `th`). Leave blank to use the game's built-in launcher language. |
| **ScaledDownMenu** | `string` | `"true"` | Main pause/status menu layout preset (`false` = Normal, `true` = scaled down `80%` with adjusted position). |
| **PSPLauncher** | `bool` | `true` | Enable the PSP-inspired launcher interface. On by default. |
| **EnableNewGamePlus** | `bool` | `true` | Enables New Game+ on the Suikoden I & II Title Screens whenever a cleared save exists, carrying over Potch, storage/warehouse items, and character progression (excluding story-granted hero runes). |
| **EnhancedGallery** | `bool` | `true` | Replaces Movies, Events, and Sounds gallery backgrounds with custom textures inspired by the PSP release. |
| **DisableUITips** | `bool` | `false` | Disable the `UITips` control/button tips overlay during battles in Suikoden I and II (the in-game Manual always keeps its tips). |
| **EnableButtonPrompts** | `bool` | `true` | Enable controller button prompt overrides across the game. |
| **ControllerPromptType** | `string` | `PlayStation` | Controller type for button prompts: `PlayStation` (`_01`), `PlayStation 5` (`_02`), `Xbox` (`_03`), `Switch` (`_04`), `Custom` (`_05`), or `Generic` (`_00`). |

---

## [03 General]

**General Visual, Save Point & Audio Settings**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **SavePointColor** | `string` | `default` | Save point crystal orb color: `black`, `blue`, `cyan`, `green`, `navy`, `pink`, `purple`, `red`, `white`, `yellow`, `default`, `random`, or `continuous`. |
| **SavePointGlow** | `enum` | `Enhanced` | Save point orb glow mode (`Off`, `Vanilla`, `Enhanced`). `Enhanced` renders a pulsing radial halo aura matched to `SavePointColor`. *(Replaces `DisableSavePointGlow`.)* |
| **DisableWorldMapClouds** | `bool` | `true` | Disable cloud overlay effects on the world map for Suikoden I and II. |
| **DisableWorldMapSunrays** | `bool` | `true` | Disable sunray glow effects on the world map for Suikoden I and II. |
| **DisableLUT** | `bool` | `false` | Disable Unity Post-Processing Color Grading (LUT / tone-mapping) in Suikoden I and II for raw, ungraded colors. |
| **CRTFilter** | `enum` | `Off` | Procedural CRT overlay filter (`Off`, `Subtle`, `Classic`, `Heavy`) with scanlines, subtle RGB aperture grille, and corner vignette. |
| **ProjectKyaroColors** | `bool` | `false` | Applies the Project Kyaro Colors profile (S-curve contrast `0.650` + saturation `-18.3`) via Unity Post-Processing without overriding per-area LUTs. |
| **EnablePortraitSystem** | `bool` | `true` | Enable custom NPC portrait injection for both Suikoden I & II (`Textures/GSD1/NPCPortraits/`, `Textures/GSD2/NPCPortraits/`, and `Textures/NPCPortraits/`). |
| **BetterLauncherBGM** | `bool` | `true` | Enable Better Launcher BGM mod from `PKCore/00-Mods/Better-Launcher-BGM-Mod/Sound/`. |

---

## [04 Game : Suikoden 1]

**Suikoden I Specific Options**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **S1ScaledDownWorldMap** | `bool` | `true` | Scale down Suikoden I world map UI to `80%` with adjusted positioning. |
| **TirRunTexture** | `string` | `default` | Texture variant for Tir's running animation (`default`, `alt`). Automatically uses `_alt` in Smooth mode and `_pixel` in Pixel mode. |
| **EnableS1CustomObjectInsertion** | `bool` | `true` | Enables Suikoden I custom graphical object insertion from `PKCore/Config/S1CustomObjectTexture.json`. |
| **EnableS1ApplePartySwitch** | `bool` | `true` | Allows Apple in Toran Castle HQ to open the native party-switching menu after her dialogue finishes. |
| **EnableS1ExtraEventViewer** | `bool` | `true` | Adds 8 additional Suikoden I story scenes to the Gallery Event Viewer at slots `#4`–`#11`. |
| **EnableS1AdditionalEventEffects** | `bool` | `true` | Enables enhanced Suikoden I cutscene effects (Gregminster pre-finale banishment VFX and continuous Night Before the Final Battle montage BGM). |

---

## [05 Game : Suikoden 2]

**Suikoden II Visuals, Minigames, Post-Game & Content**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **MercFortFence** | `string` | `default` | Mercenary Fortress fence texture variant (`default`, `bamboo`, etc.; looks for suffix `_<value>`). |
| **ColoredIntro** | `bool` | `true` | Unlocks the native 108-battle Colored Intro for Suikoden II (`event_flag[2] |= 0x80` on `va04`/`va13`). *(Split from `ColoredIntroAndFlashbacks`.)* |
| **ColoredFlashbacks** | `bool` | `true` | Disables sepia and monotone post-processing filters on Suikoden II flashback cutscenes. *(Split from `ColoredIntroAndFlashbacks`.)* |
| **EnableWarAbilityMod** | `bool` | `true` | Enable war battle ability customization via `PKCore/Config/S2WarAbilities.json`. |
| **LoopCookOffMatches** | `bool` | `true` | Automatically restarts cook-off battles from Chef Antonio after defeating the final chef. |
| **ReduceCookOffCooldown** | `enum` | `MenuBoard` | Cook-off cooldown bypass mode (`Off`, `Instant`, `MenuBoard`). |
| **ShowCookOffScoreHelper** | `bool` | `true` | Displays real-time scoring predictions and menu recommendations during cook-off battles. |
| **S2RopeClimbingHoldR1RollSix** | `bool` | `true` | Holding `R1` while throwing or landing the player's die in rope climbing always rolls a 6. |
| **S2RopeClimbingWinnerTakesAll** | `bool` | `true` | Finishing 1st in rope climbing awards 1st, 2nd, and 3rd place prizes in sequence. |
| **EnableIndependentBathUpgrade** | `bool` | `true` | Unlocks Castle Bathhouse remodel tiers (`32` / `63` / `101`, preserving the 21-visit 5th bath) independently of HQ level by counting all recruits including non-Stars. |
| **LoopCliveQuest** | `bool` | `true` | Automatically resets Clive's pursuit quest back to Lakewest upon entering Lakewest after the Sajah finale. |
| **LoopFinalBossGauntlet** | `bool` | `true` | Automatically resets enabled L'Renouille encounters upon entering `vj01` after defeating the final boss. |
| **ResetGauntletOnNextEntry** | `bool` | `false` | One-shot trigger that forces a reset of enabled L'Renouille encounters on next entry (auto-resets to `false`). |
| **ReplayHighlandGuards** | `bool` | `false` | Include Highland Soldier guard ambushes when resetting L'Renouille. |
| **ReplayHanCunningham** | `bool` | `true` | Include the Han Cunningham 1v1 duel (`vj01`) when resetting L'Renouille. |
| **ReplayLucia** | `bool` | `true` | Include the Lucia boss battle (`vj02`) when resetting L'Renouille. |
| **ReplaySeedAndCulgan** | `bool` | `true` | Include the Seed & Culgan boss battle (`vj07`) when resetting L'Renouille. |
| **ReplayBeastRune** | `bool` | `true` | Include the Silver Beast Rune final boss battle (`vj08`) when resetting L'Renouille. |
| **EnableLeonaPostFinalBoss** | `bool` | `true` | Restores Leona and the party-change menu at Dunan Castle Tavern (`vk08`) during post-final-boss free roam. |
| **EnableHaiYoAllSeasonings** | `bool` | `true` | Unlocks all 5 Hai Yo's Kitchen seasonings in memory while using the restaurant. |
| **EnableCastleMinigamesPostFinalBoss** | `bool` | `true` | Restores Dunan Castle minigames during the post-final-boss epilogue. |
| **EnableRepeatStatueRewards** | `bool` | `true` | Re-arms the Guardian Deity blessing reward whenever the statue is rebuilt or altered. |
| **AlwaysKeepStatueAssembled** | `bool` | `true` | Keeps the Guardian Deity statue's assembled 3D model (`parts_no[3] = 1`). |
| **EnableSaveKiba** | `bool` | `true` | Allows General Kiba to survive the Mercenary Fortress battle when all 108 Stars are recruited. |
| **EnableSquirrelSquadEndingCards** | `bool` | `true` | Adds epilogue ending cards for bonus Squirrel Squad members (Makumaku, Mikumiku, Mekumeku, Mokumoku). |
| **EnableS2CustomObjectInsertion** | `bool` | `true` | Enables Suikoden II custom graphical object insertion from `PKCore/Config/S2CustomObjectTexture.json`. |
| **EnableKyaroDebugRunes** | `bool` | `false` | `[Joke Patch]` Restores the unused Kyaro Town (`va12`) developer debug overlay (`Overlay_A12_Debug`). |

---

## [06 Battle & Combat]

**Battle HUD, QoL & Balance Settings** *(See [battle_and_combat_patches.md](../Documentation/battle_and_combat_patches.md) for full details)*

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **ShowBattleMaxHP** | `bool` | `true` | Displays current and maximum HP (e.g. `587/587`) in the battle party status window (S1 & S2). |
| **ShowEnemyLevelInBattle** | `bool` | `true` | Displays enemy level in the battle target selection window (S1 & S2). |
| **ShowEnemyHpInBattle** | `bool` | `true` | Displays enemy current and maximum HP on a new line in the battle target selection window (S1 & S2). |
| **EnableMemoryAutoBattle** | `bool` | `true` | Remembers each character's last manually chosen action (Attack vs Rune/Magic) and replays it during Auto-Battle (Omakase) in **S1 & S2**. |
| **EnableSmartHealing** | `bool` | `true` | Automatic after-battle party recovery in **S1 & S2** (cures Poison and heals wounds without consuming Sacrificial Jizos). |
| **S2LargeEncounterMode** | `enum` | `Normal` | Random encounter formation size in S2: `Normal`, `Increased` (75% chance for 5–6 enemies), or `Highest` (largest available formation). |
| **EnableBattlePositionAdjustments** | `bool` | `true` | Adjusts 6-character party formation positions in S2 battles so back-row characters do not block front-row characters. |
| **S2BattlePositionPreset** | `string` | `wide` | Battle formation spacing preset for S2: `default`, `wide`, or `widest`. |
| **EnableBattleCameraZoom** | `bool` | `true` | Zooms out the battle camera in S1 & S2 for a wider field of view. |
| **S1BattleCameraFovPercent** | `float` | `125` | S1 battle camera zoom-out percentage (`100` = vanilla `-1100.0` distance). |
| **S2BattleCameraFovPercent** | `float` | `125` | S2 battle camera zoom-out percentage (`100` = vanilla `15.0` FOV). |
| **RemoveCommandRuneUseLimit** | `bool` | `true` | Removes the 1-use-per-battle limit on character command runes in S2 (Meg Trick, Millie Groundhog, Shin Spider Slay, Oulan Angry Dragon). |
| **AlwaysAvailableAngryDragon** | `bool` | `true` | Allows Oulan's Angry Dragon Rune to always be available without initial damage or losing Fury. |
| **RemoveCommandRuneSelfUnbalance** | `bool` | `true` | Removes the self-unbalance penalty on the 8 physical ability command runes in S2 while preserving enemy-inflicted and Unite Unbalance. |
| **EnableCharacterRangeOverrides** | `bool` | `true` | Enables custom character weapon/attack range overrides in S2. |
| **S2CharacterRangeOverrides** | `string` | `Kasumi:M, Luc:M, Mazus:M, Viki:M, Gantetsu:M, Badeaux:M, Sierra:M, Freed Y:M, Chuchara:M` | Comma-separated `Character:Range` overrides (`S`, `M`, `L`). |
| **EnhanceBrightShieldRune** | `bool` | `true` | Enhances Riou's Bright Shield Rune (Rank A `+40%` affinity, Great Blessing + Clay Guardian, Shining Light `2x` base + `2x` recruits, Battle Oath 50% Awakened). |
| **EnhanceAlertRune** | `bool` | `true` | Makes the S2 Alert Rune grant permanent Awakened from Turn 1 for the entire battle; stacks with Fury Rune with a purple aura glow. |
| **EnableMedicineRuneDragonIncense** | `bool` | `true` | Allows the Medicine Rune in S2 to auto-trigger equipped Dragon Incense / Dragon Censer without consuming it. |
| **EnhanceFemaleCombatants** | `bool` | `true` | Rebalances S2 female combatant HP/DEF growth and Nanami's POW/HP parity with Riou (with save self-correction). |
| **EnhanceLowTierStatGrowth** | `bool` | `true` | Rebalances S2's 10 weakest combatants, fixes Chuchara's Lv 80+ Type-14 bug, and self-heals existing saves. |
| **UnlockHeroRuneSpells** | `bool` | `false` | `[GameShark Cheat]` Unlocks S1 Soul Eater Lv2–4 and S2 Bright Shield Lv4 without story flags or save edits. |

---

## [Performance]

**Optimization & Engine Settings**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **EnableTextureManifestCache** | `bool` | `false` | Caches the texture index in `PKCore/Cache/texture_manifest.xml` to skip re-scanning folders on startup. |
| **EnableMemoryCaching** | `bool` | `true` | Intelligent texture memory management across scene transitions. **Recommended: Keep Enabled.** |
| **ResolutionScale** | `float` | `1.0` | World camera render scale multiplier (`0.5` to `2.0`) while keeping UI at 100% native resolution (`1.0` = off / native). |

---

## [Utility]

**Window & Developer Tools**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **ShowMouseCursor** | `bool` | `false` | Show mouse cursor over the game window. |
| **EnableBorderlessWindow** | `bool` | `false` | Strips title bars and borders while remaining in windowed mode, allowing arbitrary or lower resolutions in compact borderless windows. |

---

## [zz - Diagnostics]

**Logging & Data Dumps**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **DetailedLogs** | `bool` | `false` | Enable verbose diagnostic logging across PKCore patches. |
| **LogReplaceableTextures** | `bool` | `false` | Log all discovered replaceable texture names at runtime. |
| **LogTextIDs** | `bool` | `false` | Log dialogue message ID lookups to the console (verbose). |
| **DumpAllLanguageTexts** | `bool` | `false` | One-shot full text dumper into `PKCore/Languages/dump/{s1,s2,shared}/<lang>/`. Resets to `false` automatically. |

---

## [zz - Experimental]

**Work In Progress**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **EnableDebugMenu2** | `bool` | `false` | `[EXPERIMENTAL]` Enable the hidden internal `DebugMenu2` developer menu object. |
| **EnableS1WarDebugBootMenu** | `bool` | `false` | `[EXPERIMENTAL]` Restores Suikoden I's unused 9-battle `WarDebugBootMenu` (`F9` to toggle in S1). |
| **EnableLiveMiniMap** | `bool` | `true` | `[EXPERIMENTAL]` Enables the live circular corner minimap in towns and dungeons (S1 & S2). |
| **ShowLiveMiniMap** | `bool` | `true` | `[EXPERIMENTAL]` Persisted visibility state for the live corner minimap (updated when pressing Square in-game). |
