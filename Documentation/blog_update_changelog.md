# Project Update & Changelog Roundup (Nov – Dec 2026)

A consolidated changelog-style overview of recent updates across all active modding projects and save editors — ready to adapt or publish directly to your blog.

---

## 1. Suikoden I & II HD Remaster Mods

### PKCore (Nov 20 – Dec 18, 2026)

#### UI, Save/Load & In-Game Settings (S1 & S2)
- **Unified Live Sprite Mode (`SpriteMode`: `Smooth` / `Pixel`)** *(Dec 16–17)*: Consolidated the 4 separate Project Kyaro sprite/filtering/SMAA/post-processing options into a single live **`Sprite Mode`** toggle at the top of both the in-game Settings menu and Title Screen Settings 2 (localized in all 9 languages) — switching instantly between Project Kyaro HD sprites (`Smooth`) and original pixel sprites (`Pixel`) without restarting.
- **Full In-Game PKCore Settings Menu & Companion Mod Controls (`InGameSettingsUiPatch` + `LauncherSettings2UiPatch`)** *(Dec 13–18)*:
  - Renamed `ButtonPromptSettingsUiPatch` to `InGameSettingsUiPatch` and exposed 16+ live, 9-language localized options directly in `UIConfigWindow` with instant runtime re-apply — **Sprite Mode**, **Button Prompts**, **Save Point Color** (including `Continuous` and `Random` modes with sprite caching), **Classic Window Set**, **World Map Clouds**, **World Map Sunrays**, **Colored Intro & Flashbacks**, **Color Grading LUT**, **Live Mini-Map**, **Resolution Scale**, **Stats Unite Box**, **Dialog Box Size**, **Battle UI Tips**, **Battle Camera Zoom**, **Scaled Down Menu**, **Battle Position**, plus companion-mod rows for **NPC Bath Visitors** (`PKS2BathNPCPatch`) and **Kraken Family Dialogue** (`SquidFam`).
  - Expanded Title Screen Settings 2 (`UIConfig2Window`) to support multiple live rows: **Launcher** (`Default` / `PSP`) and **Sprite Mode**.
- **Stats Menu Unite Attack Info Box (`ShowStatsMenuUniteInfo`)** *(Dec 15)*: Adds a native-styled **Unite** window directly beneath the party list on the Stats menu (`UIMainStrengthMenu`) for both **Suikoden I & II**, cloning the active window frame and typography, pulling localized Unite and partner names from built-in game data, highlighting partners currently in the active party, deduplicating variants, and toggling live from the Settings menu.
- **Save/Load Overhaul, Caching & Scrollbar Polish** *(Nov 20 – Dec 16)*:
  - **RAM & Disk Save Cache (`SaveLoadCachePatch`)** *(Dec 14, updated Dec 16)*: Caches decoded save JSON in RAM and `BepInEx/cache/PKCore/SaveCache` with file timestamp/size validation, instant invalidation on save/delete, and full compatibility with `Suikoden Fix`'s `EditSavePatch.Load`.
  - **Party Portraits, Area Thumbnails & Circular Scrollbar** *(Nov 20, Dec 8, Dec 16)*: Persistent disk thumbnail caching (`thumb_{id}`) eliminating scroll stutter, area/location backdrop thumbnails behind each save slot (Templeton World Map art or custom S1/S2 textures), and a refined circular scrollbar indicator on save windows.
  - **Star Count Accuracy & 108-Star Gold Highlight** *(Dec 12, Dec 14)*: Matched native S1 & S2 star-count logic (fixing 108-star S2 saves showing `105/108`) and highlighted `★ 108/108` in gold (`#FFD700`).
- **Live Circular Corner Minimap** *(Dec 13–15)*: Revives the unused native circular corner minimap (`Set01` inside `UI_Com_MiniMap`) during town and dungeon exploration for both games while leaving the vanilla WholeMap untouched (toggleable live in Settings).
- **Classic PS1 Default Window Sets** *(Dec 12, Dec 15)*: Non-destructively restores each game's original PS1 default window frame and colors without mutating save files, with live toggling from the Settings menu.
- **Battle-Scoped `DisableUITips`** *(Nov 20, Dec 13–15)*: Hides the `UITips` overlay strictly during active S1 & S2 battles (toggleable live in Settings).

