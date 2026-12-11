# Suikoden II Low-Tier Character Stat Growth Research & Rebalance

This document catalogs the vanilla stat growth mechanics in **Suikoden II HD Remaster (`GSD2`)**, documents the vanilla engine bug affecting **Chuchara**, identifies the weakest combat characters across all 83 playable character IDs, and details the rebalanced growth curves applied by [S2LowTierStatGrowthPatch.cs](../Patches/S2LowTierStatGrowthPatch.cs) (`EnhanceLowTierStatGrowth` under `[06 Battle & Combat]`).

---

## 1. Engine Stat Growth Mechanics (`G2_LEVEL` & `C_KOTEI_DAT`)

Every playable character (`ID 1..83`) stores 8 packed 4-bit growth types (`0–15`) in `CHARA_DATA.c_kotei_dat[id].seicyo_type[0..3]`:

| Byte | High Nibble (`>> 4`) | Low Nibble (`& 0x0F`) |
| :-: | :--- | :--- |
| `seicyo_type[0]` | `pk = 0` **POW** (Strength) | `pk = 1` **MAG** (Magic) |
| `seicyo_type[1]` | `pk = 2` **DEF** (Protection) | `pk = 3` **MDF** (Magic Defense) |
| `seicyo_type[2]` | `pk = 4` **TEC** (Skill / Technique) | `pk = 5` **SPD** (Speed) |
| `seicyo_type[3]` | `pk = 6` **LUK** (Luck) | `pk = 7` **HP** (Max HP) |

On each level-up (`G2_LEVEL.level_up`), the engine increments `level` first, then computes gains using fixed-point lookup tables in `G2_LEVEL`:

* **Stats (`G2_LEVEL.g2_para_increase`):** `gain = (noryoku_up_table[idx] + rand(0..255)) >> 8` (expected gain = `table[idx] / 256.0`).
* **HP (`G2_LEVEL.g2_hp_increase`):** `gain = (hp_up_table[idx] + rand(0..511)) >> 8` (expected gain = `(table[idx] + 128) / 256.0`).
* **Standard Level Brackets:**
  * **Lv 1–19** (`level < 20`): `idx = type * 3 + 0`
  * **Lv 20–59** (`20 <= level < 60`): `idx = type * 3 + 1`
  * **Lv 60–99** (`level >= 60`): `idx = type * 3 + 2`
  * *(Types `9` and `10` shift early at Lv 15; Type `14` has a 4th breakpoint at Lv 80.)*

### Exact `G2_LEVEL` Lookup Tables (Extracted from `global-metadata.dat`)

| Type | HP `<20` / `20–59` / `60–99` (avg/lv) | Stat `<20` / `20–59` / `60–99` (avg/lv) | Notes |
| :-: | :--- | :--- | :--- |
| `0` | `3.76 / 6.25 / 4.34` | `0.95 / 0.67 / 0.38` | Tuta's vanilla HP (lowest human HP) |
| `1` | `4.97 / 6.88 / 4.34` | `1.31 / 0.88 / 0.48` | Makumaku's vanilla HP |
| `2` | `6.13 / 7.75 / 4.86` | `1.68 / 1.12 / 0.56` | Mukumuku/Mikumiku/Mekumeku HP |
| `3` | `7.55 / 8.50 / 5.11` | `2.05 / 1.42 / 0.56` | Standard mage/light HP (Luc, Viki, Nanami) |
| `4` | `8.39 / 9.50 / 4.86` | `2.52 / 1.70 / 0.56` | Standard balanced HP/stat |
| `5` | `9.23 / 10.75 / 4.86` | `2.89 / 1.95 / 0.61` | Good physical/all-rounder (Riou HP) |
| `6` | `10.71 / 11.50 / 4.86` | `3.26 / 2.20 / 0.69` | Strong fighter (Viktor HP) |
| `7` | `12.18 / 12.25 / 5.11` | `3.79 / 2.40 / 0.84` | Heavy bruiser (Humphrey/Oulan HP) |
| `8` | `13.66 / 13.50 / 5.37` | `4.37 / 2.62 / 0.97` | Elite specialty (Rikimaru HP, Luc MAG) |
| `14` | `7.55 / 4.25 / 17.42` | `0.37 / 0.32 / 1.00` (`Lv80+: 0.00*`) | Chuchara's unique curve (*see bug below) |

