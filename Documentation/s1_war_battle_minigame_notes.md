# Suikoden 1 War Battle Launch & Minigame Reference Notes

> Captured while implementing Event Viewer #7 (`vaad` — Joshua & Leknaat Pre-Finale). This documents how Suikoden 1 (`GSD1`) dispatches War Battles from event bytecode so any War Battle can later be exposed as a replayable minigame (e.g. from HQ or a custom menu).

---

## 1. Bytecode Trigger (`EVENT_COMMAND.EVENTBATTLE` = Opcode `71`)

In `GSD1` village event scripts (`EVENT_WK.eventCom`), opcode `71` (`EVENT_COMMAND.EVENTBATTLE`) dispatches to `Event_c.eventBattle()` (`0x1813CB770`):

| First Argument (`arg0`) | Battle Mode | Second Argument (`arg1`) |
| :---: | :--- | :--- |
| `0xFF` (`255`) | **War Battle** (`WarChapter`) | `war_no` (e.g. `8` = Final Battle at Gregminster) |
| `0xFE` (`254`) | **1-on-1 Duel** (`Ikki` / `G1_i_main_c`) | Duel ID |
| Other (`< 254`) | **Standard RPG Battle** | Battle formation ID |

### Concrete Example: Pre-Finale Gregminster War Battle (`vaad`)
- **Village**: `vaad` (`area_no = 0`, `vil_no = 11`, `text_base_id = 1011000000`, sub-event `076`)
- **Sequence**:
  1. `vaad map[0] ev[1]` (`tmpEventFlagS[32] & 128`, `!(33 & 1)`): Windy summons monsters -> sets `33 |= 1`, transitions to `map[1]`.
  2. `vaad map[1] ev[1]` (`33 & 1`, `!(33 & 2)`): Leknaat invokes the Back Gate Rune -> sets `33 |= 2`, transitions to `map[0]`.
  3. `vaad map[0] ev[2]` (`33 & 2`, `!(33 & 4)`): Monsters pushed back -> sets `33 |= 4`, transitions to `map[1]`.
  4. `vaad map[1] ev[2]` (`33 & 4`, `!(33 & 8)`): Joshua lends the Dragon Rune -> sets `33 |= 8`, transitions to `map[0]`.
  5. `vaad map[0] ev[3]` (`33 & 8`, `!(33 & 16)`): Monsters banished -> sets `33 |= 16`, fades out (`36`), then executes **`71, 255, 8`** (`EVENTBATTLE` -> **War Battle #8**).
  6. After War Battle #8 ends, the engine returns to `vaad map[1]` with `33 & 16` set (`ev[3]`–`ev[6]`), then warps to Gregminster Castle (`area=11, vil=0`).

---

## 2. Core `GSD1` War Battle Classes & Methods

| Type | Key Members | Role |
| :--- | :--- | :--- |
| `GSD1::Event_c` | `eventBattle()` (`0x1813CB770`) | Reads `arg0 == 0xFF`, `arg1 == war_no`, sets up War Battle launch from village scripts. |
| `GSD1::GAME_WORK` | `int war_no` | Active war battle ID persisted in game work. |
| `GSD1::VILLAGE_WORK` | `byte war_no` | Pending war battle ID set by `Event_c.eventBattle()` before transitioning out of `Village_c`. |
| `GSD1::WarChapter` | `Start()`, `Update()`, `G1_w_foock(int)`, `G1_w_foock_wait(int)`, `CreateWarInstance()`, `DeleteWarInstance()` | Chapter controller that boots, updates, and tears down S1 War Battles. |
| `GSD1::G1_w_main_c` | Main war battle loop | Turn execution, unit actions, victory/defeat resolution. |
| `GSD1::G1_w_demo_c` | `GetWarSerifuDatas()`, `war_mae_serifu()`, `SetMaeSerifuStep()`, `SetAtoSerifuStep()` | Pre-battle / post-battle war dialogue sequences. |
| `GSD1::WAR_MAIN_LINK_WORK_TYPE` | Link work struct | Input/output state passed between `Village_c` / `ChapterManager` and `WarChapter`. |

### Dumped War Battle Assets (`Mobobehaviour/Suikoden1/`)
- `war_01.json` through `war_16.json` — War battle encounter/unit definitions.
- `war_gara_00.json` through `war_gara_03.json` — War battle graphics/layout data.

---

## 3. Blueprint for Turning S1 War Battles into a Replayable Minigame

1. **Snapshot / Backup State Before Launch**: Save the player's current `party_data` (`area_no`, `vil_no`, `map_no`, `x`, `y`), `member_flag` (so war casualties cannot permanently kill 108 Stars!), and relevant `tmpEventFlagS` / `storyFlagS` bytes.
2. **Launch Any War Battle (`war_no`)**:
   - Set `game_work.war_no = chosenWarNo` (and `village_work.war_no = (byte)chosenWarNo` if launching from a village NPC/menu, or trigger `Framework.Chapter.Request<WarChapter>()`).
3. **Intercept Completion**:
   - Hook `WarChapter.DeleteWarInstance()` / `WarChapter.G1_w_foock_wait()` when returning from minigame mode.
   - Restore the backed-up `member_flag` (preventing permanent war deaths), `tmpEventFlagS`/`storyFlagS`, and return `party_data` cleanly back to the originating HQ room (e.g., Mathiu's war room / Apple / custom NPC).
