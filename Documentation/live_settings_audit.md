# PKCore Live Settings Audit & Backlog

Reference inventory of all [ModConfiguration.cs](../ModConfiguration.cs) options — which ones are already live in-game / on the Title Screen, and which ones remain config-only in `PKCore.cfg` for future reassessment.

---

## 1. Currently Live in Settings UI

### Title Screen — Settings 2 ([LauncherSettings2UiPatch.cs](../Patches/LauncherSettings2UiPatch.cs))
| Setting Label | Config Key | Options | Notes |
| :--- | :--- | :--- | :--- |
| **New Game+** | `EnableNewGamePlus` | `Off` / `On` | Unified S1 & S2 Title Screen New Game+ toggle |
| **Sprite Mode** | `SpriteMode` | `Smooth` / `Pixel` | Live-switches HD sprites, filtering, SMAA, post-processing |

### In-Game Settings ([InGameSettingsUiPatch.cs](../Patches/InGameSettingsUiPatch.cs))
| Section | Setting Label | Config Key | Scope |
| :--- | :--- | :--- | :--- |
| **Controls** | **Button Prompts** | `ControllerPromptType` | S1 & S2 (hidden if external `PKButtonPrompts` is installed) |
| **Visuals** | **Color Grading (LUT)** | `DisableLUT` | S1 & S2 |
| **Visuals** | **Save Point Color** | `SavePointColor` | S1 & S2 |
| **Visuals** | **Save Point Glow** | `SavePointGlow` | S1 & S2 (`Off` / `Vanilla` / `Enhanced`) |
| **World Map** | **World Map Clouds** | `DisableWorldMapClouds` | S1 & S2 |
| **World Map** | **World Map Sunrays** | `DisableWorldMapSunrays` | S1 & S2 |
| **World Map** | **Live Minimap** | `EnableLiveMiniMap` | S1 & S2 |
| **UI & Menus** | **Launcher** | `PSPLauncher` / `BetaLauncher` | `Default` / `Beta` / `PSP` |
| **UI & Menus** | **Classic Window Set** | `ClassicDefaultWindow` | S1 & S2 |
| **UI & Menus** | **Enhanced Save Window** | `EnhancedSaveWindow` | S1 & S2 |
| **UI & Menus** | **Minimal UI** | `MinimalUI` | S1 & S2 |
| **UI & Menus** | **Scaled-Down Menu** | `ScaledDownMenu` | S1 & S2 |
| **UI & Menus** | **Dialog Box Size** | `ScaleDownDialogBox` | S1 & S2 |
| **UI & Menus** | **Stats Unite Box** | `ShowStatsMenuUniteInfo` | S1 & S2 |
| **Battle** | **Battle Camera Zoom** | `S1BattleCameraFovPercent` / `S2BattleCameraFovPercent` | S1 & S2 |
| **Battle** | **Battle Position** | `S2BattlePositionPreset` | S1 & S2 |
| **Battle** | **Battle UI Tips** | `DisableUITips` | S1 & S2 |
| **Battle** | **Battle Max HP** | `ShowBattleMaxHP` | S1 & S2 (hidden if external `PKBattlePatch` is installed) |
| **Battle** | **Enemy Level** | `ShowEnemyLevelInBattle` | S1 & S2 (hidden if external `PKBattlePatch` is installed) |
| **Battle** | **Enemy HP** | `ShowEnemyHpInBattle` | S1 & S2 (hidden if external `PKBattlePatch` is installed) |
| **Suikoden I** | **Alternative Run** | `TirRunTexture` | S1 only |
| **Suikoden I** | **Scaled-Down World Map** | `S1ScaledDownWorldMap` | S1 only |
| **Suikoden I** | **Apple Party Switch** | `EnableS1ApplePartySwitch` | S1 only |
| **Suikoden I** | **Extra Event Viewer** | `EnableS1ExtraEventViewer` | S1 only |
| **Suikoden I** | **Additional Event Effects** | `EnableS1AdditionalEventEffects` | S1 only (`S1VaadBanishEffectPatch` + `S1NightMontageBgmPatch`) |
| **Suikoden II** | **Colored Intro** | `ColoredIntro` | S2 only |
| **Suikoden II** | **Colored Flashbacks** | `ColoredFlashbacks` | S2 only |
| **Suikoden II** | **Large Encounters** | `S2LargeEncounterMode` | S2 only (`Normal` / `Increased` / `Highest`) |
| **Suikoden II** | **Cooking Helper** | `ShowCookOffScoreHelper` | S2 only |
| **Suikoden II** | **Loop Cook-Off Matches** | `LoopCookOffMatches` | S2 only |
| **Suikoden II** | **Cook-Off Cooldown** | `ReduceCookOffCooldown` | S2 only (`Off` / `Instant` / `Menu Board`) |
| **Suikoden II** | **Hai Yo All Seasonings** | `EnableHaiYoAllSeasonings` | S2 only |
| **Suikoden II** | **Rope Climb: Hold R1 = 6** | `S2RopeClimbingHoldR1RollSix` | S2 only |
| **Suikoden II** | **Rope Climb: Winner Takes All** | `S2RopeClimbingWinnerTakesAll` | S2 only |
| **Suikoden II** | **Independent Bath Upgrade** | `EnableIndependentBathUpgrade` | S2 only |
| **Suikoden II** | **Repeat Statue Rewards** | `EnableRepeatStatueRewards` | S2 only |
| **Suikoden II** | **Keep Statue Assembled** | `AlwaysKeepStatueAssembled` | S2 only |
| **Suikoden II** | **Loop Clive's Quest** | `LoopCliveQuest` | S2 only |
| **Suikoden II** | **Loop Final Boss Gauntlet** | `LoopFinalBossGauntlet` | S2 only |
| **Suikoden II** | **Post-Game Leona** | `EnableLeonaPostFinalBoss` | S2 only |
| **Suikoden II** | **Post-Game Castle Minigames** | `EnableCastleMinigamesPostFinalBoss` | S2 only |
| **Suikoden II** | **Memory Auto-Battle** | `EnableMemoryAutoBattle` | S2 only (hidden if external `PKBattlePatch` is installed) |
| **Suikoden II** | **Smart Healing** | `EnableSmartHealing` | S2 only (hidden if external `PKBattlePatch` is installed) |
| **Suikoden II** | **NPC Bath Visitors** | *(external `PKS2BathNPCPatch`)* | S2 only (shown when mod installed) |
| **Suikoden II** | **Kraken Dialogue** | *(external `SquidFam`)* | S2 only (shown when mod installed) |
| **Display** | **Resolution Scale** | `ResolutionScale` | S1 & S2 |

