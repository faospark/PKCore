# PKCore Configuration Guide

This document outlines all available configuration options for PKCore located in `BepInEx/config/faospark.pkcore.cfg`.

---

## [01 Project Kyaro Sprites]

**Enhanced Sprite & Visual Settings**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **EnableProjectKyaroSprites** | `bool` | `true` | Enable Project Kyaro HD sprite textures from `PKS1` and `PKS2` folders. Set to `false` to use original pixel-based sprites. |
| **DisableSpritePostProcessing** | `bool` | `true` | Prevent post-processing (bloom, vignette, depth of field, etc.) from affecting sprites, eliminating white outlines on edges and exposed sprite seams. |
| **SpriteFilteringEnabled** | `bool` | `true` | Enable texture filtering for sprites (Bilinear + 2x Anisotropic). Set to `false` to retain the original pixelated look. |
| **SMAAQuality** | `string` | `Low` | Anti-aliasing quality for sprites (`Off`, `Low`, `Medium`, `High`). `Low` is recommended. Does not affect game UI. |

---

## [02 User Interface]

**UI & Presentation Customization**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **ControllerPromptType** | `string` | `PlayStation` | Controller type to display for button prompts:<br>• `PlayStation`, `PlayStation4`, `DS4`, `PS4` (`_01` suffix)<br>• `PlayStation5`, `DualSense`, `PS5` (`_02` suffix)<br>• `Generic`, `PC`, `Keyboard` (`_00` suffix)<br>• `Xbox` (`_03` suffix)<br>• `Switch`, `Nintendo` (`_04` suffix) |
| **LoadLauncherUITextures** | `bool` | `true` | Load custom launcher UI textures based on unused game assets in `Textures/launcher/`. |
| **MinimalUI** | `bool` | `true` | Enable minimal UI texture variants. When `false`, custom textures with `minimal` in their path are skipped. |
| **ClassicSaveWindow** | `bool` | `true` | Restores classic PSX-style Save/Load window layout for a nostalgic presentation in both games. |
| **ShowSaveSlotPartyPortraits** | `bool` | `true` | Displays mini party member portraits next to character levels (`Txt_Lv`) in save/load slots for both Suikoden I and Suikoden II. |
| **DisablePortraitDialogMask** | `bool` | `false` | Disable the `Face_Mask_01` texture overlay on character portraits in dialog windows. Supports custom DDS/PNG masks. |
| **ScaleDownDialogBox** | `bool` | `true` | Compact dialog box (`80%` size with adjusted positioning for improved scene visibility). |
| **ScaledDownMenu** | `string` / `bool` | `true` | Scaled-down main pause/status menu (`80%` size with adjusted positioning). |
| **PSPLauncher** | `bool` | `false` | Enable the PSP-inspired launcher interface. |
| **EnhancedGallery** | `bool` | `true` | Replaces Movies, Events, and Sounds gallery backgrounds with custom textures inspired by the PSP release. |

---

## [03 General]

**General Game & Aesthetic Settings**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **SavePointColor** | `string` | `default` | Save point crystal orb color. Options: `black`, `blue`, `cyan`, `green`, `navy`, `pink`, `purple`, `red`, `white`, `yellow`, `default`, `random`. (`random` chooses a new color on room entry). |
| **DisableSavePointGlow** | `bool` | `true` | Disable the washed-out white glow effect on save point orbs to preserve rich crystal colors. |
| **DisableWorldMapClouds** | `bool` | `true` | Disable cloud overlay effects on the world map for Suikoden 1 and 2. |
| **DisableWorldMapSunrays** | `bool` | `true` | Disable sunray glow effects on the world map for Suikoden 1 and 2. |
| **BetterLauncherBGM** | `bool` | `true` | Enable Better Launcher BGM mod. Loads replacement audio from `PKCore/00-Mods/Better-Launcher-BGM-Mod/Sound/` to replace the ambient launcher music with Suikoden 2's adventure start theme. |