---

## 2. Chuchara's Vanilla Engine Bug (`G2_LEVEL` Type 14 Off-By-3 Index)

**Chuchara (`ID 79`, `g2_name_h.KKL`)** is the **only character in Suikoden II** who uses growth type **`14`** (for both **POW** and **HP**):

* **HP (Type 14):** Grows at `7.55/lv` (Lv 1–19) and a brutal **`4.25/lv`** (Lv 20–59), leaving Chuchara at **329 HP at Lv 60** — the **#1 lowest HP in the entire game**, even below Tuta's 332 HP — before spiking to `17.42/lv` from Lv 60–99 (`1,009 HP` at Lv 99).
* **POW (Type 14):** Grows at **`0.37/lv`** (Lv 1–19) and **`0.32/lv`** (Lv 20–59), leaving Chuchara at **31 POW at Lv 60** (worst in the game; even Luc has 54 POW), then `1.00/lv` from Lv 60–79 (~50 POW at Lv 79).
* **The Lv 80–99 Bug:** In both `G2_LEVEL.GetParaSeicyoIndex` (`VA 0x181A25686`) and `G2_LEVEL.g2_para_increase` (`VA 0x181A25E95`), when `seicyo_type == 14` and `level >= 80`, the game loads hardcoded index `0x2D` (**45**):
  * `noryoku_up_table[45]` is **`0`**, so Chuchara gains **+0 POW per level from Lv 80–99** (stuck at **50 POW at Lv 99**).
  * Meanwhile, the very last element `noryoku_up_table[48]` (`0x30`) is **`2560` (`+10.00` POW/level)** — which was clearly meant to take Chuchara from 50 POW at Lv 79 to **250 POW at Lv 99**, but an off-by-3 index bug completely broke it.

---

## 3. Bottom-Tier Playable Characters (Vanilla Lv 60 & Lv 99 Projections)

Ranking all 83 playable characters from `gamedata.json` reveals a steep drop-off separating the weakest combat units from the rest of the roster:

| Character | ID | Vanilla `seicyo_type` (P,M,D,MD,T,S,L,HP) | Vanilla Lv60 HP | Vanilla Lv60 Stats (P/M/D/MD/T/S/L) | Lv60 Sum | Lv99 Sum | Key Handicaps |
| :--- | :-: | :--- | :-: | :--- | :-: | :-: | :--- |
| **Mokumoku** | 78 | `4,1,4,3,1,3,3,4` | 556 | `126/70/126/106/70/106/106` | **711** | 859 | #1 lowest stat total, 0 armor, 1 rune |
| **Mikumiku** | 76 | `2,2,2,2,3,7,3,2` | 438 | `87/87/87/87/106/179/106` | **739** | 904 | #2 lowest total, 0 armor, 1 rune |
| **Mukumuku** | 48 | `3,2,2,3,3,5,3,2` | 438 | `106/87/87/106/106/144/106` | **743** | 898 | Tied #3 lowest total, 0 armor, 1 rune |
| **Mekumeku** | 77 | `3,2,2,2,3,4,5,2` | 438 | `106/87/87/87/106/126/144` | **743** | 898 | Tied #3 lowest total, 0 armor, 1 rune |
| **Tuta** | 22 | `2,2,1,3,3,5,5,0` | **332** | `87/87/70/106/106/144/144` | **744** | 898 | Lowest human HP (Type 0), DEF Type 1 |
| **Chuchara** | 79 | `14,2,5,2,5,3,6,14` | **329** | **`31`**`/87/144/87/144/106/160` | **758** | 918 | Worst Lv60 HP & POW, broken Lv80+ bug, 0 armor |
| **Makumaku** | 75 | `1,4,2,4,3,5,3,1` | **379** | `70/126/87/126/106/144/106` | **765** | 918 | #3 lowest HP (Type 1), 0 armor |
| **Hai Yo** | 66 | `3,3,4,3,3,4,4,4` | 556 | `106/106/126/106/106/126/126` | **803** | 957 | Lowest non-Tuta human stat total |
| **Hoi** | 71 | `3,2,3,2,5,6,7,3` | 497 | `106/87/106/87/144/160/179` | **869** | 1041 | Weak POW/DEF/MDF, 2nd rune locked to Lv80 |
| **Gabocha** | 29 | `3,3,3,3,6,5,6,3` | 497 | `106/106/106/106/160/144/160` | **890** | 1059 | Flat Type-3 combat stats, 1 rune slot |
| *Riou (Ref)* | 1 | `6,5,4,5,7,6,7,5` | *625* | *`160/144/127/144/179/160/179`* | *1093* | *1283* | *Protagonist benchmark* |
| *Nanami (Ref)* | 18 | `4,3,4,5,6,7,5,3` | *497* | *`126/106/126/144/160/179/144`* | *985* | *1158* | *Fast physical benchmark* |

