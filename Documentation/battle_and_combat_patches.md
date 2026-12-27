# Battle & Combat Patches Reference — PKCore

> Originally documented in the standalone `PKBattlePatch` plugin, now built directly into **PKCore** under `[06 Battle & Combat]`.

---

## Patches Overview

| Patch | Scope | Notes |
| :--- | :---: | :--- |
| `BattleEnemyLevelPatch.cs` | S1 + S2 | Formats enemy level and secondary HP line in the battle target selection window. |
| `BattlePartyHPPatch.cs` | S1 + S2 | Expands party status HP display to `Current/Max` with adjusted bounds. |
| `MemoryAutoBattlePatch.cs` | S1 + S2 | Records manual combat commands (Attack, Defend, Runes) and replays them during Auto-Battle (Omakase), falling back to Attack if MP is depleted or silenced. |
| `SmartHealingPatch.cs` | S1 + S2 | Post-battle triage (Antitoxin → Medicine / Mega Medicine, plus S2 Fried Tacos / Kindness / Healing Wind scrolls) without consuming Sacrificial Jizos. |
| `S2LargeEncounterPatch.cs` | S2 | Scales random encounter formation sizes (`Normal`, `Increased`, `Highest`) without touching scripted or boss battles. |
| `BattlePositionPatch.cs` | S2 | Adjusts 6-character formation offsets (`default`, `wide`, `widest`) so back-row sprites do not obscure front-row characters. |
| `BattleCameraZoomPatch.cs` | S1 + S2 | Scales S1 `BattleBase.cameraDefPos.z` (`-1100.0` baseline) and S2 `Field.DEFAULT_CAMERA_FOV_SIZE` (`15.0` baseline) according to `S1BattleCameraFovPercent` / `S2BattleCameraFovPercent` (default `125%`). |
| `CommandRuneReusePatch.cs` | S2 | Removes the 1-use-per-battle limit on character command runes (Meg Trick, Millie Groundhog, Shin Spider Slay, Oulan Angry Dragon) and optionally allows Angry Dragon without taking damage / losing Fury. |
| `CommandRuneSelfUnbalancePatch.cs` | S2 | Uses a `[ThreadStatic]` caster scope around `BattlePlayerCharacter.SpcDamageFunc(byte embl_no, byte magi_no)` (Prefix + Finalizer) to suppress only `PM_DATA.StatusSet(battle_h.SC_UNVALA)` (`7`) on the active caster when executing the 8 self-unbalancing physical command runes (Swallow, Fire Breath, Mayfly, White Tiger, Blue Drop, Twin Ring, Gozu, Trick), with zero table mutations and full preservation of enemy-inflicted and Unite Unbalance. |
| `CharacterRangePatch.cs` | S2 | Applies per-character weapon range overrides (`S`/`M`/`L`). See [Suikoden II Character Battle Ranges](suikoden_2_character_battle_ranges.md). |
| `S2BrightShieldEnhancementPatch.cs` | S2 | Enhances the Bright Shield Rune: promotes Riou's Bright Shield affinity to Rank A (+40%), Great Blessing also applies Clay Guardian (1.5x DEF), Shining Light doubles base damage and adds 2x current recruit count, and Battle Oath has a 50% chance to apply Awakened alongside Anger. |
| `S2AlertRuneEnhancementPatch.cs` | S2 | Makes the Alert Rune grant permanent Awakened (Magic Boost) from Turn 1 for the entire battle; stacks with the Fury Rune with a purple aura glow. |
| `S2RuneAffinityPanelPatch.cs` | S2 | Displays an Elemental Rune Affinities panel below the equipped runes box on the Suikoden II Runes menu showing rank letters for all 8 elements. |
| `S2MedicineRuneDragonIncensePatch.cs` | S2 | Allows the Medicine Rune to automatically trigger an equipped Dragon Incense / Dragon Censer (prioritized over Mega Medicine and Medicine) without consuming it. |
| `S2FemaleCombatantPatch.cs` | S2 | Brings Nanami's POW/HP growth on par with Riou, gives all 23 female combatants +1 HP growth type (cap 8) and minimum DEF type 4, and self-corrects existing saves. See [Suikoden II Stat Growth Research](suikoden_2_stat_growth_research.md). |
| `S2LowTierStatGrowthPatch.cs` | S2 | Rebalances stat/HP growth for the 10 weakest playable combatants, fixes Chuchara's vanilla Lv 80+ Type-14 index bug, and self-heals existing saves. See [Suikoden II Stat Growth Research](suikoden_2_stat_growth_research.md). |
| `HeroRuneSpellUnlockPatch.cs` | S1 + S2 | `[GameShark Cheat]` (off by default) Unlocks Tir's Soul Eater Lv2–4 spells (S1) and Riou's Bright Shield Lv4 Forgiver Sign (S2) without story flags or save edits. |
| `S2SoftResetBattleFixPatch.cs` | S2 | Guards `BATTLE_WORK.PreRelease` against a `NullReferenceException` when soft-resetting during battle. |
| `BattleUnitWindowDiagnostics.cs` | S1 + S2 | Optional battle party window hierarchy/layout diagnostics (hidden internal flag `LogBattleUnitWindow`). |

