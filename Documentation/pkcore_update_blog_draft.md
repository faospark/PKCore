# Project Kyaro (PKCore) — Major Update Overview

A player-friendly summary of everything new in **PKCore** for *Suikoden I & II HD Remaster* since the late-November release — no technical jargon, just what you'll see and feel in-game.

---

## 1. Live In-Game Settings & Visual Controls (Suikoden I & II)

You no longer need to close the game and edit `.cfg` files for most options — **PKCore now integrates directly into the game's native Settings menu** (fully translated across all 9 languages, with changes taking effect immediately):

- **Instant Smooth vs. Pixel Sprite Mode**: Switch live between **Project Kyaro's HD Smooth Sprites** and the **Original Pixel Sprites** right from the top of the Settings menu (or Title Screen Settings) — automatically adjusting filtering, anti-aliasing, and post-processing without restarting.
- **16+ Live In-Game Options**: Customize **Button Prompts**, **Save Point Crystal Colors** (including *Continuous* and *Random* cycling modes), **Classic PS1 Window Sets**, **Live Corner Mini-Map**, **Stats Menu Unite Info Box**, **World Map Clouds & Sunrays**, **Colored Intro & Flashbacks**, **Color Grading**, **Dialog Box Size**, **Scaled Down Menus**, **Battle Camera Zoom**, **Battle UI Tips**, **Battle Positions**, and **3D Render Scale** — all on the fly.
- **Live Launcher Switcher**: Toggle between the **Default** and **PSP** launchers right from the Title Screen Settings without restarting.
- **Companion Mod Toggles**: If you also use **S2 NPC Bath Patch** or **SquidFam (Kraken Patch)**, their **NPC Bath Visitors** and **Kraken Family Dialogue** options now appear right inside the in-game Settings menu too.

---

## 2. Classic Nostalgia, UI & Save/Load Upgrades (Suikoden I & II)

- **Live Circular Corner Mini-Map**: Restores the unused circular corner mini-map during town and dungeon exploration in both games (complete with a rotating direction arrow), while keeping the full-screen map button untouched.
- **Classic PS1 Default Window Sets**: Brings back each game's original PlayStation 1 default window frame and colors (Suikoden I's classic gold/green frame and dark green window; Suikoden II's classic rounded wooden frame) without modifying your save files.
- **Stats Menu Unite Attack Window**: Adds a matching in-game **Unite** info box below the party list on the Stats screen in both games, listing every Unite attack a character can perform and highlighting partners who are currently in your active party.
- **Faster, Richer Save & Load Screen**:
  - **Instant Save Menu Loading**: Smart caching dramatically speeds up opening the Save/Load menu (fully compatible with *Suikoden Fix*).
  - **Area Thumbnails & Party Portraits**: Displays location backdrop art and party portraits on every save slot, with a cleaner circular scrollbar.
  - **Accurate Star Count & Gold 108-Star Highlight**: Fixes star counts on both games (no more 108-star Suikoden II saves showing `105/108`) and highlights completed **`★ 108/108`** saves in gold.

---

## 3. New Game+ for Both Suikoden I & Suikoden II

Once you have a cleared save, a native **`NEW GAME+`** option now appears right on the Title Screen for **both games**:

- **Suikoden I New Game+**: Pick any save slot to carry over your **Potch**, **Rock's Storage items**, and **Character progression** (levels, EXP, stats, weapon levels & runes, and equipped/held gear) — while keeping the Soul Eater inheritance story scene intact.
- **Suikoden II New Game+**: Carry over your **Potch**, **Warehouse items**, **Character builds** (levels, EXP, stats, weapon levels, gear, and runes — keeping story True Runes intact), **unlocked Cooking Recipes**, and **Suggestion Box letter progression**.

---

## 4. Suikoden I Story, Gallery & Quality-of-Life Additions

- **Expanded Event Viewer (+8 Iconic Scenes)**: Adds 8 memorable Suikoden I story scenes directly into the Gallery Event Viewer in chronological order (with custom thumbnails) — *Mathiu Joins the Liberation Army*, *Gremio's Sacrifice at Soniere Prison*, *Tir's Final Duel with Teo*, *Ted's Sacrifice at Seek Valley*, *Futch's Journey to the Floating Garden*, *Sanchez's Betrayal at Shasarazade*, *Gremio's Revival (108 Stars)*, and *Joshua Helping Leknaat at the Final Battle*.
- **Gregminster Final Battle Visual Enhancement**: Enhances the pre-finale cutscene where Leknaat and Joshua banish Windy's summoned monsters with glowing Gate Rune and Dragon Rune auras, floating True Rune emblems, and light-dissolve effects (works in both normal gameplay and the Event Viewer).
- **Apple Party Switching at Toran Castle**: Talk to **Apple** in Toran Castle HQ to change your party right after her normal dialogue — no more having to walk all the way to Mathiu or Sanchez every time.