#### Suikoden I Quality of Life, Story & Gallery Expansion
- **Suikoden I Native Title Screen New Game+ (`EnableS1NewGamePlus`)** *(Dec 15)*: Detects cleared Suikoden I saves (`_clrsave_GSD1` / `ending_save`), injects a localized **`NEW GAME+`** option above `NEW GAME`, opens `UISaveLoad1` as a save-slot picker, and carries over **Potch**, **Rock's Storage**, and **Character progression** (`player_base[0..77]`: levels, EXP, HP/MP, stats, weapon levels/runes, equipped/held gear — stripping the story-granted Soul Eater Rune `#1` so Gregminster's inheritance scene plays cleanly).
- **Suikoden I Gallery Event Viewer Expansion (`S1EventViewerPatch` — 8 Added Scenes)** *(Dec 16–18)*: Expands the Suikoden I Event Viewer (`UIGallery01`) in chronological order with **8 additional story scenes** (slots `#4`–`#11`: *Mathiu Joins the Liberation Army*, *Gremio's Sacrifice at Soniere Prison*, *Tir's Final Duel with His Father*, *Ted's Sacrifice at Seek Valley*, *Futch's Journey to the Floating Garden*, *Sanchez's Betrayal at Shasarazade*, *Gremio's Revival (108 Stars)*, and *Joshua Helping Leknaat at the Final Battle*), with both DDS and PNG custom thumbnail support and JSON snapshot overrides.
- **Gregminster Banishment Cutscene Visual Enhancement (`S1VaadBanishEffectPatch`)** *(Dec 16–18)*: Enhances the pre-finale Gregminster cutscene (`vaad`, in both normal gameplay and the Event Viewer) with pulsing Gate Rune & Dragon Rune auras, floating True Rune emblems, light-dissolve effects on Windy's summoned monsters, and fixed submap transitions between `VAAD_MAP_MONSTERS` and `VAAD_MAP_CASTERS`.
- **Suikoden I Apple Party Switching (`EnableS1ApplePartySwitch`)** *(Dec 16)*: Allows Apple in Toran Castle HQ to open the native party-switching menu immediately after her normal dialogue finishes (in addition to Mathiu and Sanchez), safely guarded so story cutscenes and Seika recruitment are never disrupted.

