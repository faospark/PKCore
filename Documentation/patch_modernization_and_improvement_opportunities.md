# PKCore Patch Modernization & Improvement Opportunities

## Overview

This document catalogs opportunities to modernize, optimize, and harden existing `PKCore` patches using the newer tooling and shared infrastructure now available in the workspace:

- **Native Rust analysis CLI (`suikotool.exe`)**: `sym.bat`, `disasm.bat`, `binary_scanner.bat`, `meta_query.bat`, `mobo_query.bat`, `save_inspector.bat`, and REA targeted decompilation.
- **Shared PKCore infrastructure**: `MACHICON_OnMapInitPatch` (`CurrentMapId`, `OnMapChangedEvent`), `TextMasterData.CurrentLanguage`, and statically typed `extern alias GSD1;` / `extern alias GSD2;` bindings.

---

## 1. Eliminate Per-Frame Polling & `GameObject.Find` Loops

Older patches that predate `symbols.db` and `MACHICON_OnMapInitPatch` still poll the Unity scene graph in `Update()`. Replacing them with event-driven Harmony hooks removes unnecessary per-frame work and makes them less fragile.

- [ ] **[MenuScale.cs](../Patches/MenuScale.cs) & [Plugin.cs](../Plugin.cs)**
  - **Current behavior**: `MenuScalePatch.ApplyLauncherConfigScaling()` is called unconditionally every frame in `Plugin.Update()`, running `GameObject.Find("Launcher_Root_Variant(Clone)/Launcher_Root_UI/UI_Canvas")` even during Suikoden I & II gameplay.
  - **Improvement**: Hook the launcher config / language-select window open method directly (via `sym.bat`), or gate strictly to the `Main` scene and window `OnEnable`.

- [ ] **[CovertMissionPortraitMonitor.cs](../Patches/CovertMissionPortraitMonitor.cs)**
  - **Current behavior**: Spawns a persistent `DontDestroyOnLoad` `MonoBehaviour` that calls `GameObject.Find("vc30_01(Clone)")` and `GameObject.Find("vc08_00(Clone)")` every 1.0s across the entire game.
  - **Improvement**: Remove the polling `MonoBehaviour` and subscribe to `MACHICON_OnMapInitPatch.OnMapChangedEvent`, checking `CurrentMapId` (and optionally the exact covert-mission `event_flag` verified via `mobo_query.bat`).

- [ ] **[S2CookOffPortraitMonitor.cs](../Patches/S2CookOffPortraitMonitor.cs)**
  - **Current behavior**: Polls `GameObject.Find("AppRoot/Map/MapChara/r_action")` and `GameObject.Find("UI_Root/UI_Canvas_Root")` every 100ms (10×/sec) across both games and all maps.
  - **Improvement**: Gate strictly to cook-off maps via `MACHICON_OnMapInitPatch.CurrentMapId` and hook the `Overlay_rbattle` / reaction-window lifecycle directly instead of polling.

- [ ] **[PSPLaucherPatch.cs](../Patches/PSPLaucherPatch.cs) & [PSPGalleryEnhanced.cs](../Patches/PSPGalleryEnhanced.cs)**
  - **Current behavior**: Together execute ~13 `GameObject.Find` / `transform.Find` calls every frame while in the `Main` scene.
  - **Improvement**: Use `sym.bat` to locate and hook the launcher and gallery UI panel `Init`/`Open` methods once on activation instead of polling every frame.

- [ ] **[GameDetection.cs](../Patches/GameDetection.cs)**
  - **Current behavior**: Already listens to `SceneManager.sceneLoaded`, but `GameDetection.Update()` is still called every frame from `Plugin.Update()` calling `SceneManager.GetActiveScene()`.
  - **Improvement**: Add `SceneManager.activeSceneChanged` and remove the per-frame `Plugin.Update()` call.

---

## 2. Fix Fragile Heuristics & Replace Periodic Timer Loops in Battle/Balance Patches

Five gameplay/balance patches currently run periodic `Update()` loops (0.5s–3.0s) in `Plugin.Update()`, and two rely on pre-tooling heuristics that can be replaced with exact native data IDs.

- [ ] **[CommandRuneReusePatch.cs](../Patches/CommandRuneReusePatch.cs)**
  - **Current issues**:
    1. Identifies target command runes via English/Japanese localized name substrings (`"trick"`, `"groundhog"`, `"spider"`, `"angry dragon"`, etc.), which fails on French, German, Spanish, Italian, Chinese, and Korean installs.
    2. Polls `RefreshCommandRunes()` every 0.5s in `Update()`.
  - **Improvement**: Resolve exact `embl_data` IDs via `suikotool` (language-independent) and hook the exact battle rune-consumption / turn-reset routine (found via `disasm.bat` / `binary_scanner.bat`) so uses reset cleanly with zero polling.