---

## [04 Game : Suikoden 1]

**Suikoden 1 Specific Options**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **S1ScaledDownWorldMap** | `bool` | `true` | Scale down Suikoden 1 world map UI to `80%` with adjusted positioning for better screen visibility. |
| **TirRunTexture** | `string` | `default` | Texture variant for Tir's running animation (`default`, `alt`, `pixel`). Works with Project Kyaro Sprites on or off. |

---

## [05 Game : Suikoden 2]

**Suikoden 2 Specific Options**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **EnablePortraitSystem** | `bool` | `true` | Enable custom NPC portrait injection. Supports both Suikoden I and II. Supports PNG and DDS (BC1/BC3/BC7) in `Textures/GSD1/NPCPortraits/` and `Textures/GSD2/NPCPortraits/`. |
| **MercFortFence** | `string` | `default` | Mercenary Fortress fence texture variant (`default`, `bamboo`, etc., looks for suffix `_<value>`). |
| **ColoredIntroAndFlashbacks** | `bool` | `true` | Restores full color to Suikoden 2 intro and flashback scenes by disabling grayscale post-processing effects. |
| **EnableWarAbilityMod** | `bool` | `true` | Enable tactical war battle ability customization via `PKCore/Config/S2WarAbilities.json`. |
| **EnableKyaroDebugRunes** | `bool` | `false` | `[Joke Patch]` Restores the unused Kyaro Town (`va12`) developer debug overlay (`Overlay_A12_Debug`) granting Bright Shield & Dark Sword orbs. Off by default. |

---

## [06 Battle & Combat]

**Battle HUD, QoL & Balance Settings** *(See [battle_and_combat_patches.md](battle_and_combat_patches.md) for full details)*

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **ShowBattleMaxHP** | `bool` | `true` | Displays both current and maximum HP (e.g. `587/587`) in the battle party status window (S1 & S2). |
| **ShowEnemyLevelInBattle** | `bool` | `true` | Displays enemy level in the battle target selection window (S1 & S2). |
| **ShowEnemyHpInBattle** | `bool` | `true` | Displays enemy current and maximum HP on a new line in the battle target selection window (S1 & S2). |
| **EnableMemoryAutoBattle** | `bool` | `true` | Remembers each character's last manually chosen battle action (Attack vs Rune/Magic) and replays it during Auto-Battle (Omakase) in S2. Falls back to Attack if MP is depleted or silenced. |
| **EnableSmartHealing** | `bool` | `true` | Master toggle for after-battle automatic party recovery in S2 (Sacrificial Jizo → Antitoxin → Medicine / Mega Medicine / Healing Wind scrolls). |
| **EnableBattlePositionAdjustments** | `bool` | `true` | Adjust 6-character party formation positions in S2 battles so back-row characters do not visually block front-row characters. |
| **S2BattlePositionPreset** | `string` | `wide` | Battle formation spacing preset for S2: `default`, `wide` (Recommended), or `widest`. |
| **EnableBattleCameraZoom** | `bool` | `true` | Zoom out the battle camera in S1 & S2 for a wider field of view during combat. |
| **S1BattleCameraFovPercent** | `float` | `125` | S1 battle camera zoom-out percentage (`100` = vanilla `-1100.0` distance). |
| **S2BattleCameraFovPercent** | `float` | `125` | S2 battle camera zoom-out percentage (`100` = vanilla `15.0` FOV). |
| **RemoveCommandRuneUseLimit** | `bool` | `true` | Removes the 1-use-per-battle limit on character command runes in S2 (Meg Trick, Millie Groundhog, Shin Spider Slay, Oulan Angry Dragon). |
| **AlwaysAvailableAngryDragon** | `bool` | `true` | Allow Oulan's Angry Dragon Rune to always be available without requiring initial damage or losing Fury. |
| **RemoveCommandRuneSelfUnbalance** | `bool` | `true` | Removes the self-unbalance penalty on the 8 physical ability command runes in S2 (Swallow, Fire Breath, Mayfly, White Tiger, Blue Drop, Twin Ring, Gozu, Trick), while preserving enemy-inflicted and Unite Unbalance. |
| **EnableCharacterRangeOverrides** | `bool` | `true` | Enable custom character weapon/attack range overrides in S2 (supports live hot-reloading). |
| **S2CharacterRangeOverrides** | `string` | `Kasumi:M, Luc:M, Mazus:M, Viki:M, Gantetsu:M, Badeaux:M, Sierra:M, Freed Y:M, Chuchara:M` | Comma-separated list of character range overrides in `Character:Range` format (`S`, `M`, `L`). |
| **EnhanceBrightShieldRune** | `bool` | `true` | Enhances Riou's Bright Shield Rune (Rank A `+40%` affinity, Great Blessing + Clay Guardian, Shining Light `2x` base + `2x` recruits, Battle Oath 50% Awakened). |
| **EnableMedicineRuneDragonIncense** | `bool` | `true` | Allows the Medicine Rune in S2 to automatically trigger an equipped Dragon Incense / Dragon Censer without consuming it. |
| **EnhanceFemaleCombatants** | `bool` | `true` | Rebalances S2 female combatant HP/DEF growth and brings Nanami's POW/HP growth on par with Riou (with save self-correction). |
| **EnhanceLowTierStatGrowth** | `bool` | `true` | Rebalances S2's 10 weakest combat characters, fixes Chuchara's Lv 80+ Type-14 bug, and self-heals existing saves. |
| **UnlockHeroRuneSpells** | `bool` | `false` | `[GameShark Cheat]` Unlocks S1 Soul Eater Lv2–4 and S2 Bright Shield Lv4 without story flags or save edits. Off by default. |