---

## 5. Suikoden II Combat, Rebalancing & Side-Quest Upgrades

- **Character Growth Rebalancing (Safe for Existing Saves)**:
  - **Low-Tier Character Boost**: Gives Suikoden II's 10 weakest fighters (*Chuchara, Tuta, all 5 Flying Squirrels, Hai Yo, Hoi,* and *Gabocha*) stronger HP and stat growth curves and fixes Konami's vanilla Lv. 80+ growth bug.
  - **Female Combatant Boost**: Improves HP and DEF growth across all 23 female fighters (bringing Nanami's Power and HP growth on par with Riou).
  - Already-recruited characters on existing saves are automatically brought up to speed on load without ever lowering stats boosted by Stat Stones.
- **Rune & Combat Improvements**:
  - **Medicine Rune + Dragon Incense Synergy**: Characters with the Medicine Rune (like Tuta) can now automatically trigger an equipped **Dragon Incense** for free party-wide healing without consuming it.
  - **Bright Shield Rune Fixes**: Battle Oath's Awakened and Anger buffs now stack together cleanly without overwriting each other.
  - **Oulan Angry Dragon Fix**: Fixed a bug that caused a phantom `[3]` status icon to appear over Oulan in battle when Always-Available Angry Dragon was enabled.
  - **Optional Hero True Rune Spell Unlock** *(Off by default)*: GameShark-style toggle to unlock all 4 spell slots on Tir's Soul Eater and Riou's Bright Shield early without altering your save file.
- **Minigames, Castle HQ & Story Extras**:
  - **Rope Climbing QoL**: Hold **`R1`** on your turn to always roll a 6 (without helping CPU climbers), and finishing 1st place automatically awards the 1st-, 2nd-, and 3rd-place prizes in one go.
  - **Independent Castle Bathhouse Upgrades**: Your Castle Bathhouse now upgrades based on your total recruit count (including monsters and non-Stars) rather than waiting on story-locked Castle HQ levels.
  - **Squirrel Squad Ending Cards**: Recruited bonus squirrels (*Makumaku, Mikumiku, Mekumeku, Mokumoku*) now get their own localized epilogue ending cards right after Mukumuku in all 9 languages.
  - **Hai Yo's Kitchen — All Seasonings Ready**: All 5 seasonings are automatically available while cooking in Hai Yo's kitchen without needing trade items in your inventory.
  - **General Kiba HQ Epilogue Dialogue**: Replaced the blank placeholder dialogue in 3F HQ when Kiba survives with full localized pre-final-battle and epilogue lines.
  - **Kyaro Town Debug Runes (Optional Joke Patch, Off by Default)**: Restores Kyaro Town's unused developer debug event that grants the Bright Shield and Black Sword orbs.

---

## 6. Performance, Display & Modding Ecosystem

- **Crisp Native UI with World-Only Render Scaling**: Lowering or raising Render Scale now scales only the 3D/world view while keeping all text, menus, and portraits razor-sharp at native resolution.
- **Cleaner Borderless Fullscreen**: Full-screen borderless windows now properly hide the Windows taskbar (including vertical/side taskbars) while keeping smaller custom windows floating.
- **Smoother Performance Under the Hood**: Replaced 10 background per-frame checks with event-driven hooks for lower CPU overhead and cleaner frame pacing.
- **Multi-Language Custom NPC Portraits (All 8 Languages)**: Custom NPC portraits and expression variants now work automatically across all official game languages without duplicating config files.
- **Community Custom Language Packs**: Translators can now drop fan translations (plus custom fonts for scripts like Thai, Vietnamese, or Cyrillic) into `PKCore/Languages/` without overwriting game files or affecting saves, backed by a built-in one-shot text exporter.
- **Visual Custom Objects for Both Games**: Expanded custom map object placement to **Suikoden I** as well as **Suikoden II** (now with Day/Night texture switching).
