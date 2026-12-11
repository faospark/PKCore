# Suikoden II HD Remaster — Convoy System & Shu Mission Party Selection Research

## Overview

This document details how *Suikoden II HD Remaster* (`GSD2`) manages battle party (`CANOS(0..5)`) and convoy (`CANOS(6..7)`) slots during story briefings offered by Shu and other story party-selection prompts, with a deep-dive case study on the **Greenhill Infiltration mission** (`vk10` Sub 0 `Ev 51` and `ve01`–`ve07`), and evaluates what is required to implement convoy management via Harmony patches in `PKCore`.

**Bottom-Line Feasibility:**
- Adding convoy management during Shu's mission briefings—and/or moving forced escorts like Flik into convoy—is **feasible** via `PKCore` Harmony hooks (`MACHICON.EventInit`, `Overlay_partyin`, `Overlay_partychg`) without modifying game assets on disk.
- However, the engine hardcodes a **2-slot convoy limit (`CANOS(6..7)`)**, `Overlay_partychg` has **zero convoy UI or logic**, and `Overlay_partyin` (`Overlay_yomipartyin`) has an **unhandled convoy-full overflow trap** (`doukousei[8,2]`) when scripted convoy joins occur mid-mission (such as Teresa in `ve03` Sub 0 `Ev 11`).

---

## 1. Event-to-Overlay Dispatch Architecture

Map event scripts (`Mobobehaviour/Suikoden2/<map>.json`) load and execute party overlays through a three-opcode pipeline in `GSD2.EVENTCON`:

1. **Preload Overlay (`0x1F` — `EVENTCON$$ECFieldCdRead` @ `0x182136CF0`)**:
   - Reads `1F <slot> <type> <id>`. When `<type> == 0x0D`, loads `f_data.ovl_yomi_prg[<id>]` into the target overlay slot (`0`, `1`, or `2`).
   - Example: `1F 00 0D 1B` loads `Overlay_yomipartyin` into slot `0`; `1F 00 0D 1D` loads `Overlay_partychg` into slot `0`; `1F 02 0D 1C` loads `Overlay_yomipartyin` into slot `2`.
2. **Write Overlay Parameters (`0x70` — `ECOverlayPset2` @ `0x18213FD20` / `0x86` — `ECOverlayPset` @ `0x18213FE30`)**:
   - Reads `<len>` followed by `<len>` parameter bytes and writes them into `sys_work+0xF0[0..len-1]`.
3. **Execute Overlay (`0x46` — `EVENTCON$$ECMfreeOverlayGo` @ `0x182139B30`)**:
   - Dispatches slot `0` (`MemoryInfo.GetData<object>(1)`) or slots `1 | 2` (`MemoryInfo.GetData<object>(2)`).

### Verified `f_data.ovl_yomi_prg` Party/Menu Entries

Resolved from `f_data.ovl_yomi_prg` (`0x181BD913A..0x181BD9850`) and `ovl_yomi_prg_function` (`0x181BD9CB0..0x181BDB302`):

| Index | Entry Function String | Target Overlay Class | Metadata Pointer | Role |
| :--- | :--- | :--- | :--- | :--- |
| `0x05` | `"partychangeinit"` | `EventOverlayClass.Overlay_partychg` | `0x183809A88` | Interactive party organizer (Leona & story prompts) |
| `0x1A` / `0x31` | `"teamchg_init"` | `EventOverlayClass.Overlay_teamchg` | `0x18380A020` | War Battle unit setup (`Tc_main$$TeamChgMainAct`) |
| `0x1B` / `0x1C` | `"yomipartyin"` | `EventOverlayClass.Overlay_yomipartyin` (`Overlay_partyin`) | `0x18380A350` | Scripted party/convoy addition & choice prompt |
| `0x1D` | `"partychangeinit"` | `EventOverlayClass.Overlay_partychg` | `0x183809A88` | Interactive party organizer (Shu briefings) |
| `0x27` | `"partychangeinit1"` | `EventOverlayClass.Overlay_partychg1` | `0x183809B58` | Multi-team split selector (e.g., `vk10` `Ev 315`) |
| `0x2A` / `0x2B` | `"yomipartykininit"` | `EventOverlayClass.yomipartykin` | `0x183816270` | Forced convoy/party join (`PartyKInMain`) |
| `0x2C` | `"ysaveinit"` | Save overlay | `0x183816340` | Save menu |