---

## [Performance]

**Optimization & Engine Settings**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **EnableTextureManifestCache** | `bool` | `false` | Caches the texture index in `PKCore/Cache/texture_manifest.xml` to skip re-scanning folders on startup. Disable when adding/modifying textures. |
| **EnableMemoryCaching** | `bool` | `true` | Intelligent texture memory management. Clears non-persistent textures during scene transitions to free RAM while keeping persistent UI in memory. **Recommended: Keep Enabled.** |
| **ResolutionScale** | `float` | `1.0` | Resolution multiplier (`0.5` to `2.0`). `1.0` = off / native, `0.5` = half resolution for performance, `1.5`–`2.0` = super-sampling. |

---

## [Utility]

**Window & Developer Tools**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **ShowMouseCursor** | `bool` | `false` | Show mouse cursor over the game window. Useful for UnityExplorer or debugging overlays. |

> **Note:** Borderless window mode has been removed in favor of Unity's native `-popupwindow` launch parameter (set in Steam Launch Options).

---

## [zz - Diagnostics]

**Logging & Data Dumps**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **DetailedLogs** | `bool` | `false` | Enable verbose diagnostic logging across PKCore patches (textures, battle positions, Guardian Deity, caching, etc.). |
| **LogReplaceableTextures** | `bool` | `false` | Log every discovered replaceable texture name at runtime. Useful for identifying texture filenames for custom replacements. |
| **LogTextIDs** | `bool` | `false` | Log dialogue message IDs to console. Useful for identifying IDs for `DialogOverrides.json` and `SpeakerOverrides.json`. (Verbose!) |
| **DumpAllLanguageTexts** | `bool` | `false` | One-shot full text dumper: on next launch, exports all text tables for all built-in languages across S1, S2, and Shared into `PKCore/Languages/dump/{s1,s2,shared}/<lang>/`. Automatically resets to `false` when complete. |

---

## [zz - Experimental]

**Work In Progress**

| Setting | Type | Default | Description |
| :--- | :---: | :---: | :--- |
| **EnableDebugMenu2** | `bool` | `false` | [EXPERIMENTAL] Enable the hidden internal `DebugMenu2` developer menu object. |
