# Suikoden II (`GSD2`) Stat Growth Research & PKCore Rebalances

This document catalogs the vanilla stat growth engine in **Suikoden II HD Remaster (`GSD2`)**, documents the vanilla engine bug affecting **Chuchara**, provides complete growth tables for both **bottom-tier combatants** and all **23 playable female combatants**, and details the rebalanced growth curves applied by `PKCore`:

* [S2LowTierStatGrowthPatch.cs](../Patches/S2LowTierStatGrowthPatch.cs) (`EnhanceLowTierStatGrowth` under `[06 Battle & Combat]`)
* [S2FemaleCombatantPatch.cs](../Patches/S2FemaleCombatantPatch.cs) (`EnhanceFemaleCombatants` under `[06 Battle & Combat]`)

Related references:
* [suikoden_2_character_attributes_gender_and_baths.md](suikoden_2_character_attributes_gender_and_baths.md) — Gender flags, species classification, and female-exclusive equipment.
* [suikoden_2_character_battle_ranges.md](suikoden_2_character_battle_ranges.md) — Battle ranges (`S`, `M`, `L`) for all 70 party combatants.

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
  * **Lv 1–19** (`level < 20`): `idx = type * 3 + 0` (highest growth rate per level)
  * **Lv 20–59** (`20 <= level < 60`): `idx = type * 3 + 1` (moderate growth rate per level)
  * **Lv 60–99** (`level >= 60`): `idx = type * 3 + 2` (soft-capped flat growth, `0.38–0.97`/lv for core stats)
  * *(Types `9` and `10` shift early at Lv 15; Type `14` has a 4th breakpoint at Lv 80.)*

### Exact `G2_LEVEL` Lookup Tables & Lv 60 Scale (Extracted from `global-metadata.dat`)

| Type | HP `<20` / `20–59` / `60–99` (avg/lv) | Stat `<20` / `20–59` / `60–99` (avg/lv) | Est. Lv 60 Core Stat | Est. Lv 60 HP | Notes |
| :-: | :--- | :--- | :-: | :-: | :--- |
| `0` | `3.76 / 6.25 / 4.34` | `0.95 / 0.67 / 0.38` | ~54 | ~332 | Tuta's vanilla HP (lowest human HP) |
| `1` | `4.97 / 6.88 / 4.34` | `1.31 / 0.88 / 0.48` | ~70 | ~379 | Makumaku's vanilla HP |
| `2` | `6.13 / 7.75 / 4.86` | `1.68 / 1.12 / 0.56` | ~87 | ~438 | Mukumuku/Mikumiku/Mekumeku HP |
| `3` | `7.55 / 8.50 / 5.11` | `2.05 / 1.42 / 0.56` | ~106 | ~497 | Standard mage/light HP (Luc, Viki, Nanami) |
| `4` | `8.39 / 9.50 / 4.86` | `2.52 / 1.70 / 0.56` | ~126 | ~556 | Standard balanced HP/stat |
| `5` | `9.23 / 10.75 / 4.86` | `2.89 / 1.95 / 0.61` | ~144 | ~625 | Good physical/all-rounder (Riou HP) |
| `6` | `10.71 / 11.50 / 4.86` | `3.26 / 2.20 / 0.69` | ~160 | ~679 | Strong fighter (Viktor HP) |
| `7` | `12.18 / 12.25 / 5.11` | `3.79 / 2.40 / 0.84` | ~179 | ~736 | Heavy bruiser (Humphrey/Oulan HP) |
| `8` | `13.66 / 13.50 / 5.37` | `4.37 / 2.62 / 0.97` | ~199 | ~815 | Elite specialty (Rikimaru HP, Luc MAG) |
| `14` | `7.55 / 4.25 / 17.42` | `0.37 / 0.32 / 1.00` (`Lv80+: 0.00*`) | ~31 | ~329 | Chuchara's unique curve (*see bug below) |

---

## 2. Chuchara's Vanilla Engine Bug (`G2_LEVEL` Type 14 Off-By-3 Index)

**Chuchara (`ID 79`, `g2_name_h.KKL`)** is the **only character in Suikoden II** who uses growth type **`14`** (for both **POW** and **HP**):