```mermaid
flowchart TD
    A["Map Event Script (vk10 Ev 51)"] -->|"1F 00 0D 1B (Preload)"| B["Overlay Slot 0 = Overlay_yomipartyin"]
    A -->|"71 (ECPartyAllDel)"| C["Clear Party and Convoy Slots"]
    C -->|"70 08 01 03 7C 00 02 01 12 01"| D["Write Params to sys_work+0xF0"]
    D -->|"46 00 00 (ECMfreeOverlayGo)"| E["Overlay_partyin.PartyInCOM and PartyInMain"]
    E -->|"Insert 0x7C to Slot 6, 0x02 to Slot 1, 0x12 to Slot 2"| F["54 ch 25 (Lock Slots) and 54 ch 27 (Filter 59 Chars)"]
    F -->|"1F 00 0D 1D (Preload via Ev 54)"| G["Overlay Slot 0 = Overlay_partychg"]
    G -->|"46 00 00 (ECMfreeOverlayGo)"| H["Overlay_partychg (Battle Slots 0..5 Only, No Convoy UI)"]
```

---

## 2. Core Engine Party & Convoy Internals (`G2_SYS`)

Party membership is stored in `OldSrcBase.game_work` (`party_data`), exposed via `OldSrcBase$$CANOS(int slot)` (`0x181ABD3E0`) and `G2_SYS$$G2_p_chano_get(int slot)` (`0x181A34D30`):

- **Slots `0..5`**: Active Battle Party (`max 6`; L/XL characters with `G2_SYS$$G2_chara_size(ch) == 3` @ `0x181A2C6A0` occupy a front+back pair `slot` and `slot + 3`).
- **Slots `6..7`**: Convoy (**hard cap of 2 slots**).
- **`party_data+0x10`**: 8-bit slot lock bitmask (`1 << slot`), tested and mutated by `G2_cha_flag`.

### `G2_SYS$$G2_pamem_in(int pcno, int chano, int flg)` (`0x181A358E0`)
- When `pcno == 6 || pcno == 7` (convoy): calls `G2_pamem_num(1)` (`convoy count`). If `> 1`, aborts immediately (enforcing max 2 convoy members). Also aborts if `CANOS(pcno) != 0`.
- When `pcno == 8` (auto-assign): checks `G2_p_pano_get(chano) >= 0` (already in slots `0..7`), then scans **only slots `0..5`** for an empty slot (skipping back-row slots blocked by a size-3 character in `slot - 3`). Never places into slots `6..7`.
- Loads character data via `G2_PLY$$LoadPartyPlayer` (`0x181A26820`).

**All 16 call sites in `GameAssembly.dll`** (note: zero `EVENTCON` opcodes call `G2_pamem_in` directly—all additions go through overlays):
- `Overlay_partyin$$PartyInMain` (`0x181FA2305`)
- `PartyFOut2$$PartyFInMain2` (`0x181FA4980`)
- `PartyLOut$$PartyLInMain` (`0x181FA538E`, `0x181FA53FA`)
- `PartyMOut$$partyMOutMain` (`0x181FA60BD`)
- `yomipartykin$$PartyKInMain` (`0x181FA6751`, `0x181FA6785`, `0x181FA67B8`)
- `Overlay_partychg$$PCireruLsaizu` (`0x18210E417`, `0x18210E57F`)
- `Overlay_partychg1$$PCireruLsaizu` (`0x18217AAB9`, `0x18217ABE4`) and `PartyChageMain` (`0x18217B66F`)
- `Overlay_vb19pin$$vb19PinMain` (`0x18217DD24`, `0x18217DE4B`)
- `vg08pin$$VG08PinMain` (`0x1821CD76E`)

