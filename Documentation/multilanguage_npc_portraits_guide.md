# Multi-Language Custom NPC Portrait System — Documentation & Tutorial

## Overview

`PKCore` includes a full **Multi-Language Custom NPC Portrait System** for **Suikoden I & II HD Remaster** that works automatically across all **8 official game languages** while requiring only a **single canonical English texture set**:

| Game Language | `TextMasterData.Lang` | Language Tag | Text Table Prefixes |
| :--- | :--- | :--- | :--- |
| English | `English` | `en` | `text_gsd1_en`, `text_gsd2_en`, `text_add_en` |
| Japanese | `Japanese` | `ja` | `text_gsd1_ja`, `text_gsd2_ja`, `text_add_ja` |
| French | `French` | `fr` | `text_gsd1_fr`, `text_gsd2_fr`, `text_add_fr` |
| Italian | `Italian` | `it` | `text_gsd1_it`, `text_gsd2_it`, `text_add_it` |
| German | `German` | `de` | `text_gsd1_de`, `text_gsd2_de`, `text_add_de` |
| Spanish | `Spanish` | `es` | `text_gsd1_es`, `text_gsd2_es`, `text_add_es` |
| Traditional Chinese | `ChineseZhHant` | `zh-TW` / `zh-hant` | `text_gsd1_zh-hant`, `text_gsd2_zh-hant`, `text_add_zh-hant` |
| Simplified Chinese | `ChineseZhHans` | `zh-CN` / `zh-hans` | `text_gsd1_zh-hans`, `text_gsd2_zh-hans`, `text_add_zh-hans` |

**Key capabilities:**
- **Zero texture duplication**: Put one `Ace.dds` (or `Ace.png`) in `NPCPortraits/` and it resolves automatically whether the player plays in English, Japanese, Chinese, French, German, Italian, or Spanish.
- **Language-agnostic Text IDs**: `message:<id>` (and normalized `text_gsd1_<lang>:<id>`, `text_gsd2_<lang>:<id>`, `text_add_<lang>:<id>`) keys work identically in every language.
- **Decoupled display names and portrait keys (`@` and `#<id>@`)**: Inject expression variants or custom portraits without overwriting the game's localized speaker name.
- **Expression variants in both S1 and S2**: Supports `|expression` (e.g., `fp_140_laugh1.dds`) in both Suikoden I and Suikoden II.
- **Path-keyed Sprite caching**: Each portrait texture/sprite is decoded once and reused across all language aliases and repeated conversations.

---

## Architecture & Resolution Pipeline

```mermaid
flowchart TD
    A["Dialogue Opens (OpenMessageWindow / SetCharacterFace)"] --> B{"Speaker Override Exists? (S1/S2SpeakerOverrides.json)"}
    B -->|"Yes (message:ID or text_gsd1/2_lang:ID)"| C["ParseSpeakerDirective (Display@PortraitKey|Expr)"]
    B -->|"No"| D["Use Native Localized Speaker Name"]
    C --> E{"KeepNativeName? (@PortraitKey)"}
    E -->|"Yes"| F["Keep Game's Localized Name Box"]
    E -->|"No"| G["Set Display Name (Literal or #TextID)"]
    C --> H["Portrait Key + Expression"]
    D --> H
    H --> I["1. Explicit PortraitMappings.json (Raw Name)"]
    I -->|"Not Found"| J["2. Direct Filename on Disk (Localized PNG/DDS)"]
    J -->|"Not Found"| K["3. PortraitNameAliases.json (Localized to Canonical EN)"]
    K --> L["Check PortraitMappings.json (Canonical) and Disk"]
    I -->|"Found"| M["Resolve Expression Variant or Default File"]
    J -->|"Found"| M
    L --> M
    M --> N["GetOrCreatePortraitSprite (Cached by File Path)"]
    N --> O["Inject Sprite into UIMessageWindow"]
```

### Resolution Priority Order

When resolving a portrait for any speaker name (or `PortraitKey`), [PortraitVariants.cs](../Patches/PortraitVariants.cs) searches in this exact priority order:

1. **Explicit mapping (raw name)** in `PortraitMappings.json` (`00-Mods/<Mod>/GSD1|GSD2/` > `00-Mods/<Mod>/` > `PKCore/Config/`).
2. **Direct filename match on disk** (supports localized filenames like `エース.dds` if a mod intentionally provides language-specific art).
3. **Cross-language alias lookup** via `PortraitNameAliases.json` (embedded in `PKCore.dll`, overridden by `PKCore/Config/PortraitNameAliases.json` and `00-Mods/`), which maps the localized name to its canonical English name and then checks `PortraitMappings.json` and disk.