---

## 2. Remaining Options Not Yet in Live Settings

### A. UI, Visuals & Audio
| Config Key | Default | Scope | Reassessment Notes |
| :--- | :--- | :--- | :--- |
| `DisablePortraitDialogMask` | `false` | S1 & S2 | Good UI toggle candidate; currently filters `Face_Mask_01` at startup in `Plugin.cs`. |
| `EnablePortraitSystem` | `true` | S1 & S2 | Custom NPC portraits (`NPCPortraits/`); easy toggle candidate if players want vanilla NPC portraits. |
| `EnhancedGallery` | `true` | Launcher | Launcher gallery visuals; best kept in config or Settings 2. |
| `BetterLauncherBGM` | `true` | Launcher | Launcher audio; best kept in config or Settings 2. |
| `CustomLanguagePack` | `""` | Global | Startup text overlay + font loader; could become a Settings 2 language pack selector later, or stay config-only. |

### B. Suikoden I
| Config Key | Default | Scope | Reassessment Notes |
| :--- | :--- | :--- | :--- |
| `EnableS1CustomObjectInsertion` | `true` | S1 | Map-load object injection (`S1CustomObjectTexture.json`); easy toggle if needed, low user demand to flip mid-play. |

### C. Suikoden II — Content, Minigames & Post-Game
| Config Key | Default | Scope | Reassessment Notes |
| :--- | :--- | :--- | :--- |
| `MercFortFence` | `"default"` | S2 | Free-form string suffix for custom textures; config-only unless given fixed presets. |
| `EnableS2CustomObjectInsertion` | `true` | S2 | Map-load object injection (`S2CustomObjectTexture.json`). |
| `EnableWarAbilityMod` | `true` | S2 | Custom war abilities (`S2WarAbilities.json`); good candidate if players want vanilla war balance. |
| `EnableSaveKiba` | `true` | S2 | Story/108-Star feature; good candidate if players want a purist toggle. |
| `EnableSquirrelSquadEndingCards` | `true` | S2 | Ending cards addition. |
| `ResetGauntletOnNextEntry` | `false` | S2 | One-shot trigger; config-only. |
| `ReplayHighlandGuards` | `false` | S2 | Fine-grained L'Renouille replay sub-toggle; config-only. |
| `ReplayHanCunningham` | `true` | S2 | Fine-grained L'Renouille replay sub-toggle; config-only. |
| `ReplayLucia` | `true` | S2 | Fine-grained L'Renouille replay sub-toggle; config-only. |
| `ReplaySeedAndCulgan` | `true` | S2 | Fine-grained L'Renouille replay sub-toggle; config-only. |
| `ReplayBeastRune` | `true` | S2 | Fine-grained L'Renouille replay sub-toggle; config-only. |
| `EnableKyaroDebugRunes` | `false` | S2 | `[Joke Patch]` — keep config-only. |