---

## 4. Rebalanced Growth Curves (`EnhanceLowTierStatGrowth`)

With `EnhanceLowTierStatGrowth = true` in `BepInEx/config/faospark.pkcore.cfg` under `[06 Battle & Combat]`, [S2LowTierStatGrowthPatch.cs](../Patches/S2LowTierStatGrowthPatch.cs) upgrades all 10 characters to solid mid-to-upper-mid tier (~925–1000 Lv60 stat sum) while preserving each character's role and identity:

| Character | ID | Role | New `seicyo_type` (P,M,D,MD,T,S,L,HP) | New Lv60 HP (Lv99) | New Lv60 Stats (P/M/D/MD/T/S/L) | New Lv60 Sum (Lv99) |
| :--- | :-: | :--- | :--- | :-: | :--- | :-: |
| **Chuchara** | 79 | Solid Kraken Bruiser | `6,3,6,4,5,5,6,7` | **720** (920) | `157/105/160/125/144/143/160` | **995** (1167) |
| **Tuta** | 22 | Resilient Field Medic | `4,5,4,5,4,6,6,4` | **546** (735) | `125/142/125/143/126/160/160` | **981** (1149) |
| **Mukumuku** | 48 | Balanced Hero Squirrel | `5,4,5,5,5,6,5,5` | **614** (803) | `143/125/142/143/143/160/143` | **998** (1166) |
| **Makumaku** | 75 | Mage / Support Squirrel | `3,6,4,6,4,6,4,4` | **546** (735) | `105/159/125/159/126/160/126` | **961** (1130) |
| **Mikumiku** | 76 | Speedster / Crit Squirrel | `5,3,4,4,5,8,5,5` | **614** (803) | `142/105/125/125/143/199/143` | **981** (1156) |
| **Mekumeku** | 77 | Lucky / Dodge Squirrel | `5,3,5,4,5,5,7,5` | **614** (803) | `143/105/142/125/143/143/178` | **978** (1150) |
| **Mokumoku** | 78 | Tank / Bruiser Squirrel | `6,2,6,5,4,4,4,6` | **678** (867) | `159/87/159/143/125/126/126` | **925** (1091) |
| **Hai Yo** | 66 | Master Chef All-Rounder | `5,4,5,4,5,5,5,5` | **621** (810) | `143/126/143/126/143/143/143` | **965** (1129) |
| **Hoi** | 71 | Lucky Trickster | `5,3,4,3,6,6,8,5` | **617** (806) | `143/105/126/105/160/160/199` | **999** (1180) |
| **Gabocha** | 29 | Kobold Sharpshooter | `5,3,4,4,7,6,6,5` | **617** (806) | `143/106/126/126/178/160/160` | **1000** (1176) |

### Additional Runtime Behavior
* **Type-14 Bug Fix:** Patches `G2_LEVEL.GetParaSeicyoIndex` and `G2_LEVEL.g2_para_increase` so growth type `14` at Lv 80+ resolves index `48` (`+10/lv`) instead of broken index `45` (`0`).
* **Save Recalculation & Self-Heal:** When an existing save is loaded, any of the 10 characters who are already recruited (`G2_SYS.G2_cha_flag(2, id) == 1`) and above Lv 1 have their expected HP and stats recalculated for their current level. Stats below the new baseline are raised (`Math.Max`, never reducing Stat Stone boosts or high RNG rolls), MP is updated via `G2_LEVEL.UpdateMp`, and `now_hp` is healed to `max_hp`.