* **HP (Type 14):** Grows at `7.55/lv` (Lv 1–19) and a brutal **`4.25/lv`** (Lv 20–59), leaving Chuchara at **329 HP at Lv 60** — the **#1 lowest HP in the entire game**, even below Tuta's 332 HP — before spiking to `17.42/lv` from Lv 60–99 (`1,009 HP` at Lv 99).
* **POW (Type 14):** Grows at **`0.37/lv`** (Lv 1–19) and **`0.32/lv`** (Lv 20–59), leaving Chuchara at **31 POW at Lv 60** (worst in the game; even Luc has 54 POW), then `1.00/lv` from Lv 60–79 (~50 POW at Lv 79).
* **The Lv 80–99 Bug:** In both `G2_LEVEL.GetParaSeicyoIndex` (`VA 0x181A25686`) and `G2_LEVEL.g2_para_increase` (`VA 0x181A25E95`), when `seicyo_type == 14` and `level >= 80`, the game loads hardcoded index `0x2D` (**45**):
  * `noryoku_up_table[45]` is **`0`**, so Chuchara gains **+0 POW per level from Lv 80–99** (stuck at **50 POW at Lv 99**).
  * Meanwhile, the very last element `noryoku_up_table[48]` (`0x30`) is **`2560` (`+10.00` POW/level)** — which was clearly meant to take Chuchara from 50 POW at Lv 79 to **250 POW at Lv 99**, but an off-by-3 index bug completely broke it.

---

## 3. Low-Tier Playable Characters & Rebalance (`EnhanceLowTierStatGrowth`)

### 3.1 Bottom-Tier Playable Characters (Vanilla Lv 60 & Lv 99 Projections)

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

### 3.2 Rebalanced Growth Curves (`EnhanceLowTierStatGrowth`)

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

#### Additional Runtime Behavior
* **Type-14 Bug Fix:** Patches `G2_LEVEL.GetParaSeicyoIndex` and `G2_LEVEL.g2_para_increase` so growth type `14` at Lv 80+ resolves index `48` (`+10/lv`) instead of broken index `45` (`0`).
* **Save Recalculation & Self-Heal:** When an existing save is loaded, any of the 10 characters who are already recruited (`G2_SYS.G2_cha_flag(2, id) == 1`) and above Lv 1 have their expected HP and stats recalculated for their current level. Stats below the new baseline are raised (`Math.Max`, never reducing Stat Stone boosts or high RNG rolls), MP is updated via `G2_LEVEL.UpdateMp`, and `now_hp` is healed to `max_hp`.

---

## 4. Female Combatant Stat Growth & Rebalance (`EnhanceFemaleCombatants`)

### 4.1 Female vs. Male Vanilla Growth Profiles

