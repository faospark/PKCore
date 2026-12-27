# Suikoden II (`GSD2`) Unused, Leftover & Hidden Programmer Content Catalog

## Overview

This document catalogs verified unused, cut, leftover, and developer-only content found directly in the **Suikoden I & II HD Remaster (`GSD2`)** codebase (`Suisource/GSD2`), IL2CPP binary (`GameAssembly.dll`), and dumped Unity assets (`TextAsset/text_gsd2_en`, `TextAsset/text_gsd2_ja`, and `Mobobehaviour/Suikoden2`).

Every entry below was verified directly against the shipped HD Remaster files rather than secondhand ROM notes.

---

## 1. Leftover Programmer Debug Overlays & Test Harnesses (`GSD2.dll`)

### Kyaro Town Kitchen Debug Cheat Overlay (`Overlay_A12_Debug`) — [Restored in `PKCore`]

> **Status: Already Implemented in `PKCore`** — Turn on **EnableKyaroDebugRunes** under `[05 Game : Suikoden 2]` (off by default; you can also press `F9` while in Suikoden II to toggle it live). Implemented in [S2KyaroDebugRunesPatch.cs](../Patches/S2KyaroDebugRunesPatch.cs) — do **not** create a duplicate patch for this overlay.

**In-Game Context (What the Player Sees):**
In **Kyaro Town**, inside **Genkaku's House kitchen** (`va12`), inspecting the **"Hidden Stash of Snacks"** next to the stove normally just plays a short flavor-text message. However, the developers left a hidden cheat event on that exact spot: when enabled, inspecting the snacks displays **"Obtained Bright Shield Orb."** and **"Obtained Dark Sword Orb."**, automatically moves the **Bright Shield Orb** onto **Riou** and the **Dark Sword Orb** onto **Jowy** (removing them from the party bag), and then reverts the spot back to the normal **"Hidden Stash of Snacks"** message.

