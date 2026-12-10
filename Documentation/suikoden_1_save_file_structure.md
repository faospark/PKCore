# Suikoden I HD Remaster — Complete Save File Structure & Editor Guide

> **Purpose**: An exhaustive, human-readable reference for building a **Suikoden I HD Remaster** save editor (analogous to Brightshield for Suikoden II). Every field, bitmask, array length, and ID below is verified directly against `GSD1` / `GSDShare` classes, `GameAssembly.dll` disassembly, `text_gsd1_en`, and real decrypted save files (`SuikodenFix\Decrypted\gsd1\Data*.json`).

---

## Quick Lookup: Where Is Everything Stored?

| What You Want to Edit | Exact JSON Path | Format / Notes |
| :--- | :--- | :--- |
| **Hero's Name** | `playerName` | Plain UTF-8 text (e.g. `"Tir"`). |
| **Castle / HQ Name** | `playerCName` | Plain UTF-8 text (e.g. `"Rocklake"`). |
| **Money (Potch)** | `party_data.mochi_kin` | Integer `0`–`999,999`. |
| **Play Time** | `playTime` | **Whole seconds** (`hours * 3600 + minutes * 60 + seconds`). |
| **Difficulty** | `difficulty` | `0` = Normal, `1` = Easy, `2` = Hard. |
| **Clear Save (for S2 Import)** | `ending_save` | `0` = Normal Save, `1` = Clear Data. |
| **Castle Level (and Bathhouse Level)** | `shiro_data.level` | `0` = None, `1`–`4` = Castle Lv.1–Lv.4. **Also controls Bathhouse Level** (`(level - 1) & 3`). |
| **Active Party (up to 6)** | `party_data.chara_code[0..5]` + `party_data.player_kazu` | Stores Character IDs (`0`–`109`), **not** `player_base` indices. |
| **Party Formation (Front/Back)** | `party_data.narabi[0..5]` | Maps party slots to battle positions `0`–`2` (Front) and `3`–`5` (Back). |
| **Key Items Bag (Blinking Mirror, etc.)** | `party_data.party_item[0..7]` + `party_data.party_item_kazu` | Up to 8 Key Item IDs (`party_item_kazu` = active count). |
| **Rock's Warehouse (Storage)** | `shiro_data.azukari_kantei[item_id]` | `[normalQty, unappraisedQty]` for each Item ID `0`–`255`. **Do NOT edit legacy `shiro_data.azukari`.** |
| **Old Books (Hugo's Library, 8 Books)** | `shiro_data.tosyokan` | 8-bit bitmask (`0x01`–`0x80` = Vol. 1–8; `255` = all 8). |
| **Paint (Ivanov's Mural, 7 Colors)** | `shiro_data.hekiga[1]` (turned in) & `shiro_data.hekiga[0]` (painted) | Bitmask: bits `0`–`6` = 7 colors, bit `7` = complete (`255, 255` = 100% done). |
| **Sound Sets (Melodye, 4 Sets)** | `tmpEventFlagS[36]` (bits `4`–`7`, mask `0xF0`) | Bit 4 = Set 0 (Voices), Bit 5 = Set 1 (Animals), Bit 6 = Set 2 (Instruments), Bit 7 = Set 3 (Drums). |
| **Window Sets (Window, 4 Sets)** | `tmpEventFlagS[36]` (bits `0`–`3`, mask `0x0F`) | Bit 0 = Set 0, Bit 1 = Set 1, Bit 2 = Set 2, Bit 3 = Set 3 (`tmpEventFlagS[36] = 255` unlocks all 8 Sound + Window sets). |
| **Flower Seeds (Zen's Garden)** | Items `161`–`163` + Zen recruited (`member_flag`) | Red (`161`), Blue (`162`), Yellow (`163`) Flower Seeds are recruitment items for Zen; no separate seed counter exists after recruiting Zen. |
| **Bathhouse Decorations (Sansuke)** | `shiro_data.furo[0..7]` | Slots `0`–`5` = 6 Urn/Ornament spots; Slots `6`–`7` = 2 Painting spots (`255` = empty). |
| **108 Stars Recruitment & Revival** | `member_flag[0..109]` | `0` = Not recruited, `8` = Temporarily away, **`9` = Recruited & Alive**, `10` = Dead in War Battle. |
| **Character Stats, Gear, Weapons, Runes** | `player_base[0..77]` | 78 playable combat characters (matched via `chara_no`). |

---

## 1. Save File Flow, Paths & Encryption

Suikoden I HD Remaster uses the exact same storage and encryption layer (`GSDShare.SystemSave` + `GSDShare.Encrypter`) as Suikoden II HD Remaster, wrapping a `LitJson` JSON document.

```mermaid
flowchart TD
    Disk["Encrypted Save File\nSave/gsd1/Data0..Data16"]
    B64["Base64 Payload\nRandom Salt + AES-256-CBC Ciphertext"]
    JSON["Plaintext UTF-8 JSON\nSuikodenFix Decrypted/gsd1/Data*.json"]
    Root["SaveData Root Object\nversion = 8"]

    Party["Party, Location, Money & Key Items\nparty_data"]
    Castle["Castle HQ, Warehouse & Collections\nshiro_data"]
    Chars["78 Playable Characters\nplayer_base[78]"]
    Stars["108 Stars Recruitment & World Flags\nmember_flag[128] & tmpEventFlagS[240]"]

    Disk -->|"Strip 'GR_DATA:' header"| B64
    B64 -->|"AES-256-CBC Decrypt (SHA-256 KDF)"| JSON
    JSON -->|"Parse JSON (strip UTF-8 BOM)"| Root
    Root --> Party
    Root --> Castle
    Root --> Chars
    Root --> Stars
```

### 1.1 File Paths & Slot Layout

- **Decrypted saves (SuikodenFix)**: `<GameRoot>\SuikodenFix\Decrypted\gsd1\Data{slot}.json`
- **Native encrypted saves**: `Save/gsd1/Data{slot}` (Steam Cloud / AppData save directory)
- **Slot numbering**:
  - `Data0`: **Auto-Save** (updated automatically when entering towns/rooms).
  - `Data1`–`Data16`: **Standard manual slots** (`SystemSave.SAVE_SLOT_MAX = 16`). With slot-expansion mods (like SuikodenFix), manual slots extend to `Data155+`.
  - **Clear Save**: Any slot with `ending_save: 1` (eligible for Suikoden II data transfer).

### 1.2 Native Encryption Parameters (`GSDShare.SystemSave` & `Encrypter`)

If your editor opens/saves native encrypted files directly (not just SuikodenFix JSON):

- **Header prefix**: ASCII `"GR_DATA:"` (8 bytes), followed immediately by a Base64 string.
- **Password**: `"auDotXSC3fCBCwQk1nQ3aT7Xe1Vk3BmG"` (identical to Suikoden II HD Remaster).
- **Cipher**: **AES-256-CBC** (`KeySize = 256` bits / 32 bytes, `BlockSize = 128` bits, `IV = 128` bits / 16 bytes, PKCS7 padding).
- **Key Derivation**: Salted **SHA-256** key/IV derivation (`Encrypter.CreateKeyAndIV`) using the password UTF-8 bytes and the random salt prepended to the ciphertext.
- **Save Version**: Always keep `"version": 8`. Older versions (`4`–`7`) trigger automatic migration passes on load (`UpdateSaveData4To5` migrated `azukari` → `azukari_kantei`; `UpdateSaveData6To7` & `7To8` migrated `member_flag` bit `0x10` → `0x08`).

---

## 2. Top-Level Save File Fields

Every Suikoden I save file has these **18 top-level JSON fields**:

| Field Name | Type & Length | Human Meaning & Editor Notes |
| :--- | :--- | :--- |
| `version` | Integer (`8`) | Save format version. Always keep `8`. |
| `party_data` | Object | Active party, map location, Potch, and Key Items (see Section 3). |
| `shiro_data` | Object | Castle level, Warehouse items, Old Books, Mural Paint, Bathhouse (see Section 4). |
| `tmpEventFlagS` | `byte[240]` | Main world, story, chest, and unlock flags (including Sound Sets & Window Sets at index `36`). |
| `storyFlagS` | `byte[20]` | Secondary flag buffer (usually all `0`; preserve length 20). |
| `player_base` | `object[78]` | All 78 playable combat characters (see Section 6). |
| `member_flag` | `byte[128]` | Recruitment & alive/dead flags for all 108 Stars + Ted + Odessa (see Section 5). |
| `playerName` | String | Hero's display name (e.g. `"Tir"`). |
| `playerGName` | `ushort[8]` | Legacy font/glyph code buffer for the Hero's name (e.g. `[4,0,0,0,0,0,0,0]`). Preserve length 8. |
| `playerCName` | String | Toran Castle headquarters custom name (e.g. `"Rocklake"`). |
| `playTime` | Unsigned Int | **Total play time in whole seconds** (e.g. `70707` = `19h 38m 27s`). Save UI shows `HHH:MM`, capped at `999:59`. |
| `config_data` | `byte[4]` | In-game preferences:<br>• `[0]` = Active Sound Style (`0`=Normal, `1`=Voices, `2`=Animals, `3`=Instruments, `4`=Drums)<br>• `[1]` = Audio/Stereo option (`0`/`1`)<br>• `[2]` = Active Window Style (`0`–`4`)<br>• `[3]` = Castle/UI progression config (`0`–`4`) |
| `window_data` | `short[4]` | Window border/background color values customized at Window's shop (e.g. `[769, 1500, 2400, 3300]`). |
| `ending_save` | Byte (`0` or `1`) | `0` = Normal save; `1` = Clear Game save (importable into Suikoden II). |
| `difficulty` | Byte (`0`–`2`) | `0` = Normal, `1` = Easy, `2` = Hard. |
| `language` | Byte | Language code (`0` = Japanese, `1` = English, etc.). |
| `back_log_list` | `string[100]` | Last 100 lines of dialogue history (HD Remaster). Preserve length 100. |
| `date_time_now` | String | Save timestamp displayed on the Load screen (`"YYYY/MM/DD HH:MM:SS"`). |

---

## 3. Party, Money, Map Location & Key Items (`party_data`)

| Field Name | Type & Length | Human Meaning & Editor Notes |
| :--- | :--- | :--- |
| `mochi_kin` | Integer | **Potch (Money)**. Range `0`–`999,999`. |
| `player_kazu` | Byte (`1`–`6`) | **Active Party Size**. Must equal the number of active characters in `chara_code`. |
| `chara_code` | `short[6]` | **Active Party Members** (slots `0`–`5`). Stores **`CHARACTER_ID`** values (e.g. `8` = Tir, `2` = Gremio, `1` = Cleo, `17` = Flik, `35` = Viktor). |
| `narabi` | `sbyte[6]` | **Battle Formation**. Maps each party slot to a battle position: `0, 1, 2` = Front Row; `3, 4, 5` = Back Row. |
| `narabi_log` | `sbyte[6]` | Saved/temporary formation backup (`-1` when unused). |
| `member` | `byte[6]` | Per-slot locked/forced story-member flags (`0` = normal removable member). |
| `b_chara` | `sbyte[6]` | Convoy / locked event character IDs (`-1` = none). |
| `option` | Byte | Party menu lock/option bitmask (`255` = normal unlocked). |
| `party_item_kazu` | Byte (`0`–`8`) | **Key Items Count**. Number of active key items in `party_item`. |
| `party_item` | `byte[8]` | **Key Items Bag** (up to 8 special items: Blinking Mirror `81`, Suiko Map `82`, Odessa's Earring `85`, Fake Orders `87`, Fire Spear `88`, Binoculars `174`, Bronze Axe `178`, etc.). Pad trailing empty slots with `0`. |
| `vil_no` | Byte | Current **Town / Dungeon ID**. |
| `map_no` | Byte | Current **Room / Submap Index** inside `vil_no`. |
| `area_no` | Byte | Current **World Region / Area ID** (see [suikoden_1_map_ids_and_areas_breakdown.md](suikoden_1_map_ids_and_areas_breakdown.md)). |
| `x`, `y` | Integers | Current **Player Tile Coordinates** (`X`, `Y`) on the map. |
| `field_village_flag` | Byte (`0` or `1`) | `0` = Inside a town/castle/dungeon; `1` = Standing on the World Map. |
| `party_ido_syudan` | Byte | **World Map Transport** (`0` = On Foot; boat/ship values when sailing). |
| `sound_temp` | Integer | Active BGM track ID. |

---

## 4. Castle HQ, Warehouse & Collection Progress (`shiro_data` & `tmpEventFlagS`)

This section covers **every single Headquarters progression & collection tracker** in Suikoden I.

### 4.1 Castle Level & Bathhouse Level (`shiro_data.level`)

- **Field**: `shiro_data.level` (`byte`, `0`–`4`)
  - `0` = Toran Castle not yet acquired
  - `1` = **Castle Level 1** (also **Bathhouse Level 1**)
  - `2` = **Castle Level 2** (also **Bathhouse Level 2**)
  - `3` = **Castle Level 3** (also **Bathhouse Level 3**)
  - `4` = **Castle Level 4** (also **Bathhouse Level 4** — maximum)
- **Bathhouse Level Proof**: Disassembly of `D_bath_c.bath_demo` (`0x1812947E4`) confirms there is **no separate bathhouse level variable**—the game computes `bath_level = (shiro_data.level - 1) & 3` directly from `shiro_data.level`.

### 4.2 Rock's Warehouse / Item Storage (`shiro_data.azukari_kantei`)

- **Active Field**: `shiro_data.azukari_kantei` — an array of **256 pairs** (`[normalQty, unappraisedQty]`), indexed directly by **`item_id` (`0`–`255`)**:
  - `shiro_data.azukari_kantei[item_id][0]` = Quantity of **normal / appraised** items in Rock's Warehouse (`0`–`99`).
  - `shiro_data.azukari_kantei[item_id][1]` = Quantity of **unappraised (`???`)** antiques in Rock's Warehouse (`0`–`99`).
- **Example from `Data0.json`**:
  - `azukari_kantei[149] = [2, 0]` → 2 × **Fortune Orb** stored in Warehouse.
  - `azukari_kantei[114] = [0, 6]` → 6 × **??? Urn** (unappraised Defective Urn) stored in Warehouse.
- **Legacy Field**: `shiro_data.azukari` (`byte[256]`) is **obsolete** (replaced in save version 5). Leave it as 256 zeros.

### 4.3 Old Books — Hugo's Library (`shiro_data.tosyokan`)

- **Field**: `shiro_data.tosyokan` (`byte`, 8-bit bitmask)
- Each bit represents one Old Book turned in to Hugo:

| Bit | Hex | Value | Old Book | Item ID |
| :---: | :---: | :---: | :--- | :---: |
| Bit 0 | `0x01` | `1` | Old Book Vol. 1 | `106` |
| Bit 1 | `0x02` | `2` | Old Book Vol. 2 | `107` |
| Bit 2 | `0x04` | `4` | Old Book Vol. 3 | `108` |
| Bit 3 | `0x08` | `8` | Old Book Vol. 4 | `109` |
| Bit 4 | `0x10` | `16` | Old Book Vol. 5 | `110` |
| Bit 5 | `0x20` | `32` | Old Book Vol. 6 | `111` |
| Bit 6 | `0x40` | `64` | Old Book Vol. 7 | `112` |
| Bit 7 | `0x80` | `128` | Old Book Vol. 8 | `113` |

- **All 8 Books Unlocked**: `shiro_data.tosyokan = 255` (`0xFF`).

### 4.4 Paint — Ivanov's Mural (`shiro_data.hekiga`)

- **Field**: `shiro_data.hekiga` (`byte[2]`)
  - **`hekiga[1]`** = **Paints turned in to Ivanov** (bitmask written by `D_wall_c.check_enogu`):
    - Bits `0`–`6` correspond to the **7 Paints**: Red (`99`), Blue (`100`), Yellow (`101`), Green (`102`), White (`103`), Black (`104`), Pink (`105`).
    - Bit `7` (`0x80`) = Mural completion flag.
  - **`hekiga[0]`** = **Mural visual painting progress** (tracks which colors Ivanov has finished painting onto the wall).
- **100% Completed Mural**: Set **`shiro_data.hekiga = [255, 255]`**.

### 4.5 Sound Sets (Melodye) & Window Sets (Window) (`tmpEventFlagS[36]`)

Verified directly from `Ms_ws_main_c.CheckNewMelody` (`0x18123A720`) and `Ws_ws_main_c.CheckNewWindow` (`0x18131B910`). **Both collections share a single byte: `tmpEventFlagS[36]` (`0x24`)!**

| Bit | Hex | Value | Collection | Unlocked Set | Item ID |
| :---: | :---: | :---: | :--- | :--- | :---: |
| Bit 0 | `0x01` | `1` | **Window Sets** (Window) | Window Set 0 | `95` |
| Bit 1 | `0x02` | `2` | **Window Sets** (Window) | Window Set 1 | `96` |
| Bit 2 | `0x04` | `4` | **Window Sets** (Window) | Window Set 2 | `97` |
| Bit 3 | `0x08` | `8` | **Window Sets** (Window) | Window Set 3 | `98` |
| Bit 4 | `0x10` | `16` | **Sound Sets** (Melodye) | Sound Set 0 (Voices) | `91` |
| Bit 5 | `0x20` | `32` | **Sound Sets** (Melodye) | Sound Set 1 (Animals) | `92` |
| Bit 6 | `0x40` | `64` | **Sound Sets** (Melodye) | Sound Set 2 (Instruments) | `93` |
| Bit 7 | `0x80` | `128` | **Sound Sets** (Melodye) | Sound Set 3 (Drums) | `94` |

- **Unlock all 4 Window Sets**: `tmpEventFlagS[36] |= 0x0F`
- **Unlock all 4 Sound Sets**: `tmpEventFlagS[36] |= 0xF0`
- **Unlock ALL Sound + Window Sets**: `tmpEventFlagS[36] = 255` (`0xFF`)
- **Active Selection & Custom Colors**:
  - **Active Sound Style**: `config_data[0]` (`0` = Normal, `1` = Voices, `2` = Animals, `3` = Instruments, `4` = Drums)
  - **Active Window Style**: `config_data[2]` (`0` = Default, `1`–`4` = Window Sets 0–3)
  - **Custom Window Colors** (set at Window's shop): `window_data[0..3]` (`short[4]`)

### 4.6 Flower Seeds — Zen's Garden

- In Suikoden I, **Red Flower Seeds (`161`)**, **Blue Flower Seeds (`162`)**, and **Yellow Flower Seeds (`163`)** are the three items required to recruit **Zen** at Qlon Temple.
- Once Zen is recruited (`member_flag` set to `9`), he tends the castle flower garden automatically—there is **no separate post-recruitment seed-collection bitmask** in `shiro_data` (unlike Old Books, Paints, Sound Sets, and Window Sets). If you want to give the player seeds before recruiting Zen, add Item IDs `161`, `162`, and `163` to a character's bag or Rock's Warehouse (`azukari_kantei`).

### 4.7 Bathhouse Decorations (Sansuke) & HQ Discovery Bitmask

- **Bathhouse Keeper**: **Sansuke** (`member_flag[95]`, recruited at Qlon Temple). Bathhouse level scales automatically with `shiro_data.level` (`1`–`4`).
- **`shiro_data.furo[8]`**: The **8 antique display slots** inside Sansuke's Bathhouse:
  - `furo[0]`–`furo[5]`: 6 Urn / Ornament pedestals (Item IDs `114`–`129`).
  - `furo[6]`–`furo[7]`: 2 Wall Painting frames (Item IDs `130`–`134`).
  - `255` (`0xFF`) = Empty slot (note: `D_bath_c.bath_demo` automatically converts `0` to `255` on entry).
- **`shiro_data.furo_data[8]`**: Auxiliary bathhouse slot flags (usually all `0`).
- **`shiro_data.okimono[20]`**: Castle ornament placement array (preserve length 20).
- **`shiro_data.dougu[8]`**: **256-bit item discovery / HQ shop unlock bitmask** (8 × 32-bit unsigned integers). Item `id` is flagged at `(dougu[id / 32] >> (id % 32)) & 1`.
- **`shiro_data.consume[4]`**: HQ consumable counters (preserve length 4).

### 4.8 HQ Facility & Collection Caretakers (`member_flag` Indices)

Each Toran Castle collection/facility is unlocked by recruiting its caretaker (`member_flag[id] = 9`):

| Facility / Collection | Caretaker | `member_flag` Index | Recruitment Location | Save Data Field(s) |
| :--- | :--- | :---: | :--- | :--- |
| **Warehouse / Storage** | **Rock** | `85` | Pannu Yakuta Castle | `shiro_data.azukari_kantei[0..255]` |
| **Sound Sets** | **Melodye** | `86` | Kirov | `tmpEventFlagS[36]` (bits `4`–`7`), `config_data[0]` |
| **Window Sets** | **Window** | `87` | Warriors' Village | `tmpEventFlagS[36]` (bits `0`–`3`), `config_data[2]`, `window_data[0..3]` |
| **Flower Garden / Seeds** | **Zen** | `90` | Qlon Temple | Items `161`–`163` (recruitment); no separate post-recruit counter |
| **Library / Old Books** | **Hugo** | `93` | Qlon Temple | `shiro_data.tosyokan` (bits `0`–`7`) |
| **Mural / 7 Paints** | **Ivanov** | `94` | Scarleticia Castle | `shiro_data.hekiga[0..1]` |
| **Bathhouse** | **Sansuke** | `95` | Qlon Temple | `shiro_data.level` (bath level), `shiro_data.furo[0..7]` (decorations) |

---

## 5. 108 Stars of Destiny Recruitment & Status (`member_flag[128]`)

`member_flag` has 128 bytes. Indices **`0`–`107`** are the **108 Stars of Destiny**; **`108`** is **Ted**; **`109`** is **Odessa**; **`110`–`127`** are unused (`0`).

### 5.1 Bitmask Values (Verified in `ShowMemberFlg`, `UpdateSaveData6To7` & `7To8`)

| Byte Value | Hex | Meaning | When to Use in Your Editor |
| :---: | :---: | :--- | :--- |
| **`0`** | `0x00` | **Not Recruited** | Default for unrecruited Stars. |
| **`8`** | `0x08` | **Temporarily Away** | Previously recruited (`0x08`), currently unavailable in story (`0x01` cleared). |
| **`9`** | `0x09` | **Recruited & Alive** (`0x08 \| 0x01`) | **ALWAYS use `9` (not `1`) to recruit a Star in v8 saves** so Tablet of Stars & HD achievements register properly! |
| **`10`** | `0x0A` | **Killed in War Battle** (`0x08 \| 0x02`) | Permanently dead (e.g. Gremio before resurrection, or War Battle casualty). Change **`10` → `9`** to revive! |

---

## 6. Playable Character Data (`player_base[78]`)

`player_base` always contains **78 entries**—one for every combat-capable character (including story guests Ted and Odessa). Non-combat castle staff (Mathiu, Rock, Marie, Hugo, Ivanov, Sansuke, Melodye, Window, Zen, etc.) only exist in `member_flag`, not in `player_base`.

### 6.1 Character Fields (`PLAYER_BASE`)

| Field | Type & Range | Human Meaning |
| :--- | :--- | :--- |
| `chara_no` | Integer (`0`–`109`) | Canonical `CHARACTER_ID` linking to `party_data.chara_code` and `member_flag[chara_no]`. **Do not modify.** |
| `level` | Byte (`1`–`99`) | Character Level. |
| `exp` | UShort (`0`–`999`) | Experience points toward next level (levels up at `1000`). |
| `hp` / `max_hp` | UShort (`0`–`999`) | Current HP and Maximum HP. |
| `magic_point` | `byte[5]` | Remaining Magic Points per spell tier: `[0]` unused (`0`), `[1]` = Lv.1 MP, `[2]` = Lv.2 MP, `[3]` = Lv.3 MP, `[4]` = Lv.4 MP. |
| `noryoku` | `byte[6]` (`0`–`255`) | Base stats in exact order:<br>• `[0]` = **PWR** (Strength)<br>• `[1]` = **SKL** (Skill / Tech)<br>• `[2]` = **DEF** (Defense / Guard)<br>• `[3]` = **SPD** (Speed)<br>• `[4]` = **MGC** (Magic)<br>• `[5]` = **LUK** (Luck) |
| `status` | UShort (Bitmask) | Status ailment flags (`0` = Healthy). Non-zero bits cover Poison, Balloon, Bucket, Unconscious, Unbalanced, Silence. Set to `0` to cure all ailments. |
| `seicho_type` | `byte[7]` | Growth-rate curve IDs (HP + 6 stats). Keep untouched in standard editing. |
| `item_kazu` | Byte (`0`–`9`) | **Active Personal Inventory Count**. Only slots `0` through `item_kazu - 1` are real; slots `>= item_kazu` contain leftover garbage! |
| `item` | `PLAYER_ITEM[9]` | 9 personal inventory slots (holds both equipped gear and carried items). |
| `buki_data` | `PLAYER_BUKI` | Character's weapon, sharpen level (`1`–`16`), and embedded rune pieces. |
| `monsyo_data` | `PLAYER_MONSYO` | Character's equipped Rune (`monsyo_id`). |

### 6.2 Personal Inventory Slots (`PLAYER_ITEM`)

Each of the 9 entries in `player_base[i].item` has 3 fields:

- **`item_id`** (`ushort`): Item ID (`1`–`179`; `0` = empty).
- **`soubi`** (`byte`): Equipment / appraisal state:
  - `0` = Carried in bag (not equipped)
  - `1` = Equipped — **Head** (Helmet / Hat)
  - `2` = Equipped — **Body** (Armor / Robe)
  - `3` = Equipped — **Shield** (Hand)
  - `4` = Equipped — **Accessory Slot 1**
  - `5` = Equipped — **Accessory Slot 2**
  - `0x80` (`128`) bit = **Locked / Unremovable Equipment** (e.g. `129` = Locked Head, `130` = Locked Body, `132` = Locked Accessory 1)
  - `255` (`0xFF`) = **Unappraised (`???`) Antique** carried in bag
- **`data`** (`byte`): **Stack / Charge count** for stackable consumables (e.g. Medicine `data: 1..6`, Mega Medicine `data: 1..3`, Antitoxin, Escape Talisman). `0` for equipment and runes.

### 6.3 Weapon & Weapon Rune Pieces (`buki_data`)

- **`buki_id`** (`byte`): Character's unique weapon ID (`1`–`79`).
- **`level`** (`byte`): Blacksmith sharpen level (`1`–`16`).
- **`monsyo`** (`byte[6]`): **Elemental Rune Pieces attached at the Blacksmith**:
  - `monsyo[0]` = **Active Element**: `0` = None, `1` = Fire, `2` = Water, `3` = Wind, `4` = Earth, `5` = Thunder.
  - `monsyo[1]` = Fire Piece count (when `monsyo[0] == 1`)
  - `monsyo[2]` = Water Piece count (when `monsyo[0] == 2`)
  - `monsyo[3]` = Wind Piece count (when `monsyo[0] == 3`)
  - `monsyo[4]` = Earth Piece count (when `monsyo[0] == 4`)
  - `monsyo[5]` = Thunder Piece count (when `monsyo[0] == 5`)

### 6.4 Equipped Rune (`monsyo_data`)

- **`monsyo_id`** (`byte`): Equipped Rune ID (`0` = None; see Section 7.2 for all 33 Runes).
- **`monsyo_level`** (`byte`) & **`monsyo_exp`** (`ushort`): Typically `0`.

---

## 7. Complete Human-Readable Lookup Tables

### 7.1 All 33 Equipped Runes (`monsyo_data.monsyo_id`)

| ID | Rune Name | | ID | Rune Name | | ID | Rune Name |
| :---: | :--- | :---: | :---: | :--- | :---: | :---: | :--- |
| `0` | *(None)* | | `12` | Clone Rune | | `24` | Champion's Rune |
| `1` | Soul Eater | | `13` | Double-Jab Rune | | `25` | Turtle Rune |
| `2` | Fire Rune | | `14` | Killer Rune | | `26` | Phero Rune |
| `3` | Water Rune | | `15` | Counter Rune | | `27` | Rage Rune |
| `4` | Wind Rune | | `16` | Spark Rune | | `28` | Flowing Rune |
| `5` | Lightning Rune | | `17` | Haziness Rune | | `29` | Cyclone Rune |
| `6` | Earth Rune | | `18` | Gale Rune | | `30` | Mother Earth Rune |
| `7` | Resurrection Rune | | `19` | Sunbeam Rune | | `31` | Thunder Rune |
| `8` | Boar Rune | | `20` | Speed Rune | | `32` | Soul Eater (Ted / Awakened) |
| `9` | Shrike Rune | | `21` | High-Speed Rune | | `33` | High-Speed Rune (True / Stallion) |
| `10` | Falcon Rune | | `22` | Fortune Rune | | | |
| `11` | Blaze Rune | | `23` | Prosperity Rune | | | |

### 7.2 Complete Item ID Reference (Categories & Key Ranges)

Verified against `G1_item_h`, `text_gsd1_en`, and live `Data0.json` inventories & Warehouse (`azukari_kantei`):

- **Headgear (`1`–`8`)**: `1` Bandana, `2` Headband, `3` Pointy Hat, `4` Half Helmet, `5` Headgear, `6` Full Helmet, `7` Silver Hat, `8` Horned Helmet.
- **Body Armor (`9`–`24`)**: `9` Robe, `10` Tunic, `11` Fur Robe, `12` Chest Plate, `13` Guard Robe, `14` Martial Arts Robe, `15` Leather Armor, `16` Half Armor, `17` Magic Robe, `18` Ninja Garb, `19` Dragon Armor, `20` Master's Robe, `21` Full Armor, `22` Taikyoku Tunic, `23` Master's Garb, `24` Windspun Armor.
- **Basic Consumables (`25`–`29`, `72`–`73`)**: `25` Medicine (stack up to 6), `26` Antitoxin (stack up to 6), `27` Needle, `72` Mega Medicine (stack up to 3), `73` Escape Talisman (stack up to 1).
- **Accessories — Boots, Gloves, Capes, Rings, Collars (`30`–`59`)**:
  - Boots: `30` Wooden Shoes, `31` Boots, `32` Toe Shoes, `33` Winged Boots, `34` Earth Boots
  - Gloves: `35` Gloves, `36` Gauntlet, `37` Silverlet, `38` Goldlet, `39` Main-Gauche, `40` Power Gloves
  - Capes: `41` Cape, `42` Fur Cape, `43` Cape of Darkness, `44` Crimson Cape
  - Rings & Misc: `45` Circlet, `46` Blue Ribbon, `47` Feather, `48` Silver Ring, `49` Greaves, `50` Shoulder Pads, `51` Emblem, `52` Star Earrings, `53` Rose Brooch, `54` Guard Ring, `55` Speed Ring, `56` Power Ring, `57` Collar, `58` Silver Collar, `59` Gold Collar
- **Elemental Weapon Rune Pieces (`60`–`64`)**: `60` Fire, `61` Water, `62` Wind, `63` Lightning, `64` Earth Rune Piece.
- **Shields (`67`–`70`)**: `67` Wooden Shield, `68` Iron Shield, `69` Chaos Shield, `70` Earth Shield.
- **Stat Rune Pieces (`74`–`79`)**: `74` STR, `75` DEX, `76` PROT, `77` MAG, `78` SPD, `79` LCK Rune Piece.
- **Special & Key Items (`80`–`90`, `173`–`179`)**: `80` Dragon Incense, `81` Blinking Mirror, `82` Suiko Map, `83` Sacrificial Buddha, `84` Astral Predications, `85` Odessa's Earring, `86` Flowing Water Cane, `87` Fake Orders, `88` Fire Spear, `89` Moonlight Herb, `90` Mathiu's Letter, `173` Illustrated War Scroll, `174` Binoculars, `175` Kirinji, `176` Engine, `177` Blueprints, `178` Bronze Axe.
- **Sound Sets (`91`–`94`)**: `91` Sound Set 0, `92` Sound Set 1, `93` Sound Set 2, `94` Sound Set 3.
- **Window Sets (`95`–`98`)**: `95` Window Set 0, `96` Window Set 1, `97` Window Set 2, `98` Window Set 3.
- **Paints for Ivanov (`99`–`105`)**: `99` Red, `100` Blue, `101` Yellow, `102` Green, `103` White, `104` Black, `105` Pink Paint.
- **Old Books for Hugo (`106`–`113`)**: `106` Old Book Vol. 1 through `113` Old Book Vol. 8.
- **Antiques — Urns (`114`–`122`), Ornaments (`123`–`129`), Paintings (`130`–`134`)**:
  - Urns: `114` Defective Urn, `115` Octopus Pot, `116` Flower Vase, `117` Wide Urn, `118` Persian Lamp, `119` Blue Dragon Urn, `120` Celadon Urn, `121` Black Urn, `122` Fine China
  - Ornaments: `123` Hex Doll, `124` Japanese Dish, `125` Chinese Dish, `126` Peeing Boy, `127` Bonsai Tree, `128` Knight Statue, `129` Goddess Statue
  - Paintings: `130` Graffiti, `131` Flower Painting, `132` Lovers' Garden, `133` Landscape Scroll, `134` Beauties of Nature
- **Rune Orbs (`135`–`153`, `164`–`172`)**: `135` Boar, `136` Shrike, `137` Falcon, `138` Blaze, `139` Gadget, `140` Clone, `141` Double-Jab, `142` Killer, `143` Counter, `144` Spark, `145` Haziness, `146` Gale, `147` Sunbeam, `148` Speed, `149` Fortune, `150` Prosperity, `151` Champion's, `152` Turtle, `153` Phero; `164` Resurrection, `165` Rage, `166` Flowing, `167` Cyclone, `168` Mother Earth, `169` Thunder, `171` Sound Orb, `172` Window Orb.
- **Recruitment & Trade Quest Items (`154`–`163`)**: `154` Nameless Urn (Jabba), `155` Opal (Esmeralda), `156` Soap, `157` Soy Sauce, `158` Salt, `159` Yardstick, `160` Sugar, **`161` Red Flower Seeds**, **`162` Blue Flower Seeds**, **`163` Yellow Flower Seeds** (Zen).

### 7.3 Key Character IDs (`CHARACTER_ID` ↔ `player_base` Index)

All 110 entries in `member_flag[0..109]` correspond to `CHARACTER_ID` (`0`–`107` = 108 Stars of Destiny, `108` = Ted, `109` = Odessa). Key combat characters and their exact `player_base` slot:

| Character | `chara_no` (`CHARACTER_ID`) | `player_base` Index | | Character | `chara_no` (`CHARACTER_ID`) | `player_base` Index |
| :--- | :---: | :---: | :---: | :--- | :---: | :---: |
| **Tir (Hero)** | `8` | `0` | | **Flik** | `17` | `45` |
| **Gremio** | `2` | `1` | | **Humphrey** | `21` | `20` |
| **Pahn** | `6` | `2` | | **Kasumi** | `23` | `58` |
| **Cleo** | `1` | `3` | | **Kwanda** | `25` | `61` |
| **Ted** *(Guest)* | `108` | `4` | | **Luc** | `26` | `31` |
| **Viktor** | `35` | `5` | | **Lepant** | `30` | `16` |
| **Odessa** *(Guest)* | `109` | `6` | | **Tai Ho** | `32` | `8` |
| **Camille** | `3` | `7` | | **Tengaar** | `33` | `76` |
| **Kirkis** | `4` | `10` | | **Valeria** | `36` | `11` |
| **Mose** | `5` | `22` | | **Kai** | `91` | `25` |
| **Sonya** | `10` | `47` | | **Stallion** | `74` | `21` |
| **Futch** | `19` | `48` | | **Pesmerga** | `107` | `72` |

*(For the full 110-character localized name list, pull directly from `TextAsset/text_gsd1_en` IDs `1`–`78` and `CHARACTER_ID.cs` `0`–`109` when generating your editor's JSON data tables.)*

---

## 8. Suikoden II Clear Save Import (`G2_G1SAVE`)

When Suikoden II HD Remaster imports a Suikoden I Clear Save (`ending_save: 1`), `GSDShare.G2_G1SAVE` reads:
- **Names & Metadata**: `playerName` (McDohl's name in S2), `playerCName`, `playTime`, `difficulty`, `language`, `date_time_now`.
- **Story Continuity**: `member_flag[2]` (Gremio alive/dead), `member_flag[6]` (Pahn alive/dead), total count of recruited Stars in `member_flag[0..107]` (108 enables Gremio's revival / best ending continuity), `shiro_data.level`.
- **Returning Characters**: Level, weapon level, and equipped armor for all returning S1 characters (`player_base[*]`).

---

## 9. Save Editor Validation Rules (Must-Haves)

1. **Keep Exact Array Lengths**: `tmpEventFlagS` (`240`), `storyFlagS` (`20`), `player_base` (`78`), `member_flag` (`128`), `playerGName` (`8`), `config_data` (`4`), `window_data` (`4`), `back_log_list` (`100`), `shiro_data.azukari_kantei` (`256` pairs), `shiro_data.azukari` (`256`), `shiro_data.dougu` (`8`), `shiro_data.furo` (`8`), `shiro_data.okimono` (`20`), `party_data.chara_code` (`6`), `party_data.party_item` (`8`), `player_base[i].item` (`9`).
2. **Sync Counts**: Always keep `party_data.player_kazu`, `party_data.party_item_kazu`, and `player_base[i].item_kazu` synchronized with the compacted active entries.
3. **Strip UTF-8 BOM on Read**: `SuikodenFix` decrypted files may begin with a UTF-8 BOM (`\uFEFF`).
4. **Silent `.bak` Backups**: Always create `.bak` backups silently without download popups or modal dialogs.

---

## 10. Complete Portrait Mapping (`CHARACTER_ID` → `fp_gsd1_XXX`)

In Suikoden I HD Remaster, portrait assets live at `gsd1/hd/face/fp_gsd1_{faceId:000}` and are resolved from a character's `CHARACTER_ID` (`chara_no` / `member_flag` index) via `Ws_face_c.FACE_ID_CONVERT_TABLE[characterId]` (extracted directly from `global-metadata.dat`).

**Special Runtime Overrides** (in `Ws_face_c.CharacterIDConvertToFaceIDStatic`):
- **Ted (`108`)**: Uses `fp_gsd1_118` (flashback / young Ted) when `party_data.area_no == 8`, otherwise `fp_gsd1_112`.
- **NPC (`122`)**: Uses `fp_gsd1_039` when `area_no == 8` or (`area_no == 0` and `vil_no == 11`).
- **Rule for all 78 Combat Characters**: Face IDs `40`–`117` correspond 1-to-1 with `text_gsd1_en` IDs `1`–`78` (`text_id = faceId - 39`).

### 10.1 All 108 Stars of Destiny + Guests (`0`–`109`)

| `chara_no` | Name | Portrait Asset | Face ID | | `chara_no` | Name | Portrait Asset | Face ID |
| :---: | :--- | :--- | :---: | :---: | :---: | :--- | :--- | :---: |
| `0` | Eileen | `fp_gsd1_040` | `40` | | `55` | Fuma | `fp_gsd1_055` | `55` |
| `1` | Cleo | `fp_gsd1_049` | `49` | | `56` | Lotte | `fp_gsd1_081` | `81` |
| `2` | Gremio | `fp_gsd1_062` | `62` | | `57` | Esmeralda | `fp_gsd1_009` | `9` |
| `3` | Camille | `fp_gsd1_071` | `71` | | `58` | Templeton | `fp_gsd1_020` | `20` |
| `4` | Kirkis | `fp_gsd1_075` | `75` | | `59` | Hellion | `fp_gsd1_066` | `66` |
| `5` | Mose | `fp_gsd1_090` | `90` | | `60` | Apple | `fp_gsd1_008` | `8` |
| `6` | Pahn | `fp_gsd1_095` | `95` | | `61` | Mina | `fp_gsd1_093` | `93` |
| `7` | Liukan | `fp_gsd1_101` | `101` | | `62` | Sheena | `fp_gsd1_110` | `110` |
| `8` | **Tir (Hero)** | `fp_gsd1_105` | `105` | | `63` | Hix | `fp_gsd1_067` | `67` |
| `9` | Sylvina | `fp_gsd1_107` | `107` | | `64` | Crowley | `fp_gsd1_052` | `52` |
| `10` | Sonya | `fp_gsd1_108` | `108` | | `65` | Fu Su Lu | `fp_gsd1_059` | `59` |
| `11` | Anji | `fp_gsd1_041` | `41` | | `66` | Eikei | `fp_gsd1_054` | `54` |
| `12` | Varkas | `fp_gsd1_044` | `44` | | `67` | Kamandol | `fp_gsd1_047` | `47` |
| `13` | Ronnie Bell | `fp_gsd1_045` | `45` | | `68` | Quincy | `fp_gsd1_097` | `97` |
| `14` | Kuromimi | `fp_gsd1_048` | `48` | | `69` | Meese | `fp_gsd1_088` | `88` |
| `15` | Krin | `fp_gsd1_050` | `50` | | `70` | Maas | `fp_gsd1_084` | `84` |
| `16` | Kasim | `fp_gsd1_053` | `53` | | `71` | Mace | `fp_gsd1_086` | `86` |
| `17` | Flik | `fp_gsd1_056` | `56` | | `72` | Moose | `fp_gsd1_092` | `92` |
| `18` | Fukien | `fp_gsd1_057` | `57` | | `73` | Blackman | `fp_gsd1_046` | `46` |
| `19` | Futch | `fp_gsd1_058` | `58` | | `74` | Clive | `fp_gsd1_051` | `51` |
| `20` | Gen | `fp_gsd1_060` | `60` | | `75` | Stallion | `fp_gsd1_109` | `109` |
| `21` | Humphrey | `fp_gsd1_065` | `65` | | `76` | Meg | `fp_gsd1_085` | `85` |
| `22` | Kage | `fp_gsd1_069` | `69` | | `77` | Maximillian | `fp_gsd1_000` | `0` |
| `23` | Kasumi | `fp_gsd1_072` | `72` | | `78` | Ledon | `fp_gsd1_001` | `1` |
| `24` | Kun To | `fp_gsd1_005` | `5` | | `79` | Taggart | `fp_gsd1_006` | `6` |
| `25` | Kwanda | `fp_gsd1_079` | `79` | | `80` | Gon | `fp_gsd1_061` | `61` |
| `26` | Luc | `fp_gsd1_083` | `83` | | `81` | Kirke | `fp_gsd1_078` | `78` |
| `27` | Mathiu | `fp_gsd1_002` | `2` | | `82` | Georges | `fp_gsd1_010` | `10` |
| `28` | Milich | `fp_gsd1_087` | `87` | | `83` | Giovanni | `fp_gsd1_011` | `11` |
| `29` | Milia | `fp_gsd1_091` | `91` | | `84` | Sancho | `fp_gsd1_012` | `12` |
| `30` | Lepant | `fp_gsd1_098` | `98` | | `85` | **Rock** *(Warehouse)* | `fp_gsd1_013` | `13` |
| `31` | Sydonia | `fp_gsd1_106` | `106` | | `86` | **Melodye** *(Sound Sets)* | `fp_gsd1_014` | `14` |
| `32` | Tai Ho | `fp_gsd1_111` | `111` | | `87` | **Window** *(Window Sets)* | `fp_gsd1_015` | `15` |
| `33` | Tengaar | `fp_gsd1_113` | `113` | | `88` | Gaspar | `fp_gsd1_016` | `16` |
| `34` | Tesla | `fp_gsd1_004` | `4` | | `89` | Onil | `fp_gsd1_017` | `17` |
| `35` | Viktor | `fp_gsd1_114` | `114` | | `90` | **Zen** *(Garden)* | `fp_gsd1_018` | `18` |
| `36` | Valeria | `fp_gsd1_115` | `115` | | `91` | Kai | `fp_gsd1_070` | `70` |
| `37` | Warren | `fp_gsd1_116` | `116` | | `92` | Sergei | `fp_gsd1_104` | `104` |
| `38` | Yam Koo | `fp_gsd1_117` | `117` | | `93` | **Hugo** *(Library)* | `fp_gsd1_019` | `19` |
| `39` | Juppo | `fp_gsd1_068` | `68` | | `94` | **Ivanov** *(Mural)* | `fp_gsd1_021` | `21` |
| `40` | Kessler | `fp_gsd1_073` | `73` | | `95` | **Sansuke** *(Bathhouse)* | `fp_gsd1_102` | `102` |
| `41` | Leonardo | `fp_gsd1_080` | `80` | | `96` | Jabba | `fp_gsd1_022` | `22` |
| `42` | Griffith | `fp_gsd1_063` | `63` | | `97` | Viki | `fp_gsd1_024` | `24` |
| `43` | Kanak | `fp_gsd1_076` | `76` | | `98` | Qlon | `fp_gsd1_025` | `25` |
| `44` | Joshua | `fp_gsd1_003` | `3` | | `99` | Jeane | `fp_gsd1_026` | `26` |
| `45` | Kimberly | `fp_gsd1_074` | `74` | | `100` | Kasios | `fp_gsd1_027` | `27` |
| `46` | Marie | `fp_gsd1_023` | `23` | | `101` | Antonio | `fp_gsd1_042` | `42` |
| `47` | Lorelai | `fp_gsd1_100` | `100` | | `102` | Lester | `fp_gsd1_099` | `99` |
| `48` | Alen | `fp_gsd1_043` | `43` | | `103` | Marco | `fp_gsd1_028` | `28` |
| `49` | Glenshiel | `fp_gsd1_064` | `64` | | `104` | Chapman | `fp_gsd1_029` | `29` |
| `50` | Vincent | `fp_gsd1_007` | `7` | | `105` | Chandler | `fp_gsd1_030` | `30` |
| `51` | Rubi | `fp_gsd1_082` | `82` | | `106` | Leon | `fp_gsd1_031` | `31` |
| `52` | Morgan | `fp_gsd1_089` | `89` | | `107` | Pesmerga | `fp_gsd1_096` | `96` |
| `53` | Kreutz | `fp_gsd1_077` | `77` | | `108` | **Ted** *(Guest)* | `fp_gsd1_112` *(or `118`)* | `112` |
| `54` | Sarah | `fp_gsd1_103` | `103` | | `109` | **Odessa** *(Guest)* | `fp_gsd1_094` | `94` |

### 10.2 Key Story NPCs (`110`–`169`)

| `chara_no` | NPC | Portrait Asset | Face ID | | `chara_no` | NPC | Portrait Asset | Face ID |
| :---: | :--- | :--- | :---: | :---: | :---: | :--- | :--- | :---: |
| `110` | Teo McDohl | `fp_gsd1_036` | `36` | | `118` | Leknaat | `fp_gsd1_124` | `124` |
| `111` | Barbarossa | `fp_gsd1_119` | `119` | | `139` | Neclord | `fp_gsd1_125` | `125` |
| `112` | Windy | `fp_gsd1_120` | `120` | | `140` | Zorak | `fp_gsd1_127` | `127` |
| `113` | Kraze | `fp_gsd1_121` | `121` | | `141` | Yuber | `fp_gsd1_039` | `39` |
| `114` | Kanaan | `fp_gsd1_122` | `122` | | `150` | Dwarf Chief | `fp_gsd1_128` | `128` |
| `115` | Sanchez | `fp_gsd1_038` | `38` | | `157` | Han Cunningham | `fp_gsd1_129` | `129` |
| `117` | Ain Gide | `fp_gsd1_123` | `123` | | `165`–`169` | Special / Event Portraits | `fp_gsd1_032`–`035`, `037` | `32`–`35`, `37` |
