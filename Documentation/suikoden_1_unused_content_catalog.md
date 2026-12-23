# Suikoden I (`GSD1`) Unused & Leftover Content Catalog

## Overview

This document catalogs verified unused, leftover, and developer-only content found directly in the **Suikoden I & II HD Remaster (`GSD1`)** codebase (`Suisource/GSD1`), IL2CPP binary (`GameAssembly.dll`), and dumped Unity assets (`TextAsset/text_gsd1_en`, `TextAsset/text_gsd1_ja`, and `Mobobehaviour/Suikoden1`).

Every entry below was verified directly against the shipped HD Remaster files rather than secondhand ROM notes.

---

## 1. Original 1995 PS1 "Sample Version" (Playable Demo) Narration

Text from the original 1995 PlayStation 1 **Mt. Seifu playable demo** remains embedded across four separate text banks in `text_gsd1_ja`. All of these entries were blanked out in `text_gsd1_en`.

| Text IDs | Japanese (`text_gsd1_ja`) | English (`text_gsd1_en`) | Translation / Notes |
| :--- | :--- | :--- | :--- |
| `1002000446`<br>`1003000170`<br>`1008000097`<br>`1628000170` | `「サンプル バージョン」` / `「♂㈱たち一行は 上官であるクレイズの命によって 清風山にたてこもる山賊たいじに やってきていた。」` | *(blank)* | *"Sample Version — [Hero] and party had come to exterminate the bandits holed up on Mt. Seifu on the orders of their superior, Kraze."* |
| `1003000171`<br>`1008000098`<br>`1628000171` | `「セーブポイント」` / `「現在、へいさ中」` | *(blank)* | *"Save Point — Currently Closed"* (disabled saving in the demo build). |
| `1002000448`<br>`1003000172`<br>`1008000099`<br>`1628000172` | `「山賊たちをたおした♂㈱は 我が家のあるグレッグミンスターへ 帰ることになる。しかし、そこでは♂㈱の 運命をかえるじけんが 待ち受けていた。」「サンプルバージョン」ＥＮＤ` | *(blank)* | *"Having defeated the bandits, [Hero] returns home to Gregminster. However, an incident that will change [Hero]'s fate awaits him there... 'Sample Version' END"* |

---

## 2. Hidden Developer Diary ("Hirotaka's Development Diary")

Hidden inside the **Old Books** text table (`1950`–`2331`) in `text_gsd1_ja` is a 50-line secret developer diary (`2039`–`2088`) written by a Konami Computer Entertainment Tokyo (KCET RD7) programmer named **Hirotaka** in **July 1995**. Every line in this block is replaced with `■` in `text_gsd1_en`.

### Summary & Translated Excerpts (`2039`–`2088`)

* **Title (`2039`–`2040`)**: `ひろたかの 開発にっき` (*"Hirotaka's Development Diary"*)
* **Library / Old Books (`2041`–`2054`)**:
  * *"The Game Master used a 'Please Card'. My days of helping out began."*
  * **July 10 (Mon)**: *"Made the BG display."*
  * **July 11 (Tue)**: *"Made the page display."*
  * **July 12 (Wed)**: *"Put in the text."*
* **Mural / Painting (`2055`–`2061`)**:
  * *"Brought me the next job."*
  * **July 13 (Thu)**: *"Made the fragment display. Out of time, finished in one day."*
* **Stone Tablet (`2062`–`2066`)**:
  * **July 17 (Mon) – July 21 (Fri)**: *"Couldn't tell the faces apart, it was really tough."*
* **Bathhouse (`2067`–`2071`)**:
  * **July 24 (Mon) – July 29 (Sat)**: *"I want to take a bath too!"*
* **Konami 1995 Fan-Mail Address (`2072`–`2081`)**:
  * *"Send your thoughts and impressions of this game! Postal 101, 3-25 Kanda Jinbocho, Chiyoda-ku, Tokyo — KCET RD7, Usagi-san Team (`うさぎさんチーム係`)."*
* **1995 MLB All-Star Easter Egg (`2082`–`2088`)**:
  * *"Congratulations to Hideo Nomo (`のもひでお`) on starting in the Major League All-Star Game!"* (Hideo Nomo started the 1995 MLB All-Star Game on **July 11, 1995**.)

---

## 3. Leftover Developer Placeholder Dialogue & "Unused" Strings

### Unreplaced Script Placeholders

Several internal script notes were left in the text banks. Notably, three of them (`1027000114`–`1027000116`) were **literally translated into English** for the HD Remaster:

| Text ID | Japanese (`text_gsd1_ja`) | English (`text_gsd1_en`) | Notes |
| :--- | :--- | :--- | :--- |
| `1027000114` | `アップルが仲間になるときのセリフ` | `Apple's dialogue when she joins you.` | Literally translated placeholder. |
| `1027000115` | `マリーが仲間になるときのセリフ` | `Marie's dialogue when she joins you.` | Literally translated placeholder. |
| `1027000116` | `アントニオが仲間になるときのセリフ` | `Antonio's dialogue when he joins you.` | Literally translated placeholder. |
| `1007000112` | `仲間にならないときのチャンドラーのセリフ` | *(blank)* | *"Chandler's line when he doesn't join."* |
| `1007000113` | `チャンドラーが仲間になる時のセリフ` | *(blank)* | *"Chandler's line when he joins."* |
| `1628000044` | `「こどもを いじめているときの∠せりふ」` | *(blank)* | *"Line when bullying the kid."* |
| `1628000045` | `「あっちいけせりふ」` | *(blank)* | *"'Go away' line."* |
| `1122` | `パーン・セリフ` | `■` | *"Pahn's line."* |
| `1123` | `グレミオ・セリフ` | `■` | *"Gremio's line."* |
| `1004000304` | `「ウインドウをどうにかするかい？∠のせりふ」` | `How would ya like your windows?` | Active Castle HQ prompt that still retains `のせりふ` (*"...line"*) in Japanese. |
| `1004000306` | `「ウインドウ音を変更する？∠のせりふ」` | `Change window sound?` | Active Castle HQ prompt that still retains `のせりふ` (*"...line"*) in Japanese. |

### Explicitly Marked "Unused" Menu Strings

| Text ID | Japanese (`text_gsd1_ja`) | English (`text_gsd1_en`) | Context |
| :--- | :--- | :--- | :--- |
| `770` | `未使用` | *(blank)* | Inside Rune Master shop dialogue block (`768`–`780`). |
| `1002000031` | `未使用メッセージ` | `Unused message` | Inside Rune Master shop dialogue block (`1002000030`–`1002000040`). |

---

## 4. Original 1995 PS1 Debug Menu & Memory Card Strings

### PS1 3D / Battle Debug Menu Labels

Located in `text_gsd1_ja` (and mostly replaced with `■` in `text_gsd1_en`) are toggle labels from the original PlayStation development debug menus:

* **Rendering, Hitbox & Battle Debug (`2332`–`2350`)**:
  `ＯＮ`, `ＯＦＦ`, `ＤＡＭＡＧＥ`, `ＧＭ`, `ＯＢＪＣＬＩＰ`, `ＣＬＩＰ`, `ＳＨＡＤＯＷ`, `ＳＨＡＤＯＷ２`, `ＥＱＵＩＰ`, `ＲＯＴ`, `ＲＧＢ`, `ＤＥＢＵＧ`, `ＡＵＴＯ`, `ＣＥＮＴＥＲ`, `ＧＲＤ`, `ＡＴＡＲＩ` (collision/hitboxes), `ロード` (Load), `ＣＩＲＣＬＥ`, `ＴＲＥＥ`
* **3D Terrain / Wireframe Debug (`2382`–`2386`)**:
  `テクスチャ` (Texture), `ＷＩＲＥ` (Wireframe), `もりあがり` (Terrain elevation), `ＴＲＥＥ１`, `ＰＡＲＴＹ`
* **Dungeon / Level Selector Labels (`2816`–`2821`)**:
  `ＯＦＦ`, `ＤＮＧ` (Dungeon), `ＬＶ１` (`Lv. 1`), `ＬＶ２`, `ＬＶ３`, `ＬＶ４` (appended immediately after the spell name list).

### Legacy PlayStation 1 Memory Card Prompts

Although the HD Remaster uses modern platform save storage, the original PS1 Memory Card prompts remain in the text tables:

* `1747` — `Please insert a Memory Card in Slot 1.` (`メモリーカードをスロット１にさしこんで下さい`)
* `2390` — `Now loading the save file. Please do not remove your Memory Card.`
* `2391`, `2395`, `2398`, `2399` — Japanese Slot 0/1 missing card, unformatted card prompt, and file-open failure messages (all replaced with `■` in `text_gsd1_en`).

---

## 5. Items, Weapons, Runes & Enemy Table Curiosities

### Unused Placeholder Weapon Names