### `G2_SYS$$G2_pamem_out(int pcno)` (`0x181A360C0`)
- If `pcno < 6`, calls `G2_hvit_chk_and_del(pcno)` (`0x181A2F660`) and clears battle slot arrays; if `pcno >= 6`, branches to convoy clear at `0x181A3637A`.
- **All 16 call sites** include `Overlay_partyin$$PartyInCOM` (`0x181F9DAE8`), `Overlay_partyin$$PartyInMain` (`0x181FA21A9`), `Overlay_partychg$$PCHazsuMain` (`0x18210A464`), `Overlay_partychg1` (`0x182176BBB`, `0x18217B60C`, `0x18217D2DD..0x18217D406`), `EVENTCON$$ECPartyAllDel` (`0x18213FF96`), `EVENTCON$$ECPartyDelExcludingCharaNo` (`0x182140B58`), `EVENTCON$$ECPartyDelIN` (`0x182140C05`), and `EVENTCON$$ECPartyDel` (`0x182140CB0`).

### `EVENTCON` Removal Opcodes: `ECPartyDelIN` (`0x3E`) vs `ECPartyDel`
- **`EVENTCON$$ECPartyDelIN` (`0x182140B90`, opcode `0x3E`)**: reads `(flag, chano)`, finds the character across **all slots `0..7`** via `G2_p_pano_get(chano)`, removes them with `G2_pamem_out(slot)` if `flag == 0`, and compacts via `G2_pamem_push` (`0x181A364D0`). **Safe for characters moved to convoy.**
- **`EVENTCON$$ECPartyDel` (`0x182140C30`)**: reads a raw `<slot>` index and checks `(slot - 1) <= 4` (**slots `1..5` only**). It cannot remove anyone in convoy slots `6..7`.

### `G2_SYS$$G2_pamem_num(int mode)` (`0x181A35F00`)
Scans `CANOS(0..7)` and accumulates:
- `edi`: occupied battle slots (`0..5`).
- `esi`: occupied convoy slots (`6..7`).
- `r14d`: occupied battle slots (`0..5`) whose `chara_flag` does not have `(flag & 0x60) == 0x60`.
- Returns `edi` (`mode 0`), `esi` (`mode 1`), `edi + esi` (`mode 2`), `r14d` (`mode 4`), or `r14d + esi`.

### `G2_SYS$$G2_cha_flag(int mode, int chano)` (`0x181A29990`)
Controls recruitment visibility, availability filters, and slot locks (jump tables at `0x1A28F80..0x1A28FFC` / `0x1A2A380..0x1A2A3A8`):

| Mode | Purpose | Exact Behavior |
| :--- | :--- | :--- |
| `4` | Selectable in roster | Returns `1` iff `(chara_flag[ch] & 4) != 0`, `(chara_flag[ch] & 0x10) == 0`, `(chara_flag[ch] & 0x20) == 0`, and `ch` is not in `CANOS(0..7)` |
| `8` | Removable from party | Returns `1` iff `(party_data+0x10 & (1 << slot)) == 0` |
| `9` | Currently in party/convoy | Returns `1` iff `ch` is present in `CANOS(0..7)` |
| `0x1F` | Recruit | Sets recruited flag |
| `0x20` | Unrecruit | Clears recruited flag |
| `0x21` | Dead | Marks character dead |
| `0x23` | Temporary depart | `chara_flag[ch] \|= 0x30; chara_flag[ch] &= ~2` |
| `0x24` | Rejoin after depart | `chara_flag[ch] &= ~0x30; chara_flag[ch] \|= 2` |
| `0x25` | Lock slot | Sets bit `1 << slot` in `party_data+0x10` |
| `0x26` | Unlock slot | Clears bit `1 << slot` in `party_data+0x10` |
| `0x27` | Mark mission-unavailable | `chara_flag[ch] \|= 0x12` (used for the 59 Greenhill exclusions) |
| `0x28` | Clear mission-unavailable | `chara_flag[ch] &= ~0x10` |

---

## 3. Overlay Deep Dive

### A. `EventOverlayClass.Overlay_partyin` (`Overlay_yomipartyin`, `0x1B` / `0x1C`)