For file extensions, `.dds` (BC1/BC3/BC7) takes priority over `.png`, `.jpg`, and `.jpeg`.

---

## Speaker Directive Syntax Reference

You can use these directive formats in `S1SpeakerOverrides.json`, `S2SpeakerOverrides.json`, and inline `<speaker:...>` tags in `DialogOverrides.json`:

| Format | On-Screen Name Box (`Txt_Name`) | Portrait Lookup Key | Expression | Best Use Case |
| :--- | :--- | :--- | :--- | :--- |
| `"Ace"` | `Ace` | `Ace` | *(default)* | Simple English-only override (backward compatible) |
| `"Ace\|angry"` | `Ace` | `Ace` | `angry` | Simple override + expression (backward compatible) |
| `"@Luca\|laugh1"` | **Unchanged (native localized name)** | `Luca` | `laugh1` | **Recommended for expression swaps on named characters** across all 8 languages |
| `"エース@Ace\|angry"` | `エース` | `Ace` | `angry` | Custom localized display name pointing to canonical English portrait asset |
| `"#1078@Shopkeeper"` | **Text ID `1078` in active language** | `Shopkeeper` | *(default)* | Unnamed NPC whose title already exists in the game's text table |
| `"#message:1078@Shopkeeper\|happy"` | **Table `message`, ID `1078` in active language** | `Shopkeeper` | `happy` | Explicit table + ID localized display name + expression |

> [!TIP]
> Whenever you only want to swap a character's portrait or expression (such as Luca Blight's battle/cutscene expressions) and the game already displays their name in the player's language, prefix the value with `@` (for example, `"@Luca|laugh1"`). That keeps `"ルカ"`, `"卢卡"`, `"Luca"`, etc. intact automatically.

---

## Language-Agnostic Text IDs & Per-Language Overrides

### 1. Automatic Prefix Normalization

In `S1SpeakerOverrides.json` and `S2SpeakerOverrides.json`, you should prefer the language-agnostic `message:<id>` key format:

```json
{
  "message:1002160039": "@Luca|laugh1"
}
```

When the game requests `text_gsd1_ja:1003000077`, `text_gsd2_zh-hant:1002160039`, or `text_add_de:500`, `PKCore` automatically normalizes `text_gsd1_<lang>:`, `text_gsd2_<lang>:`, and `text_add_<lang>:` to `message:<id>`. Even if an older config used `"text_gsd2_en:1002160039"`, `PKCore` indexes a `message:1002160039` fallback automatically on load.

### 2. Centralized Speaker Name Dictionaries (`S1SpeakerNames.json` & `S2SpeakerNames.json`) — Recommended

Instead of repeating translations on every dialogue line in `S1SpeakerOverrides.json` / `S2SpeakerOverrides.json`, declare each speaker's localized names **once** per game in:
- `PKCore/Config/S1SpeakerNames.json` (and `00-Mods/<ModName>/[GSD1/]S1SpeakerNames.json`)
- `PKCore/Config/S2SpeakerNames.json` (and `00-Mods/<ModName>/[GSD2/]S2SpeakerNames.json`)

**`S1SpeakerNames.json` (declared once):**
```json
{
  "Grady": {
    "en": "Grady",
    "ja": "グレィディ",
    "fr": "Grady",
    "it": "Grady",
    "de": "Grady",
    "es": "Grady",
    "zh-TW": "古雷迪",
    "zh-CN": "古雷迪",
    "default": "Grady"
  }
}
```

**`S1SpeakerOverrides.json` (clean 1-line-per-dialogue-ID):**
```json
{
  "message:1003000077": "Grady",
  "message:1003000079": "Grady"
}
```

At runtime, `"Grady"` (or `"Luca|laugh1"`) keeps `"Grady"` / `"Luca"` as the **portrait key** while automatically resolving the **on-screen name box** from `S1SpeakerNames.json` / `S2SpeakerNames.json` for the player's active language!

### 3. Inline Per-Line Language Overrides (`LocalizedOverrideMap`)

You can still override display names inline per message ID if a specific line needs a one-off translation:

**Per-entry language format:**
```json
{
  "message:1003000077": {
    "en": "Grady@Grady",
    "ja": "グレィディ@Grady",
    "zh-TW": "古雷迪@Grady",
    "zh-CN": "古雷迪@Grady",
    "fr": "Grady@Grady",
    "de": "Grady@Grady",
    "es": "Grady@Grady",
    "it": "Grady@Grady",
    "default": "Grady@Grady"
  }
}
```

**Top-level language section format:**
```json
{
  "en": {
    "message:1003000044": "Imperial Bully@Imperial Bully"
  },
  "ja": {
    "message:1003000044": "帝国兵@Imperial Bully"
  },
  "es": {
    "message:1003000044": "Matón imperial@Imperial Bully"
  },
  "message:1003000044": "Imperial Bully@Imperial Bully"
}
```