### D. Suikoden II — Combat Balance & Cheats
| Config Key | Default | Scope | Reassessment Notes |
| :--- | :--- | :--- | :--- |
| `RemoveCommandRuneUseLimit` | `true` | S2 | Combat balance tweak. |
| `AlwaysAvailableAngryDragon` | `true` | S2 | Combat balance tweak. |
| `RemoveCommandRuneSelfUnbalance` | `true` | S2 | Combat balance tweak. |
| `EnableCharacterRangeOverrides` | `true` | S2 | Combat balance tweak (paired with `S2CharacterRangeOverrides` string). |
| `S2CharacterRangeOverrides` | *(string)* | S2 | Free-form `Character:Range` list; config-only. |
| `EnhanceBrightShieldRune` | `true` | S2 | Combat balance tweak. |
| `EnableMedicineRuneDragonIncense` | `true` | S2 | Combat balance tweak. |
| `EnhanceFemaleCombatants` | `true` | S2 | Stat growth rebalance (modifies party stats on load); better config-only. |
| `EnhanceLowTierStatGrowth` | `true` | S2 | Stat growth rebalance (modifies party stats on load); better config-only. |
| `UnlockHeroRuneSpells` | `false` | S1 & S2 | `[GameShark Cheat]` — keep config-only. |

### E. Performance, Utility & Diagnostics (Config-Only by Nature)
| Config Key | Default | Notes |
| :--- | :--- | :--- |
| `EnableTextureManifestCache` | `false` | Startup cache |
| `EnableMemoryCaching` | `true` | Memory management ("never turn this off") |
| `ShowMouseCursor` | `false` | Window utility |
| `EnableBorderlessWindow` | `false` | Window utility (used by `DisplaySettingsUiPatch`) |
| `DetailedLogs` | `false` | Diagnostics |
| `LogReplaceableTextures` | `false` | Diagnostics |
| `LogTextIDs` | `false` | Diagnostics |
| `DumpAllLanguageTexts` | `false` | One-shot text dumper |
| `EnableDebugMenu2` | `false` | Experimental debug menu |
| `ShowLiveMiniMap` | `true` | Runtime state persisted automatically by Square button |

---

## 3. Future Revisit Notes
- **Suikoden I compatibility for `EnableMemoryAutoBattle` and `EnableSmartHealing`**: Currently S2-only (`GSD2::BattleManager` / `GSD2::G2_SYS`) and placed under the **Suikoden II** section in `InGameSettingsUiPatch.cs`. Once S1 support is implemented, move both rows up to the shared **Battle** section.
- **Launcher 3-way selector in Settings 2 (`Default` / `Beta` / `PSP`)**: Fold `LoadLauncherUITextures` (unused/beta launcher UI textures from `Textures/launcher/` & `Launcher-Mod`) into `LauncherSettings2UiPatch`'s **Launcher** row alongside `PSPLauncher`, with live launcher texture refresh when switching between `Default` and `Beta`.
- **High-value future live UI candidates** (if we want another polish pass later):
  - `DisableSavePointGlow` (Visuals)
  - `DisablePortraitDialogMask` (UI & Menus)
  - `ReduceCookOffCooldown` (`Off` / `Instant` / `MenuBoard`) & `LoopCookOffMatches` (Suikoden II)
  - `EnableSaveKiba` (Suikoden II)