| Text ID | Japanese (`text_gsd1_ja`) | English (`text_gsd1_en`) | Notes |
| :--- | :--- | :--- | :--- |
| `2774` | `ひのしのボう０` | `■` | Placeholder staff entry immediately preceding the Celestial Sword entries (`2776`–`2777`). |
| `2775` | `ひのしのボう１` | `■` | Second placeholder staff entry. |

### Unobtainable / Unseen Table Entries

* **`Sound Set 0` (`1597`) & `Window Set 0` (`1601`)**: Defined as full item entries in the `1597`–`1604` item range alongside Sets 1–3, even though Set 0 is the game's built-in default and never exists as a collectible inventory item.
* **Unseen Low-Tier Weapon Names (`2552`–`2773`)**: Every recruitable character has three weapon evolution tier names defined (Lv. 1–4, Lv. 5–11, Lv. 12–16). Characters who join the party already at weapon Lv. 5 or higher never display their Lv. 1–4 weapon name during normal gameplay.
* **Enemy Name Table Gaps (`201`–`296`)**: Six numeric IDs are omitted from the enemy name table: **`210`, `211`, `230`, `231`, `232`, and `270`**.

---

## 6. Remaster Developer Debug Systems in `GSD1.dll`

The HD Remaster ships with several inactive debug classes and stripped debug stubs compiled into `GSD1.dll`:

### Active-Code Debug Classes (Unbound in Retail)

| Class | Source Reference | Capabilities |
| :--- | :--- | :--- |
| **`DebugDatas`** | `Suisource/GSD1/GSD1/DebugDatas.cs` | Static toggles and presets: `GoToCreditsScene`, `GoToEndingScene`, `AutoGuard`, `FinalBossAttactSetting`, `FinalBossAttackMode`, `BadStatusEnable`, `BadStatusSettings`, `DebugEmblems`, `BASE_DATA`, and `NAME` (`DebugDatas.PlayerData[]`). |
| **`DebugWindow`** & **`DebugWindowCallback`** | `Suisource/GSD1/GSD1/DebugWindow.cs`<br>`Suisource/GSD1/GSD1/DebugWindowCallback.cs` | Full in-game debug dialog & menu window (`CreateDebugWindow`, `GetDebugWindow`, `SetCallback`, `SetSelectMode`, `DevideText`, `SetText`, `UpdateSelectText`). |
| **`DebugBadStatusSetting`** | `Suisource/GSD1/GSD1/DebugBadStatusSetting.cs` | Battle status-ailment test injector supporting `BadStatusKind`: `Dead`, `Baikin`, `Piyo`, `Silence`, `Baketsu`, `Unbalance`, and `Baloon`. |
| **`PostProcessEffectManager.DebugDisplayCurveData`** | `Suisource/GSD1/GSD1/PostProcessEffectManager.cs` | Debug curve visualization helper (`VA 0x1810F35E0`). |
| **`WarDebugBootMenu`** | `GameAssembly.dll` (`Start` `VA 0x1813760A0`, `Update` `VA 0x1813760F0`, `OnGUI` `VA 0x181375DB0`, `.ctor` `VA 0x181376270`) | Complete Unity `OnGUI` developer War Battle launcher (0 direct callers). Renders a 9-battle menu with HD/Classic live toggling (`"上下キーで項目を選び、左右キーでHD,Classic切り替え"`, `"【HD】"`, `"【Classic】"`). Writes the selected war battle ID to `GlobalWork.Instance + 0x18 + 0x88` and calls `GlobalWork.ChangeHDMode`. |
| **`BattleChapter.BattleDirectDebug`** & **`BattleDirect.SetMember`** | `GameAssembly.dll` (`VA 0x1811CA0D0`, `VA 0x1811CB910`) | Direct-boot battle test helpers (0 direct callers). Sets up a `PLAYER_DATA` for direct battle entry (`999`/`0x3E7` stats, test `PLAYER_ITEM` ID `8` / `0x1A`, rune/spell bytes set to `1`). |
| **`SaveDataManager.LoadGameWorkDebug`** | `GameAssembly.dll` (`VA 0x181325CE0`) | Debug UTF-8 JSON save loader (0 direct callers) that calls `SystemSave.Decode`, deserializes `GAME_WORK_1`, and runs legacy save migrations (`UpdateSaveData4To5`, plus inline v5→v6, v6→v7, and v7→v8 upgrade loops). |
| **`HDMapEditorWork`**, **`HDMapEditorDebugMenu`** & **`ChapterManager.IsHDMapEditor`** | `GameAssembly.dll` (`SetParam` `VA 0x1811D2DA0`, `get_IsHDMapEditor` `VA 0x18055EFF0`, `.ctor` `VA 0x1803BE830`) | Unreferenced HD Remaster map-editor parameter container (`_is_auto`, `_is_field`, `_area_no`, `_vil_no`, `_map_no`, `_is_collision_off`, `_is_event_off`, `_posx`, `_posy`, `_is_disp_collision`). |
| **`DebugMenuEventHistoryPanel`** | `GameAssembly.dll` (`VA 0x182245970`–`0x182249D40`, 31 methods) | Full Remaster debug event-history tracker UI supporting both S1 and S2 (`UpdateGS1`, `UpdateGS2`, `EventLog_Insert`, `CreateEventPoint`, `ReleaseEventPoint`, etc.; 0 direct callers to `EventLog_Insert`). |