**Technical Details:**
* **Source**: `Suisource/GSD2/GSD2/EventOverlayClass/Overlay_A12_Debug.cs`
* **PKCore Patch**: [S2KyaroDebugRunesPatch.cs](../Patches/S2KyaroDebugRunesPatch.cs) (hooks `area_func.GetEventOverlayFunction` to alias `"Overlay_a12_Debug_Init"` → `"Overlay_A12_Debug_Init"` in `eventOverlayFuncTbl`, and sets `event_flag[0x3C] |= 0x04` on `MACHICON.EventInit` when entering `va12`).
* **Entry VA**: `0x181F73010` (virtual override of `OverlayClassBase.Entry`, resolved dynamically via `area_func.GetEventOverlayFunction(27)` at `VA 0x181AC9EB0`; string literals `"Overlay_A12_Debug_Init"` at `0x383ACD8` and `"Overlay_a12_Debug_Init"` at `0x383B2F0` remain in metadata).
* **Map Wiring (`va12` — Genkaku's House, Kitchen)**:
  * Wired to **`va12` Submap 0, Event `19`** (`Obj [11]` at tile `(67, 20)` — the **"Hidden Stash of Snacks"** interactable next to the stove/Foot-Washing Pail, `message:1001120177`), with `va12.overlay_func = [26, 27]` (`26` = `"OverlayAddItem2Init"`, `27` = `"Overlay_a12_Debug_Init"`).
  * `eventForm`: `[03 3C 04 05 13 FF FE]` (`FlgOnAnd(flag=60/0x3C, bit=0x04)` + interact with `Obj [11]`, since `05 XX` object IDs are offset by `+8`). When `event_flag[0x3C] & 0x04 == 0`, interacting triggers `Ev [20]` (`"Hidden Stash of Snacks"`).
* **Why It Is Double-Locked / Unreachable in Vanilla HD Remaster**:
  1. **Flag Gate**: `event_flag[0x3C] & 0x04` is never set during normal gameplay.
  2. **HD Remaster Case-Sensitivity Bug**: In `area_func..cctor` (`VA 0x181AA3B80`), `eventOverlayFuncTbl` is a default case-sensitive `Dictionary<string, Type>` registering `typeof(Overlay_A12_Debug)` under **`"Overlay_A12_Debug_Init"`** (uppercase `A`, `0x181AA87CA`), while `g_area_func_name[27]` stores **`"Overlay_a12_Debug_Init"`** (lowercase `a`, `0x181AB3138`). Calling `GetEventOverlayFunction(27)` therefore fails `ContainsKey` and falls back to `DummyOverlayFunc` unless patched.
* **Verified Step-by-Step Execution**:
  1. `Ev [19]` calls `OverlayAddItem2Init` twice, displaying **"Obtained Bright Shield Orb."** (`kind = 2, id = 13 / 0x0D`) and **"Obtained Dark Sword Orb."** (`kind = 2, id = 14 / 0x0E`) and placing both into the party bag.
  2. `Ev [19]` then invokes `ECOverlayGo(1)` → `Overlay_A12_Debug.Entry()`, which loops across all 30 party bag slots (`0..29`) via `G2_SYS.PIT_KIND(slot)` / `G2_SYS.PIT_NO(slot)` and removes both orbs from the party bag via `G2_SYS.G2_min_item_move(null, null, place: 8, chano, kind: 2, no, f_place: 0, f_no: slot)` — moving **Bright Shield Orb** (`0x0D`) to **`chano = 1` (Riou)** and **Dark Sword Orb** (`0x0E`) to **`chano = 80 / 0x50` (Jowy)** (dest `place = 8`, character rune/slot storage rather than the party bag).
  3. Finally, `Ev [19]` clears `event_flag[0x3C] & 0x04` (`0A 3C 04` → `Byte 0x3C &= ~0x04`), reverting the spot to **"Hidden Stash of Snacks"**.

### Compiled Developer Test Harnesses

The retail `GSD2.dll` retains several inactive developer test classes populated with hardcoded Japanese test strings:

| Class | Source Reference | Capabilities / Contents |
| :--- | :--- | :--- |
| **`MessageDummyText`** | `Suisource/GSD2/GSD2/MessageDummyText.cs` | Static test dictionary (`DummyMessages`, `msg_00`–`msg_03`, `msg_019`) initialized in `.cctor` (`VA 0x181E06820`) with overflow-pagination test strings such as `「ページが多い場合の<強制表示処理デバッグ用メッセージ@２ページ目ああああああ...」` (*"Forced display debug message when there are many pages @ Page 2 aaaa..."*) and choice-box test string `選択肢１<選択肢２` (*"Choice 1 / Choice 2"*). |
| **`DummyMessageData`** | `Suisource/GSD2/GSD2/DummyMessageData.cs` | Companion `MessageData` array (`dummy_00`–`dummy_03`, `dummy_19`, `dummyDatas`) paired with `MessageDummyText`. |
| **`NameDummyData`** | `Suisource/GSD2/GSD2/NameDummyData.cs` | Hardcoded speaker-name test table (`.cctor` at `VA 0x181E08F70`): `少年兵` (*Youth Brigade Soldier*), `主人公` (*Protagonist*), and `ジョウイ` (*Jowy*). |
| **`DummyMaster`** | `Suisource/GSD2/GSD2/DummyMaster.cs` | Offline UI/menu test harness holding `FieldGamen`, `MagicDatas`, `MagicNames`, and `ItemDatas`. |
| **`DummyData`** | `Suisource/GSD2/GSD2/DummyData.cs` | Minimal placeholder struct (`PARYT_MENBER_NO` — including the original typo). |
| **`DummyOverlayFunc`** | `Suisource/GSD2/GSD2/DummyOverlayFunc.cs` | Fallback no-op overlay stub (`Entry` at `VA 0x181ABB9E0`) carrying `id` and `funcname`. |

### Static Debug Flags & HD Remaster Unity Debug Helpers

* **`g2_main_h.DEBUG_MODE`** (`Suisource/GSD2/GSD2/g2_main_h.cs`): Static debug mode flag preserved from the original PS1 `g2_main.h` header.
* **`sndtest_h.SOUNDTEST_DEBUG`** (`Suisource/GSD2/GSD2/EventOverlayClass/sndtest_h.cs`): Static debug toggle inside the Sound Test overlay header.
* **`Field.CreateDebugMarker`** (`VA 0x181C74D20`, 0 callers): Unity HD Remaster helper that calls `GameObject.CreatePrimitive` and positions it at a target world coordinate for debug visualization.
* **`Field.CheckDebug_DrawCenterPointOfView`** (`VA 0x1803B2D60`): Stripped in the retail IL2CPP build — points to the shared empty `ret 0` stub.
* **`Overlay_a03_Debug_Init` (Orphaned Overlay Table Slot)** (`StringLiteral_10402` at `0x18383B228`): Registered directly inside `area_func$$.cctor` (`0x181AB2F3E`, `mov rdx,[18383B228h]`, bytes `488b15e382d801`, followed by `call 0x180004E60`) between `"Overlay_Flag_Jump_Init"` (`0x181AB2F28`) and `"ColChanInit"` (`0x181AB2F54`). Unlike `Overlay_A12_Debug`, no implementing `Overlay_a03_Debug` class/method remains in `GSD2.dll`.
* **`EventOverlayClass.report.report_info`** (`VA 0x181F7CBF0`, 0 direct callers): Retains a leftover PS1 debug `OldSrcBase.FntPrint("OVERLAY TEST!! %x\n", sys_work_2[0xe0][0])` call (`StringLiteral_9058` at `0x183831F30`).
* **`DebugMenuEventHistoryPanel`** (`VA 0x182245970`–`0x182249D40`, 31 methods): Shared Remaster debug event-history tracker UI covering both S1 and S2 (`UpdateGS1`, `UpdateGS2`, `EventLog_Insert`, `CreateEventPoint`, `ReleaseEventPoint`, etc.; 0 direct callers to `EventLog_Insert`).
* **Leftover Debug String Literals (`GameAssembly.dll`)**:
  * `0x37FF778` — `"battle_turn_magic_debug"`
  * `0x381B098` / `0x381B158` — `"DebugMenu1"`, `"DebugMenu2"`
  * `0x381AE28` — `"Debug/Prefabs/DebugRevision"`

---

## 2. Cut & Unused Game Systems / Engine Remnants

### Cut Hero's Bedroom Antique Display (`GAME_DATA.room_item`)

* **Source**: `Suisource/GSD2/GSD2/GAME_DATA.cs` (offset `0xA8`, immediately following `furo_item` at `0xA0`).
* **Details**: An 8-slot `PARTY_ITEM[]` array (`ROOM_ITEM_MAX = 8`) explicitly allocated in `GAME_DATA..ctor` (`VA 0x181A46B20`) and serialized into modern HD Remaster JSON saves. While Konami shipped Tetsu's Bathhouse antique display (`furo_item`), the sister display system for the Hero's Castle Bedroom (`room_item`) was severed prior to the 1998 PS1 release.
* See [suikoden_2_room_item_restoration_whitepaper.md](suikoden_2_room_item_restoration_whitepaper.md) for the full technical breakdown.

### Unused Bathhouse Actor Slots (`f_main.FuroInit`)

* The bathhouse engine internally allocates **8 bather actor slots**, while vanilla gameplay only ever instantiates up to **6** bathers, leaving 2 internal slots unused.
* See [suikoden_2_character_attributes_gender_and_baths.md](suikoden_2_character_attributes_gender_and_baths.md).

### Zeroed Character Slot `84` (`g2_name_h.BAK2`) & `"NA-"` Placeholders

* `CHARA_DATA.c_kotei_dat` and `CHARA_DATA.c_varia_dat` are allocated with length `85` (`0x55`, indices `0..84`). Indices `1..83` are populated, while index `84` (`g2_name_h.BAK2`, sitting immediately between `MI2` at `83` and the first non-combatant ally NPC `APP` / Apple at `85`) has text ID `85` blanked to `■` (`text_gsd2_ja`) / empty (`text_gsd2_en`), is completely zeroed out in `Data0.json`, lacks `arms_data` (length `84`) and `player_tbl` entries, and is skipped by `Overlay_partychg`'s `< 0x52` loop. Note: there is no internal binary/text link confirming that `BAK2` refers to Bonaparte (`text_gsd2_ja[916]` = `ボナパルト`); that label came only from an external reference table (`gamedata.json`).
* In `CHARA_DATA.chara_flag` (length `128`), indices `126..127` are `"NA-"` placeholder slots.
* See [playable_character_feasibility_and_s2_jeane_gilbert_plan.md](playable_character_feasibility_and_s2_jeane_gilbert_plan.md).

### Pruned & Recoverable Castle Level 4 Scripts (`base_lv == 4`)

* Across all 62 verified `Opcode 33` (`base_lv == 4` / `>= 4`) scripts in `Mobobehaviour/Suikoden2`:
  * **24 scripts** are pruned dead-code ghost spawns referencing deleted entities.
  * **14 scripts** are unused/recoverable cemetery scenes, props, and dialogue.
  * **`vk13` Submap 4 (`ev[13]`)** retains an architectural leftover doorway warp (`[32, 3, 0, 50, 23]`) pointing back to `vk03` from earlier penthouse layout revisions.
* See [castle_level_4_scripts_debunking_and_recovery_audit.md](castle_level_4_scripts_debunking_and_recovery_audit.md).

### Unused Save Padding Arrays (`GAME_DATA`)

* `GAME_DATA.aki_data` (`byte[]`, *"empty data"*) and `GAME_DATA.yobi` (`byte[]`, *"spare/reserve"*) remain serialized in the save container for struct alignment.

---

## 3. Unused Text, Developer Joke Placeholders & Legacy Hardware Prompts

### Developer Joke "Orb-Flattening" Rune Master Shop Dialogue (`3015`–`3025`)

Embedded directly inside the Rune Master shop dialogue block (`3017`–`3026`, alongside active lines like `3017` *"Which orb would you like?"* and `3021` *"Where should I attach it? ....Yuck!"*) are seven rough-talking placeholder lines in `text_gsd2_ja` about *"flattening orbs"* — all blanked to `■` in `text_gsd2_en`:

| Text ID | Japanese (`text_gsd2_ja`) | English (`text_gsd2_en`) | Translation / Notes |
| :--- | :--- | :--- | :--- |
| `3015` | `いらっしゃーーい、∠どんな球でもひらたくするぜ！！` | `■` | *"Welcoooome!! I'll flatten any orb you got!!"* |
| `3016` | `まだ平たくしたりねってか！` | `■` | *"Still haven't flattened enough?!"* |
| `3018` | `どいつを∠平たくするんだ` | `■` | *"Which one am I flattening?"* |
| `3019` | `いっちょ∠あがり！` | `■` | *"One coming right up!"* |
| `3020` | `この平たいので∠いいかい？` | `■` | *"Is this flat one good?"* |
| `3024` | `いつでも平たくしてやるぜ！！` | `■` | *"I'll flatten it for ya anytime!!"* |
| `3025` | `いっくぞ・・` | `■` | *"Here goes..."* |

### Legacy Portable / PSP & PlayStation 1 Hardware Strings

* **Portable / PSP "Power Saving Setting" (`1169`–`1170`)**:
  * `1169`: `省電力設定` (*"Power Saving Setting"*) — blanked to `■` in `text_gsd2_en`.
  * `1170`: `・ＯＮ    ・ＯＦＦ` — blanked to `■` in `text_gsd2_en`.
* **PlayStation 1 Memory Card Prompts (`1194`–`1213`)**:
  * Still present in `text_gsd2_en`, including `1194` (*"Choose the MEMORY CARD slot"*), `1195` (*"MEMORY CARD slot 1 / MEMORY CARD slot 2"*), `1203` (*"MEMORY CARD not formatted / Okay to format?"*), and `1206` (*"Cannot save on MEMORY CARD, two blocks required"*).

### Explicitly Marked "Unused", "Temporary" & "Dummy" Strings

| Text IDs | Japanese (`text_gsd2_ja`) | English (`text_gsd2_en`) | Notes |
| :--- | :--- | :--- | :--- |
| `2039` | `かり` | `■` | *"Temporary / Placeholder"* — sits directly between the last Rune Skill (`2037`–`2038`, *Rabid Fang*) and the first consumable item (`2040`, *Medicine*). |
| `1220`, `1221` | `どぇどぇ`, `どあ` | `■` | Developer gibberish placeholders in the system text table. |
| `1001030137` | `未使用になりました` | *(blank)* | *"Became unused."* |
| `1003211265`, `1004010374`, `1004010881`–`1004010903`, `1004150601`–`1004150602` | `未使用` / `「未使用００」`–`「未使用２５」` | *(blank)* | 25+ explicitly marked *"Unused"* dialogue slots. |
| `1001030226`–`1001030250`, `1004021571`, `1004050923`, `1004190594`, `1004190791`, `1004190803` | `「町人セリフ…」` / `「町人セリフ…∠（未使用）」` | *(blank)* | Unreplaced townsperson dialogue placeholders, several explicitly tagged `（未使用）`. |
| `2000010007`–`2000160011` | `予備１`–`予備５` | *(blank)* | *"Spare 1–5"* repeated across all 16 battle text banks. |
| `2000010520`–`2000160520` | `ダミー` | *(blank)* | *"Dummy"* entry at index `520` across all 16 battle text banks. |

---

## 4. Hidden / Easily Missed Gameplay Features (Intentionally Active)

These features are **fully functional** in the shipped game, though easy to miss during a normal playthrough:

* **Post-Final-Boss World State & Secret Sajah Village Shop (`event_flag[143] & 0x01`)**:
  * In the narrow window after defeating the Beast Rune in L'Renouille and *before* triggering the Great Hall ending, **43 maps** swap in post-war epilogue NPC dialogue (`1,084` flag checks) and **Sajah Village (`vj17`)** spawns a hidden Rare Item Shop.
  * See [suikoden_2_story_flag_143_post_game_catalog.md](suikoden_2_story_flag_143_post_game_catalog.md).
* **Secret Bathhouse Vignettes & Curse / Graffiti Effects (`fc_event.cs`, `ff_event.cs`, `HDBath.cs`, `HDFuroEffectManager.cs`)**:
  * **All active vanilla features (not leftovers)**:
    * `EventOverlayClass.fc_event` (`CheckCharaEvent00`–`04`, `VA 0x182000BF0`–`0x1820011C0`) triggers the 5 known character skits (Flik + Viktor on baths `1`/`3`, Flik + Viktor + Nina on bath `2`, Long Chan-Chan + Bolgan + Gantetsu on bath `0`, and **6× Chinese Dish** `TRADE #12` when Long Chan-Chan and Wakaba are not both in the party).
    * `EventOverlayClass.ff_event` (`CheckFuroEvent00`–`06`, `VA 0x1820023C0`–`0x182002700`) triggers the 7 antique bathhouse effects (6× Hex Doll, 6× Octopus Pot + Abizboah/Rulodia, 3× Knight Statue + 3× Goddess Statue, 6× Flower Vase + 2× Flower Painting, Peeing Boy in `furo_item[6]`, 6× Blue Dragon Urn + 2× Landscape Scroll, and 6× Persian Lamp).
    * **Nested Hex Dolls + Graffiti Bloody-Tears Phase (`ff_event.FE00_Func02`, `VA 0x1820033A1`)**: `CheckFuroEvent00` only checks **6× Hex Doll** (`TRADE #10`), which is why naive trigger-table audits miss the second half. Inside `FE00_Func02`, step 2 performs a nested `CheckFuroItemNum(0x12, 0x40) == 2` check for **2× Graffiti** (`TRADE #18`, `TR_KAIGA1`), switching both Graffiti paintings to animation `0x24` and firing `blood_anime`, `HDFuroEffectManager.SetActiveCurse2EffectGS2`, `SetCurse2EyePositionGS2`, and `SetBloodyTears` (in contrast to Suikoden I's `D_bath_c.DollCheck`, `VA 0x18128DD30`, which requires all 8 slots — 6× Hex Doll `0x7B` + 2× Graffiti `0x82` — simultaneously).
  * `GAME_DATA.ero_lv` (`GAME_DATA + 0x48`) is preserved in the save struct; note that `f_phase.FuroPhaseLookEvent` (`VA 0x18201F180`) is the normal bathhouse "Look" camera mode, not a peeping handler.

---

## 5. False Positives (Confirmed *Used* Content)

To avoid confusion during future reverse engineering, the following items look suspicious at first glance in symbol or asset dumps but are **actively used** in-game:

* **`EventOverlayClass.is_all_girls` (`VA 0x181F7C940`)**: **Not a leftover or cut content.** Shows 0 direct C# call sites in static binary scans because it is dispatched dynamically via `EVENTCON.ECOverlayGo` → `area_func.GetEventOverlayFunction(269)` from `vd01.json` (`overlay_func[0] = 269`, registered at `area_func.g_area_func_name[269]`). Actively powers **Oulan's recruitment in Kuskus (`vd01` Submap 0)**: Ev 27 (`eventCom: [1E 00 00 FF FE]`) runs `is_all_girls`, which iterates all 8 party slots (`0..7`, including both convoy slots) via `G2_SYS.G2_p_chano_get`, skips `chano <= 1` (empty slot `0` and Riou `1`), validates each remaining character's gender/attribute nibble (`& 0xF`) for `1` or `4`, and toggles `event_flag[155] & 0x04` (`OldSrcBase.eventFlgON`/`eventFlgOFF(0x9B, 4)`). That bit is consumed exclusively by `vd01` Submap 0 Ev 28, Ev 29, and Ev 31 (bridge ambush & Oulan `fpno = 46` recruitment).
* **`EventOverlayClass.fc_event`, `EventOverlayClass.ff_event`, `HDBath` curse hooks, and `HDFuroEffectManager`**: **Not leftovers or cut content** (see Section 4 above for the full breakdown). An exhaustive scan of all 10 `f_phase.CheckFuroItemNum` (`VA 0x18201C6D0`) call sites confirmed zero unwired or leftover bathhouse antique combinations in S2.
* **`EventOverlayClass.sndtest` (`st_main`, `st_name_dt`, `hp_sndtest_00`–`05`)**: Not an unused developer sound test — this powers the **HQ Sound Test / Music Box** (27 tracks via Annallee's band), although `sndtest_h.SOUNDTEST_DEBUG` inside it is a leftover debug constant.
* **`s_potch`, `s_star`, `h_potch`** (`EventOverlayClass`): Active data tables (`secret_potch_table`, `stone_star_table`, `howto_potch_table`) used by **Richmond's** detective investigations.
* **`vz1_map_00_03.json`, `vzv_map_00_battle_00_monster_data_00_00.json`, `sdtest_00.json`**: Sprite animation tables (`path: "person"`, `"monster"`, `"opd_res"`), not hidden maps.