---

## Configuration Reference (`BepInEx/config/faospark.pkcore.cfg`)

```ini
[06 Battle & Combat]
ShowBattleMaxHP = true                  # Show Current/Max HP in party status window (S1 & S2)
ShowEnemyLevelInBattle = true           # Show enemy level in target selection window (S1 & S2)
ShowEnemyHpInBattle = true              # Show enemy HP Current/Max line in target selection window (S1 & S2)
EnableMemoryAutoBattle = true           # Repeat last manual command during Auto-Battle (S1 & S2)
EnableSmartHealing = true               # Auto-cure Poison and heal wounds after battle without consuming Jizos (S1 & S2)
S2LargeEncounterMode = Normal           # Encounter size: Normal, Increased, or Highest (S2)
EnableBattlePositionAdjustments = true  # Adjust 6-character formation spacing (S2)
S2BattlePositionPreset = wide           # Formation preset: default, wide, or widest
EnableBattleCameraZoom = true           # Enable wider battle camera FOV (S1 & S2)
S1BattleCameraFovPercent = 125          # S1 battle camera zoom % (100 = vanilla -1100.0)
S2BattleCameraFovPercent = 125          # S2 battle camera zoom % (100 = vanilla 15.0 FOV)
RemoveCommandRuneUseLimit = true        # Remove 1-use-per-battle limit on character command runes (S2)
AlwaysAvailableAngryDragon = true       # Angry Dragon Rune always usable without damage/Fury loss (Oulan)
RemoveCommandRuneSelfUnbalance = true   # Remove self-unbalance penalty on whitelisted ability runes (S2)
EnableCharacterRangeOverrides = true    # Enable per-character weapon range overrides (S2)
S2CharacterRangeOverrides = Kasumi:M, Luc:M, Mazus:M, Viki:M, Gantetsu:M, Badeaux:M, Sierra:M, Freed Y:M, Chuchara:M
EnhanceBrightShieldRune = true          # Enhance Bright Shield Rune spells (Rank A affinity, Great Blessing, Shining Light, Battle Oath)
EnhanceAlertRune = true                 # Alert Rune grants permanent Awakened from Turn 1; stacks with Fury (S2)
EnableMedicineRuneDragonIncense = true  # Medicine Rune auto-triggers equipped Dragon Incense without consuming it (S2)
EnhanceFemaleCombatants = true          # Rebalance female combatant HP/DEF growth + Nanami POW/HP parity (S2)
EnhanceLowTierStatGrowth = true         # Rebalance 10 weakest combatants + fix Chuchara Lv 80+ Type-14 bug (S2)
UnlockHeroRuneSpells = false            # [GameShark Cheat] Unlock S1 Soul Eater Lv2-4 & S2 Bright Shield Lv4 (off by default)

```

```ini
[02 User Interface]
ShowRuneAffinitiesInMenu = true         # Show Elemental Rune Affinities panel on S2 Runes menu
```

*(Note: `LogBattleUnitWindow` is now a hardcoded hidden internal flag in `ModConfiguration.cs`, and `LogBattlePositions` has been removed.)*