There are **23 female playable combatants** in Suikoden II: **21 human/vampire** characters plus **2 beasts** (**Rulodia** and **Mikumiku**). Comparing the 21 human/vampire female combatants against the 39 male human/demi-human combatants (excluding Viktor's special Type 10 POW curve) highlights a clear design pattern:

| Group | POW | MAG | DEF | MDF | TEC | SPD | LUK | HP | Avg Lv 60 Stat Sum | Avg Rune Slots |
| :--- | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :-: |
| **Female (21 Human/Vamp)** | 4.00 | **3.81** | 3.76 | **4.81** | 4.81 | **4.67** | **4.81** | 4.10 | **924** | **2.05** |
| **Male (39 Human/Demi)** | **4.67** | 3.21 | **4.18** | 4.00 | **4.90** | 4.51 | 4.08 | **4.59** | 903 | 1.79 |

* **Higher Floor & Better Rune Economy:** Female combatants average a **higher Level 60 stat total (`924` vs. `903`)** and **more rune slots (`2.05` vs. `1.79`)**, including three 3-slot units (**Rina**, **Millie**, **Karen**).
* **Stronger Secondary & Magic-Defense Stats:** They lead decisively in **MDF**, **LUK**, and **MAG**, and hold a slight edge in **SPD**.
* **Lower Hard Ceilings on POW, MAG, and HP:**
  * **POW caps at Type 6** (**Valeria** only) — no female combatant has Type 7, 8, or 10 POW (compared to Viktor, Georg, Pesmerga, Humphrey, Hauser, Bolgan on the male side).
  * **MAG caps at Type 6** (**Rina**, **Tengaar**, **Sierra**, **Viki**) — no female combatant reaches Type 7–8 MAG (compared to Luc, Mazus, Jowy, and Tir McDohl).
  * **HP mostly sits at Type 3–4** (`497–556` at Lv 60) — only **Oulan** (`HP Type 7`) and **Rulodia** (`HP Type 15`, 2-slot monster) break past Type 5 HP.
* **Where Female Units Hit Type 7–8 Ceilings:**
  * **SPD:** **Kasumi** (`Type 8`, tied with Stallion for fastest in the game), **Nanami** (`Type 7`), **Mikumiku** (`Type 7`).
  * **LUK:** **Viki** (`Type 8`), **Meg** (`Type 7`), **Millie** (`Type 7`).
  * **DEF / MDF:** **Oulan** (`Type 7` DEF and `Type 7` MDF).

### 4.2 Complete Female Combatant Growth Table (Vanilla, Sorted by Lv 60 Stat Sum)

`Rune Slots` shows total unlockable slots and the `Head / Right Hand / Left Hand` unlock levels from `mon_kosu_type` (`-` = `100`, permanently locked).

| ID | Character | Range | POW | MAG | DEF | MDF | TEC | SPD | LUK | HP | Est. Lv 60 HP | Est. Lv 60 Sum | Rune Slots (`H/RH/LH`) | Archetype & Notes |
| :-: | :--- | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :--- | :--- |
| 18 | **Nanami** | M | 4 | 3 | 4 | 5 | 6 | **7** | 5 | 3 | 497 | **985** | **2** (`-/1/16`) | Blistering speed/all-rounder; held back only by `HP 3` and `POW 4` |
| 73 | **Kasumi** | S | 4 | 3 | 3 | 5 | 6 | **8** | 5 | 4 | 556 | **985** | **2** (`1/50/-`) | Tied fastest in game (`SPD 8`); dodge/crit ninja (mutually exclusive w/ Valeria) |
| 12 | **Valeria** | S | **6** | 3 | 4 | 4 | 6 | 6 | 5 | 5 | 625 | **982** | **2** (`-/1/45`) | Highest female POW (`6`) + Falcon Rune; premier physical striker |
| 68 | **Wakaba** | S | 5 | 3 | 4 | 4 | 6 | 6 | 6 | 4 | 556 | **982** | **2** (`-/1/45`) | Elite martial artist (`6/6/6` TEC/SPD/LUK); excels with Double-Beat/Fury |
| 39 | **Anita** | S | 5 | 4 | 4 | 5 | 6 | 5 | 4 | 5 | 625 | **970** | **2** (`-/1/50`) | Valeria-lite with better MAG/MDF (`4/5`) + Falcon Rune |
| 14 | **Lorelai** | M | 4 | 4 | 4 | 6 | 6 | 5 | 4 | 4 | 556 | **968** | **2** (`30/1/-`) | Balanced M-range hybrid; high MDF/TEC |
| 19 | **Eilie** | L | 4 | 4 | 4 | 5 | 5 | 5 | 5 | 4 | 556 | **954** | **2** (`-/1/25`) | Flat, reliable L-range hybrid; early 2nd rune unlock |
| 43 | **Ayda** | L | 4 | 3 | 4 | 4 | 5 | 6 | 6 | 4 | 556 | **948** | **2** (`-/1/42`) | Fast, lucky L-range archer |
| 17 | **Tomo** | M | 5 | 3 | 4 | 4 | 6 | 5 | 4 | 4 | 556 | **932** | **2** (`-/1/45`) | Solid physical striker (`5 POW, 6 TEC`) |
| 55 | **Nina** | M | 4 | 5 | 4 | 6 | 3 | 4 | 4 | 4 | 556 | **914** | **2** (`53/1/-`) | Surprisingly bulky MAG/MDF hybrid; late 2nd slot |
| 8 | **Tengaar** | L | 3 | **6** | 3 | 5 | 4 | 4 | 5 | 4 | 556 | **912** | **2** (`-/1/32`) | Sturdiest pure L-range mage (`HP 4`, `MAG 6`) |
| 41 | **Meg** | L | 3 | 3 | 3 | 5 | 5 | 4 | **7** | 3 | 497 | **911** | **2** (`-/25/1`) | High Luck (`7`), L-range utility |
| 20 | **Rina** | L | 3 | **6** | 3 | 6 | 4 | 4 | 4 | 3 | 497 | **910** | **3** (`35/1/22`) | Best female caster: `MAG 6`, `MDF 6`, **3 open rune slots** |
| 60 | **Lo Wen** | M | 5 | 3 | 4 | 4 | 4 | 4 | 5 | 5 | 625 | **898** | **1** (`-/1/-`) | Good physical frame (`5 POW, 5 HP`), capped by 1 rune slot |
| 45 | **Sierra** | S | 4 | **6** | 3 | 5 | 4 | 5 | 2 | 4 | 556 | **893** | **2** (`55/1/-`) | Strongest melee-mage vampire hybrid (Blue Moon locked; 2nd slot Lv 55) |
| 24 | **Millie** | L | 2 | 4 | 3 | 6 | 3 | 4 | **7** | 3 | 497 | **890** | **3** (`35/12/1`) | Weak raw stats, saved by **3 slots** (2 open early) |
| 4 | **Viki** | S | 2 | **6** | 2 | 4 | 5 | 2 | **8** | 3 | 497 | **890** | **2** (`30/1/-`) | Glass-cannon mage (`MAG 6, LUK 8`, `DEF/SPD 2`); Blinking Rune backfire |
| 25 | **Karen** | M | 4 | 4 | 3 | 4 | 4 | 4 | 5 | 4 | 556 | **880** | **3** (`58/1/1`) | Average raw stats, but **3 rune slots** (head unlocks Lv 58) |
| 46 | **Oulan** | S | 5 | 1 | **7** | **7** | 4 | 3 | 1 | **7** | **736** | **874** | **2** (`-/33/1`) | Extreme tank (`7 HP/DEF/MDF`), very slow (`SPD 3`), `MAG/LUK 1` |
| 23 | **Hanna** | S | 5 | 2 | 6 | 3 | 5 | 3 | 4 | 5 | 625 | **873** | **1** (`-/1/-`) | Tough front-line brawler (`6 DEF, 5 HP`), limited to 1 rune slot |
| 57 | **Yoshino** | M | 3 | 4 | 3 | 4 | 4 | 4 | 5 | 4 | 556 | **860** | **2** (`-/35/1`) | Lowest human female stat sum; flat Type 3–4 curve across the board |
| 74 | **Rulodia** | M | 5 | 3 | 5 | 3 | 3 | 2 | 4 | **15** | ~850 | **819** | **2** (`1/1/-`) | 2-slot Kraken; massive HP, slow (`SPD 2`), no armor |
| 76 | **Mikumiku** | L | 2 | 2 | 2 | 2 | 3 | **7** | 3 | 2 | 438 | **739** | **1** (`-/1/-`) | Vanilla bottom-tier squirrel (`SPD 7` only); no armor *(buffed by PKCore)* |

#### Reference Benchmarks
* **Riou (ID 1):** `6 / 5 / 4 / 5 / 7 / 6 / 7`, `HP 5` → `625 HP`, `1093` Lv 60 Sum (3 slots).
* **Tir McDohl (ID 82):** `6 / 7 / 6 / 6 / 7 / 5 / 6`, `HP 6` → `679 HP`, `1159` Lv 60 Sum (2 slots).

#### Practical Archetype Breakdown
* **Top Physical / Multi-Hit Carries:** **Valeria** (highest female POW + Falcon Rune), **Wakaba** (6/6/6 TEC/SPD/LUK + Double-Beat/Fury synergy), **Anita** (Valeria-style kit with better magic resistance), **Kasumi** & **Nanami** (turn-1 speed control).
* **Top Spellcasters:** **Rina** (3 rune slots + `MAG 6` + early unlocks) and **Tengaar** (`MAG 6` + sturdier `HP 4`), with **Sierra** as the strongest melee-mage hybrid.
* **Top Tank:** **Oulan** (`HP 7 / DEF 7 / MDF 7` is unmatched among female combatants and rivals Humphrey and Pesmerga).
* **3-Slot Sleepers:** **Karen** and **Millie** have modest raw growth, but having 3 rune slots lets them out-scale 1-slot bruisers like **Hanna** and **Lo Wen** in the late game.

### 4.3 PKCore Female Combatant Growth Boost (`EnhanceFemaleCombatants`)

Implemented in [S2FemaleCombatantPatch.cs](../Patches/S2FemaleCombatantPatch.cs) (toggle under `[06 Battle & Combat]`, default on). Tables above are **vanilla** values; with the toggle on:

* **Nanami (ID 18):** POW type `4 -> 6`, HP type `3 -> 5` (on par with Riou).
* **All 23 female combatants** (including Mikumiku and Rulodia): HP growth type `+1` (cap `8`; Rulodia's type `15` untouched) and DEF growth type raised to at least `4`.
* **Existing saves:** Recruited women above Lv 1 are self-corrected on load. Expected stats and max HP at the current level are computed on the new curve (Lv 1 bases: `12` per stat, `16` HP) and anything below is raised, never lowered; extra max HP is added to current HP (no full heal).
* **Mikumiku:** Uses `EnhanceLowTierStatGrowth`'s curve as the base when that toggle is also on.