- [ ] **[CharacterRangePatch.cs](../Patches/CharacterRangePatch.cs)**
  - **Current issues**:
    1. `KnownCharacterIds` contains overlapping/ambiguous IDs from early reverse engineering (e.g., ID `71` mapped to both `gantetsu` and `badeaux`, ID `72` to both `kasumi` and `badeaux`, ID `60` under `gantetsu` while `60` is Lo Wen in `S2FemaleCombatantPatch`).
    2. Polls `ApplyArmsDataOverrides()` every 3.0s in `Update()`.
  - **Improvement**: Ground exact `chara_data` / `arms_data` character IDs via `suikotool` and hook the weapon-table load / battle-init path once instead of polling.

- [ ] **[CommandRuneSelfUnbalancePatch.cs](../Patches/CommandRuneSelfUnbalancePatch.cs), [S2LowTierStatGrowthPatch.cs](../Patches/S2LowTierStatGrowthPatch.cs), & [S2FemaleCombatantPatch.cs](../Patches/S2FemaleCombatantPatch.cs)**
  - **Current behavior**: Each runs a periodic 1.5s–3.0s `Update()` loop to re-apply in-memory table overrides in case a save load or data reload resets them.
  - **Improvement**: Use `sym.bat` / `binary_scanner.bat` to pinpoint the exact save-load / `ovit_data` / `c_kotei_dat` initialization entry points and hook them directly, eliminating all three polling loops.

- [ ] **[S2CookOffLoopPatch.cs](../Patches/S2CookOffLoopPatch.cs)**
  - **Current behavior**: In `Instant` cooldown mode, runs a 1.0s timer loop in `Update()` to saturate Timers 8 & 10.
  - **Improvement**: Apply on `vk05`/`vk06` map entry via `MACHICON_OnMapInitPatch.OnMapChangedEvent`, or hook `EVENTCON`'s Opcode 37 timer check directly.

---

## 3. Replace Legacy Workarounds & Runtime Reflection with Typed Native Hooks

- [ ] **[LanguageSelectionPatch.cs](../Patches/LanguageSelectionPatch.cs)**
  - **Current behavior**: Probes localized strings (`add_message:495`, `508`, `507`) and guesses the active language by text pattern matching.
  - **Improvement**: Use `TextMasterData.CurrentLanguage` directly as the single source of truth (already proven in `S2NewGamePlusPatch.cs`) and hook its change method directly.

- [ ] **[WarAbilityPatch.cs](../Patches/WarAbilityPatch.cs)**
  - **Current behavior**: Marked `(Experimental)`, uses `FindTypeInAssemblies` + `AccessTools` runtime reflection, and hooks `WarChapter.Update` (per-frame).
  - **Improvement**: Switch to statically typed `extern alias GSD2;` references and hook the exact war-battle unit/table initialization method once per battle (verified via `sym.bat` / `disasm.bat`).

- [ ] **[S2CustomObjectInsertionPatch.cs](../Patches/S2CustomObjectInsertionPatch.cs)**
  - **Current behavior**: Uses ~12 runtime reflection calls (`GetProperty`, `GetMethod`, `GetField`) to manipulate `MapBGManagerHD` (`sprites`, `eventObjects`, `HDScale`, `Pointer`).
  - **Improvement**: Replace reflection with direct typed `GSD2::` IL2CPP property/method access for better performance and compile-time safety.

- [ ] **[EnableDebugMenu2.cs](../Patches/EnableDebugMenu2.cs)**
  - **Current behavior**: Traverses `UI_Root` on scene load trying to `SetActive(true)` on a `DebugMenu2` GameObject.
  - **Improvement**: Inspect native debug menu controllers in `GSD1`/`GSD2` via `sym.bat` / `disasm.bat` to see if `DebugMenu2` is gated by a code flag that can be cleanly toggled, or retire the patch if superseded by the ImGui overlay.

---

## 4. Codebase Hygiene & Unfinished Stubs

- [ ] **[RestoreBaseWindow.cs](../Patches/RestoreBaseWindow.cs)** — 0-byte empty file; remove from `Patches/`.
- [ ] **[CustomTexturePatch.cs](../Patches/CustomTexturePatch.cs)** — Review remaining `TODO` stubs (`PreloadSavePointSprites`, `SpriteAtlasCache.Clear()`).
- [ ] **[SavePointMonitor.cs](../Patches/SavePointMonitor.cs)** — Evaluate whether the per-frame `LateUpdate()` Animator-fighting fallback is still needed now that in-place texture replacement works on `t_obj_savePoint_ball`.

---

## Suggested Execution Order

1. **Correctness first**: Fix `CommandRuneReusePatch` (exact `embl_data` IDs for all languages) and `CharacterRangePatch` (clean up overlapping character IDs).
2. **Polling cleanup**: Replace the per-frame `GameObject.Find` loops (`MenuScalePatch`, `CovertMissionPortraitMonitor`, `S2CookOffPortraitMonitor`, `PSPLauncherPatch`, `PSPGalleryEnhanced`) and consolidate the 5 battle/stat `Update()` loops into event/load hooks.
3. **Native modernization**: Simplify `LanguageSelectionPatch` to `TextMasterData.CurrentLanguage`, and remove runtime reflection from `WarAbilityPatch` and `S2CustomObjectInsertionPatch`.
4. **Hygiene**: Remove `RestoreBaseWindow.cs` and clean up `CustomTexturePatch` / `SavePointMonitor` stubs.
