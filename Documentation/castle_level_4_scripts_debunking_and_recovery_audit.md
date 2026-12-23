# Suikoden II Castle Level 4 Scripts Audit

## Summary

This report documents all **62 scripts** in **Suikoden II HD Remaster (`GSD2`)** that check for **Castle Level 4** (`base_lv == 4` or `base_lv >= 4`, bytecode `[33, 0, 4]` and `[33, 1, 4]`).

### Why people thought these were cut content
- **Castle level numbering:** In the game's code, headquarters progression starts at `0` (before you get North Window Castle) and goes up to `4` (the fully upgraded Grand Fortress at 101+ Stars of Destiny). Seeing `4` in the script files made it look like an unused "Level 5" when it is actually just **normal Castle Level 4**.
- **NPC index offset (`+8`):** Earlier versions of this report read the raw spawn numbers directly as object list indices and falsely labeled **24 scripts** as "deleted ghost NPCs." In `GSD2`, NPC event indices are shifted by **`+8`** (`obj_index = ehuman_index - 8`). Once you subtract `8`, **every single one of those 24 scripts points to a real, working Castle Level 4 NPC.**

### Bottom line
- Across all scanned map files in `Mobobehaviour/`:
  - **22 scripts** check `base_lv == 4` (`[33, 0, 4]`).
  - **40 scripts** check `base_lv >= 4` (`[33, 1, 4]`).
  - **0 scripts** check for a Level 5 (`[33, 0, 5]` or `[33, 1, 5]`).
- **No cut Level 4 story scenes or hidden dialogue were found.** Almost everything on this list is active retail content.

### Breakdown at a Glance

| Category | Count | Plain-English Meaning |
| :--- | :---: | :--- |
| **Normal story & recruitment triggers** | 8 | Active outer-world events (Genshu, Pesmerga, Radat sluice gate, Mazus). |
| **Extra Castle Level 4 NPCs** | 24 | Real background/ambient NPCs added when your castle hits Level 4 (previously mislabeled as dead code). |
| **Visual tile updates** | 12 | Small fence, banner, wall, and monument tile swaps at Level 4. |
| **Mainline cutscene container (`vk16`)** | 12 | Normal story cutscenes staged in an unplayable room (not hidden content). |
| **Older layout remnants & warp** | 6 | Unused earlier doorway links / staging scripts in `vk13` (plus one active floor warp). |
| **Total** | **62** | |

### What Was Debunked (Old Claims vs. Reality)

| Old Claim | Verified Reality | Status |
| :--- | :--- | :--- |
| **`base_lv == 4` is a cut "Castle Level 5"** | `base_lv` is `0`-based (`0` = mobile HQ, `1–4` = Castle Levels 1–4). `4` is simply normal **Castle Level 4**. There are zero references to `5`. | **Debunked** |
| **24 "Pruned Dead Code / Severed Ghost Spawns" that crash if triggered** | The old audit forgot the **`+8` NPC index offset** (`obj_index = script_id - 8`). Subtracting `8` shows all **24 of 24** point to real, in-bounds `otyp=1` NPCs with valid sprites. | **Debunked** |
| **14 "Authentic Recoverable Content" scripts** | Every one of those entries is either normal retail story staging (`vk16`), invisible collision boxes superseded by `vk19` (`vk03`), active Castle Lv. 4 library NPCs/dialogue (`vk12`), or a normal floor warp (`vk13`). | **Debunked** |
| **Castle Library `vk12` `ev[15]` & `ev[25]` are cut "Huan's Clinic / medical shelf & patient" scripts** | They are active retail **Castle Library** events gated by `base_lv >= 4` and `flag[112] & 0x40`. `ev[15]` spawns the extra counter NPC (`obj[30]`); `ev[25]` plays **`1011120046`** (*"There are some very fine books here."*). | **Debunked** |
| **`vk13` Submap 3 `ev[9]` has hidden penthouse dialogue** | It is only a floor warp (`[12, 4, 42, 133]`) to `vk13` Submap 4 with no dialogue. | **Debunked** |
| **`vk16` is a locked "Fallen Heroes Memorial Room" with cut scenes** | It is the standard unplayable cutscene staging room used for normal mainline scenes (Viktor & Flik epilogue departure, Shu & Kiba's war council, Apple & Shu's night card scene). | **Debunked** |
| **`vk03` has a cut pasture/farm & secret wooden door** | Objects `38–40` are invisible collision boxes (`otyp=4`, `fpno=0`) and the stone-wall door is a dead backdrop. The real playable farm and Yuzu's dialogue live in **`vk19`**. | **Debunked** |
| **Castle Observatory telescope is an abandoned feature** | Fully implemented and active in retail (`peeping.cs`, `p_main.cs`, `p_sub.cs`). | **Debunked** |