- **Parameter Packet (`para[]` from `sys_work+0xF0`)**:
  - `para[0]` $\rightarrow$ `PARTY_IN_WORK.ktyp` (`+0x15`): behavior flag (`1` = auto/silent unless full; `0` = interactive confirm). Note: in `PartyInCOM` (`0x181F9DCEF`), if any non-convoy incoming member is processed while `G2_pamem_num(0) >= 3`, `[rbx+0x15]` is cleared to `0`.
  - `para[1]` $\rightarrow$ `PARTY_IN_WORK.snin` (`+0x19`): number of `(chara_no, typ)` pairs.
  - `para[2 + 2*i]`, `para[3 + 2*i]`: character ID and join type:
    - `typ == 0`: **Convoy** (`text_gsd2_en` ID `1223`: `"joins convoy."`)
    - `typ == 1`: **Battle Party** (`1224`: `"joins party."`)
    - `typ == 2`: **Player Choice** (`1225`: `"joins convoy or party."`)
- **Initialization (`PartyInCOM` @ `0x181F9D7E0`)**:
  - Allocates `PARTY_IN_WORK` with `ihum` (`+0x20`), `syoihum` (`+0x28`), `hhum` (`+0x30`), `parnin = byte[8]` (`+0x38`), `dounin = byte[8]` (`+0x40`), `parkousei = byte[8,6]` (`+0x48`), `doukousei = byte[8,2]` (`+0x50`), and windows `syswin` (`+0x60`), `senwin` (`+0x68`), `parwin` (`+0x70`), `douwin` (`+0x78`).
  - First pass (`0x181F9DA74..0x181F9DAF7`): if any incoming character in `para` is already in `CANOS(0..7)`, unlocks them (`G2_cha_flag(0x26, ch)`) and removes them (`G2_pamem_out(slot)`).
  - Snapshots the remaining `CANOS(0..5)` into `parkousei[0, 0..5]` (`parnin[0]`) and `CANOS(6..7)` into `doukousei[0, 0..1]` (`dounin[0]`).
- **State Machine (`PartyInMain`, 28-entry jump table @ `0x1FA2E24`)**:
  - **Step `3` (`0x181F9ED12`)**: dispatches on incoming `typ`:
    - `typ == 0` (convoy): jumps directly to `0x181F9F157` and calls `PartyInFuncIN(r8b = 1)` **without checking whether `dounin >= 2`**.
    - `typ == 1` (battle party): checks `PartyInNinChk` (`0x181FA2ED0`). If `>= 6`, transitions to Step `0x0D` (`"Select character to remove"`, `1228`) on battle slots `0..5`. Otherwise calls `PartyInFuncIN(r8b = 0)`.
    - `typ == 2` (choice): transitions to Step `6` (`0x181F9F34B`), opening both `parwin` and `douwin` for the player to choose Party or Convoy (`Step 8` @ `0x181F9F8C6` checks `dounin == 2` when the player selects Convoy and displays `"Can't add"` / `SID_MAIN(0x4D1)` with buzzer `SD_call(0x500)`!).
  - **Step `10` (`0x181F9FE72`)**: skips opening `douwin` on global map ID `0x30600` (`MachiLoader$$GetGlobalMapID(a, b, c) = (a << 16) | (b << 8) | c`).
  - **Step `20` (`0x181FA1965`)**: commits final state—adds convoy selections via `TG2_doukou_in(8, ch)` (`0x181FA30C0`, its sole caller at `0x181FA1CE4`), then transitions to **Step `24` (`0x181FA21D4`)** to add battle party selections via `G2_pamem_in(8, ch, 1)` + `OldSrcBase$$G2_chara_move`.
- **Critical Convoy-Full Trap (`PartyInFuncIN` @ `0x181F9E1E0`)**:
  - When `r8b == 1` (convoy) and `dounin[layer]` is already `2`, `PartyInFuncIN` indexes `doukousei[layer + 1, dounin[layer]]` (`0x181F9E45A`), whose second dimension is hardcoded to `2`. This hits the IL2CPP bounds check (`jae 0x181F9E5FD` $\rightarrow$ `IndexOutOfRangeException`).