#### `WarDebugBootMenu` Hardcoded 9-Battle List (`WarDebugBootMenu$$.ctor`, `VA 0x181376270`)

| Index | StringLiteral | Address | Japanese Label | English Translation |
| :--- | :--- | :--- | :--- | :--- |
| `0` | `StringLiteral_6491` | `0x183821838` | `パンヌ・ヤクタ城 攻防戦` | Battle of Pannu Yakuta Castle |
| `1` | `StringLiteral_6195` | `0x18381FAB0` | `ガランの城塞 攻略` | Capture of Garan's Fortress |
| `2` | `StringLiteral_6315` | `0x1838206B0` | `スカーレティシア城 攻防戦１` | Battle of Scarleticia Castle 1 |
| `3` | `StringLiteral_6323` | `0x183820770` | `スカーレティシア城 攻防戦２` | Battle of Scarleticia Castle 2 |
| `4` | `StringLiteral_6387` | `0x183820DD0` | `テオとの戦い１` | Battle Against Teo 1 |
| `5` | `StringLiteral_6395` | `0x183820EA8` | `テオとの戦い２` | Battle Against Teo 2 |
| `6` | `StringLiteral_6787` | `0x1838235A8` | `北の関所 攻略` | Capture of the Northern Checkpoint |
| `7` | `StringLiteral_7331` | `0x183826BD0` | `水上砦シャサラザード攻防戦` | Battle of Floating Fortress Shasarazade |
| `8` | `StringLiteral_7035` | `0x183824E68` | `最後の戦い` | The Final Battle |

### Stripped Release Debug Stubs

The following debug methods remain in `GSD1` metadata but were compiled out in the retail IL2CPP build:

* `W_cexist_c.DebugCharacterExist()` (`Suisource/GSD1/GSD1/W_cexist_c.cs`) — shared empty `ret 0` stub at **`VA 0x1803B2D60`**.
* `BattleBase.Debug_b_action(int action_no, int bc, int step)` (`Suisource/GSD1/GSD1/BattleBase.cs`) — shared empty `ret 0` stub at **`VA 0x1803B2D60`**.
* `D_stone_c.demo_debug_disp()` (`VA 0x1812BB120`) — only calls `il2cpp_runtime_class_init`.
* `D_wall_c.demo_debug_disp()` (`VA 0x1812BEB30`) — only calls `il2cpp_runtime_class_init` and returns a static pointer.
* `TurugaiFunc_c.PrintEffectDebug()` (`VA 0x1812EB9F0`) — empty 4-iteration loop (logging body compiled out).

---

## 7. Internal Map & Character ID Gaps

* **Missing `bg_vz4` Background**: In `G1_fdata_c` (`Suisource/GSD1/GSD1/G1_fdata_c.cs`), Toran Castle HQ background definitions jump from `bg_vz3` directly to `bg_vz5` (`bg_vz1`, `bg_vz2`, `bg_vz3`, `bg_vz5`). There is no `bg_vz4` property or IL2CPP string literal in the binary.
* **`CHARACTER_ID` Enum (`Suisource/GSD1/GSD1/CHARACTER_ID.cs`)**: Contains placeholder/special IDs such as `FP_XXX`, `FP_MAS_UNKNOWN`, and `FPNONE`, alongside generic NPC portrait slots `FP_00P`–`FP_21P`.

---

## 8. False Positives (Confirmed *Used* Content)

To avoid confusion during future reverse engineering, the following items look suspicious at first glance in text or asset dumps but are **actively used** in-game:

* **`2519` (`???????` / `？？？？？？？`)**: Not an unused rune — this is the disguised display name for the **Soul Eater** (`2518`) before its true name is revealed in the story.
* **`1004000286` (`Perform sound test?`) & `hp_sndtest.json` (`sndtest_init`)**: Not an unused developer sound test — these power **Kasios's Sound Test** feature in Toran Castle HQ.