---

## 1. How Castle Levels Work

Internally the game tracks `GAME_WORK.base_lv` from `0` to `4`. Players and guides call `1` through `4` **Castle Levels 1–4**:

| Internal `base_lv` | What It Is in the Game | Common Name |
| :---: | :--- | :--- |
| `0` | Mercenary Fort, Muse Inn, Leona's Tavern (before liberating North Window) | Pre-Castle / Mobile HQ |
| `1` | North Window Castle right after Barbara opens the vault | Castle Level 1 |
| `2` | First expansion (after the Two River mission) | Castle Level 2 |
| `3` | Second expansion (after liberating Greenhill, ~60 recruits) | Castle Level 3 |
| `4` | Grand Fortress (101+ Stars of Destiny) | Castle Level 4 |

### How scripts check the castle level (Opcode `33`)
Format: `[33, mode, level]`

- `mode = 0`: true only when `base_lv == level`
- `mode = 1`: true when `base_lv >= level`
- `mode = 2`: true when `base_lv <= level`

Examples:
- `[33, 0, 4]` → Castle Level 4 only
- `[33, 1, 4]` → Castle Level 4 or higher
- `[33, 2, 2]` → Castle Level 2 or lower

**Conclusion — Debunked:** `base_lv == 4` is not a cut Castle Level 5; it is simply normal Castle Level 4.

### How object/NPC IDs work (`+8` offset)
When a script turns on an NPC (`ECODispOn`, `[0, id]`) or checks which NPC you talked to (`[5, id]`), the game reserves slots `0–7` for party/system actors. Map objects start at `8`:

> **`eventobj` array index = script ID minus 8**

For example, in the Castle Library (`vk12` Submap 0), `ev[15]` runs `[0, 38]`. That does **not** mean `obj[38]` — it means `obj[30]` (`38 - 8`), which is the extra librarian standing behind the counter at Castle Level 4.

**Conclusion — Debunked (prior index bug):** Subtracting `8` accounts for all 24 scripts previously thought to reference missing objects.

---

## 2. Where the 62 Scripts Are Located

| Area | Map File | Scripts | What They Are |
| :--- | :--- | :---: | :--- |
| **Coronet Town Docks** | `vc18.json` | 2 | Active: Genshu recruitment checks |
| **Radat Sluice Gate** | `vd02.json` | 1 | Active: Sluice gate/bridge visual state |
| **Cave of the Wind** | `vd06.json` | 4 | Active: Pesmerga spawn, cutscene, recruitment, exit trigger |
| **Tinto Mines** | `vg15.json` | 1 | Active: Mazus enclave dialogue |
| **Castle Shopping Area** | `vk02.json` | 9 | Active: Extra Level 4 NPCs |
| **Old Castle Dojo / Pasture Draft** | `vk03.json` | 7 | Superseded: Invisible boxes & fence tiles (active farm is in `vk19`) |
| **Castle Barracks & Quarters** | `vk04.json` | 2 | Active: Extra Level 4 NPCs |
| **Castle Entrance / Tavern** | `vk08.json` | 1 | Active: Extra Level 4 NPC |
| **Concert Stage / Dance Hall** | `vk09.json` | 5 | Active: 3 extra Level 4 NPCs + 2 banner tile updates |
| **Castle Square** | `vk11.json` | 6 | Active: Extra Level 4 NPCs |
| **Castle Library** | `vk12.json` | 3 | Active: 2 extra Level 4 NPCs (including the counter NPC with `1011120046`) |
| **4F VIP Area / War Room / Penthouse** | `vk13.json` | 6 | Mixed: 1 extra NPC, 1 floor warp, 4 older layout/staging remnants |
| **Castle Garden** | `vk14.json` | 3 | Active: 1 extra Level 4 NPC + 2 wall tile updates |
| **Cutscene Stage Room** | `vk16.json` | 12 | Active: Normal mainline story cutscenes |
| **Total** | **14 Maps** | **62** | |

