# PKCore Custom Language Packs — Community Translator Guide

PKCore includes a built-in **Custom Language Pack** framework for **Suikoden I & II HD Remaster**. Community translators can add support for any language — such as **Portuguese (Brazil)** (`pt-BR`), **Bahasa Indonesia** (`id`), **Thai** (`th`), **Polish** (`pl`), **Russian** (`ru`), **Vietnamese** (`vi`), and more — by dropping standard UTF-8 JSON files (and an optional `.ttf`/`.otf` font) into a single folder.

No Unity Editor, AssetBundle packing, or C# coding is required.

---

## How It Works
- The game's built-in launcher language selector and save-file language flags stay **100% untouched** (so saves remain completely safe and compatible).
- PKCore overlays your translated strings directly into the game's native `TextMasterData` tables on load (zero per-frame overhead).
- **Partial translations are fully supported**: any ID you haven't translated yet automatically falls back to the game's selected base language (e.g. English).
- **Dynamic custom fonts**: if your language uses characters missing from the game's default font (Thai, Cyrillic, Vietnamese, Polish, etc.), drop a `.ttf` or `.otf` into your pack folder and PKCore will dynamically build a TextMeshPro SDF font at runtime.

---

## Step 1: Dump the Base Text Templates

PKCore includes a one-shot text dumper that exports **every** text table in the collection across all 8 built-in languages.

1. Open `<GameRoot>\BepInEx\config\faospark.pkcore.cfg`.
2. Under `[zz - Diagnostics]`, set:
   ```ini
   DumpAllLanguageTexts = true
   ```
3. Launch the game and wait a few seconds on the launcher screen.
4. PKCore will export pretty-printed UTF-8 JSON files to:
   ```text
   <GameRoot>\PKCore\Languages\dump\
     dump_summary.json
     s1\
       text_gsd1_tbl.json
       en\text_gsd1.json      <-- All Suikoden I text
       ja\text_gsd1.json
       ...
     s2\
       text_gsd2_tbl.json
       en\text_gsd2.json      <-- All Suikoden II text
       ja\text_gsd2.json
       ...
     shared\
       en\text_add.json       <-- Launcher, Settings, Gallery, Sound Mode, Achievements, Shared UI
       ja\text_add.json
       ...
   ```
5. `DumpAllLanguageTexts` automatically resets itself back to `false` once finished.

---

## Step 2: Create Your Language Pack Folder

Create a new folder under `<GameRoot>\PKCore\Languages\` named with a standard BCP-47 language code (for example `pt-BR`, `id`, `th`, `pl`, `ru`):

```text
<GameRoot>\PKCore\Languages\
  pt-BR\
    manifest.json        (optional — metadata & font settings)
    text_gsd1.json       (Suikoden I — copied from dump\s1\en\text_gsd1.json)
    text_gsd2.json       (Suikoden II — copied from dump\s2\en\text_gsd2.json)
    text_add.json        (Shared / Launcher / UI — copied from dump\shared\en\text_add.json)
    settings_ui.json     (optional — PKCore Settings UI translations)
    font.ttf             (optional — custom TTF/OTF font for missing glyphs)