- **Related Overlay — `EventOverlayClass.yomipartykin` (`0x2A` / `0x2B`)**:
  - `PartyKInMain` (`0x181FA6670`) forces a convoy add to slot `6` or `7` and sets step `0x63` (abort) if both are occupied (unless `flag == 1`, in which case it calls `G2_pamem_in(8, ch)`).

### B. `EventOverlayClass.Overlay_partychg` (`0x05` / `0x1D`)

Used by **both Leona (`vk08`) and all single-party Shu briefings**. It has **no convoy support whatsoever**:
- **Window layout**: `PWINKAZ = 5` (`PWSYS`, `PWSEN`, `PWPAR`, `PWTYP`, `PWIME`); no convoy window exists.
- **`PCpartyTblSet` (`0x18210EAE0`)**: populates `PCCON.pst` (`+0x58`) by looping `edi = 0..5` via `G2_p_chano_get(edi)` (marking `0xFF` for the second slot of size-3 characters). Slots `6..7` are never read.
- **`PCpartyAllTblSet` (`0x18210E760`) & `PCireruTblSet` (`0x18210E5E0`)**: build the addable roster `PCCON.ist` (`+0x60`) by looping `edi = 1..0x51` (`1..81`) and requiring:
  - `G2_cha_flag(4, edi) == 1` (recruited, not temp-departed, not mission-filtered), **and**
  - `G2_cha_flag(9, edi) != 1` (not currently in `CANOS(0..7)` — meaning characters in convoy `6..7` are also excluded from being added to battle party).
- **`PCirehazOk` (`0x18210DAA0`) & `PCHazsuMain` (`0x18210A220`)**: checks `G2_cha_flag(8, ch) == 1` (slot not locked) and calls `G2_pamem_out` only on battle slots `0..5`.
- **`PCire2Ok` (`0x18210C420`) & `PCireruLsaizu` (`0x18210E3C0`)**: validates L/XL room (`G2_chara_size == 3` blocked if `sppnin >= 5`) and calls `G2_pamem_in(8, ch, 1)` (auto-assigns `0..5` only) + `G2_chara_move`.
- **`PartyChageMain` (`0x18210ED00`) & `WinMainFunc` (`0x18210FAD0`)**: drives the `PARTY_FUNC` delegate state machine using `sys_work+0x40` pad bits (`0x20`, `0x40`, `0x1000`, `0x2000`, `0x4000`, `0x8000`).

### C. `EventOverlayClass.Overlay_partychg1` (`0x27`)
Used for multi-team splits (`vk10` Sub 0 `Ev 315` with `86 01 00/01/02`). `PCpartyTblSet` (`0x18217B000`) and `PCHazsuMain` (`0x182176990`) mirror `Overlay_partychg` (battle slots `0..5` only) and leave convoy slots `6..7` untouched.

---

## 4. Case Study: Greenhill Infiltration (`vk10`, `ve01`–`ve07`)

### Character IDs Relevant to Shu Missions
| Hex ID | Dec | Name (`text_gsd2_en`) | Hex ID | Dec | Name (`text_gsd2_en`) |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `0x02` | `2` | Flik | `0x26` | `38` | Tai Ho |
| `0x03` | `3` | Viktor | `0x36` | `54` | Chaco |
| `0x05` | `5` | Sheena | `0x3B` | `59` | Koyu |
| `0x0F` | `15` | Shin | `0x55` | `85` | Apple |
| `0x12` | `18` | Nanami | `0x58` | `88` | Fitcher |
| `0x23` | `35` | Freed Y. | `0x65` | `101` | Teresa |
| `0x25` | `37` | Amada | `0x7C` | `124` | Pilika |

### Briefing (`vk10` Sub 0 `Ev 51`, `Ev 53`, `Ev 54`)
- **Dialogue (`text_gsd2_en`)**:
  - `1011100690`: *"Flik, I want you to accompany the Commander."*
  - `1011100696`: *"Now Commander ..., please select the rest of your party. However, please choose only those of an appropriate age for school. Also, once you enter Greenhill, you will not be able to change your roster, so please choose carefully."*