---

## 3. Detailed Breakdown by Category

### A. Normal Story & Recruitment Triggers (8 Scripts — Active)
Standard retail events that work as intended and need no changes.

| Map | Submap | Event | Trigger | What It Does |
| :--- | :---: | :---: | :--- | :--- |
| `vc18` | 0 | `ev[27]` | Interact | Genshu recruitment check (Castle Level 4 & Riou Lv. 40+) |
| `vc18` | 0 | `ev[28]` | Interact | Genshu alternate dialogue at Castle Level 4 |
| `vd02` | 0 | `ev[56]` | On map load | Updates Radat sluice gate/bridge state |
| `vd06` | 18 | `ev[10]` | On map load | Spawns Pesmerga in the Cave of the Wind |
| `vd06` | 18 | `ev[11]` | Interact | Pesmerga intro cutscene |
| `vd06` | 18 | `ev[12]` | Interact | Pesmerga recruitment dialogue |
| `vd06` | 18 | `ev[13]` | Step-on | Chamber boundary / exit trigger |
| `vg15` | 2 | `ev[46]` | Interact | Mazus enclave dialogue in Tinto Mines |

**Conclusion — Confirmed Active (not cut content):** All 8 scripts are normal retail gameplay events.

---

### B. Extra Castle Level 4 NPCs (24 Scripts — Active)
All 24 spawn real, in-bounds NPCs (`otyp=1`, valid sprite `fpno`) when your castle reaches **Level 4** (`base_lv >= 4`). Most also check `event_flag[112] & 0x40`, the standard castle expansion/unlock flag.

| Map | Submap | Event | Script ID → Real Object | Tile `(x, y)` | Sprite ID (`fpno`) | Extra Flag |
| :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| `vk02` | 1 | `ev[36]` | `20` → `obj[12]` (of 20) | `(45, 100)` | `65073` | `flag[112] & 0x40` |
| `vk02` | 7 | `ev[19]` | `20` → `obj[12]` (of 14) | `(32, 25)` | `65043` | `flag[112] & 0x40` |
| `vk02` | 8 | `ev[6]` | `19` → `obj[11]` (of 13) | `(86, 32)` | `65043` | `flag[112] & 0x40` |
| `vk02` | 9 | `ev[32]` | `25` → `obj[17]` (of 19) | `(31, 33)` | `65105` | `flag[112] & 0x40` |
| `vk02` | 9 | `ev[33]` | `26` → `obj[18]` (of 19) | `(49, 93)` | `65037` | `flag[112] & 0x40` |
| `vk02` | 10 | `ev[13]` | `26` → `obj[18]` (of 19) | `(97, 45)` | `65161` | `flag[112] & 0x40` |
| `vk02` | 11 | `ev[22]` | `18` → `obj[10]` (of 18) | `(28, 56)` | `65213` | `flag[112] & 0x40` |
| `vk02` | 11 | `ev[25]` | `21` → `obj[13]` (of 18) | `(40, 55)` | `64929` | `flag[112] & 0x40` |
| `vk02` | 11 | `ev[29]` | `25` → `obj[17]` (of 18) | `(45, 59)` | `64548` | `flag[112] & 0x40` |
| `vk04` | 0 | `ev[22]` | `47` → `obj[39]` (of 41) | `(25, 65)` | `65105` | `flag[112] & 0x40` |
| `vk04` | 0 | `ev[23]` | `48` → `obj[40]` (of 41) | `(74, 39)` | `65153` | `flag[112] & 0x40` |
| `vk08` | 0 | `ev[42]` | `32` → `obj[24]` (of 25) | `(58, 45)` | `65163` | `!flag[144] & 0x04`, `flag[112] & 0x40` |
| `vk09` | 0 | `ev[63]` | `37` → `obj[29]` (of 36) | `(29, 68)` | `65181` | `flag[112] & 0x40`, op `34(27,8)` |
| `vk09` | 0 | `ev[65]` | `38` → `obj[30]` (of 36) | `(27, 67)` | `65038` | `flag[112] & 0x40`, op `34(27,8)` |
| `vk09` | 0 | `ev[67]` | `40` → `obj[32]` (of 36) | `(48, 76)` | `64557` | `flag[112] & 0x40` |
| `vk11` | 0 | `ev[29]` | `37` → `obj[29]` (of 34) | `(8, 41)` | `65208` | `flag[112] & 0x40` |
| `vk11` | 0 | `ev[31]` | `39` → `obj[31]` (of 34) | `(35, 28)` | `64961` | *(none)* |
| `vk11` | 0 | `ev[32]` | `40` → `obj[32]` (of 34) | `(43, 109)` | `65011` | *(none)* |
| `vk11` | 1 | `ev[5]` | `15` → `obj[7]` (of 8) | `(17, 26)` | `65047` | `flag[112] & 0x40` |
| `vk11` | 2 | `ev[26]` | `35` → `obj[27]` (of 31) | `(8, 41)` | `65208` | `flag[112] & 0x40` |
| `vk11` | 2 | `ev[28]` | `37` → `obj[29]` (of 31) | `(35, 28)` | `64961` | *(none)* |
| `vk12` | 0 | `ev[18]` | `41` → `obj[33]` (of 40) | `(82, 110)` | `65035` | `flag[112] & 0x40` |
| `vk13` | 2 | `ev[37]` | `23` → `obj[15]` (of 16) | `(28, 88)` | `65009` | *(none)* |
| `vk14` | 0 | `ev[67]` | `49` → `obj[41]` (of 45) | `(44, 103)` | `65218` | `flag[112] & 0x40` |