> [!NOTE]
> The `"default"` key (or a flat root-level entry) acts as the fallback for any language not explicitly listed. Supported language tags include `en`, `ja`, `fr`, `it`, `de`, `es`, `zh-TW` (`zh-Hant`), and `zh-CN` (`zh-Hans`).

---

## Cross-Language Alias Table (`PortraitNameAliases.json`)

`PKCore.dll` ships with an **embedded** [PortraitNameAliases.json](../Resources/PortraitNameAliases.json) generated from all 8 extracted game text tables (`GSD1`: 5,333 entries, `GSD2`: 12,143 entries, `Shared`: 2,819 entries).

### Adding Custom Aliases (Optional)

If your mod introduces custom NPC names or fan-translation spellings not in the base game tables, create or edit:
- `PKCore/Config/PortraitNameAliases.json` (global user overrides)
- `PKCore/00-Mods/<YourMod>/PortraitNameAliases.json` (shared mod overrides)
- `PKCore/00-Mods/<YourMod>/GSD1/PortraitNameAliases.json` (Suikoden I only)
- `PKCore/00-Mods/<YourMod>/GSD2/PortraitNameAliases.json` (Suikoden II only)

Both sectioned and flat formats are supported:

```json
{
  "GSD1": {
    "カスタム名": "CustomNPC"
  },
  "GSD2": {
    "カスタム名2": "CustomNPC2"
  },
  "Shared": {
    "商人": "Merchant"
  }
}
```

### Regenerating the Built-In Alias Table (Developers)

If the game text tables are updated, regenerate [PortraitNameAliases.json](../Resources/PortraitNameAliases.json) using `suikotool.exe`:

```cmd
PKCore\tools\suikotool.exe aliases --text-dir "D:\Modding\suikodum\TextAsset" --out "D:\Appz\SuikodenModding\PKCore\Resources\PortraitNameAliases.json"
```

Then rebuild `PKCore` in `Debug` (`dotnet build PKCore.csproj`).

---

## Step-by-Step Tutorials

### Tutorial 1: Add a Portrait for a Named NPC (Works in All 8 Languages Automatically)