- **Key Bytecode Slice (`vk10` Sub 0 `Ev 51`, 727 bytes total)**:
  ```text
  71                                   ; ECPartyAllDel
  70 08 01 03 7C 00 02 01 12 01        ; ECOverlayPset2: Pilika(00=Convoy), Flik(01=Party), Nanami(01=Party)
  46 00 00                             ; ECMfreeOverlayGo(0) -> Overlay_yomipartyin (Ev 53: 1F 00 0D 1B)
  54 12 25  54 02 25  54 7C 25         ; Lock Nanami, Flik, Pilika (0x25)
  ...
  2E 54 58 23                          ; Temp-depart Fitcher (0x58, 0x23)
     <59x 54 <ch> 27>                  ; Mark 59 adult/non-student characters unavailable (0x27)
  2F
  46 00 00                             ; ECMfreeOverlayGo(0) -> Overlay_partychg (Ev 54: 1F 00 0D 1D)
  ```
- **23 Eligible IDs (`0x01..0x52` not excluded by `54 <ch> 27`)**:
  `0x01, 0x02, 0x05, 0x07, 0x08, 0x09, 0x12, 0x13, 0x15, 0x16, 0x18, 0x1A, 0x1C, 0x1D, 0x29, 0x2B, 0x30, 0x35, 0x36, 0x44, 0x50, 0x51, 0x52`.

### Random Encounters Across `ve01`–`ve07`
| Map | `battle_dat` Count | Submap Random Encounters (`batlno` / `batlpro`) |
| :--- | :--- | :--- |
| `ve01` | 1 | `m0: 0/0`, `m1: 0/0` |
| `ve02` | 1 | `m0: 0/0`, `m1: 0/0` |
| `ve03` | 4 | `m0: 1/4`, `m1: 1/4`, `m2: 1/4`, `m3: 0/0`, `m4: 1/4` |
| `ve04` | 4 | `m0: 1/7`, `m1: 1/7`, `m2: 1/7`, `m3: 1/7`, `m4: 1/7` |
| `ve05` | 1 | `m0: 0/0` |
| `ve06` | 1 | `m0: 0/0` |
| `ve07` | 1 | `m0: 0/0`, `m1: 0/0` |

### Flik, Pilika, Nanami & Teresa Lifecycle Inside Greenhill
1. **`ve06` Sub 0 `Ev 36` (Academy Arrival)**: Unlocks and removes Flik from the party (`54 02 26 54 02 26 3E 00 02 54 02 23`). Because `ve01`, `ve02`, `ve05`, and `ve06` have `batlno = 0`, Flik is removed before Academy exploration even begins.
2. **`ve06` Sub 0 `Ev 49, 53, 56, 57` & `Ev 51`**: Cutscenes toggle Flik back in (`54 02 24 55 01 00 04 00/01 01 02 01 54 02 25`) and remove him again (`Ev 51`: `54 02 26 54 02 26 3E 00 02 54 02 23`).
3. **`ve07` Sub 0 `Ev 62` (preloaded by `Ev 61: 1F 02 0D 1C`)**: Re-adds Flik to Battle Party (`54 02 24 7F 00 0A 01 70 04 01 01 02 01 46 02 00 ... 54 02 25`).
4. **`ve07` Sub 1 `Ev 53` & `Ev 57` (preloaded by `Ev 58: 1F 02 0D 1C`)**: Temporarily removes Nanami & Pilika (`Ev 53`: `54 12 26 ... 54 7C 26 ... 3E 00 12 3E 00 7C`) and re-adds them (`Ev 57`: `70 06 01 02 7C 00 12 01 46 02 00 ... 54 12 25 54 7C 25`).
5. **`ve07` Sub 1 `Ev 70`**: Removes Flik again (`54 02 26 54 02 26 3E 00 02 54 02 23`).
6. **`ve03` Sub 0 `Ev 11` (preloaded by `Ev 12: 1F 02 0D 1C`)**: Adds **Teresa (`0x65`) to Convoy (`00`)** and locks her (`70 04 01 01 65 00 46 02 00 54 65 25`), filling Convoy slot `7` alongside Pilika in slot `6`.
7. **`vk10` Sub 0 `Ev 59` (Return Cleanup)**: Restores Fitcher/Shin/etc. (`54 58 24`, `54 0F 24`, `54 37 24`, `54 65 24`), clears `0x27` on all 59 excluded characters (`54 <ch> 28`), unlocks `0x12, 0x02, 0x7C, 0x65` (`0x26`), and resets via `71`.