**Conclusion — Debunked (not dead code / not ghost spawns):** All 24 scripts are active Castle Level 4 background/ambient NPC spawns once the `+8` `ehuman` offset is applied.

---

### C. Visual Tile Updates (12 Scripts — Active)
Small background/foreground tile changes (`ECOverlayPset`, opcode `46`) that run purely on map tiles:

- **`vk03` Submap 0 (`ev[110–113]`):** 4 pasture fence tile updates (superseded visually by the active farm in `vk19`).
- **`vk09` Submap 0 (`ev[62]`, `ev[64]`):** 2 courtyard entrance banner updates.
- **`vk14` Submap 0 (`ev[65]`, `ev[66]`):** 2 garden/watchtower wall fortification updates.
- **`vk16` Submap 0 (`ev[1]`, `ev[6]`, `ev[10]`, `ev[13]`):** 4 monument tile layouts inside the cutscene stage room.

**Conclusion — Confirmed Active / Superseded:** Purely visual tile updates at Castle Level 4 (`vk03` pasture fence tiles were visually replaced by `vk19`). No hidden rooms or dialogue.

---

### D. Items Previously Misidentified as "Hidden Content"

- **Castle Library (`vk12` Submap 0, `ev[15]` & `ev[25]`):** Active retail library events.
  - `ev[15]` (`[0, 38]`) spawns the extra woman behind the library counter (`obj[30]` at `(73, 132)`) once `base_lv >= 4` and `flag[112] & 0x40`.
  - `ev[25]` (`[5, 36]`) is her talk trigger across the counter (`obj[28]` at `(71, 129)`), playing **`1011120046`**: *"There are some very fine books here."*
- **Penthouse Floor Warp (`vk13` Submap 3, `ev[9]`):** Just a transition (`[12, 4, 42, 133]`) to `vk13` Submap 4 `(42, 133)` at Level 4. No dialogue.
- **Penthouse Remnants & Night Staging (`vk13` Submap 4, `ev[12]`, `ev[13]`, `ev[15]`, `ev[16]`):**
  - `ev[12]`: Local transition back to `vk13` Submap 0 `(10, 15)`.
  - `ev[13]`: Older doorway link pointing to `vk03` `(50, 23)` from an earlier castle layout draft.
  - `ev[15]`, `ev[16]`: Copied guard spawn scripts (`[0, 18]` → `obj[10]`, `[0, 19]` → `obj[11]`) gated by `flag[126] & 0x40` and `base_lv == 4`.
- **Cutscene Stage Room (`vk16`):** Not a secret memorial room — it is simply the unplayable stage used for normal story cutscenes (epilogue departure with Viktor & Flik, Shu & Kiba's war council, Apple & Shu's night card scene).
- **Old Pasture Props (`vk03` Submap 0, `ev[107–109]`):** Objects `38–40` are invisible collision boxes (`otyp=4`, `fpno=0`). The actual playable farm is in **`vk19`**, with all of Yuzu's dialogue intact (`1011190001–1011190555`).
- **Observatory Telescope:** Not cut — fully implemented in `peeping.cs`, `p_main.cs`, and `p_sub.cs`.