```

> **Tip:** Every file is optional. You can start by translating just `text_add.json` (the launcher and menus) to test your setup before tackling `text_gsd1.json` or `text_gsd2.json`.

### Example `manifest.json`
```json
{
  "displayName": "Português (Brasil)",
  "code": "pt-BR",
  "baseLanguage": "en",
  "author": "YourName",
  "version": "1.0",
  "fontFile": "font.ttf",
  "fontMode": "fallback"
}
```
- `displayName`: Friendly name shown in the in-game Settings menu and logs.
- `code`: Language code (e.g. `pt-BR`, `id`, `th`, or a prefixed retranslation tag like `en-reworded` / `zh-TW-custom` for automatic matching).
- `baseLanguage`: Optional built-in fallback language code (default `"en"`). Documents the base language your pack is built on so untranslated strings fall back cleanly without modifying your save-file language byte.
- `fontFile`: Optional filename of a `.ttf` or `.otf` inside your pack folder. (If omitted, PKCore will still auto-detect `font.ttf` or `font.otf` if present.)
- `fontMode`:
  - `"fallback"` *(default, recommended)*: Keeps the game's original font styling and pulls only missing glyphs from your `.ttf`/`.otf`.
  - `"replace"`: Replaces the game's font entirely with your `.ttf`/`.otf`.

---

## Step 3: Translating the JSON Files

You can use **either** the exact native dump format:
```json
{
  "textList": [
    { "id": 1, "text": "Eileen" },
    { "id": 715, "text": "Bem-vindo, bem-vindo!" }
  ]
}
```
**or** a compact flat dictionary format (great for small test packs or WIP overrides):
```json
{
  "715": "Bem-vindo, bem-vindo!",
  "716": "Como posso ajudar?"
}
```

### Important In-Game Control Tokens (Keep These Intact!)
When translating strings, preserve special symbols used by the game engine:
- `∠` — Manual line break inside dialogue and menu boxes.
- `〓1`, `〓2` — Dynamic placeholders (item names, potch amounts, damage numbers, character names).
- `♂㈱` (and similar placeholders) — Hero / HQ name tokens.
- `■` — Blank/padding markers used by some menus.

### Optional: Translating PKCore's Own Settings UI (`settings_ui.json`)
If you also want PKCore's injected Settings rows translated, add a flat `settings_ui.json` in your pack folder:
```json
{
  "Launcher": "Inicializador",
  "Launcher.Default": "Padrão",
  "Launcher.Beta": "Beta",
  "Launcher.PSP": "PSP",
  "SpriteMode": "Modo de Sprites",
  "SpriteMode.Smooth": "Suave",
  "SpriteMode.Pixel": "Pixel"
}
```

---

## Step 4: Custom Fonts for Non-Latin / Extended Scripts

- **Portuguese (`pt-BR`), Bahasa Indonesia (`id`), Spanish, French, German, Italian**: Most standard Latin characters and accents already exist in the game's built-in English/European font. If any specific accent (like `ã` or `õ`) shows as a box `□`, drop a clean Latin `.ttf` (e.g. Noto Sans / Roboto) in your pack folder with `"fontMode": "fallback"`.
- **Thai (`th`), Vietnamese (`vi`), Cyrillic (`ru`/`uk`), Polish (`pl`), Turkish (`tr`), Korean (`ko`)**: Drop a Unicode `.ttf` or `.otf` covering your script (for example `Sarabun-Regular.ttf` or `NotoSansThai-Regular.ttf` for Thai) into your pack folder and set `"fontFile"` in `manifest.json`.

---

## Step 5: Activate & Test Your Pack

Players have **two** easy ways to activate an installed pack inside `PKCore\Languages\` (while keeping the game's vanilla launcher Language Select screen 100% untouched):

### Option A: In-Game Settings Menu (Recommended)
1. Whenever at least one valid pack exists in `PKCore\Languages\`, a **Language Pack** row automatically appears in the in-game **Settings** menu.
2. Select your pack (or **Off**) and save — changes take effect when switching languages or restarting.

### Option B: Config File (`faospark.pkcore.cfg`)
1. Open `<GameRoot>\BepInEx\config\faospark.pkcore.cfg`.
2. Under `[02 User Interface]`, set `CustomLanguagePack`:
   ```ini
   CustomLanguagePack = pt-BR
   ```
   - Set to **`auto`** (or leave blank `""`) to automatically match a pack whose folder name or `manifest.json` `code` matches the active built-in language (including prefixed tags like `en-custom`, `zh-TW-reworded`, or `zh-Hant-*`).
   - Set to **`off`** (or **`none`**) to disable custom language packs completely.
   - Set to an exact folder name (e.g. `pt-BR`) to force-load that pack.
3. Launch the game and check `<GameRoot>\BepInEx\LogOutput.log` for confirmation:
   ```text
   [LanguagePack] Active: 'Português (Brasil)' (pt-BR, base=en) | S1=..., S2=..., Shared=..., SettingsUI=...
   [LanguagePack] Applied ... overrides to TextSet 'add_message'
   ```

---

## Packaging Your Translation for Release

To share your translation with players on Nexus Mods or Discord:
1. Zip the folder structure starting from `PKCore\`:
   ```text
   PKCore\Languages\<your-code>\
     manifest.json
     text_gsd1.json
     text_gsd2.json
     text_add.json
     settings_ui.json   (optional)
     font.ttf           (optional — check font license!)
   ```
2. Tell players to extract it into their `Suikoden I and II HD Remaster` game folder (where `PKCore` is installed), then pick the pack from the in-game **Settings → Language Pack** row, or by setting `CustomLanguagePack = <your-code>` in `BepInEx\config\faospark.pkcore.cfg`.

---

## Quick Troubleshooting
- **Text didn't change**: Double-check that `CustomLanguagePack` in `faospark.pkcore.cfg` matches the exact folder name inside `PKCore\Languages\`, and check `BepInEx\LogOutput.log` for any JSON syntax errors (like a missing comma or unescaped `"` quote).
- **Characters appear as `□` boxes**: Add a `.ttf`/`.otf` font that includes those glyphs to your pack folder and reference it in `manifest.json` (`"fontFile"`).
- **Text overflows a dialogue box**: Insert `∠` line breaks to match the line width of the English template.
- **Encoding issues**: Always save your JSON files as **UTF-8** (without BOM or standard UTF-8).