#### Battle, Runes & Character Rebalancing (S1 & S2)
- **Character Stat Growth Rebalancing (S2)** *(Dec 11)*:
  - **Female Combatant Growth Boost**: Adjusts growth curves across all 23 female combatants (bringing Nanami's POW/HP on par with Riou, +1 HP tier, minimum DEF tier 4) with safe save self-correction on load.
  - **Low-Tier Character Stat Growth Rebalance**: Improves curves for Suikoden II's 10 weakest fighters (Chuchara, Tuta, all 5 Flying Squirrels, Hai Yo, Hoi, Gabocha), fixes Konami's vanilla Lv 80+ growth-type-14 index bug, and self-corrects existing saves.
- **Rune Enhancements & Unlocks**:
  - **Bright Shield Rune Enhancement (S2)** *(Nov 27, fixed Dec 13)*: Great Blessing applies Clay Guardian (1.5x DEF), Shining Light scales with `2x` recruit count, and Battle Oath adds an independent 50% Awakened roll that coexists cleanly with Anger (`SC_AWAKE` + `SC_ANGRY`).
  - **Medicine Rune + Dragon Incense Synergy (S2)** *(Dec 14)*: Allows the Medicine Rune (e.g. Tuta) to auto-trigger equipped **Dragon Incense** (party-wide, unlimited, never consumed), prioritizing `Dragon Incense > Mega Medicine > Medicine`.
  - **Hero True Rune Spell Unlock (S1 & S2)** *(Dec 10)*: Optional toggle (off by default) unlocking all 4 spell slots on Tir's Soul Eater and Riou's Bright Shield Rune in memory without modifying save flags.
  - **Reusable & Self-Unbalance Command Runes (S2)** *(Nov 20, fixed Dec 13 & Dec 15)*: Reusable Trick, Groundhog, Spider Slay, and always-available Angry Dragon, plus language-independent self-unbalance removal (upgraded to exact `embl_data` IDs, and fixed Oulan's bogus `0x20` status bit that displayed a phantom `[3]` icon by switching to `battle_h.MS_GEKIDO_FLG`).
- **Combat QoL & Visuals (S1 & S2)** *(Nov 20)*: Battle Enemy HP & Level display, configurable Battle Camera Zoom, Memory Auto-Battle (S2), Smart After-Battle Auto-Healing (S2), and expanded Medium-range character overrides (Freed Y, Chuchara, etc., with overlapping ID fixes).

#### Suikoden II Story, Castle HQ & Minigames
- **Save General Kiba & L'Renouille War Unit** *(Nov 27–29)*: With 108 Stars recruited, prevents Kiba's scripted death, restores him to Dunan Castle HQ with localized post-Rockaxe & epilogue dialogue (all 9 languages), updates his epilogue card, and deploys him as a standalone general in War Battle 16.
- **Squirrel Squad Ending Cards** *(Dec 2)*: Adds full epilogue ending cards for recruited bonus squirrels (Makumaku, Mikumiku, Mekumeku, Mokumoku) right after Mukumuku across all 9 languages.
- **Independent Castle Bathhouse Upgrade** *(Dec 14)*: Computes Castle Bathhouse remodel tiers (`32` / `63` / `101`, preserving the 21-visit 5th secret bath) independently of Castle HQ level by counting all recruits including non-Stars (`1..125`).
- **Rope Climbing Minigame Enhancements** *(Dec 12)*: **Hold `R1` to Always Roll 6** (player turns only) and **1st Place Winner Takes All** (awards 1st, 2nd, and 3rd prizes in sequence).
- **Hai Yo's Kitchen & Cook-Off Suite** *(Nov 20–29)*: Live Cook-Off Scoring Assistant (`/20` rating + optimal recipes across all 240 dishes × 12 tastes), Infinite 12-Chef Loop, **Menu Board** cooldown mode ("Today's Special"), **All Seasonings in Memory**, and Tetsu Bathhouse flag fix + self-healing.
- **Kyaro Town Developer Debug Runes Joke Patch (`EnableKyaroDebugRunes`, off by default)** *(Dec 14)*: Opt-in joke patch transferred from `PKDev` restoring Kyaro Town (`va12`)'s unused `Overlay_A12_Debug` granting Bright Shield & Black Sword orbs.

#### New Game+ & Post-Game Replay Suite (S2)
- **Suikoden II New Game+** *(Nov 29, updated Dec 13)*: Native **`NEW GAME+`** Title Screen option carrying over Potch, Warehouse items, Character builds/stats/equipment/runes (stripping story-granted Bright Shield & Black Sword), Cooking Recipes, and **Suggestion Box letter progression (`meyasu_data`)** across all 9 languages.
- **Post-Game & Quest Replay** *(Nov 20, fixed Nov 27)*: Clive Quest Replay, configurable L'Renouille Final Boss Gauntlet Replay, Post-Final-Boss Epilogue Leona Tavern & Castle Minigames (scoped strictly to post-Beast Rune saves), Repeatable Guardian Deity Statue Rewards, and War Battle Formation Menu sync.

#### Localization, Custom Objects, Portraits, Display & Performance (S1 & S2)
- **Community Custom Language Packs & One-Shot Text Dumper (`CustomLanguagePackPatch` & `LanguageTextDumpPatch`)** *(Dec 18)*: Added a zero-overhead community translation pack loader (`PKCore/Languages/{packFolder}/` with `manifest.json`, `text_gsd1/gsd2/add.json`, optional `settings_ui.json`, and custom `.ttf`/`.otf` fallback/replacement fonts for scripts like Thai, Vietnamese, or Cyrillic), plus a one-shot `DumpAllLanguageTexts` Addressables text dumper and `custom_language_packs_guide.md`.
- **Suikoden I & II Visual Custom Object Insertion + Day/Night & Submap Support** *(Dec 16–17)*: Added visual custom object insertion for **Suikoden I** (`S1CustomObjectTexture.json`), split per-game JSON configs (`S1` / `S2` with backwards-compatible fallback), added `NightTexture` and `TimeOfDay` (`Day`/`Morning`, `Night`, `Any`) live day/night transitions, submap-specific injection, duplicate-injection guards on cached reloads, and a full `custom_objects_guide.md`.
- **Multi-Language Custom NPC Portrait System (All 8 Languages)** *(Dec 14)*: Language-agnostic text ID normalization, embedded 8-language `PortraitNameAliases.json` (generated via `suikotool aliases`), centralized `S1SpeakerNames.json` / `S2SpeakerNames.json`, decoupled `@` / `#<id>@` speaker & portrait syntax, S1 expression variants, and path-keyed `Dictionary<string, Sprite>` caching.
- **World-Only Render Scaling with Native UI (`ResolutionScale`)** *(Dec 13)*: Renders active 3D/world cameras to a scaled offscreen `RenderTexture` (`0.5`–`2.0`) while keeping all UI, menus, and portraits at 100% native resolution, with `WorldToScreenPoint` alignment for floating battle UI.
- **Borderless Window & Cursor** *(Nov 20, fixed Dec 13)*: True Win32 Borderless Fullscreen with `WS_POPUP` / `rcMonitor` taskbar auto-hide fix (keeping smaller custom windows floating) and live mouse cursor toggle.

#### Architecture, Consolidation & Bug Fixes
- **Event-Driven Patch Modernization & Zero-Reflection** *(Dec 13)*: Eliminated 10 per-frame `Update()` / `GameObject.Find` polling loops in favor of native Harmony hooks (fixing a `UIGallery02` sprite leak), de-reflected `WarAbilityPatch` & `S2CustomObjectInsertionPatch` (plus improved custom object transform handling), hooked `TextMasterData.CurrentLanguage` directly, and upgraded `EnableDebugMenu2` to native `Dbg.isDispMenu` / `DebugMenuRoot`.
- **Diagnostics Configuration Consolidation & Cleanup** *(Dec 18)*: Streamlined `[zz - Diagnostics]` from 11 entries down to 4 non-overlapping toggles (`DetailedLogs`, `LogReplaceableTextures`, `LogTextIDs`, `DumpAllLanguageTexts`), removed orphaned/superseded entries and legacy `cimgui` artifacts, and updated `configuration_guide.md`.
- **Plugin Consolidation & Migrations** *(Nov 20, Dec 14)*: Folded `PKBattlePatch`, `PKButtonPrompts`, and `PKReplayPlus` back into `PKCore` for a single-DLL install (with legacy DLL detection), and transferred **Rockaxe Castle Dungeon Escape Talisman (`vi06`)** out of `PKCore` into standalone `PKOpenPaths`.

---

### PKRecruitmentPatch (Nov 2 – Dec 13, 2026 — `v2026.12.13`)

- **Release Packaging (`v2026.12.13`)** *(Dec 13)*: Packaged the `v2026.12.13` release bundle with updated Nexus Mods description, compatibility notes, and installation guide.
- **Flying Squirrels Castle HQ Transplant** *(Dec 10)*: Spawns Makumaku, Mikumiku, Mekumeku, and Mokumoku directly in the Castle HQ Grounds (`vk11`) — recruitable in any order without Mukumuku or an open party slot, complete with portrait dialogue, gendered join prompts, Star of Destiny fanfare, and automatic World Map / Great Hall sync.
- **Luc — Story-Gated Sealed True Wind Rune Overhaul** *(Dec 10–11)*: Permanently seals Luc's Right Hand Cyclone Rune so it cannot be removed, and automatically transitions its localized name (across all 8 languages) and custom battle casting crest (`truewindrune.png`) to **True Wind Rune** once Luc reveals it in the Luca Blight / Sasarai war battle.
- **Early Castle Upgrades & Story Safeguards** *(Nov 7–8, Dec 10–11)*:
  - Enables story-independent HQ expansions (Levels 2, 3, and 4) purely upon hitting Star census thresholds (32 / 63 / 101+).
  - Added **Pre-Kiba Quarters & Elevator Guard** (keeps Riou's upper quarters at Level 2 and caps the elevator at 4F until Kiba is recruited), **Level 4 Lucia Night Attack Safeguard**, and Pilika / Matilda night scene compatibility fixes.
- **Shilo Early Recruitment** *(Dec 10)*: Lowers Shilo's Lakewest Inn recruitment gate from Castle Level 2+ down to Castle Level 1+ while preserving his 5,000-potch Chinchirorin requirement.
- **Pesmerga vs. Yuber Confrontation** *(Dec 10)*: Adds a custom localized dialogue exchange (7 languages) during the Greenhill Liberation Bone Dragon encounter when Pesmerga is in the active party.
- **Early McDohl Sidequest Flow & First-Entry Prefix Fix** *(Nov 7–8, Dec 11)*: Restores the natural Banner Village Part 1 quest flow immediately after the Toran alliance, fixes NPC invisibility on re-entry, fixes the Toran Border Checkpoint trigger, and adds a `[HarmonyPrefix]` clearing transient `event_flag[67] & 0x80` so Gremio spawns reliably on the very first entry.
- **Recruitment Polish & Fixes**:
  - **Chuchara**: Added `[HarmonyPrefix]` and idempotency/compatibility guards on `vk22` so it pairs cleanly with `SquidFam`.
  - **Emilia**: Restored missing Star of Destiny fanfare and join banner in New Leaf Academy 1F (with retroactive support for existing saves) and refined liberation visibility.
  - **Jeane & Jude**: Early Two River recruitment for Jeane, full Greenhill Academy despawn synchronization, and Jude infiltration/liberation fixes.
  - **Yuzu, Tomo & Lebrante**: Removed Hix & Tengaar spawn checks for Yuzu in Kobold Village; streamlined Tomo's patch to `vb09`; fixed Lebrante's shop talk upper bound (`Dec 15`).
  - **Greenhill Companions**: Renamed config to `ExpandGreenhillCompanions`, unlocking 9 additional companions for the Greenhill mission.

---

### SquidFam — Kraken Patch (v1.1.0 – v1.3.0+, Nov 2 – Dec 18, 2026)

- **v1.3.0 — Genuine Non-Star Family Recruitment, Ending Cards & Stability Fixes** *(Dec 11–18)*:
  - Expands the Castle HQ Docks (`vk22`) recruitment cutscene so **Abizboah (Lv 46)**, **Rulodia (Lv 40)**, and **Chuchara (Lv 40)** each get their own Riou spin/jump fanfare, native join banner, and vanilla starting levels without consuming Listening Crystals.
  - **Kraken Family Ending Cards (`KrakenEndingCardsPatch`)**: Injects localized 8-language ending epilogue cards in section 5 (`end_dat5`) for recruited Abizboah, Rulodia (with Star badge when `RulodiaAsStar` is active), and Chuchara — fixed an off-by-one slot offset so it coexists cleanly with `PKCore`'s Squirrel Squad ending cards without duplicating Makumaku.
  - **End-of-Credits Crash Fix (`SyukuseiChk`) & Beast Star Self-Healing**: Removed the unstable `G2_SYS.SyukuseiChk` leaf-function detour that crashed at the end of the credits roll, moved beast-star adjustments into `CountJoinMembers_Postfix`, and added automatic `l_mon_no` reconciliation on every map load.
  - Rewrote the Castle HQ Docks recruitment cutscene and all three phases of ambient dialogue across all 8 languages, fixed early Chuchara map-init timing, and added Save Editor reset instructions in `README.md`. Legacy spoof mode is now deprecated and off by default.
- **v1.2.0 — Optional Tinto Mines Routes & Readable Kraken Dialogue** *(Dec 2)*:
  - Added optional toggles to remove Listening Crystal requirements for Rulodia and Abizboah in Tinto Mines, Bright Shield Rune translated kraken dialogue across 8 languages, and 108-Star / Tablet of Promise credit capping (max 2 Stars across the beast pool).

---

### PKS2BathNPCPatch (v1.0.1 – v1.0.5+, Nov 8 – Dec 17, 2026)

- **v1.0.5+ — Non-Combatant HP Table Guard & Hook Reliability** *(Dec 11, Dec 17)*: Guards `G2_SYS.G2_chara_hp` against non-combatant Castle NPC IDs (`>= 83`) to prevent `IndexOutOfRangeException` errors during `FuroEnd` bath healing, ensures hooks are always installed cleanly so live toggling works from `PKCore`'s in-game Settings menu, and added a full reverse-engineering white paper on Suikoden II's cut bathhouse NPCs.
- **v1.0.2–v1.0.4 — Forensic Sprite Audit**: Audited all bathhouse atlases and purged 8 unfinished/placeholder Konami NPC bath sprites (Tony, Marlowe, Gilbert, Boris, Gremio, Yam Koo, Hans, Jude, Maximillian) while retaining Pilika as a static bather.
- **v1.0.1 — Vignette Protection & Gender Routing**: Protected all 4 native bathhouse vignettes (Flik/Viktor/Nina/Muscle Men), scoped gender routing strictly to Castle NPCs, and fixed 8-bather `G2_hoka` index errors.

---

### Companion Suikoden Mods
- **PKRuneSagePlus (`v1.1.0`)** *(Nov 12)*: Migrated Remote Castle Rune Master access for Suikoden I (`Right Stick Down` / `F7`) from PKCore and added all 5 socketable Elemental Weapon Pieces to Jeane's Level 1 shop.
- **PKDev (`v1.2.0+`)** *(Nov 6 – Dec 13)*: Standalone Dear ImGui developer telemetry HUD, migrated S1/S2 Real-Time Event Flag Logger from PKCore, **Crash & Anomaly Diagnostic Engine** with markdown incident reports, and *(Dec 13)* a new **Custom Objects** tab with live object positioning/texture resolution plus S1 & S2 input-polling blocking while the overlay is active.

---

## 2. Eiyuden Chronicle: Rising — ECR Enhanced (v1.0.0 – v1.5.0+, Dec 3 – Dec 7, 2026)

Started as `ERButtonsPlus` (a PlayStation button-prompt replacement) and grew into a full BepInEx 6 (`Unity.Mono`) QoL, gameplay, and URP performance suite with full **Steam Deck / Proton** support and an **`F1` / `L3 + R3`** live overlay menu localized in all **11 in-game languages**.

#### Quality of Life & Gameplay
- **Title Screen Backgrounds**: Automatically switches the Title Screen to rebuilt New Nevaeh Plaza on cleared saves, or lets you cycle live (`Shift+F11`) between `Vanilla`, `New Nevaeh`, and a solid white `Plain` background.
- **Up to 100 Manual Save Slots**: Expands the vanilla 3-slot limit up to 100 scrollable slots (default 30) with auto-detection, emerald-green cleared-save highlights, and save-scan progress.
- **Expanded Baqua Limit (`999,999,999`)**: Raises the `999,999` cap by 3 digits with automatic text best-fit sizing across HUD, shops, and storage.
- **Unlimited Resource Bag & Loot Magnet**: Removes dungeon bag limits (keeping story upgrades/quests intact) and adds an optional room-wide Loot Magnet.
- **Town Party Swap & True Pause**: Press `L1`/`LB` in New Nevaeh to swap between CJ, Garoo, and Isha (with CJ follower support), and use `Select`/`P` as a True Pause across gameplay, cutscenes, and dialogue.
- **Extra QoL & Tweaks (Off by Default)**: Run Speed (`1.5x`–`3x`), Easy Fishing, Auto-Advance Dialogue, Fullscreen Cutscenes, Skip Startup Logos, Soft Reset, Enemy HP / EXP / Baqua / Loot multipliers, Guaranteed Drops & Rare Drops, Infinite Health, Zero Cooldown Isha, Always Critical, and Stealth Mode — all toggleable via `F2`–`F12` hotkeys with native sliding HUD notifications.

#### UI, Performance & Bonus
- **Controller Prompts & Custom Textures**: Built-in PS5 / PS4 / Switch / Xbox / Custom prompt styles, plus a Custom Texture Override loader (`.dds`/`.png`/`.jpg` including Spine components) and one-shot Texture Exporter.
- **URP Performance Suite**: Independent 3D Resolution Scale (`0.25`–`1.00`, keeping 2D UI native), Half-Rate/Off Water Reflections, Shadow & Dynamic Light controls, dormant Nintendo Switch LOD background meshes, Borderless Fullscreen, FPS Cap & Counter, PNG Screenshots (`Numpad -`), Hide Completed Stamp Card, and granular toggles for DoF, God Rays, Fog (`Off`/`ScreenOnly`/`All`), Vignette, Screen Distortion, SSAO, Bloom, Blur, and HDR — plus an always-on fix for broken vanilla particle effects.
- **Hidden Developer Debug Menus**: Optional toggle (`EnableNativeDebugMenus`) restoring the retail build's unused Title Screen Debug Mode, in-game `MenuDebugOpt`, and Debug Save menus.

---

## 3. Save Editors

### Bright Shield Save Editor — Suikoden II (v2.0.0 – v2.1.2, Nov 22 – Dec 12, 2026)

- **Native Rust Desktop Overhaul (`BrightShield.exe`)**: Rebuilt as a fast, single-file native Windows desktop app (`iced`) with all 125 HD character portraits baked into an embedded WebP atlas (~607 KB, zero external folders required).
- **Saves Home Browser & Safety Suite**: Auto-scans `SuikodenFix\Decrypted\gsd2\` with rich save cards (party/convoy portraits, playtime, Potch, Stars), silent immutable `backups\*.bak` backups, a side-by-side **Restore Backup Diff Modal**, and one-click full `.zip` snapshots.
- **9-Language Support & Themes**: Full UI and official game-data localization across 9 languages (English, Japanese, German, Spanish, French, Italian, Simplified/Traditional Chinese, and Bahasa Indonesia) with bundled Noto Sans CJK & Material Symbols icons, plus 6 Base Background themes × 6 Accent themes.
- **Expanded Game Editors**:
  - **General & Story**: Difficulty Mode, Toasty Bath Buff, Suikoden I Clear-Save Transfer Data card, Clive Quest Event Timer offset & pause toggle, and one-click cooldown resets (Cook-Offs, Investigations, Suggestion Box).
  - **Castle HQ & Cooking**: Tessai's Blacksmith Hammers, Tetsu's Bath House Decor & Cutscene Presets (all 8 decor sets + Long Chan-Chan/Wakaba preset + Active Bath Style), Hai Yo's Kitchen Seasonings (`taste_flag`), grounded Tony's Vegetable Farm & Yuzu's Pasture, smart undelivered Guardian Deity Plan badges, and acquisition hints for all books, recipes, and animals.
  - **Experimental & Mod Detection**: Visited Towns/Viki (`town_flag`), Shops & Rare-Find timers (`shop_data`), and automatic detection of `BetterLeona` and `SquidFam`.
- **Key Fixes (`v2.1.2`)**:
  - Fixed **Unappraised Inventory Item Decoding** (`use_cnt` bit 7 / `0x80`), preventing unappraised antiques and base items from being misidentified as Food dishes.
  - Fixed **Guardian Deity Blueprint & Statue Bit Mapping** (`parts_no` segments and swapped Rabbit/Turtle nibbles).
  - Added **Kraken Family** (Chuchara, Abizboah, Rulodia) and fixed **Feather & Ayda** full recruitment resets.
  - Corrected Richmond Investigation secret counts (`442` total) & odd/even nibble encoding, plus Weapon Runes (`Fire Lizard`, `Magic Drain`) and `Exertion Orb` ID.

---

### Soul Eater Save Editor — Suikoden I (v0.1.0 – v0.2.0, Dec 9 – Dec 10, 2026)

- **Brand-New Suikoden I Native Save Editor (`SoulEater.exe`)**: Built alongside Bright Shield in the shared Rust workspace (`suisave-core`), featuring all 130 embedded Suikoden I portraits, Windows single-instance enforcement, silent immutable `.bak` backups, diff/restore modal, and `.zip` snapshots for `SuikodenFix\Decrypted\gsd1`.
- **Full Save Editing Coverage**:
  - **General & Recruits**: Hero/Castle names, Potch (up to `99,999,999`), Play Time, clickable 6-member party portraits, 108 Stars grid with bulk recruit, and separate **Ally** badges for Ted and Odessa.
  - **Combatants**: Vitals, stats, Magic Points, Weapon Level, Active Element & individual Rune Pieces, attached Rune, and 9 personal item slots with `★ EQP` indicators.
  - **Key Items, Rock's Warehouse, Castle HQ & Flags**: 8 Party Key Item slots, 120-slot Rock's Warehouse, Castle HQ cards with portraits & exact collectible locations (Sansuke's Bathhouse, Window Sets, Melodye's Sound Sets, Hugo's Old Books, Ivanov's Mural & 7 Paints), and raw `tmpEventFlagS` inspector.
- **v0.2.0 BrightShield-Parity Upgrade**:
  - Added **9-Language Support** (embedding official *Suikoden I HD Remaster* localization tables for all 110 characters, 179 items/gear/antiques, and 33 runes).
  - Ported full theme swatches, environment status cards (`BepInEx`, `SuikodenFix`, inline `EditSave` toggle), full keyboard shortcuts & drag-and-drop support, and fixed scrollbar placement, active party count compaction, Ivanov's paint bit order, and 18 swapped S1 character IDs.

---

### KupoRecords — Final Fantasy IX Save Editor (Nov 2026)

- **Dual-Format Rust Editor (`egui`/`eframe`)**: Full round-trip editing for both **Vanilla FFIX** (`SavedData_ww.dat`, AES-256-CBC) and **Memoria Extended Saves** (22+ modded characters, custom items, `pa_extended`/`sa_extended`, `rareItemsEx`, Tetra Master / Triple Triad rules, Canon ATE tracking, Autosave block support, 6 themes, and automatic `KupoBackups/` snapshots).
- **Recent Highlights**:
  - Fixed cumulative Magic Stones calculation and added `KupoGemSATweak` `AbilityCostMode` support.
  - Added scrollable Memoria extended slots (`Slot 11+`), compact autosave cards, Mod Source column on ability tables, and 1–4 active party member support without false warnings.
  - Upgraded UI responsiveness across Active Mods, Story & Progression, World State, and Settings tabs, plus full-card drag-and-drop party reordering, font filter search with emergency reset, and a save overwrite confirmation modal.

---

## 4. Unreleased / Work-in-Progress & Experimental Projects

### RomSagaMinstrelTweaks — Romancing SaGa: Minstrel Song Remastered *(Dec 6–7, 2026 — WIP)*

- **Project Rebrand**: Expanded and renamed from `RomSagaMinstrelSongButtonPrompts` to **`RomSagaMinstrelTweaks`** (`com.romsagaminstrelsong.tweaks`, BepInEx 6 IL2CPP) as its scope moved beyond button prompts into framerate and QoL enhancements.
- **60+ FPS Transform & Skeleton Interpolation** *(Dec 7)*:
  - Added Unity-side 60+ FPS Transform interpolation (`TransformInterpolator.cs`) to smooth out the 30 Hz PS2-era overworld/gameplay camera and 3D objects.
  - Added optional **Skeletal Bone Interpolation (`InterpolateSkeletons`)** for smoother 60+ FPS walk, run, and idle animations.
  - Added a live **`F10`** hotkey (`HotkeyToggleInterpolation`) to toggle interpolation on/off in real time during gameplay.
- **Live Metrics Overlay** *(Dec 7)*: Added a toggleable on-screen performance and interpolation metrics overlay (`ShowMetricsOverlay` / `HotkeyToggleOverlay`).
- **Controller Button Prompts Foundation**: Retains full multi-style button prompt overrides (`PS4`, `PS5`, `Switch` with native Nintendo A/B & X/Y layout, `XboxOne`, `Steam`, `Keyboard`, `Auto`), dynamic TextMeshPro tag patching, smart KBM/gamepad switching, live config hot-reload, and **`F9`** on-the-fly style cycling.

---

### Suikoden IV PC Static Recompilation (`SLUS_209.79`) *(Nov 24, 2026 — Experimental)*

- **PS2Recomp Native PC Port Prototype**: Static PlayStation 2 recompilation of *Suikoden IV (USA)* built on `PS2Recomp` (`ps2xRuntime` + `ps2xIOP`), compiling ~48,730 generated C++ functions into a native Windows executable (`Suikoden4.exe`) with `raylib` + `rlImGui` debug UI.
- **Current Milestone**:
  - Boots `SLUS_209.79` cleanly at `0x00280008`, applies game overrides, and binds all **53/53** EE kernel syscalls.
  - Loads all **10** IOP IRX modules (`SIO2MAN`, `MCMAN`, `MCSERV`, `PADMAN`, `LIBSD`, `SDRDRV`, `CDVDSTM`, `SDSTR3`, `LIBSMF2`, `SD_CALL`), executes initial GS/GIF packets, and reaches the VSync main polling loop.
  - Built a companion SQLite Hyper Indexer (`s4.bat`) for sub-5ms symbol, disassembly, cross-reference, and MMIO lookups across the ELF and generated C++ codebase.

---

### TR123 OpenGL-to-D3D11 Translator (`TR123translate`) *(Dec 2–3, 2026 — Experimental)*

- **Custom `opengl32.dll` Wrapper for *Tomb Raider I–III Remastered***: Translates the game's OpenGL 3.2 Core calls and 695 embedded GLSL 150 shaders into **native Direct3D 11 + HLSL** (with persistent on-disk `tr123_shader_cache`) so ReShade and D3D11 overlays work natively without OpenGL.
- **Built-In GPU Resolution Scaler (`tr123_d3d11.ini`)**: Configurable internal render scale (default `75%`) or custom width/height, 4 GPU upscale filters (**Bilinear**, **Nearest**, **Bicubic**, and **AMD CAS** with adjustable sharpness), native desktop SwapChain presentation, Borderless Fullscreen override, and VSync control.

---

### MyProjectDock *(Nov 29, 2026 — WIP)*

- **Native Windows Desktop Dock**: Lightweight RocketDock-inspired launcher built in **C# & WPF (.NET 10)** (~35–50 MB RAM, DirectX hardware accelerated) featuring 60 FPS parabolic icon magnification, dynamic auto-expansion, Windows taskbar collision avoidance, mouse-responsive pop-to-top, multi-monitor & free-floating placement, drag-and-drop shortcut creation, and integrated Clock/Calendar + Open-Meteo Live Weather widgets.

---

## 5. Other Suikoden Mods, Tooling & Site Updates

### Standalone Suikoden I & II Mods *(Nov 1–3, 2026)*
- **`PKMatildaGlitchRestoration` (`v2.0.0`)** *(Nov 1)*: Rebuilt from a standalone `.bundle` asset overwrite into a pure in-memory BepInEx 6 (IL2CPP) Harmony patch with live HD wooden gate texture synchronization (`Push` / `Open` / `False` modes).
- **`PKOpenPaths` (`v1.1.0`)** *(Nov 2, Dec 14–16)*: Added Forest Village Armor Shop early door unlock (`ve02`), early unlock for **Kyaro Big Tree treasure**, and **Rockaxe Castle Dungeon Escape Talisman (`vi06` & `vi08`)** (transferred from `PKCore`).
- **`PKTenzanPassPatch` (`v1.0.1`)** *(Nov 3)*: Cleaned up verbose encounter logging and added strict config guards.

### Modding Tooling & Vortex Extension
- **`suikotool.exe` — Unified Native Rust Modding CLI** *(Nov 30)*: Replaced all legacy Python reverse-engineering scripts with a single fast native Rust CLI (`sym`, `disasm`, `scan`, `mobo`, `meta`, `save`, `index`) backed by SQLite `symbols.db` (<5ms symbol/IL2CPP lookups) and parallel memory-mapped scanning of `GameAssembly.dll`.
- **Suikoden I & II HD Remaster Vortex Extension (`v1.0.2`)** *(Nov 26)*: Updated the Nexus Mods Vortex game support extension for *Suikoden I and II HD Remaster*.

### Den of Fao (`denoffao.me`) Website Updates *(Nov 28 – Dec 16, 2026)*
- Added dedicated project pages for **ECR Enhanced**, **KupoRecords**, and the **Suikoden I & II Save Editors** (`Bright Shield` & `Soul Eater`), overhauled the responsive navigation menu & JRPG Command Window button system, updated `recent-updates.html` with custom banners, fixed PJAX search modal closing & Service Worker offline fallback, and hardened `dentool`.