---

## 5. Catalog of Shu & Story Mission Party-Selection Events

| Map / Event | Preload Overlays | Scripted `Overlay_yomipartyin` (`70 ...`) | Locks (`0x25`) | Free Convoy Slots After Briefing |
| :--- | :--- | :--- | :--- | :--- |
| `vk10` Sub 0 `Ev 16` | `Ev 19: 0x1B`, `Ev 20: 0x1D` | `26 00` (Tai Ho Convoy), `58 00` (Fitcher Convoy) | `0x58` | **0** (both `6..7` full) |
| `vk10` Sub 0 `Ev 17` | `Ev 19: 0x1B`, `Ev 20: 0x1D` | `25 00` (Amada Convoy), `58 00` (Fitcher Convoy) | *(none on `25`/`58`)* | **0** (both `6..7` full) |
| `vk10` Sub 0 `Ev 51` | `Ev 53: 0x1B`, `Ev 54: 0x1D` | `7C 00` (Pilika Convoy), `02 01` (Flik Party), `12 01` (Nanami Party) | `0x12, 0x02, 0x7C` | **1** (`slot 7` reserved for Teresa in `ve03 Ev 11`) |
| `vk10` Sub 0 `Ev 64` | `Ev 65: 0x1D` | *(none; clears `0x28` on Viktor `0x03`, Flik `0x02`)* | — | 2 |
| `vk10` Sub 0 `Ev 184` | `0x1B` | `23 01` (Freed Y. Party), `05 02` (Sheena Choice) | `0x23, 0x05` | 1–2 |
| `vk10` Sub 0 `Ev 292` / `412` | `0x1B` | `12 01` (Nanami Party) | `0x12` | 2 |
| `vk10` Sub 0 `Ev 315` | `Ev 316: 0x27` (`Overlay_partychg1`) | 3-team split via `86 01 00/01/02` | — | 2 (untouched) |
| `vk10` Sub 0 `Ev 339` / `343` | `Ev 340: 0x1B`, `Ev 341: 0x1D` | `65 00` (Teresa Convoy), `36 01` (Chaco Party) | `0x65, 0x36` | 1 |
| `vk10` Sub 0 `Ev 352` | `0x1B` | `03 01` (Viktor Party), `3B 02` (Koyu Choice) | `0x03, 0x3B` | 1–2 |
| `vk24` Sub 0 `Ev 24` (`1005070516`) | `Ev 25: 0x1B`, `Ev 26: 0x1D` | `55 00` (Apple Convoy), `12 01` (Nanami Party) | `0x12, 0x55` | 1 |
| `ve13` Sub 0 `Ev 13` (`1005010525`) | `Ev 15/17: 0x05` (`Overlay_partychg`) | `65 00` (Teresa Convoy), `0F 02` (Shin Choice) or `65 00` alone | `0x65` (and `0x0F`) | 0–1 |
| `vg13` Sub 0 `Ev 20` (`1003250043`) | `Ev 21: 0x1D` | *(none)* | — | 2 |

---

## 6. Harmony Implementation Options & Edge-Case Traps (`PKCore`)