**Goal:** Add a custom portrait for **Bonaparte** (or any NPC whose name already appears in the game's dialogue box) so it works in English, Japanese, Chinese, French, German, Italian, and Spanish.

1. Create your portrait image as `Bonaparte.dds` (BC7 recommended) or `Bonaparte.png`.
2. Place it in:
   ```text
   <GameRoot>\PKCore\Textures\GSD2\NPCPortraits\Bonaparte.dds
   ```
   *(Or inside a mod folder: `<GameRoot>\PKCore\00-Mods\MyPortraitMod\GSD2\Bonaparte.dds`)*
3. Launch the game in **any** language (e.g., Japanese where the speaker box says `ボナパルト`, or Simplified Chinese `波纳巴特`).
4. `PKCore` resolves `ボナパルト` → `Bonaparte` via the embedded alias table and displays `Bonaparte.dds` while keeping `ボナパルト` in the name box. **No JSON edits required.**

---

### Tutorial 2: Add Expression Variants Without Breaking Non-English Names

**Goal:** Give **Luca Blight** (`fp_140`) a laughing expression on dialogue line `1002160039` while keeping his localized name (`Luca`, `ルカ`, `卢卡`, `盧卡`) untouched.

1. Place your expression textures in `NPCPortraits/`:
   ```text
   <GameRoot>\PKCore\Textures\GSD2\NPCPortraits\fp_140.dds
   <GameRoot>\PKCore\Textures\GSD2\NPCPortraits\fp_140_laugh1.dds
   ```
2. Map `"Luca"` to `"fp_140"` in `<GameRoot>\PKCore\Config\PortraitMappings.json`:
   ```json
   {
     "Luca": "fp_140"
   }
   ```
3. Register the expression in `<GameRoot>\PKCore\Config\PortraitVariants.json`:
   ```json
   {
     "fp_140": {
       "laugh1": "fp_140_laugh1.dds"
     }
   }
   ```
4. Add the line override in `<GameRoot>\PKCore\Config\S2SpeakerOverrides.json` using the `@` prefix:
   ```json
   {
     "message:1002160039": "@Luca|laugh1"
   }
   ```
5. **Result:** On line `1002160039`, `fp_140_laugh1.dds` is injected in all 8 languages, and the speaker's name box remains in the player's selected language.

> [!NOTE]
> The exact same `PortraitMappings.json`, `PortraitVariants.json`, and `S1SpeakerOverrides.json` workflow also supports `|expression` variants in **Suikoden I**!

---

### Tutorial 3: Add a Portrait & Localized Name to an Unnamed NPC (S1 or S2)

**Goal:** An NPC has no speaker name and no portrait in vanilla dialogue. You want to show a custom portrait AND a localized speaker name.

#### Step 1 — Find the Dialogue Line's Numeric Text ID
1. Open `<GameRoot>\BepInEx\config\faospark.pkcore.cfg` and set:
   ```ini
   LogTextIDs = true
   ```
2. Talk to the NPC in-game and check `<GameRoot>\BepInEx\LogOutput.log` for a line like:
   ```text
   [TextDebug] [text_gsd1_en:1003000077] -> "Welcome to Rockland..."
   ```
   The language-agnostic key is `message:1003000077`.

#### Step 2 — Place the Portrait Texture
Put one canonical English portrait file in `NPCPortraits/`:
```text
<GameRoot>\PKCore\Textures\GSD1\NPCPortraits\Grady.dds
```

#### Step 3 — Choose How to Supply the Localized Display Name

**Option A — Centralized `S1SpeakerNames.json` / `S2SpeakerNames.json` (Recommended — zero duplication):**
Declare the speaker once in `S1SpeakerNames.json`:
```json
{
  "Grady": {
    "en": "Grady",
    "ja": "グレィディ",
    "zh-TW": "古雷迪",
    "zh-CN": "古雷迪",
    "default": "Grady"
  }
}
```
Then reference `"Grady"` with a single line per message ID in `S1SpeakerOverrides.json`:
```json
{
  "message:1003000077": "Grady",
  "message:1003000079": "Grady"
}
```

**Option B — Native Text ID reference (best if the name already exists in the game's text table):**
If text ID `1078` in the game's text table already contains the NPC's translated title in all 8 languages:
```json
{
  "message:1003000077": "#1078@Shopkeeper"
}
```
At runtime, `PKCore` fetches ID `1078` in the player's active language for `Txt_Name` and loads `Shopkeeper.dds` for the portrait.

---

### Tutorial 4: Packaging a Multi-Language Portrait Mod in `00-Mods/`

You can ship a self-contained, multi-language portrait pack inside `<GameRoot>\PKCore\00-Mods\<YourModName>\` without touching any user files in `PKCore\Config\`:

```text
PKCore/00-Mods/MyMultiLangPortraits/
├── GSD1/
│   ├── PortraitMappings.json
│   ├── PortraitVariants.json
│   ├── PortraitNameAliases.json   (optional — only needed for custom/non-vanilla names)
│   ├── S1SpeakerNames.json        (declare each speaker's localized names once)
│   ├── S1SpeakerOverrides.json    (1-line-per-ID: "message:1003000077": "Grady")
│   └── NPCPortraits/
│       ├── Grady.dds
│       └── Grady_angry.dds
└── GSD2/
    ├── PortraitMappings.json
    ├── PortraitVariants.json
    ├── S2SpeakerNames.json        (declare each speaker's localized names once)
    ├── S2SpeakerOverrides.json    (1-line-per-ID: "message:1002160039": "Luca|laugh1")
    └── NPCPortraits/
        ├── Ace.dds
        ├── fp_140.dds
        └── fp_140_laugh1.dds
```

Mods in `00-Mods/` are merged in alphabetical order (alphabetically last wins on key conflicts) and always take priority over `PKCore/Config/`.

---

## Sprite Caching, Hot-Reloading & Troubleshooting

- **Caching:** Portraits are decoded once from disk and cached in memory by resolved file path (`GetOrCreatePortraitSprite`). Switching between localized aliases that resolve to the same file reuses the exact same `Sprite` instance.
- **Hot-Reloading:** Calling `PortraitVariants.Reload()` (or switching between Suikoden I and Suikoden II) clears the sprite cache and reloads all mappings, variants, and aliases.
- **Troubleshooting:**
  - Enable `DetailedLogs = true` and `LogTextIDs = true` in `faospark.pkcore.cfg`, then inspect `BepInEx\LogOutput.log`.
  - Look for `[PortraitVariants]` entries showing the resolved alias and file path (e.g., `Using default: ボナパルト -> Bonaparte -> Bonaparte`).
  - If a custom portrait doesn't appear in a non-English language:
    1. Check the exact speaker string logged by `[PotraitSystem] OpenMessageWindow called - Name: '...'`.
    2. If the name isn't in the embedded alias table (e.g., a custom fan translation or new NPC), add `"LocalizedName": "CanonicalEnglishKey"` to `PKCore/Config/PortraitNameAliases.json`.
    3. Make sure `EnableDialogOverrides = true` is enabled if you rely on `S1SpeakerOverrides.json` or `S2SpeakerOverrides.json`.
