# Suikoden II Female Combatant Stat Growth Reference

This document summarizes the vanilla stat growth curves, Level 60 projections, rune slot progression, and archetype breakdown for all **23 playable female combatants** in **Suikoden II (`GSD2`)**, extracted directly from `CHARA_DATA.c_kotei_dat` (`seicyo_type` and `mon_kosu_type`) and `G2_LEVEL` lookup tables.

Related references:
* [suikoden_2_low_tier_stat_growth.md](suikoden_2_low_tier_stat_growth.md) — Engine `G2_LEVEL` formulas, exact lookup tables, and `EnhanceLowTierStatGrowth` rebalance.
* [suikoden_2_character_attributes_gender_and_baths.md](suikoden_2_character_attributes_gender_and_baths.md) — Gender flags, species classification, and female-exclusive equipment.
* [suikoden_2_character_battle_ranges.md](suikoden_2_character_battle_ranges.md) — Battle ranges (`S`, `M`, `L`) for all 70 party combatants.

---

## 1. The Big Picture: Female vs. Male Growth Profiles

There are **23 female playable combatants** in Suikoden II: **21 human/vampire** characters plus **2 beasts** (**Rulodia** and **Mikumiku**). Comparing the 21 human/vampire female combatants against the 39 male human/demi-human combatants (excluding Viktor's special Type 10 POW curve) highlights a clear design pattern:

| Group | POW | MAG | DEF | MDF | TEC | SPD | LUK | HP | Avg Lv 60 Stat Sum | Avg Rune Slots |
| :--- | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :-: | :-: |
| **Female (21 Human/Vamp)** | 4.00 | **3.81** | 3.76 | **4.81** | 4.81 | **4.67** | **4.81** | 4.10 | **924** | **2.05** |
| **Male (39 Human/Demi)** | **4.67** | 3.21 | **4.18** | 4.00 | **4.90** | 4.51 | 4.08 | **4.59** | 903 | 1.79 |

### Key Takeaways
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

---

## 2. Growth Type (`0–8`) Reference Scale

Every stat grows across three level brackets in `G2_LEVEL`:
* **Lv 1–19:** Highest growth rate per level.
* **Lv 20–59:** Moderate growth rate per level.
* **Lv 60–99:** Soft-capped flat growth (`0.38–0.97` per level for core stats).

Approximate naked **Level 60** expected values by growth type:

| Growth Type | Est. Lv 60 Core Stat | Est. Lv 60 HP |
| :-: | :-: | :-: |
| `0` | ~54 | ~332 |
| `1` | ~70 | ~379 |
| `2` | ~87 | ~438 |
| `3` | ~106 | ~497 |
| `4` | ~126 | ~556 |
| `5` | ~144 | ~625 |
| `6` | ~160 | ~679 |
| `7` | ~179 | ~736 |
| `8` | ~199 | ~815 |

---

## 3. Complete Female Combatant Growth Table (Sorted by Lv 60 Stat Sum)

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

### Reference Benchmarks
* **Riou (ID 1):** `6 / 5 / 4 / 5 / 7 / 6 / 7`, `HP 5` → `625 HP`, `1093` Lv 60 Sum (3 slots).
* **Tir McDohl (ID 82):** `6 / 7 / 6 / 6 / 7 / 5 / 6`, `HP 6` → `679 HP`, `1159` Lv 60 Sum (2 slots).

---

## 4. Practical Archetype Breakdown

* **Top Physical / Multi-Hit Carries:** **Valeria** (highest female POW + Falcon Rune), **Wakaba** (6/6/6 TEC/SPD/LUK + Double-Beat/Fury synergy), **Anita** (Valeria-style kit with better magic resistance), **Kasumi** & **Nanami** (turn-1 speed control).
* **Top Spellcasters:** **Rina** (3 rune slots + `MAG 6` + early unlocks) and **Tengaar** (`MAG 6` + sturdier `HP 4`), with **Sierra** as the strongest melee-mage hybrid.
* **Top Tank:** **Oulan** (`HP 7 / DEF 7 / MDF 7` is unmatched among female combatants and rivals Humphrey and Pesmerga).
* **3-Slot Sleepers:** **Karen** and **Millie** have modest raw growth, but having 3 rune slots lets them out-scale 1-slot bruisers like **Hanna** and **Lo Wen** in the late game.
* **Rebalance Candidates (if tuning vanilla growth):** **Yoshino** (`860` sum, flat 3–4 curve), **Hanna** & **Lo Wen** (hamstrung by 1 rune slot), **Millie** (`2 POW, 3 DEF/TEC/HP`), and **Mikumiku** (already covered by `EnhanceLowTierStatGrowth`).

---

## 5. PKCore Female Combatant Growth Boost (EnhanceFemaleCombatants)

Implemented in [S2FemaleCombatantPatch.cs](../Patches/S2FemaleCombatantPatch.cs) (toggle under `[06 Battle & Combat]`, default on). Tables above are the **vanilla** values; with the toggle on:

* **Nanami (ID 18):** POW type 4 -> 6, HP type 3 -> 5 (on par with Riou).
* **All 23 female combatants** (incl. Mikumiku and Rulodia): HP growth type +1 (cap 8; Rulodia's type 15 untouched) and DEF growth type raised to at least 4.
* **Existing saves:** recruited women above Lv 1 are self-corrected on load. Expected stats and max HP at the current level are computed on the new curve (Lv 1 bases: 12 per stat, 16 HP) and anything below is raised, never lowered; extra max HP is added to current HP (no full heal).
* **Mikumiku:** uses `EnhanceLowTierStatGrowth`'s curve as the base when that toggle is also on.