### Option A — Targeted Mission Bytecode Patch (Example: Moving Flik to Convoy in Greenhill)
Hook `[HarmonyPatch(typeof(MACHICON), "EventInit")]` (following `../Patches/MapTrackingPatch.cs` and `../Patches/S2SaveKibaPatch.cs`) for `vk10`, and patch `eventdat[51].eventCom` **in place with identical byte length**:
- Change `70 08 01 03 7C 00 02 01 12 01` $\rightarrow$ `70 08 01 03 7C 00 02 00 12 01` (Flik joins Convoy instead of Battle Party, freeing a 4th combat slot).
- **Edge-Case Traps to Guard**:
  1. **Teresa Convoy Overflow (`ve03` Sub 0 `Ev 11`)**: With Pilika (`slot 6`) and Flik (`slot 7`) both in convoy, both convoy slots are full (`2/2`). If `ve06 Ev 36` (`3E 00 02`, which uses `ECPartyDelIN` and removes across `0..7`) has already run before `ve03 Ev 11`, slot `7` is freed automatically. If `ve03 Ev 11` can ever be reached while `G2_pamem_num(1) >= 2`, `PartyInFuncIN` will throw an `IndexOutOfRangeException` on `doukousei[k+1, 2]`. A safety prefix on `Overlay_partyin.PartyInCOM` should detect `typ == 0` when `G2_pamem_num(1) >= 2` and vacate a non-locked (or overridden) convoy slot first.
  2. **6-Member Battle Party on Flik Rejoin (`ve07` Sub 0 `Ev 62`)**: Because the player can now fill all 6 battle slots (`Hero + Nanami + 4 students`), when `ve07 Ev 62` re-adds Flik via `70 04 01 01 02 01` (`Overlay_yomipartyin`), `PartyInNinChk >= 6` will trigger `"Select character to remove"` unless `ve07 Ev 62` is also patched to `02 00` (convoy) or handled cleanly.

### Option B — General Convoy Management Inside `Overlay_partychg`
To allow players to view, add, remove, and swap convoy slots (`CANOS(6..7)`) during Leona and Shu briefings:
1. **UI Layer Choice**:
   - **Native `Overlay_partychg` extension**: Requires hooking `partychangeinit`, `PCpartyTblSet`, `PCpartyAllTblSet`, `PCHazsuMain`, `PCireruLsaizu`, `PCire2Ok`, and `WinMainFunc` to extend `PWINKAZ` / `pano` beyond 6 slots and redirect add/remove calls to `G2_pamem_in(6/7, ch, 1)` / `G2_pamem_out(6/7)`.
   - **Overlay / Toggle UI (Dear ImGui or modal toggle while `Overlay_partychg` is active)**: Much lower risk against native window/box coordinate math; directly inspects `G2_p_chano_get(6..7)` and mutates via `G2_pamem_in` / `G2_pamem_out`, then calls `PCpartyAllTblSet(pcon)` to keep `Overlay_partychg`'s roster synchronized.
2. **Mandatory Guardrails**:
   - **Respect the 2-Slot Hard Cap**: Keep convoy strictly within `CANOS(6..7)` (`G2_pamem_in`, `doukousei[8,2]`, and save layouts all hardcode 2 slots).
   - **Protect Mid-Mission Scripted Convoy Joins**: Add a `HarmonyPrefix` on `Overlay_partyin.PartyInCOM` so that if a scripted `typ == 0` join arrives with `G2_pamem_num(1) >= 2`, a player-added (non-locked) convoy member is automatically removed instead of crashing `PartyInFuncIN`.
   - **Honor `G2_cha_flag` Locks (`0x25`) & Mission Filters (`0x27`)**:
     - Do not allow removing locked convoy members (`G2_cha_flag(8, ch) == 0`, e.g., Pilika, Teresa, Apple, Fitcher) unless the user explicitly enables an unlock option (`G2_cha_flag(0x26, ch)`).
     - Populate selectable convoy candidates using the same filter as `PCpartyAllTblSet` (`G2_cha_flag(4, ch) == 1 && G2_cha_flag(9, ch) != 1`) so mission restrictions (such as Greenhill's school-age filter) remain consistent.
     - Note that moving a mandatory battle-party member (`0..5`) into convoy (`6..7`) is safe for `ECPartyDelIN` (`0x3E`), but will not be removed by `ECPartyDel` (`0x182140C30`, slots `1..5` only).
