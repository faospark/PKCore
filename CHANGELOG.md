# Changelog

All notable changes to PKCore (formerly PKextended) are documented in this file.

---

## [2026.12.24]

### Added / Changed
- **Elemental Rune Affinities Panel (Suikoden II) (`ShowRuneAffinitiesInMenu`, default `true`) ([S2RuneAffinityPanelPatch.cs](Patches/S2RuneAffinityPanelPatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [InGameSettingsUiPatch.cs](Patches/InGameSettingsUiPatch.cs), [SettingsUiLocalization.cs](Patches/SettingsUiLocalization.cs))**:
  - Displays a native-styled **Rune Affinities** panel below the equipped runes box on the Suikoden II Runes menu showing element icons and rank letters for all 8 elements (Fire, Water, Wind, Earth, Lightning, Resurrection, Darkness, Bright Shield).
- **Screenshot & Project Kyaro Colors Hotkeys (`EnableScreenshotHotkey`, default `true`) ([ScreenshotHotkeyPatch.cs](Patches/ScreenshotHotkeyPatch.cs), [ProjectKyaroColorsPatch.cs](Patches/ProjectKyaroColorsPatch.cs), [ModConfiguration.cs](ModConfiguration.cs))**:
  - Press **Numpad `-`** to save a native PNG screenshot to `Screenshots/`, or **Numpad `*`** to toggle **Project Kyaro Colors** live. Captures the post-processed D3D11 backbuffer directly when Project Kyaro Colors is active.
- **Toast Notification System ([ToastNotification.cs](Patches/ToastNotification.cs))**:
  - Added a lightweight top-right uGUI toast notification helper used for hotkey and status feedback.
- **Built-In Project Kyaro Colors Preset (`ProjectKyaroColors`, off by default) ([ProjectKyaroColorsPatch.cs](Patches/ProjectKyaroColorsPatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs))**:
  - Applies the **Project Kyaro Colors** look (crisper midtone clarity, balanced S-curve contrast, and toned-down vibrance) natively across every screen — **no ReShade install required**. Works independently of the game's per-area LUTs and `DisableLUT`.
  - *Technical*: Native D3D11 `IDXGISwapChain::Present` / `ResizeBuffers` hook (`INativeDetour`) compiling HLSL at runtime via `d3dcompiler_47.dll` (`Clarity.fx` Radius=3/Offset=2/Strength=0.4/Dark=0.4, `Curves.fx` Luma Contrast=0.650, `Vibrance.fx` -0.183).
- **Procedural CRT Filter Overlay (`CRTFilter`: `Off` / `Subtle` / `Classic` / `Heavy`, default `Off`) ([CRTEffectPatch.cs](Patches/CRTEffectPatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs))**:
  - Adds a live-switchable CRT overlay featuring scanlines, a subtle RGB aperture grille, and a corner vignette in four presets (**Off**, **Subtle**, **Classic**, **Heavy**), without interfering with game cameras, post-processing, or UI input.
  - *Technical*: Renders on a top-level `ScreenSpaceOverlay` Canvas with `raycastTarget` disabled, updating automatically on mode change or window resize.
- **Enhanced Gallery Submenu Headers ([PSPGalleryEnhanced.cs](Patches/PSPGalleryEnhanced.cs))**:
  - Gallery submenus (Sounds, Movies/Events, etc.) now display a matching native-styled header in the corner using the game's own window background, frame, and font.
- **UI Tips Re-Activation Fix ([DisableUITipsPatch.cs](Patches/DisableUITipsPatch.cs))**:
  - Ensures UI tips properly reappear when allowed again instead of staying stuck inactive.
- **Alert Rune Enhancement — Fury-Style Awakened + Purple Dual Aura (Suikoden II) (`EnhanceAlertRune`) ([S2AlertRuneEnhancementPatch.cs](Patches/S2AlertRuneEnhancementPatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs))**:
  - Suikoden II's **Alert Rune** (Alertness Orb) now works like the **Fury Rune**: it grants **Awakened** immediately on **Turn 1** (instead of waiting until Turn 4) and keeps it active for the entire battle without expiring.
  - When a character equips **both the Fury Rune and Alert Rune**, both **Berserk** and **Awakened** stay active at the same time, and their pulsing battle aura glows **purple**.
  - *Technical*: Hooks `BattlePlayerCharacter.StatusDataInit`, `BattleManager.StatusFunc01` (preserving `SC_ANGRY` + `ikari_val = 100` alongside `SC_AWAKE`), `BATTLE_CHARA.AuraAnimeDisp`, and `ANIME.anmSetRGB` (converting vanilla cyan `(0, val, val)` to purple `(val, 0, val)` while respecting Invincible/Boost aura priority).
- **Bright Shield Rune Localized Spell Descriptions (Suikoden II) ([S2BrightShieldEnhancementPatch.cs](Patches/S2BrightShieldEnhancementPatch.cs), [CustomLanguagePackPatch.cs](Patches/CustomLanguagePackPatch.cs))**:
  - Updated the in-game **Rune/Status** and **Battle** menu descriptions for **Great Blessing**, **Shining Light**, and **Battle Oath** across all 8 languages (`en`, `ja`, `fr`, `de`, `es`, `it`, `zh-Hant`, `zh-Hans`) so they accurately reflect the enhanced Bright Shield Rune effects. Custom language packs keep priority when they override those IDs.
  - *Technical*: Hooks `TextMasterData.GetSystemText` / `GetSystemTextEx` for IDs `1372`, `1373`, `1374`, `1932`, and `1934`, guarded by `CustomLanguagePackPatch.HasGsd2Override`.
- **Suikoden II HD Magic & Summon Effect Texture Replacement Restored ([S2MagicEffectTexturePatch.cs](Patches/S2MagicEffectTexturePatch.cs))**:
  - **Custom summon and HD magic effect textures are supported again** in Suikoden II — texture packs can once more replace textures and sprites on HD magic and summon effect prefabs (such as `Eff_tex_Summon_*.dds` / `.png`) cleanly as soon as they finish loading, without the stutter or crashes from the old removed `SummonMonitor` hooks. `LogReplaceableTextures` now logs their texture names too.
  - *Technical*: Hooks the parameterless `GSD2::MagicBase._LoadHDEffect_d__39.MoveNext` coroutine postfix (avoiding IL2CPP Harmony trampoline issues with `Nullable<Vector3>`/`Nullable<Quaternion>` on `_CreateEffect`), updating `SpriteRenderer.sprite` and `sharedMaterials` (`mainTexture`, `_MainTex`, `_BaseMap`).
- **Zero-Overhead Portrait & Dialog JSON Hot-Reload ([PortraitSystemPatch.cs](Patches/PortraitSystemPatch.cs), [PortraitVariants.cs](Patches/PortraitVariants.cs))**:
  - Editing dialog, speaker, portrait mapping, variant, or alias JSON files in `PKCore/Config/` or `PKCore/00-Mods/` now hot-reloads live in-game without restarting or adding per-frame polling overhead.
  - *Technical*: Added debounced (200 ms) `FileSystemWatcher` watchers on `Config/*.json` and `00-Mods/**/*.json` with lazy main-thread reload in `CheckHotReload()`, plus `PortraitVariants.ReloadJsonConfigs()` to refresh JSON configs without re-scanning texture directories.
- **Configuration Cleanup ([ModConfiguration.cs](ModConfiguration.cs))**:
  - Moved `EnablePortraitSystem` from `[05 Game : Suikoden 2]` to `[03 General]` (reflecting support for both Suikoden I & II) and fixed the `[Utilty]` section typo to **`[Utility]`** (`ShowMouseCursor`, `EnableBorderlessWindow`).

---

## [2026.12.23]

### Added / Changed
- **Enhanced Save Point Glow (`SavePointGlow`: `Enhanced` / `Vanilla` / `Off`, default `Enhanced`) ([SavePointMonitor.cs](Patches/SavePointMonitor.cs), [ModConfiguration.cs](ModConfiguration.cs), [InGameSettingsUiPatch.cs](Patches/InGameSettingsUiPatch.cs), [SettingsUiLocalization.cs](Patches/SettingsUiLocalization.cs))**:
  - Save point crystals now default to a soft, pulsing **Enhanced** radial halo aura matched to the active **Save Point Color** (styled after Leknaat's Gate Rune aura). You can switch live in the in-game Settings menu between **Enhanced**, **Vanilla** (original white glow), and **Off** across all 9 languages.
  - *Technical*: Replaced `DisableSavePointGlow` (`bool`) with `SavePointGlowMode` (`Off`, `Vanilla`, `Enhanced`) and added live `SavePointSpriteMonitor.ApplyGlowLive()` updates with additive blending when available.
- **Custom Language Pack Auto-Matching & In-Game Settings Menu Row ([CustomLanguagePackPatch.cs](Patches/CustomLanguagePackPatch.cs), [InGameSettingsUiPatch.cs](Patches/InGameSettingsUiPatch.cs), [Plugin.cs](Plugin.cs))**:
  - Community translation packs placed in `PKCore/Languages/` are now auto-discovered and automatically matched to your active built-in game language when `CustomLanguagePack` is empty or `auto` (supporting prefixed tags such as `zh-TW-*`, `zh-Hant-*`, and `zh-CN-*`).
  - Added a **Language Pack** row in the in-game Settings menu (shown only when packs are installed) while leaving the vanilla launcher Language Select screen, compiled language enum, and save-file language byte completely untouched.
  - *Technical*: Added `BaseLanguage` manifest support (default `"en"`), `RefreshAvailablePacks()`, `SetActivePack()`, and `SetActivePackByIndex()`.
- **Suikoden I Unused War Debug Boot Menu (`EnableS1WarDebugBootMenu`, off by default) ([WarDebugBootMenuPatch.cs](Patches/WarDebugBootMenuPatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs))**:
  - Restores access to Suikoden I's unused `WarDebugBootMenu` under `[zz - Experimental]` — press **`F9`** in Suikoden I to toggle the 9-battle launcher with live **HD / Classic** mode switching and English battle titles.
  - *Technical*: Launches battles via `ChapterManager.CheckNextChapter(ChapterType.War)`, translates the native Japanese `OnGUI` list into English, and sets `WarChapter.war_syouhai_tusin_flag = 1` in `WarChapter.G1_w_foock` so finishing a debug-launched fight exits cleanly to the Title screen (`next_step_no = 0x63`) instead of soft-locking on a missing post-war cutscene trigger.
- **Large Encounter Formation Mode (Suikoden II) (`S2LargeEncounterMode`: `Normal` / `Increased` / `Highest`, default `Normal`) ([S2LargeEncounterPatch.cs](Patches/S2LargeEncounterPatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [InGameSettingsUiPatch.cs](Patches/InGameSettingsUiPatch.cs), [SettingsUiLocalization.cs](Patches/SettingsUiLocalization.cs))**:
  - Adds a live in-game Settings option to control random encounter sizes in Suikoden II: **Normal** (vanilla), **Increased** (75% chance for 5–6 enemy formations when available), or **Highest** (always picks from the largest enemy formation available in the current area, even if the max is under 5). Scripted, event, and boss battles are never modified.
  - *Technical*: Hooks `BattleManager.BattleDataSetup` (`Prefix` / `Postfix`), leaving `sys_work.para[0] != 0` battles untouched and restoring `para[0] = 0` after setup.
- **Smart After-Battle Healing Expanded to Suikoden I & Sacrificial Jizo Protection ([SmartHealingPatch.cs](Patches/SmartHealingPatch.cs), [ModConfiguration.cs](ModConfiguration.cs))**:
  - **Smart Healing** now works in **Suikoden I** as well as Suikoden II, automatically curing Poison with **Antitoxin** and healing wounds with **Medicine** (`+100 HP`) and **Mega Medicine** (`+500 HP`) from party members' personal inventories (using the injured character's own items first, then allies' inventories).
  - In **Suikoden II**, Smart Healing now runs after `SetDeadCharaHpOne` so KO'd allies are revived to 1 HP by the game without consuming **Sacrificial Jizos**.
- **Split Colored Intro & Colored Flashbacks Options (Suikoden II) ([DisableCustomPostEffect.cs](Patches/DisableCustomPostEffect.cs), [ModConfiguration.cs](ModConfiguration.cs), [InGameSettingsUiPatch.cs](Patches/InGameSettingsUiPatch.cs), [SettingsUiLocalization.cs](Patches/SettingsUiLocalization.cs))**:
  - Split `ColoredIntroAndFlashbacks` into two separate live-switchable Settings toggles: **Colored Intro** (`ColoredIntro`) and **Colored Flashbacks** (`ColoredFlashbacks`).
  - **Colored Intro** now uses Suikoden II's own native 108-battle flag (`event_flag[2] |= 0x80` on `va04` / `va13` in `MACHICON.OnMapInit`) so the opening intro renders in color natively.
  - **Colored Flashbacks** selectively bypasses sepia/monotone shaders during flashback cutscenes while preserving Unity's `Graphics.Blit(src, dest)` and freeze-frame `RenderTexture` capture/replay (preventing blank or broken flashback frames).
- **World-Only Resolution Scaling Flashback & Dialog Overlay Fix ([ResolutionPatch.cs](Patches/ResolutionPatch.cs))**:
  - Fixed flashbacks and overlay effect cameras (such as `NoFilterCamera`) hiding dialogs or wiping the world to black when **Resolution Scale** is active.
  - *Technical*: Uses a two-pass camera scan so only cameras strictly below `minUiDepth` are treated as world cameras, keeping overlay cameras at or above UI depth on the native backbuffer and disabling `allowHDR` on non-clearing overlay cameras.
- **Dialog Overrides Init Guard ([PortraitSystemPatch.cs](Patches/PortraitSystemPatch.cs))**:
  - Only calls `LoadDialogOverrides()` when `EnableDialogOverrides` is enabled.
- **In-Game Settings Menu Reorganization ([InGameSettingsUiPatch.cs](Patches/InGameSettingsUiPatch.cs))**:
  - Placed **Save Point Glow** directly below **Save Point Color**, added **Language Pack** (when installed), and grouped **World Map LUT** (`ColorGradingLut`), **World Map Clouds**, **World Map Sunrays**, and **Live Minimap** together under the **World Map** header.

### Fixed / Improved
- **Command Rune Self-Unbalance Removal (Suikoden II) ([CommandRuneSelfUnbalancePatch.cs](Patches/CommandRuneSelfUnbalancePatch.cs))**:
  - When **Remove Command Rune Self-Unbalance** is enabled, characters using any of the 8 self-unbalancing physical command runes (Gozu, Trick, Mayfly, Swallow, Fire Breath, Blue Drop, White Tiger, Twin Ring) no longer get staggered/Unbalanced on their own attack, while **still remaining vulnerable to enemy Unbalance attacks and other status ailments** as intended.
  - *Technical*: Replaced the old `MAGI_DATA.status[]` mutation and broad equipped-rune check with a surgical `[ThreadStatic]` caster scope around `BattlePlayerCharacter.SpcDamageFunc` (`0x181B7BC40`) that suppresses only `PM_DATA.StatusSet(battle_h.SC_UNVALA)` (`7`) on the active caster, keeping in-memory rune tables untouched and making the Settings toggle take effect live on the next turn.
- **Cook-Off Off-Course Score Predictions & Summary Window Cleanup (Suikoden II) ([CookOffScoreEngine.cs](Patches/CookOffScoreEngine.cs), [S2CookOffScorePatch.cs](Patches/S2CookOffScorePatch.cs))**:
  - When serving a dish outside its preferred course in Hai Yo's Cook-Off (for example, serving a Main Course dish as an Appetizer or Dessert), the predicted score shown in the recipe menu now matches the game's true expected points instead of rounding down too harshly (eliminating up to a 2-point under-prediction across the 4 judges).
  - Kept the bottom course summary window (listing Appetizer / Main Course / Dessert and already-chosen dishes) clean vanilla instead of adding prediction tags to finished dishes.
  - *Technical*: Mirrors native `Overlay_rbattle.CalcPoints` (`0x18211C2C0`) and `PointRetouch` (`0x182124DB0`) by applying the `0.5x` off-course penalty on the internal `x20` (`0..100`) scale before converting back with probabilistic rounding. In `S2CookOffScorePatch`, restricted recipe annotations to the `"Select recipe"` window (`wIdx == 1 && !WindowHasCourseRow(win)`) and matched `"Main Course"` specifically.
- **Memory Auto-Battle Expanded to Suikoden I + Self-Target & Direct-Spell MP Fixes (S1 & S2) ([MemoryAutoBattlePatch.cs](Patches/MemoryAutoBattlePatch.cs), [ModConfiguration.cs](ModConfiguration.cs))**:
  - **Memory Auto-Battle** now works in **Suikoden I** as well as Suikoden II — remembering each character's last manually chosen action (Attack, Defend, or Magic/Rune) across battles and falling back to Attack when MP runs out or the character can't cast.
  - In **Suikoden II**, self-targeted runes and spells replayed during **Auto-Battle** now stay aimed at the caster instead of accidentally getting redirected to an enemy slot, and special direct-ID spells properly fall back to a basic Attack when Level 4 MP runs out.
  - *Technical*: Added `S1MemoryAutoBattleHooks` (`BattleBase.init_player_command`, `command_magic99`, `g1_battle_turn`, `omakase_window`) with `_s1RememberedActions` cleared on Title/MainMenu. In S2, treats both `0x10` (Ally) and `0x30` (Self) in `MAGI_DATA.status[1] & 0x30` as friendly/self targets (verified in `SpcDamageFunc` `0x181B7BD60`), and checks Level 4 MP (`mp[3]`) when `c_item >= 4` (verified in `BattlePlayerCharacter.PlayerCalcMagic` `0x181B77E80`).
- **Live Mini-Map Free-Roam Flicker Fix (Suikoden II) ([LiveMiniMapPatch.cs](Patches/LiveMiniMapPatch.cs))**:
  - The corner live minimap no longer fades in and out during free roam in towns with ambient looping animations (such as Wakaba and L.C. Chan sparring in `vk03_00`).
  - *Technical*: Removed the `econ.ewflg != 0` guard because ambient/parallel `etyp=128` animation events toggle `ewflg` repeatedly during normal exploration.
- **New Game+ Title Screen Recovery & Black Sword Rune ID Fix (S1 & S2) ([S1NewGamePlusPatch.cs](Patches/S1NewGamePlusPatch.cs), [S2NewGamePlusPatch.cs](Patches/S2NewGamePlusPatch.cs))**:
  - Cancelling out of the New Game+ save-slot picker or returning to the Title Screen now reliably restores the menu and focuses **NEW GAME+**.
  - Corrected Suikoden II's `BlackSwordRuneId` from `10` to `14` so the story-granted Black Sword Rune is properly stripped on New Game+.
  - *Technical*: Added `_ngPlusPickerOpened` tracking and a shared `RestoreTitleMenuAfterNgPlus` helper across `MenuInit` / `MenuSelect` transitions.
- **Save Slot Party Portrait Cleanup & Duplicate Prevention ([SaveSlotPartyPortraitPatch.cs](Patches/SaveSlotPartyPortraitPatch.cs))**:
  - Prevented duplicate or stale party portraits from lingering on Save/Load slots after cache resets, menu reopens, or empty-slot redraws.
  - *Technical*: Calls `Cleanup()` on cache resets, adds `DestroyDuplicateContainers` and orphaned container adoption, deactivates destroyed child objects immediately, and iterates children by index when syncing layers.

---

## [2026.12.18]

### Added / Improved
- **Community Custom Language Pack Loader & One-Shot Addressables Text Dumper ([CustomLanguagePackPatch.cs](Patches/CustomLanguagePackPatch.cs), [LanguageTextDumpPatch.cs](Patches/LanguageTextDumpPatch.cs), [custom_language_packs_guide.md](Documentation/custom_language_packs_guide.md), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs))**:
  - Added `CustomLanguagePackPatch` loading community translation packs from `PKCore/Languages/{packFolder}/` (`manifest.json`, `text_gsd1.json`, `text_gsd2.json`, `text_add.json`, optional `settings_ui.json`, and optional `.ttf`/`.otf` fallback/replacement fonts for missing scripts like Thai, Vietnamese, or Cyrillic), overlaying strings directly into `TextMasterData.TextSet.fileNodes` with zero per-frame overhead while leaving native launcher language selection and save files untouched.
  - Added `LanguageTextDumpPatch` (`DumpAllLanguageTexts` one-shot toggle) to export all built-in S1, S2, and Shared Addressables text tables across all languages to UTF-8 JSON under `PKCore/Languages/dump/`.
- **Suikoden I Gallery Event Viewer Expansion (8 Scenes + DDS/PNG Thumbnails) ([S1EventViewerPatch.cs](Patches/S1EventViewerPatch.cs), [S1VaadBanishEffectPatch.cs](Patches/S1VaadBanishEffectPatch.cs))**:
  - Expanded the Suikoden I Event Viewer (`UIGallery01`) from 4 to **8 additional story scenes** in chronological order (slots `#4`–`#11`: *Mathiu Joins the Liberation Army*, *Gremio's Sacrifice at Soniere Prison*, *Tir's Final Duel with His Father*, *Ted's Sacrifice at Seek Valley*, *Futch's Journey to the Floating Garden*, *Sanchez's Betrayal at Shasarazade*, *Gremio's Revival (108 Stars)*, and *Joshua Helping Leknaat at the Final Battle*), with both DDS and PNG custom thumbnail support.
  - Fixed `S1VaadBanishEffectPatch` submap transitions between `VAAD_MAP_MONSTERS` and `VAAD_MAP_CASTERS` and refined summoned-monster texture checks.
- **In-Game Settings & Title Screen Settings 2 Expansion ([InGameSettingsUiPatch.cs](Patches/InGameSettingsUiPatch.cs), [LauncherSettings2UiPatch.cs](Patches/LauncherSettings2UiPatch.cs), [SettingsUiLocalization.cs](Patches/SettingsUiLocalization.cs))**:
  - Renamed `ButtonPromptSettingsUiPatch` to `InGameSettingsUiPatch` and added live localized settings rows (**Enhanced Save Window** consolidating `ClassicSaveWindow` + `ShowSaveSlotPartyPortraits` + `ShowSaveSlotScreenshots` into `EnhancedSaveWindow` and **Minimal UI** under UI & Menus; **Battle Max HP**, **Enemy Level**, and **Enemy HP** under Battle; **Apple Party Switch**, **Extra Event Viewer**, and **Additional Event Effects** (`EnableS1AdditionalEventEffects`) for Suikoden I; **Loop Cook-Off Matches**, **Cook-Off Cooldown** (`Off` / `Instant` / `Menu Board`), **Hai Yo All Seasonings**, **Rope Climb: Hold R1 = 6**, **Rope Climb: Winner Takes All**, **Independent Bath Upgrade**, **Repeat Statue Rewards**, **Keep Statue Assembled**, **Loop Clive's Quest**, **Loop Final Boss Gauntlet**, **Post-Game Leona**, **Post-Game Castle Minigames**, **Memory Auto-Battle**, **Smart Healing**, **NPC Bath Visitors** for `PKS2BathNPCPatch`, and **Kraken Family Dialogue** for `SquidFam` for Suikoden II).
  - Refactored `LauncherSettings2UiPatch` to support multiple custom rows in Title Screen Settings 2 (`UIConfig2Window`), exposing **New Game+** (`EnableNewGamePlus`, consolidating S1 & S2 New Game+) and **Sprite Mode** (`Smooth` / `Pixel`) live on the Title Screen, and moved **Launcher** to regular Settings (`InGameSettingsUiPatch`) as a 3-way selector (**Default** / **Beta** / **PSP**).
- **S2 Custom Objects Submap & Reload Hardening ([S2CustomObjectInsertionPatch.cs](Patches/S2CustomObjectInsertionPatch.cs))**: Added submap-specific injection support, duplicate-injection guards on cached `MACHIDAT` reloads, and improved custom examine text formatting.

### Changed / Cleaned Up
- **Diagnostics Configuration Consolidation (`[zz - Diagnostics]`) ([ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs), [TextDatabasePatch.cs](Patches/TextDatabasePatch.cs), [BattlePositionPatch.cs](Patches/BattlePositionPatch.cs), [GuardianDeityRepeatRewardsPatch.cs](Patches/GuardianDeityRepeatRewardsPatch.cs))**: Streamlined `[zz - Diagnostics]` from 11 entries down to 4 non-overlapping toggles (`DetailedLogs`, `LogReplaceableTextures`, `LogTextIDs`, `DumpAllLanguageTexts`). Removed orphaned `DumpJsonAssets` and `EnableJsonOverrides` entries, removed `DumpTextDatabase` (superseded by `DumpAllLanguageTexts`), folded `LogBattlePositions` and `EnableGuardianDeityDiagnostics` into `DetailedLogs`, and moved `EnableTavernDiagnostics` and `LogBattleUnitWindow` to internal `HiddenConfigEntry<bool>(false)` toggles.

---

## [2026.12.16]

### Added / Improved
- **Unified Live Sprite Mode (`SpriteMode`: `Smooth` / `Pixel`, default `Smooth`) ([ModConfiguration.cs](ModConfiguration.cs), [ButtonPromptSettingsUiPatch.cs](Patches/ButtonPromptSettingsUiPatch.cs), [SettingsUiLocalization.cs](Patches/SettingsUiLocalization.cs), [CustomTexturePatch.cs](Patches/CustomTexturePatch.cs), [GRSpriteRendererPatch.cs](Patches/GRSpriteRendererPatch.cs), [SpriteFilteringPatch.cs](Patches/SpriteFilteringPatch.cs), [DisableSpritePostProcessing.cs](Patches/DisableSpritePostProcessing.cs), [SMAAPatch.cs](Patches/SMAAPatch.cs), [Plugin.cs](Plugin.cs))**: Replaced the 4 separate `[01 Project Kyaro Sprites]` config options (`EnableProjectKyaroSprites`, `DisableSpritePostProcessing`, `SpriteFilteringEnabled`, `SMAAQuality`) with a single unified `SpriteMode` (`Smooth` / `Pixel`) setting and added it at the top of the in-game Settings menu (localized across all 9 languages). Switching between `Smooth` (Project Kyaro HD sprites + Bilinear/2x Aniso filtering + SMAA Low + Sprite Post-Processing disabled) and `Pixel` (original pixel sprites + Point filtering + SMAA Off + vanilla sprite post-processing) applies live without restarting by re-indexing textures, swapping active `GRSpriteRenderer` sprites, and refreshing filtering, post-processing layers, and camera SMAA immediately.
- **Suikoden I Apple Party Switching (`EnableS1ApplePartySwitch`, enabled by default) ([S1ApplePartySwitchPatch.cs](Patches/S1ApplePartySwitchPatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs))**: Allows Apple in Toran Castle HQ to open the native party-switching menu (`Teventf4_c.member_main`) immediately after her normal dialogue finishes (in addition to Mathiu and Sanchez). Tracks manual NPC talk events (`Event_c.chk_map_event(mode == 1)`), verifies Apple's character ID (`CHARACTER_ID.FP_APP` via `Event_c.face_matter_chk`, which runs in both Classic and HD UI modes) with no other speaker involved, and guards by Toran Castle HQ location, recruited status (`(member_flag[60] & 0x08) != 0`), and idle event state so story cutscenes and Seika recruitment are never disrupted.
- **Suikoden I Visual Custom Object Insertion & Per-Game JSON Split (`EnableS1CustomObjectInsertion`, off by default) ([S1CustomObjectInsertionPatch.cs](Patches/S1CustomObjectInsertionPatch.cs), [S2CustomObjectInsertionPatch.cs](Patches/S2CustomObjectInsertionPatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs), [custom_objects_guide.md](Documentation/custom_objects_guide.md))**: Added visual custom object insertion for **Suikoden I** under `[04 Game : Suikoden 1]` hooking `GSD1::MapBGManager` (`_LoadHD_d__81.MoveNext`, `SetAllLayerActivate`, `Clear`, `DestroyBGManager`) and registering auto-sorted sprites with `MapBGManager.spriteHD`. Separated per-game configs into `PKCore/Config/S1CustomObjectTexture.json` (Suikoden I) and `PKCore/Config/S2CustomObjectTexture.json` (Suikoden II, with backwards-compatible fallback to `CustomObjectTexture.json`).
- **Custom Objects Day/Night Support & Guide ([S2CustomObjectInsertionPatch.cs](Patches/S2CustomObjectInsertionPatch.cs), [DiscoveredObject.cs](Patches/DiscoveredObject.cs), [custom_objects_guide.md](Documentation/custom_objects_guide.md))**: Added optional `NightTexture` (alternate texture swapped in when `MapBGManagerHD.IsNight` is `true`) and `TimeOfDay` (`"Day"`/`"Morning"`, `"Night"`, `"Any"`) fields to `S2CustomObjectTexture.json` / `CustomObjectTexture.json`, hooked `MapBGManagerHD.SetNight()` and `MapBGManagerHD.ClearNight()` for live scene transitions, and added a complete Custom Objects guide in `Documentation/custom_objects_guide.md`.

---

## [2026.12.15]

### Added / Improved
- **Suikoden I Native Title Screen New Game+ (`EnableS1NewGamePlus`, enabled by default; `S1NewGamePlusSourceSlot`) ([S1NewGamePlusPatch.cs](Patches/S1NewGamePlusPatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs))**: Adds native Title Screen New Game+ support for **Suikoden I** under `[04 Game : Suikoden 1]`. Automatically detects any cleared Suikoden I save (`_clrsave_GSD1` or `ending_save != 0`), injects a localized `"NEW GAME+"` `TitleMenuItem` above `NEW GAME` on `TitlePanel`, opens `UISaveLoad1` as a save-slot picker before entering Difficulty → New Game, and imports **Potch** (`party_data.mochi_kin`), **Storage** (`shiro_data.azukari` + `shiro_data.azukari_kantei`), and **Character progression** (`player_base[0..77]`: levels, EXP, HP/MP, stats, weapon levels/runes, equipped runes, and equipped/held gear — stripping the story-granted **Soul Eater Rune** `#1` from Hero so Gregminster's inheritance scene plays cleanly) on first village initialization (`Village_c.village_init`).
- **Full In-Game PKCore Settings Menu Expansion (15 Live Options, All 9 Languages) ([ButtonPromptSettingsUiPatch.cs](Patches/ButtonPromptSettingsUiPatch.cs), [SettingsUiLocalization.cs](Patches/SettingsUiLocalization.cs), [ClassicDefaultWindowPatch.cs](Patches/ClassicDefaultWindowPatch.cs), [DialogBoxScalePatch.cs](Patches/DialogBoxScalePatch.cs), [MenuScale.cs](Patches/MenuScale.cs), [BattlePositionPatch.cs](Patches/BattlePositionPatch.cs), [WorldMapEffectsPatch.cs](Patches/WorldMapEffectsPatch.cs), [DisableLutPatch.cs](Patches/DisableLutPatch.cs), [DisableCustomPostEffect.cs](Patches/DisableCustomPostEffect.cs), [ResolutionPatch.cs](Patches/ResolutionPatch.cs), [LiveMiniMapPatch.cs](Patches/LiveMiniMapPatch.cs), [DisableUITipsPatch.cs](Patches/DisableUITipsPatch.cs))**: Expanded the native in-game Settings menu (`UIConfigWindow`) to expose 15 live PKCore options with localized titles and descriptions across all 9 languages — **Button Prompts**, **Save Point Color**, **Classic Window Set**, **World Map Clouds**, **World Map Sunrays**, **Colored Intro & Flashbacks**, **Color Grading LUT**, **Live Mini-Map**, **Resolution Scale**, **Stats Unite Box**, **Dialog Box Size**, **Battle UI Tips**, **Battle Camera Zoom**, **Scaled Down Menu**, and **Battle Position** — with immediate runtime refresh hooks so changes apply live without restarting.
- **Stats Menu Unite Attack Info Box (`ShowStatsMenuUniteInfo`, enabled by default) ([StatsMenuUnitePatch.cs](Patches/StatsMenuUnitePatch.cs), [ButtonPromptSettingsUiPatch.cs](Patches/ButtonPromptSettingsUiPatch.cs), [SettingsUiLocalization.cs](Patches/SettingsUiLocalization.cs), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs))**: Adds a native-styled **Unite** window directly beneath the party list on the Stats menu (`ShareUI.Menu.UIMainStrengthMenu`) for both **Suikoden I** and **Suikoden II**, with a live **`Stats Unite Box` (`On` / `Off`)** toggle in the in-game Settings menu (localized across all 9 languages). Clones the active window frame and typography, pulls the localized `"Unite"` header, Unite attack names, and combatant names directly from built-in game data (`UNITE_DATAS` `"gsd2/classic/unite"/"bc_udat"` + `G2_SYS.G2_name_get` in S2; `BattleBase.kyoryoku_data_table` + `Azukari_ch_name_c` / `G1_string_id_h.G1_SID_MSG` in S1), highlights partners currently in the active party while dimming others, deduplicates duplicate variants (e.g. Jowy1/Jowy2), and shows `"None"` when a character has no Unite attacks.

---

## [2026.12.14]

### Added / Improved
- **Save/Load Menu RAM & Disk Cache ([SaveLoadCachePatch.cs](Patches/SaveLoadCachePatch.cs), [Plugin.cs](Plugin.cs))**: Accelerates Save/Load menu opening by caching decoded save JSON in RAM and `BepInEx/cache/PKCore/SaveCache` (outside the mod folder), validated against real save file timestamps/sizes and immediately invalidated on `SystemSave.Save` / `SystemSave.Delete`.
- **In-Game Settings 2 Live Launcher Switcher & Localized Descriptions ([LauncherSettings2UiPatch.cs](Patches/LauncherSettings2UiPatch.cs), [ButtonPromptSettingsUiPatch.cs](Patches/ButtonPromptSettingsUiPatch.cs), [SettingsUiLocalization.cs](Patches/SettingsUiLocalization.cs))**: Injects a translation-ready **`Launcher` (`Default` / `PSP`)** choice row into the Title Screen Settings 2 menu (`UIConfig2Window`) to switch between the default and PSP launchers live without restarting, and adds localized setting descriptions across all languages for the injected Button Prompts, Save Point Color, and Launcher rows.
- **Medicine Rune + Dragon Incense Synergy (S2) ([S2MedicineRuneDragonIncensePatch.cs](Patches/S2MedicineRuneDragonIncensePatch.cs), [Plugin.cs](Plugin.cs))**: Allows Suikoden II's Medicine Rune (e.g. Tuta) to auto-trigger using an equipped **Dragon Incense / Dragon Censer** (item ID `0x1C`, party-wide and never consumed), prioritizing `Dragon Incense > Mega Medicine > Medicine`.
- **Save/Load 108-Star Gold Highlight ([SaveSlotPartyPortraitPatch.cs](Patches/SaveSlotPartyPortraitPatch.cs))**: Highlights the `★ 108/108` star count line in gold (`#FFD700`) for saves with 108+ Stars of Destiny while keeping Potch and HQ Level in their default color.
- **Kyaro Town Developer Debug Runes Joke Patch (`EnableKyaroDebugRunes`, off by default) ([S2KyaroDebugRunesPatch.cs](Patches/S2KyaroDebugRunesPatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs))**: Opt-in Suikoden II joke patch under `[05 Game : Suikoden 2]`. Restores Kyaro Town (`va12`)'s unused developer debug overlay (`Overlay_A12_Debug`) by aliasing `"Overlay_a12_Debug_Init"` to `"Overlay_A12_Debug_Init"` in `area_func.eventOverlayFuncTbl` and setting `event_flag[0x3C] |= 0x04` on `va12` load so Object `[19]` triggers Event `[19]` and grants the Bright Shield and Black Sword rune orbs.
- **Independent Castle Bathhouse Upgrade (`EnableIndependentBathUpgrade`, enabled by default) ([S2CastleBathUpgradePatch.cs](Patches/S2CastleBathUpgradePatch.cs), [ModConfiguration.cs](ModConfiguration.cs), [Plugin.cs](Plugin.cs))**: Hooks `EventOverlayClass.f_main.FuroDataRead` in Suikoden II to compute Castle Bathhouse remodel tiers (`32` -> Lv2, `63` -> Lv3, `101` -> Lv4, preserving the native 21-visit unlock for the 5th secret bath via `furo_info[1]`) independently of Castle HQ level (`game_data.base_lv`) by counting **all** recruited characters including non-Stars (IDs `1..125`: monsters `74..84`, flying squirrels, Boris, McDohl, etc.), temporarily swapping `game_data.base_lv` only for `FuroDataRead` and restoring it immediately in `Postfix`.
- **Multi-Language Custom NPC Portrait System (All 8 Languages) ([PortraitSystemPatch.cs](Patches/PortraitSystemPatch.cs), [PortraitVariants.cs](Patches/PortraitVariants.cs), [TextDatabasePatch.cs](Patches/TextDatabasePatch.cs), [LocalizedOverrideMap.cs](Patches/LocalizedOverrideMap.cs), [CovertMissionPortraitMonitor.cs](Patches/CovertMissionPortraitMonitor.cs), [PortraitNameAliases.json](Resources/PortraitNameAliases.json))**:
  - **Language-Agnostic Text ID Normalization**: Added `text_gsd2_<lang>:` prefix normalization across `PortraitSystemPatch.TryGetSpeaker`, `LocalizedOverrideMap.TryGetValue`, and `TextDatabasePatch`'s `isDialogue` tracking, and indexed language-agnostic `message:<id>` fallbacks when loading `S1SpeakerOverrides.json` and `S2SpeakerOverrides.json`.
  - **Built-in 8-Language Name Alias Table**: Added a `suikotool aliases` generator ([cmd_aliases.rs](tools/suikotool/src/cmd_aliases.rs)) and embedded `Resources/PortraitNameAliases.json` (GSD1: 5,333, GSD2: 12,143, Shared: 2,819 entries across `ja`, `en`, `fr`, `it`, `de`, `es`, `zh-hans`, `zh-hant`) so localized speaker names automatically resolve to a single canonical English portrait/mapping set (with optional overrides in `PKCore/Config/PortraitNameAliases.json` and `00-Mods/`). Also localized `CovertMissionPortraitMonitor`'s Jowy name fallback.
  - **Centralized Per-Game Speaker Name Dictionaries (`S1SpeakerNames.json` / `S2SpeakerNames.json`)**: Added `PortraitVariants.ResolveLocalizedDisplayName` loading from `PKCore/Config/` and `00-Mods/` so speakers' 8-language display names are declared once per game while `S1SpeakerOverrides.json` and `S2SpeakerOverrides.json` stay clean 1-line-per-ID entries (`"Grady"`, `"Luca|laugh1"`).
  - **Decoupled Display Name & Portrait Key Syntax (`@` and `#<id>@`)**: Extended `PortraitVariants.ParseSpeakerDirective` to support `"Display@PortraitKey|expr"`, `"@PortraitKey|expr"` (keeps the game's native localized speaker name untouched), and `"#<textId>@PortraitKey|expr"` (resolves display name from `TextMasterData` in the active language via re-entrancy-safe `TextDatabasePatch.LookupLocalizedTextSafe`), plus full expression variant support in Suikoden I (`S1_InjectPortrait` and `SetCharacterFace_Prefix`).
  - **Sprite Cache Cleanup**: Replaced the linear `List<PortraitEntry>` and per-line `Sprite.Create` allocations with a path-keyed `Dictionary<string, Sprite>` cache (`GetOrCreatePortraitSprite` / `ClearSpriteCache`) shared across all language aliases and cleared on hot-reload or game change.

### Changed
- **Transferred Rockaxe Castle Dungeon Escape Talisman (`vi06`) to `PKOpenPaths`**: Removed `S2RockaxeEscapeTalismanPatch.cs`, `EnableRockaxeDungeonEscapeTalisman` from [ModConfiguration.cs](ModConfiguration.cs), and its hook registration from [Plugin.cs](Plugin.cs); the feature now lives standalone in `PKOpenPaths` (`RockaxeEscapeTalismanPatch.cs`).

---

## [2026.12.13]

### Performance & Display (`[Performance]`, `[Utilty]`)
- **Patch Modernization — Event-Driven Hooks, Zero-Reflection & Accuracy Fixes ([Plugin.cs](Plugin.cs), [GameDetection.cs](Patches/GameDetection.cs), [MenuScale.cs](Patches/MenuScale.cs), [CovertMissionPortraitMonitor.cs](Patches/CovertMissionPortraitMonitor.cs), [S2CookOffPortraitMonitor.cs](Patches/S2CookOffPortraitMonitor.cs), [PSPLaucherPatch.cs](Patches/PSPLaucherPatch.cs), [PSPGalleryEnhanced.cs](Patches/PSPGalleryEnhanced.cs), [CommandRuneReusePatch.cs](Patches/CommandRuneReusePatch.cs), [CommandRuneSelfUnbalancePatch.cs](Patches/CommandRuneSelfUnbalancePatch.cs), [CharacterRangePatch.cs](Patches/CharacterRangePatch.cs), [S2LowTierStatGrowthPatch.cs](Patches/S2LowTierStatGrowthPatch.cs), [S2FemaleCombatantPatch.cs](Patches/S2FemaleCombatantPatch.cs), [S2CookOffLoopPatch.cs](Patches/S2CookOffLoopPatch.cs), [LanguageSelectionPatch.cs](Patches/LanguageSelectionPatch.cs), [WarAbilityPatch.cs](Patches/WarAbilityPatch.cs), [S2CustomObjectInsertionPatch.cs](Patches/S2CustomObjectInsertionPatch.cs), [EnableDebugMenu2.cs](Patches/EnableDebugMenu2.cs), [SavePointMonitor.cs](Patches/SavePointMonitor.cs))**:
  - Eliminated 10 per-frame `Update()` / `GameObject.Find` polling loops across `Plugin.Update()`, `MenuScalePatch`, `CovertMissionPortraitMonitor`, `S2CookOffPortraitMonitor` (gated to `vk30*` maps), `PSPLauncherPatch`, `PSPGalleryEnhanced` (also fixed `UIGallery02` `Img_Pic` sprite recreation leak), `GameDetection`, `CommandRuneReusePatch`, `CommandRuneSelfUnbalancePatch`, `CharacterRangePatch`, `S2LowTierStatGrowthPatch`, `S2FemaleCombatantPatch`, and `S2CookOffLoopPatch`, replacing them with native Harmony hooks (`LauncherView`, `UIConfigWindow`, `UIConfig2Window`, `UIGalleryTop01`, `UISoundList01`, `UIGallery01`, `UIGallery02`, `BattleManager.BattleCharaInit`, `BattleManager.init_player_command`, `BootProgram.BoNewGameSet`, `MACHICON_OnMapInitPatch.OnMapChangedEvent`, and `SceneManager.activeSceneChanged`).
  - **Multi-Language & ID Accuracy Fixes**: Replaced EN/JP string-matching in `CommandRuneReusePatch` with exact `embl_data` IDs (`39` Trick/Gadget, `45` Groundhog, `51` Spider Slay, `52` Angry Dragon) and fixed Oulan's Fury check to resolve `chara_id == 46`; fixed overlapping character IDs in `CharacterRangePatch` (`Kasumi=73`, `Luc=53`, `Mazus=61`, `Viki=4`, `Gantetsu=70`, `Badeaux=51`, `Sierra=45`, `Freed Y=35`, `Chuchara=79`) so unrelated characters (Nina `55`, Oulan `46`, Lo Wen `60`, Hoi `71`) are no longer affected.
  - **Native Upgrades & Hygiene**: Switched `LanguageSelectionPatch` to read and hook `TextMasterData.CurrentLanguage` directly (removing `GetSystemText` string probing); de-reflected `WarAbilityPatch` (replacing per-frame `WarChapter.Update` with `WarChapter.Start`) and `S2CustomObjectInsertionPatch` (direct typed `MapBGManagerHD` / `MapSpriteHD` / `MapEventObjectHD`); upgraded `EnableDebugMenu2` to toggle native `Dbg.isDispMenu` and `DebugMenuRoot`; removed empty `RestoreBaseWindow.cs` and added an early-disable guard to `SavePointMonitor`.
- **World-Only Render Scaling with Native UI (`ResolutionScale`) ([ResolutionPatch.cs](Patches/ResolutionPatch.cs), [Plugin.cs](Plugin.cs), [DisplaySettingsUiPatch.cs](Patches/DisplaySettingsUiPatch.cs), [ModConfiguration.cs](ModConfiguration.cs))**: Refactored `ResolutionScale` (`0.5`–`2.0`) to decouple world rendering from UI rendering instead of overriding `Screen.SetResolution`:
  - Keeps the swapchain/backbuffer and all UI (`ScreenSpaceOverlay` canvases, menus, portraits, and UI cameras) at 100% native resolution while redirecting active world cameras (`CameraManager.ActiveCamera`, `noFilterCamera`, battle cameras) to a scaled offscreen `RenderTexture` and blitting it back via a lightweight `PKCore_WorldBlitCamera` positioned between world and UI camera depths.
  - Added `Camera.WorldToScreenPoint` postfixes for redirected cameras so floating world-anchored battle UI (damage numbers, status icons, cursors) aligns cleanly to native screen coordinates.
  - Scoped `DisplaySettingsUiPatch` to `EnableBorderlessWindow` only, eliminating resolution conflicts with in-game display presets and Suikoden Fix.
- **Borderless Fullscreen Taskbar/Sidebar Fix (`EnableBorderlessWindow`) ([BorderlessWindowPatch.cs](Patches/BorderlessWindowPatch.cs))**: Updated `ApplyBorderlessStyle()` to apply `WS_POPUP`, strip extended frame edges (`WS_EX_DLGMODALFRAME`, `WS_EX_WINDOWEDGE`, `WS_EX_CLIENTEDGE`, `WS_EX_STATICEDGE`), cache the game window handle (`GetActiveWindow` / `Process.MainWindowHandle`), and query `MonitorFromWindow` / `GetMonitorInfo` so full-monitor borderless windows snap to `rcMonitor` bounds (allowing Windows to hide vertical/horizontal taskbars automatically) while smaller custom borderless windows stay floating.

### Suikoden II Quality of Life (`[05 Game : Suikoden 2]`)
- **Suikoden II New Game+ — Suggestion Box Progress Carry-Over (`EnableS2NewGamePlus`) ([S2NewGamePlusPatch.cs](Patches/S2NewGamePlusPatch.cs))**: Updated `ApplyNewGamePlus` to carry over `game_data.meyasu_data` (32 bytes, packed 2-bit per-character Suggestion Box letter progress levels `0–3`) while intentionally leaving `meyasu_time`, `b_meyasu`, and `unread_letter` reset so the play-clock cooldown and unread box state initialize cleanly on NG+. Updated the localized NG+ confirmation prompt across all 9 languages.

---

## [2026.12.12]

### Suikoden II Quality of Life (`[05 Game : Suikoden 2]`)
- **Rope Climbing Minigame Enhancements ([S2RopeClimbingPatch.cs](Patches/S2RopeClimbingPatch.cs))**: Added two independent toggles in [ModConfiguration.cs](ModConfiguration.cs) (registered in [Plugin.cs](Plugin.cs)) for the Suikoden II Rope Climbing (`kikori`) minigame:
  - **Hold R1 to Always Roll 6 (`S2RopeClimbingHoldR1RollSix`, enabled by default)**: Tracks player turns via `EventOverlayClass.k_phase.KikoriPhasePlayer` and hooks `EventOverlayClass.dice.eval_dice` so holding `R1` (`GRInputManager.Type.R1`) while throwing or landing the die snaps the 3D die (`d.rpy`) to the 6-up orientation and evaluates to `6`, without affecting CPU climbers (`KikoriPhaseEnemy` / `KikoriPhaseComp`) or Chinchirorin.
  - **1st Place Winner Takes All (`S2RopeClimbingWinnerTakesAll`, enabled by default)**: Hooks `EventOverlayClass.k_get.KikoriItemGet` and `KikoriItemGetLoop` so finishing in 1st place (`kikori.juni_no == 0`) queues the 2nd- and 3rd-place items from the active league's prize table (`lank1_prize` / `lank2_prize` / `lank3_prize`) and awards all three prizes in sequence via the native `AddItemWin` popup.

### User Interface (`[02 User Interface]`)
- **Save/Load Screen Star Count Accuracy ([SaveSlotPartyPortraitPatch.cs](Patches/SaveSlotPartyPortraitPatch.cs))**: Fixed `GetSaveSlotStats` for both games to match native star-count logic:
  - **Suikoden I**: Now loops `member_flag[0..107]` (`< 0x6C`) and checks `(f & 0x01) != 0 && (f & 0x02) == 0` (matching `Event_c.get_member_sum`), instead of `1..108` without the dead/departed exclusion.
  - **Suikoden II**: Now checks `chara_flag[i] & 0x04` (matching `G2_SYS.Mem108Chk(1)` → `G2_SYS.G2_cha_flag(2, i)`) instead of `0x02`, fixing 108-star saves showing `105/108` when characters like Nanami (`18`), Kiba (`87`), or Ridley (`117`) have `0x04` set with `0x02` cleared.
- **Classic PS1 Default Window Sets (`ClassicDefaultWindow`, enabled by default)**: Added [ClassicDefaultWindowPatch.cs](Patches/ClassicDefaultWindowPatch.cs) (registered in [Plugin.cs](Plugin.cs) and [ModConfiguration.cs](ModConfiguration.cs)) — non-destructively restores each game's original PS1 default window set without mutating save files:
  - **Suikoden I (`GSD1`)**: Swaps `WindowManager.WindowFrameIndexTable[0]` (`1` / `UI_Com_Frame001`) ↔ `[3]` (`11` / `UI_Com_Frame011`, classic gold/green frame) and `WindowManager.WindowColorTable[0]` (Black) ↔ `[4]` (Dark Green `RGB(0, 0.2, 0)`), and remaps `UIColorSettings.GetWindowFrameColor` (`0 ↔ 3`) plus legacy `Q_window_c.WindowFrameTextureName` and `Q_window_c.UpdateWindowStyle` (`winType/style 0 ↔ 3`, `winNo/col 0 ↔ 4`).
  - **Suikoden II (`GSD2`)**: Remaps `winType` `0 ↔ 1` (`UI_Com_Frame001` ↔ `UI_Com_Frame002`, classic wooden rounded frame) across `WindowManager.LoadWindowFrame`, `GetWindowFrameSprite`, `GetWindowPanelSprite`, `GetWindowGrayoutSprite`, `UIColorSettings.GetWindowFrameColor`, and legacy `window.WindowFrameTextureName` / `window.UpdateWindowStyle`.

---

## [2026.12.11]

### Battle & Combat (`[06 Battle & Combat]`)
- **Female Combatant Growth Boost (`EnhanceFemaleCombatants`, enabled by default)**: Added [S2FemaleCombatantPatch.cs](Patches/S2FemaleCombatantPatch.cs) (registered in [Plugin.cs](Plugin.cs) and [ModConfiguration.cs](ModConfiguration.cs); reference in [Documentation/suikoden_2_female_combatant_stat_growth.md](Documentation/suikoden_2_female_combatant_stat_growth.md)). Adjusts `C_KOTEI_DAT.seicyo_type` for all 23 female combatants (including Mikumiku `76` and Rulodia `74`): **Nanami** `18` POW growth type 4 -> 6 and HP 3 -> 5 (on par with Riou), every woman gets +1 HP growth type (cap 8; Rulodia's type 15 untouched) and a minimum DEF growth type of 4. Already-recruited women on existing saves are self-corrected on load: stats and max HP below the new curve's expected values for their level (computed from conservative Lv 1 bases) are raised, never lowered, and extra max HP is added to current HP without a full heal. Mikumiku's curve is layered on top of `EnhanceLowTierStatGrowth` when both are enabled.
- **Low-Tier Character Stat Growth Rebalance (`EnhanceLowTierStatGrowth`, enabled by default)**: Added [S2LowTierStatGrowthPatch.cs](Patches/S2LowTierStatGrowthPatch.cs) (registered in [Plugin.cs](Plugin.cs) and [ModConfiguration.cs](ModConfiguration.cs); research reference in [Documentation/suikoden_2_low_tier_stat_growth.md](Documentation/suikoden_2_low_tier_stat_growth.md)) — improves `C_KOTEI_DAT.seicyo_type` HP and stat growth curves for Suikoden II's 10 weakest combat characters (**Chuchara** `79`, **Tuta** `22`, **Mukumuku** `48`, **Makumaku** `75`, **Mikumiku** `76`, **Mekumeku** `77`, **Mokumoku** `78`, **Hai Yo** `66`, **Hoi** `71`, and **Gabocha** `29`), fixes Konami's vanilla Lv 80+ off-by-3 index bug for growth type `14` in `G2_LEVEL.GetParaSeicyoIndex` / `g2_para_increase` (`0x2D` -> `48`), and automatically recalculates and self-heals (`now_hp = max_hp`, plus `G2_LEVEL.UpdateMp`) already-recruited characters (`G2_cha_flag(2, id) == 1`) on existing saves without ever lowering stats boosted by Stat Stones or high RNG.

---

## [2026.12.10]

### Battle & Combat (`[06 Battle & Combat]`)
- **Hero True Rune Spell Unlock (`UnlockHeroRuneSpells`, off by default)**: Added [HeroRuneSpellUnlockPatch.cs](Patches/HeroRuneSpellUnlockPatch.cs) (registered in [Plugin.cs](Plugin.cs) and [ModConfiguration.cs](ModConfiguration.cs)) — GameShark-style toggle that bypasses story-progression spell gates without modifying save files:
  - **Suikoden I**: Temporarily exposes all 4 spell slots (`mahou_kazu = 4`) on Tir's Soul Eater (`G_monsyo_c_data.monsyo_data_table[1]`) during `BattleBase.make_magic_window` and `G_cmd_c.make_magic_window`, restoring the true value in a `Finalizer` so `SaveDataManager.CopyGameWorkToSaveData` never persists the override into `config_data[3]`.
  - **Suikoden II**: Scoped bypass of the 108-Stars Forgiver Sign flag (`event_flag[0x81]` bit 5 / `0x20`) for Riou's Bright Shield Rune (`0x0D`) during `BattleManager.GetEmblMagicNum` (`OldSrcBase.eventFlgCHK2`) and `fcommand.FCSetMonsyoCursorHD` (`GAME_WORK.eventFlgCHK`), leaving `event_flag[0x81]` untouched in save data.

---

## [2026.12.02]

### Suikoden II Quality of Life (`[05 Game : Suikoden 2]`)
- **Squirrel Squad Ending Cards (`EnableSquirrelSquadEndingCards`)**: Added [S2SquirrelEndingCardsPatch.cs](Patches/S2SquirrelEndingCardsPatch.cs) (enabled by default; registered in [Plugin.cs](Plugin.cs) and [ModConfiguration.cs](ModConfiguration.cs)) — appends `EndingPersonalDataType` entries in `end_dat5.idp_init_end_dat5` for any recruited bonus Squirrel Squad members (**Makumaku** `0x4B`, **Mikumiku** `0x4C`, **Mekumeku** `0x4D`, **Mokumoku** `0x4E`), adjusts `af_disp.chara_no_max[5]`, remaps `af_disp.GetCharaNo` (for `ending_c.ending.data_no == 5`) so their cards appear right after **Mukumuku** while preserving Listening Crystal slot indices, hides the Star of Destiny badge (`StartNameSprite` / `StarNameText`) on `UISystemEDChara` for bonus squirrels and restores visibility when boards are reused, and supplies localized 9-language epilogue text (`3001000900`–`3001000907`) via `TextMasterData.GetSystemText` / `GetSystemTextEx`.

---

## [2026.11.29]

### Suikoden II Quality of Life (`[05 Game : Suikoden 2]`)
- **Kiba Post-Rockaxe & Epilogue HQ Dialogue (`1011060065`) ([S2SaveKibaPatch.cs](Patches/S2SaveKibaPatch.cs))**: Replaced the blank `■` placeholder on `1011060065` in `vk06_01` (3F HQ) when Kiba survives (`IsKibaSavedAndAlive()`), providing localized pre-final-battle dialogue and a dedicated *"The war is finally over"* epilogue line when `event_flag[143] & 0x01` (Beast Rune defeated) is set across all 9 languages.
- **Suikoden II New Game+ (`EnableS2NewGamePlus`, `S2NewGamePlusSourceSlot`)**: Added [S2NewGamePlusPatch.cs](Patches/S2NewGamePlusPatch.cs) (enabled by default; registered in [Plugin.cs](Plugin.cs) and [ModConfiguration.cs](ModConfiguration.cs)) — detects whether a cleared Suikoden II save exists (`ShareSaveData.ClearSavePath(SystemObject.Mode.GSD2)`, `SuikodenFix\Decrypted\share\_clrsave_GSD2.json`, `Save\<userid>\share\_clrsave_GSD2`, or `game_data.staff_save != 0`), injects a native **`NEW GAME+`** `TitleMenuItem` above `NEW GAME` on `Share.UI.Panel.TitlePanel` (supporting D-pad/stick/keyboard and mouse `EventTrigger`), and opens `UISaveLoad2` as a save-slot picker when selected (`UISaveLoad2.Init` header `NEW GAME+ : SELECT SAVE`, `UISaveLoad2.Confirm` prompt, and `UISaveLoad2.ConfirmDecide` + `GSD2SaveData.LoadFile` interception). Suppresses both the DLC offer (`SystemDLC.IsDLC()`) and DLC giveaway (`UISaveLoad2.AddDLC()`) during NG+ startup. On `MACHICON.EventInit` for the new game, imports Potch (`party_data.gold`), Warehouse items (`game_data.base_item`), Character levels/EXP/HP/MP/stats/weapon levels/runes/equipped armor & accessories (`chara_data.c_varia_dat[]`, stripping the story-granted Bright Shield Rune ID `13` and Black/Dark Sword Rune ID `10`), and unlocked Recipes (`game_data.food_resipi`) detached from `event_flag`, supporting both Suikoden Fix decrypted JSON saves and native encrypted saves.
- **Hai Yo's Kitchen All Seasonings in Memory (S2)**: Added [S2HaiYoSeasoningsPatch.cs](Patches/S2HaiYoSeasoningsPatch.cs) (`EnableHaiYoAllSeasonings`, enabled by default) — spoofs `GAME_DATA.taste_flag` (`0x3E`, bits 1–5: Mayonnaise, Red Pepper, Sugar, Soy Sauce, Salt) in memory while `EventOverlayClass.h_rest` (`restinit`, `SeasoningDisplay`) is active and restores the original `taste_flag` byte on `h_rest.Destroy`, making all 5 seasonings available for restaurant cooking without needing the trade items in any inventory or modifying save data.

---

## [2026.11.27]

### Suikoden II Side Quests, Story & Battle (`[05 Game : Suikoden 2]`, `[06 Battle & Combat]`)
- **Save General Kiba & L'Renouille War Unit (S2)**: Added [S2SaveKibaPatch.cs](Patches/S2SaveKibaPatch.cs) (`EnableSaveKiba`, enabled by default) — when all 108 Stars of Destiny are recruited (`G2_SYS.Mem108Chk(1) >= 108`, Forgiver Sign unlocked), prevents Kiba's scripted death in Mercenary Fortress Ruins (`vb10` Sub 0 `Ev [17]`, NOPing `[0x54, 0x57, 0x21]` and guarding `G2_cha_flag(33, 87)`), restores him to Dunan Castle HQ (`vk07`, `vk06`, `vk13`), updates his epilogue card (`3001000213`) and post-Rockaxe dialogue (`1009010114`, `1011050014`), and deploys him as a standalone general unit in War Battle 16 (The Conquest of L'Renouille).
- **Bright Shield Rune Enhancement (S2)**: Added [S2BrightShieldEnhancementPatch.cs](Patches/S2BrightShieldEnhancementPatch.cs) (`EnhanceBrightShieldRune`, enabled by default):
  - **Great Blessing (Lv1)**: Also applies Clay Guardian (`MS_EARTH_PROTECT_FLG`, 1.5x DEF) to all healed allies.
  - **Shining Light (Lv2)**: Adds `2x` the player's current recruit count directly to computed magic damage.
  - **Battle Oath (Lv3)**: Adds an independent 50% chance per ally to apply Awakened (`SC_AWAKE`, 3 turns) alongside vanilla's 50% Anger (`SC_ANGRY`) roll, allowing both buffs to coexist.
- **Cook-Off Scoring Engine Accuracy ([CookOffScoreEngine.cs](Patches/CookOffScoreEngine.cs), [S2CookOffScorePatch.cs](Patches/S2CookOffScorePatch.cs))**:
  - Verified all 240 dishes × 12 tastes against native `rb_dat.hyoka_table` and fixed 2 matrix mismatches (`Sunomono` Chinese score `2` -> `1`; `Flaming Sea` full row `[3,2,5,3,3,3,3,2,3,5,1,3]`).
  - Updated `GetJudgeTaste()` to read native `rb_dat.favorite[examIdx].table` first (matching `Overlay_rbattle.CalcPoints`), falling back to `CharacterTastes` only if unavailable.
  - Added the native `0.5x` (`pts /= 2`) off-course penalty to `CalculateDishScore()` when evaluating fallback dishes outside the active course.
  - Added `IsSpecialGamble` tracking for all 18 `food_kind_table == 4` gamble dishes, marking them with `!` in the recipe menu (e.g. `[14:Pepper!]`).
- **Menu Board Cooldown Mode (`ReduceCookOffCooldown`)**: Converted `ReduceCookOffCooldown` in [ModConfiguration.cs](ModConfiguration.cs) from a boolean to `CookOffCooldownMode` (`Off`, `Instant`, `MenuBoard`), defaulting to `MenuBoard`.
  - In `MenuBoard` mode, interacting with the **"Today's Special"** menu board in Hai Yo's restaurant (`vk06_01`, text IDs `1664` / `1666` via [TextDatabasePatch.cs](Patches/TextDatabasePatch.cs)) primes the next cook-off match on demand (`ApplyCooldownReduction()`), instead of automatically priming on every room transition (`Instant`).
- **Tetsu Bathhouse Flag Fix & Save Self-Healing ([S2CookOffLoopPatch.cs](Patches/S2CookOffLoopPatch.cs))**:
  - Removed the unintended clear of `event_flag[132]` bit `0x40` (`KITCHEN_TRIGGER_BYTE` / `FLAG_1062_BIT`) from `CheckAndResetCookOffs()` after defeating Jinkai (Match 12), which was deactivating Tetsu's hot bath in `vk06_00`.
  - Added automatic self-healing in `CheckAndResetCookOffs()` to restore `event_flag[132]` bit `0x40` for saves that already completed Match 12 under the earlier build (when Tetsu is recruited, `event_flag[128] & 0x01` is set, and `event_flag[134] & 0x01` is clear).
- **Epilogue Leona Tavern Crash Fix ([S2EpilogueLeonaPatch.cs](Patches/S2EpilogueLeonaPatch.cs))**:
  - Guarded `s2EpilogueLeona.ApplyForMap()` so flag spoofing (`event_flag[144]` bit `0x04`) only activates during the post-final-boss epilogue (`event_flag[143] & 0x01` set: Beast Rune defeated), preventing wrong `vk08` Map Init events and `MACHICON.EBGSet()` crashes during normal story scenes (such as solo Riou before L'Renouille).

### Stability & Core Engine
- **Submap Index Tracking**: Added `CurrentSubmapIndex` (`mno:`) parsing in `MACHICON_OnMapInitPatch` ([MapTrackingPatch.cs](Patches/MapTrackingPatch.cs)).

---

## [2026.11.20]

### Suikoden II Side Quests, Replay & Post-Game (`[05 Game : Suikoden 2]`)
- **Cook-Off Live Scoring Assistant**: Added a full cook-off scoring engine modeling all 12 judge taste profiles and 104 dishes, displaying a live on-screen rating card (`/20`) and optimal unlocked-recipe recommendations per course during dish selection (`ShowCookOffScoreHelper`), with accurate course tracking via `menu_step`.
- **Infinite Cook-Off Loop & Cooldown Removal**:
  - Automatically restarts the 12-chef cook-off circuit after defeating Jinkai while preserving all recipes and seasonings, with automatic queue self-healing to prevent opponent desyncs (`LoopCookOffMatches`).
  - Removes the 30-60 minute active gameplay cooldown between cook-off matches (`ReduceCookOffCooldown`).
- **Clive Quest Replay**: Automatically resets Clive's pursuit questline back to Lakewest upon entering Lakewest after completing the Sajah Village finale, allowing indefinite late-game replays (`LoopCliveQuest`).
- **Final Boss Gauntlet Replay**: Added configurable replay support for L'Renouille encounters (`LoopFinalBossGauntlet`, `ResetGauntletOnNextEntry`) with per-encounter toggles (`ReplayHighlandGuards`, `ReplayHanCunningham`, `ReplayLucia`, `ReplaySeedAndCulgan`, `ReplayBeastRune`).
- **Post-Final-Boss Epilogue Access**:
  - Restores Leona at Dunan Castle Tavern for party management during the epilogue (`EnableLeonaPostFinalBoss`).
  - Re-enables Dunan Castle minigames (such as Laundry & Gardens) during the epilogue (`EnableCastleMinigamesPostFinalBoss`).
- **Repeatable Guardian Deity Statue Rewards**: Re-arms the Guardian Deity blessing reward whenever the statue design is rebuilt or altered at Jude's workshop (`EnableRepeatStatueRewards`) and keeps the assembled 3D statue model visible instead of reverting to plain stone (`AlwaysKeepStatueAssembled`).
- **War Battle Formation Menu Sync**: Synchronized custom `S2WarAbilities.json` character stats and subunit bonuses (`bonusAttack`/`bonusDefense`) directly into Apple's Unit Formation & Team Change menu.

### Battle & Combat (`[06 Battle & Combat]`)
- **Battle Enemy HP Display & Typography (S1 & S2)**: Added live current/max enemy HP beneath enemy names and levels in the battle target selection window (`ShowEnemyHpInBattle`), and aligned S2 enemy name typography to native `25f` font sizing.
- **Battle Camera Zoom (S1 & S2)**: Added configurable combat camera zoom-out for a wider battlefield view (`EnableBattleCameraZoom`, `S1BattleCameraFovPercent`, `S2BattleCameraFovPercent`, defaulting to `125%`) with synchronized S2 `GroundCamera`/`FieldFrontCamera` alignment for front-layer status effects.
- **Memory Auto-Battle (S2)**: Remembers each character's last manually chosen command (Attack, Defend, or Rune/Magic — including Riou, ID `0`) across battles and replays it during Auto-Battle, automatically falling back to Attack if MP is depleted or the character is silenced (`EnableMemoryAutoBattle`).
- **Smart After-Battle Auto-Healing (S2)**: Automated post-battle recovery pipeline (`EnableSmartHealing`) that revives fallen allies with Sacrificial Jizo, cures Poison with Antitoxin, and heals HP deficits using all 5 healing items (Medicine, Mega Medicine, Kindness Drops, Kindness Rain, Healing Wind) with party-wide group healing priority, strict Party Bag scoping (preserving characters' personal equipped items), bit-masked charge decrementing, and stat-stone protection.
- **Command Rune Enhancements (S2)**:
  - Streamlined reusable command runes under `RemoveCommandRuneUseLimit` (Trick, Groundhog, Spider Slay, Angry Dragon) and `AlwaysAvailableAngryDragon`.
  - Refined `RemoveCommandRuneSelfUnbalance` into a language-independent boolean toggle covering all 8 authentic self-unbalancing physical command runes (Swallow, Fire Breath, Mayfly, White Tiger, Blue Drop, Twin Ring, Gozu, Trick) while preserving enemy and Unite attack unbalance.
- **Character Range Overrides (S2)**: Expanded default Medium-range (`M`) roster to include **Freed Y** and **Chuchara** alongside Kasumi, Luc, Mazus, Viki, Gantetsu, Badeaux, and Sierra (`S2CharacterRangeOverrides`).

### UI, Display & Performance
- **Save Slot Party Portraits Overhaul & Stutter Elimination (S1 & S2)**:
  - Added pre-generated persistent disk thumbnail caching (`thumb_{portraitId}.dds`/`.png`) and RAM preservation for instant menu scrolling.
  - Added negative lookup caching for missing portraits and bypassed redundant save-directory scans inside the Save/Load menu, eliminating menu stutter.
  - Fixed blank white-square portraits appearing after soft-resetting or returning to the title screen.
- **Disable UI Tips**: Added `DisableUITips` (`DisableUITipsPatch`) to hide `UI_Root/UI_Canvas_Root/UITips` overlay prompts.
- **Floating Borderless Window Mode & Display Settings UI Sync**: Restored true Win32 borderless windowed mode at arbitrary custom resolutions (`EnableBorderlessWindow`) and added `DisplaySettingsUiPatch` to keep the in-game display settings UI synchronized with borderless/resolution overrides.
- **Resolution Scaling Simplification**: Removed the redundant `EnableResolutionScaling` toggle; `ResolutionScale` now controls scaling directly (`1.0` = native).
- **Runtime Mouse Cursor Toggle**: Added live OS cursor visibility toggling without requiring a restart.

### Stability & Core Engine
- **Soft Reset Battle Fix (S2)**: Fixed a `NullReferenceException` when soft-resetting during battle.
- **Multi-Tier Game Context Detection**: Upgraded `GameDetection` to a 4-tier zero-latency architecture (active scene match, `SceneManager.sceneLoaded` dispatch, native memory validation, and on-demand resolution) to eliminate startup and scene-transition race conditions.
- **Log Spam Reduction**: Gated routine startup, battle, resolution, sound redirect, texture preload, and monitor logs behind `DetailedLogs` for clean default output.

### Plugin Consolidation & Companion Migrations
- **Plugin Realignment Called Off (Re-absorbed Standalone Plugins)**: The planned split into separate standalone plugins has been called off — `PKBattlePatch`, `PKButtonPrompts`, and `PKReplayPlus` have been folded back into `PKCore` for a simpler single-DLL installation. Added automatic legacy plugin detection (`DetectLegacyStandalonePlugins`) that skips built-in patches and logs a warning if any of the old standalone DLLs are still present in `BepInEx/plugins/`.
- **Controller Button Prompt Overrides (`GlobalControllerPromptPatch`)**: Restored built-in PlayStation/Xbox/Generic button prompt override support (`EnableButtonPrompts`, `ControllerPromptType`).
- **Removals & Migrations**:
  - Removed `EncounterNonePatch` (delegated to `Suikoden_Fix`).
  - Migrated `S1QuickRunePatch` to `PKRuneSagePlus` and moved `EventFlagLogger` out of `PKCore`.

---

## [2026.10.05]

- **Battle Enemy Level Display (Suikoden I & II)**:
  - Created [BattleEnemyLevelPatch.cs](Patches/BattleEnemyLevelPatch.cs) to display enemy levels in the battle target selection window (e.g. `Bonapart Lv.25`, `Highland Captain Lv.34`).
  - Implemented automatic level lookup from active battle combatants across both games:
    - **Suikoden I**: Reads `GSD1::BattleBase.battle_work` and `window_work` position mappings to retrieve monster levels from `monster_data_table`.
    - **Suikoden II**: Reads `GSD2::BattleParty` and `PM_DATA.monster_data.level` with front/back row formation slot indexing.
  - Dynamically configures TextMeshPro auto-sizing on the monster selection cell text (`leftText`) with single-line clamping (`enableWordWrapping = false`, `fontSizeMin = 13f`) to prevent truncation or line wrapping on longer enemy names.
  - Configurable via `ShowEnemyLevelInBattle` under `[02 User Interface]` (enabled by default).
- **Unlimited & Reusable Command Runes in Battle (Suikoden II)**:
  - Created [CommandRuneUnlimitedPatch.cs](Patches/CommandRuneUnlimitedPatch.cs) to remove the 1-use-per-battle lockouts on unique ability command runes:
    - **Meg & Gadget**: Trick / Gadget Rune (からくりの紋章 / Windup Doll ATK) is now reusable every turn.
    - **Millie & Bonaparte**: Groundhog Rune (モグラの紋章) is now reusable every turn.
    - **Shin**: Spider Slay Rune (八房の紋章 / 蜘蛛斬り) is now reusable every turn.
    - **Oulan**: Angry Dragon Rune (怒竜の紋章 / 狂竜 / 激怒) is now permanently available across every battle turn without requiring damage-triggered Fury or losing Fury status after execution.
  - Implemented multi-layered battle engine overrides:
    - Hooked `BattleManager.GetEmblMagicNum` and `PM_DATA.SpecialCanCheck` to enforce valid ability usage counts across turns.
    - Automatic `C_VARIA_DAT.mp` replenishment and `w_battle.tokusyu_sel_kaisu` / `tokusyu_sel_flag` state refresh during battle turn cycles.
    - Hooked `BattlePlayerCharacter.CalcIkariEnd` and `PlayerStatusClear` to preserve Oulan's Fury state (`0x20`).
  - Added dedicated BepInEx configuration options under `[05 Game : Suikoden 2]`:
    - `EnableUnlimitedCommandRunes` (Default: `true`)
    - `UnlimitedTrickRune` (Default: `true`)
    - `UnlimitedGroundhogRune` (Default: `true`)
    - `UnlimitedSpiderSlayRune` (Default: `true`)
    - `AlwaysAvailableAngryDragon` (Default: `true`)
- **Rune Unbalance Removal (Suikoden II)**:
  - Created [RuneUnbalancePatch.cs](Patches/RuneUnbalancePatch.cs) to disable the Unbalance status penalty and dizzy stars animation on physical ability runes (e.g. Titan, Falcon, Viper, Shrike, Swallow, Trick, Fire Breath, Mayfly, Lion, Unicorn, Pixie, Blue Drop).
- **Battle Party Max HP Display (Suikoden I & II)**:
  - Added configurable current / max HP display (`ShowBattleMaxHP`) in the battle party status window (e.g. `587/587` instead of just `587`).
  - Enabled dynamic auto-sizing on the HP text mesh (`m_hpText`) to ensure clean alignment without clipping or overflow on larger values (e.g. `999/999`).
- **Summon & Battle Magic Stutter Fix (Suikoden II)**:
  - Resolved severe frame drops, memory spikes, and crashes when casting summon spells (e.g. Pale Gate Rune) by removing intrusive Il2Cpp effect hooks and running summon animations natively.
- **Texture Engine Memory & Performance Fixes**:
  - Fixed a memory leak where temporary DDS textures accumulated in memory during gameplay.
  - Added in-memory file byte caching (`rawFileBytesCache`) to accelerate texture loading and eliminate duplicate disk I/O.
- **Battle Window Diagnostic Suite**:
  - Added internal runtime inspection tools (`BattleUnitWindowDiagnostics`) to diagnose battle party window hierarchies and UI text components across both games.

---

## [2026.09.15]

- **Battle Position Adjustments (Suikoden II)**:
  - Added configurable 6-character party formation spacing via `EnableBattlePositionAdjustments` and `S2BattlePositionPreset` (`wide`, `widest`, `default`).
  - Adjusts front/back row spacing and vertical slot offsets during Suikoden II battles so that back-row characters do not visually obstruct front-row party members.
  - Added `LogBattlePositions` diagnostics setting (disabled by default) to suppress verbose coordinate/offset logs unless explicitly enabled for debugging.
- **Character Battle Range Overrides (Suikoden II)**:
  - Added configurable weapon range modification via `S2CharacterRangeOverrides` in `BepInEx/config/faospark.pkcore.cfg` (enabled by `EnableCharacterRangeOverrides`).
  - Default enhancements change **Kasumi, Luc, Mazus, Viki, Gantetsu, Badeaux, and Sierra** from Short (`S`) to Medium (`M`) Range, allowing them to attack with physical weapons directly from the back row.
  - Automatically synchronizes `fcommand.range`, `s_phase.arms_range`, `G2_arms_range`, and native `arms_data` memory tables across battle, formation, tavern, and status UI screens.
  - Resolved party formation warnings (removes red `[X]` / `S` indicator over back-row platforms in Castle Tavern) and displays `M` in the Status menu.

- **Save Slot Party Member Portraits (Suikoden I & II)**:
  - Added visual party member mini portraits next to character level (`Txt_Lv`) in save and load menu slots (`ShowSaveSlotPartyPortraits` configuration option).
  - High-performance in-memory portrait caching ensuring 0ms lookups after initial load, prioritizing crisp custom textures from `PKCore/Textures/` over native sprites.
  - **Suikoden I Integration**:
    - Hooked `UISaveLoad1.Init` and dynamic slot virtualization (`UISaveLoadSlot.UpdateItem` / `UISaveLoadBase.OnUpdateItem`).
    - Resolved party member codes (`chara_code`) across in-memory save data (`UISaveLoad1.Inst.saveDataList`), native temp saves (`SaveDataManager.TmpSavePath`), and decrypted JSON fallbacks.
    - Integrated `Ws_face_c.CharacterIDConvertToFaceIDStatic` for character ID to Face ID mapping to support standard Suikoden I portrait indexing (e.g. `fp_gsd1_000` for Joshua Levenheit, Tir McDohl, etc.).
    - Added textured candidate resolution supporting `fp_gsd1_{faceId:D3}`, `fp_gsd1_{faceId}`, `fp_{faceId:D3}`, and `fp_gsd1_{charId:D3}` variants.
  - **Suikoden II Integration**:
    - Hooked `UISaveLoad2.Init` and party member array (`party_cha_no`) via `UISaveLoad2.Inst.saveDataList`, `GSD2SaveData.TmpSavePath`, and native `ImageLoader` fallback.
  - Isolated cached portrait keys per game (`$"{game}_{charId}"`) to prevent portrait collisions between Suikoden I and Suikoden II during the same session.

- **Battle Engine & Targeting Stability**:
  - Removed intrusive `PM_DATA` check postfixes (`AttackCanCheck`, `MokuhyoCanCheck`, `CheckRowFormation`) to eliminate battle state machine freezes, enabling native enemy target selection and animation flow.
- **Live Configuration Hot-Reloading**:
  - Added real-time event listeners for `SettingChanged` on `S2CharacterRangeOverrides` and `EnableCharacterRangeOverrides`, allowing on-the-fly configuration updates via BepInEx Configuration Manager or UnityExplorer without restarting the game.
- **DDS Portrait Format & Directory Search (Fix for previous update oversight)**:
  - Fixed an issue where converting textures to `.dds` format in the previous update caused custom portraits and UI masks to stop loading (previously only `.png` was supported).
  - Added full DDS format support (BC1/BC3/BC7) to the NPC & Dialogue Portrait System using `AssetLoader`.
  - Added recursive directory searching across both `Portraits/` and `NPCPortraits/` subfolders within `Textures/GSD1/`, `Textures/GSD2/`, `Textures/`, and `00-Mods/`.
  - Preserved native in-game portraits in Event Viewer and cutscenes: missing custom emotion/expression variants will no longer overwrite original dialogue faces with question mark fallbacks (`fp_219`).
- **UI Mask Replacement Pipeline**:
  - Updated `DisablePortraitDialogMask.cs` to use the unified custom texture pipeline, adding DDS texture support for custom mask replacements.
- **Activation Log Spam Reduction**:
  - Deduplicated sprite and mesh texture replacement logging in `GameObjectPatch.cs` during background manager and scene activations to prevent repeated messages for duplicate environment assets (e.g. repeated trees).

---

## [2026.03.01] - 2026-03-22

- **PSP Launcher UI**:
  - Added `PSPLauncher` configuration option (off by default) to recreate the PSP Launcher interface.
- **Enhanced Gallery UI**:
  - Added `EnhancedGallery` configuration option (enabled by default) inspired by the PSP version to replace Movies, Events, and Sounds gallery backgrounds with custom textures independently of the PSP launcher mode.
- **BGM Replacement System**:
  - Added non-destructive Background Music replacement support for swapping music without modifying game files.
  - Place `.acb` / `.awb` audio files under `PKCore/00-Mods/<ModName>/Sound/`.
- **Better Launcher BGM**:
  - Included `BetterLauncherBGM` (enabled by default), replacing the launcher ambient music with Suikoden 2's adventure start theme as a reference implementation.
- **Modular 00-Mods Directory Structure**:
  - Relocated `00-Mods` to the root of PKCore for enhanced visibility and ease of use.
  - Expanded mod support beyond textures to include texture, sound, dialogue, and war battle customization packages.
  - Moved Suikoden 2 war battle assets to `PKS2` to allow individual toggling.
- **Suikoden 1 Dialogue & Portrait System**:
  - Full portrait injection support for Suikoden 1 with custom name display in dialog boxes for unnamed NPCs.
  - Fixed portrait display logic for named characters during story-based name changes (e.g. Kanaan and Viktor dialogue scenes).
  - Added custom portraits for Grady, Assassin (Iga), Rosh, Elder Dwarf (Durin), Elven Elder (Soveliss), Imperial Guard, and Zombie (Andie).
  - Split dialogue override loading per game (`TextDB_GSD1` / `TextDB_GSD2`) to prevent cross-game message ID collisions.
- **Visual & Location Polish**:
  - Foliage overhaul for Magician's Island.
  - Removed unnecessary mask overlays in Dragon's Den for improved visibility.
  - Transferred menu and object strings from Reworded+ into PKCore.
  - Converted performance-critical textures to `.dds` format.
  - Renamed `DisablePortraitDialogMaskPortraitDialog` to `DisablePortraitDialogMask`.
  - Revised Project Kyaro sprites for young Riou, Jowy, Nanami, Teo (1v1 duel sprite), and Kasios (instrument playing).

---

## [2026.02.2] - 2026-02-17

- **Dialogue Placeholders**:
  - Added dynamic parsing of text placeholders to reflect custom names of protagonists and headquarters from save files.
- **Texture Discovery & Logging**:
  - Restored `LogReplaceableTextures` configuration toggle to give users control over detailed log volume when logging text IDs.
  - Custom texture patch logging now outputs exact file index names instead of indexed variants.
  - Removed obsolete texture filename sanitization that previously caused hash collisions.
- **Portrait & Mask Refactoring**:
  - Renamed `NPCPortraits` class to `PortraitSystemPatch` to represent broader functionality.
  - Renamed `DisableMask` to `DisablePortraitDialogMask` for clarity.
  - Removed deprecated `ReactionMonitor`.
- **Window Management**:
  - Replaced internal borderless window patch with recommendation to use Unity's native `-popupwindow` launch parameter.
- **Suikoden 1 UI**:
  - Refined Suikoden 1 dialog scaling calculations.

---

## [2026.02.0] - 2026-02-09

- **Reaction Portrait UI**:
  - Enhanced visual presentation with smooth fade-in animation, removed purple background artifact, and standardized dimensions (300x300 at x:636.85, y:-262.34).
- **Log Spam Reduction**:
  - Suppressed `DisablePortraitDialogMask` log spam, routing messages only when `DetailedTextureLog` is active.
  - Coalesced repeated sprite variations in `GRSpriteRenderer` (e.g. `person_vj10_01_XX`) into single aggregated log entries.
- **Dialogue & Config Fixes**:
  - Fixed CS0029 compilation error in `ModConfiguration.cs`.
  - Removed obsolete dialog chaining functionality (Interceptor Pattern).
  - Reverted experimental multi-character support for Jowy's disguise.

---

## [2026.01.1] - 2026-02-05

- **World Map Visual Improvements**:
  - Disabled `sm_wk_cloud` objects to remove visual clutter and artifacts on the world map.
  - Corrected sunray glow rendering for consistent lighting.
- **Configuration Cleanup**:
  - Moved developer debug options (`LogReplaceableTextures`, `LogTexturePaths`) to internal hidden settings.
- **Caching Documentation**:
  - Updated `Caching.md` with technical documentation on priority layers, DDS compression handling, and memory persistence.

---

## [2026.01.0] - 2026-01-31

- **SpriteAtlas Loose File Interception**:
  - Implemented postfix interception for Unity SpriteAtlas, allowing runtime replacement of packed sprites using loose external texture files.
- **Minimal UI & Selective Filtering**:
  - Added `MinimalUI` boolean option to control minimal UI texture variant loading.
  - Implemented selective texture filtering system for Project Kyaro, Launcher, and Minimal UI assets.
  - Enhanced cache invalidation to track `MinimalUI` state.
- **UI Scaling & Dialog Simplification**:
  - Refactored `DialogBoxScale` to boolean `ScaleDownDialogBox` (`false` = normal, `true` = 80% compact size).
  - Improved `MenuTopPartyStatus` texture refresh with `UIMainMenu.Open` hook for proper atlas updating.
  - Enhanced menu transformation logic and footer container handling.
- **Performance & Diagnostics**:
  - Added `HashSet` tracking in `TextDatabasePatch` to eliminate duplicate runtime log entries.
  - Streamlined portrait directory scanning and loading performance.
  - Fixed save point replacement log message formatting.
  - Simplified battle sprite detection in `DisableSpritePostProcessingPatch`.
  - Upgraded core asset loader with asynchronous operations and DDS support.
- **Version Numbering**:
  - Adopted year-based versioning format (`YYYY.MM.MINOR`) for clearer release tracking.

---

## [2.1.0] - 2026-01-23

- **Native DDS Support**:
  - Pre-compressed `.dds` (BC1/BC3/BC7) texture loading for reduced VRAM usage and faster startup times.
- **Manifest Caching**:
  - XML-based texture index cache system dramatically reducing startup loading times.
- **SMAA Anti-Aliasing**:
  - High-quality Subpixel Morphological Anti-Aliasing applied to the main camera (`SMAAQuality`).
- **Custom NPC Portraits & Dialogue Overrides**:
  - High-resolution portrait injection system for NPCs lacking base-game portraits (`PKCore/NPCPortraits/`).
  - JSON-based dialogue replacement system with custom speaker injection via `<speaker:Name>` tags.
- **Visual Enhancements**:
  - Portrait mask removal (`DisablePortraitDialogMask`) disabling the `Face_Mask_01` overlay.
  - Restored full color to Suikoden 2 intros and flashbacks (`ColoredIntroAndFlashbacks`).
  - Classic PSX-style fullscreen Save/Load interface for Suikoden 2 (`ClassicSaveWindow`).
  - Save point customization with 5 color options (`SavePointColor`) and glow toggle (`DisableSavePointGlow`).
- **Specialized Suikoden 2 Support**:
  - `SummonMonitor` system for replacing summon effect textures (`Eff_tex_Summon_*`).
  - Configurable war battle character stats and abilities via `PKCore/Config/S2WarAbilities.json`.
  - Texture variants for Tir's running animation (`TirRunTexture`) and Mercenary Fortress fence (`MercFortFence`).
- **UI Scaling**:
  - Compact dialog box sizing (`ScaleDownDialogBox`) and compact main menu layout (`ScaledDownMenu`).
  - Borderless fullscreen window mode and cursor visibility toggle (`ShowMouseCursor`).

---

## [2.0.0] - 2025-12-23

- **Save Point Customization**:
  - 5 selectable color options (blue, red, yellow, pink, green, default) via `SavePointColor` with automatic fallback.
  - Option to disable save point orb glow effect via `DisableSavePointGlow`.
- **Config-Aware Manifest Caching**:
  - Texture cache tracks configuration changes (`LoadLauncherUITextures`, `SavePointColor`, `EnableProjectKyaroSprites`) and automatically rebuilds without requiring manual file deletion.
- **Centralized Texture Variant System**:
  - Added unified `TextureOptions.GetTextureNameWithVariant()` handler for organized texture variant lookup.

---

## [1.6.0] - 2025-12-20

- **Project Rebranding**:
  - Rebranded from `PKextended` (`faospark.pkextended`) to **`PKCore`** (`faospark.pkcore`).
  - Updated paths: `BepInEx/plugins/PKCore/Textures/` and `PKCore.dll`.
- **Priority Override System**:
  - Added `00-Mods/` root folder with highest priority over base textures, allowing modular add-on packs.
- **Logging Optimizations**:
  - Deduplicated texture replacement logs to log only once per texture.
  - Startup shows aggregate indexed count instead of listing every file (detailed list available when `DetailedLogs = true`).
- **Bath Backgrounds**:
  - Added support for custom bath background sprite replacement.

---

## [1.5.0 - 1.5.1] - 2025-12-16

- **Custom PNG/JPG/TGA Texture Replacement**:
  - Runtime texture injection for UI elements, event backgrounds, and static sprites.
  - Automatic subfolder scanning under `PKCore/Textures/`.
  - Added `LogReplaceableTextures` discovery helper to inspect replaceable sprite names.
- **Controller Prompt Override System**:
  - Global button prompt override for PlayStation 4 (`_01`), PlayStation 5 (`_02`), and Xbox/Generic (`_00`).
  - Patches `UnityEngine.UI.Image.sprite` setter across menus, battles, dialogues, and minigames.
  - Smart minigame button sequence cycle conversion.

---

## [1.0.0] - 2025-12-01

- **Granular Sprite Filtering**:
  - Bilinear, Trilinear, Anisotropic (up to 8x), and Mipmap bias controls tailored for Project Kyaro HD upscaled sprites.
- **Resolution Scaling**:
  - Dynamic internal rendering resolution multiplier (0.5x to 2.0x) without requiring game restarts.
- **Borderless Fullscreen**:
  - Native window frame removal and multi-monitor borderless display support.
- **Sprite Post-Processing Isolation**:
  - Selectively removes bloom and vignette distortion from character sprites to eliminate outline and seam artifacts during battles and exploration.