**Conclusion — Debunked:** Every item in this section is either normal active retail content (`vk12`, `vk13` Sub 3 warp, `vk16`, Observatory telescope) or an outdated/invisible draft superseded elsewhere (`vk03` farm → `vk19`, `vk13` Sub 4 layout link). No cut or hidden dialogue was found.

---

## 4. Optional Restoration Ideas (Ambient NPCs)

- **Kobold & human construction workers:** During earlier castle expansion stages, Kobold and human construction worker NPCs appear around the castle grounds and interiors, then disappear completely once the castle finishes leveling up.
- **How to restore them:** Even though they aren't "cut Level 4 content," they could optionally be brought back to populate Castle Level 4 areas (for example, by replacing the 3-byte `[33, mode, level]` check with NOP padding `[0, 0, 0]` in `MACHICON.EventInit`, preserving exact byte length, or placing them via custom object insertion) if you want the Grand Fortress to feel livelier.

### Disappearing Stage-Gated Ambient NPCs (`base_lv <= 3` or `== 1, 2, 3`)

| Map | Submap | Event | Real Object | Tile `(x, y)` | Sprite `fpno` | Condition (Why They Vanish) | Notes / Dialogue |
| :--- | :---: | :---: | :---: | :---: | :---: | :--- | :--- |
| `vk01` | 0 | `ev[25]` | `obj[52]` (`eh=60`) | `(39, 120)` | `65009` | `base_lv <= 3`, `flag[112] & 0x40` | Says `*grrr*` (`1011010455` / `1011010656`). |
| `vk07` | 3 | `ev[13]`, `ev[14]` | `obj[49]`, `obj[50]` | `(40, 35)`, `(48, 35)` | `65105` | `base_lv == 1`, `flag[112] & 0x40`, `flag[126] & 0x40` | Pair of castle guards/soldiers; gone after Level 1. |
| `vk13` | 0 | `ev[126]`, `ev[127]` | `obj[35]`, `obj[36]` | `(45, 29)`, `(51, 29)` | `65105` | `base_lv == 2`, `flag[126] & 0x10` | Pair of guards/soldiers; gone after Level 2. |
| `vk13` | 7 | `ev[61]`, `ev[62]` | `obj[18]`, `obj[19]` | `(49, 93)`, `(59, 93)` | `65105` | `base_lv == 3`, `flag[126] & 0x40` | Pair of guards/soldiers; gone after Level 3. |
| `vk35` | 3, 4 | `ev[2]`, `ev[3]` | `obj[33]`, `obj[34]` | `(40, 35)`, `(48, 35)` | `65105` | `base_lv == 1`, `flag[126] & 0x10` | Same guard pair in the `vk35` variant map. |

### Adding NPC Sprites via `PKCore` Custom Objects (`S2CustomObjectInsertionPatch`)

Custom or returning ambient NPCs (such as Kobold or human construction workers) can also be placed into Castle Level 4 (`vk*`) maps through `PKCore/Config/S2CustomObjectTexture.json` ([S2CustomObjectInsertionPatch.cs](../Patches/S2CustomObjectInsertionPatch.cs)):

1. **Static PNG sprite (Layer 2 + optional Layer 1 interaction):**
   - Place an exported PNG sprite (e.g. from `D:\Modding\suikodum`) in `PKCore`'s custom objects texture folder and add a JSON entry for the target map ID and position.
   - Optional `HasCollision`, `IsInteractable`, and `DialogText` automatically inject an invisible native `otyp=4` interact zone and dialogue trigger (`eventCom: [24, ehumanIdx, bank, slot]`).
   - Supports any custom/edited PNG, though it is static without animation support.
2. **Native game sprite (Layer 1, `FaceNo` / `fpno`):**
   - Set `FaceNo` to an existing game sprite ID (e.g. `65105` castle guard/worker, `65009` kobold/beast, `65074` librarian, `65035`), with `ObjectType = 1`, `NativeX`, `NativeY`, optional `WalkType`/`Speed`, and optional `DialogText`.
   - Injects a real animated native NPC directly into `MACHIDAT.eventobj` with built-in depth, lighting, and collision.
   - Requires no external PNG files, though limited to sprites already in the game's assets.
