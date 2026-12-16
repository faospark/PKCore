# Custom Objects Guide (Suikoden I & II)

## Overview

PKCore's Custom Object Insertion system lets you place custom 2D sprite objects (decorations, architectural fixes, props, and S2 day/night overlays) into Suikoden I and Suikoden II HD maps using per-game JSON configuration files — no code or asset bundle rebuilding required.

The system is powered by [S1CustomObjectInsertionPatch.cs](../Patches/S1CustomObjectInsertionPatch.cs) (Suikoden I, visual objects), [S2CustomObjectInsertionPatch.cs](../Patches/S2CustomObjectInsertionPatch.cs) (Suikoden II), and [DiscoveredObject.cs](../Patches/DiscoveredObject.cs).

---

## Quick Start

### 1. Enable the Feature
In `BepInEx/config/PKCore.cfg`:
- **Suikoden I**: Enable `EnableS1CustomObjectInsertion` under `[04 Game : Suikoden 1]`.
- **Suikoden II**: Enable `EnableS2CustomObjectInsertion` under `[05 Game : Suikoden 2]`.

### 2. Place Your Textures
Put your custom `.png`, `.dds`, `.tga`, or `.jpg` textures in PKCore's custom textures folder (see [Custom Textures Guide](custom_textures_guide.md)).

### 3. Create or Edit Your Per-Game JSON Config
PKCore uses separate config files per game, searched in the following priority order:

**Suikoden I:**
1. `<Game Root>/PKCore/Config/S1CustomObjectTexture.json` *(recommended)*
2. `BepInEx/plugins/PKCore/Config/S1CustomObjectTexture.json`

**Suikoden II:**
1. `<Game Root>/PKCore/Config/S2CustomObjectTexture.json` *(recommended)*
2. `BepInEx/plugins/PKCore/Config/S2CustomObjectTexture.json`
3. `<Game Root>/PKCore/Config/CustomObjectTexture.json` *(legacy fallback)*
4. `BepInEx/plugins/PKCore/Config/CustomObjectTexture.json` *(legacy fallback)*
5. `BepInEx/plugins/PKCore/CustomObjects/objects.json` *(legacy fallback)*

> **Live Reload:** Both JSON files are automatically reloaded on every map transition (`ResetForNewScene()`), so you can edit positions, sorting orders, or textures and simply re-enter the map without restarting the game.

---

## JSON Structure & Map Matching

The root of `CustomObjectTexture.json` is a JSON object mapping **map/prefab keys** to arrays of object definitions:

```json
{
  "vk04_00": [
    {
      "Name": "RichmondsCorner",
      "Texture": "RCorner_1",
      "HasSpriteRenderer": true,
      "Position": { "X": -1090, "Y": 2194, "Z": 0 },
      "Scale": { "X": 1, "Y": 1, "Z": 1 },
      "SortingOrder": -441,
      "Active": true
    }
  ]
}
```

### How Keys Are Matched
When a map loads (`MapBGManagerHD.SetMap` or `MapBGManagerHD.Init`), PKCore resolves the JSON key in two steps:
1. **Exact Prefab Name (Primary):** `sceneRoot.name` with `(Clone)` stripped (for example, `vk04_00`, `vk14_00`).
2. **Map ID Fallback:** If no exact prefab key exists, it falls back to `MACHICON_OnMapInitPatch.CurrentMapId` (for example, `vk04`).

> **Tip:** Use the exact prefab name (`vk04_00`) when a map has multiple visual variants and you only want objects on one variant. Use the base map ID (`vk04`) to target all variants of that map.

---

## Morning (Day) vs. Night Scenes

Suikoden II handles night scenes in two ways: either by loading a separate map prefab, or by toggling `MapBGManagerHD.SetNight()` / `ClearNight()` on the same prefab.

### Option A: Same Prefab with `NightTexture` and `TimeOfDay`
Every object entry supports two optional fields that respond automatically to `MapBGManagerHD.IsNight` (both on initial map load and when `SetNight()` / `ClearNight()` fire mid-scene during events):

- **`NightTexture`** *(string, optional)*: Alternate texture displayed when `IsNight` is `true`. Automatically reverts to `Texture` when returning to day/morning. If omitted, `Texture` is used for both.
- **`TimeOfDay`** *(string, optional, case-insensitive)*: Controls whether the object is active during day or night:
  - `"Day"` or `"Morning"` — visible only during daytime (`!IsNight`)
  - `"Night"` — visible only during night (`IsNight`)
  - `"Any"` or omitted — visible in both day and night

#### Example: Texture Swap Between Morning & Night
```json
{
  "vk14_00": [
    {
      "Name": "gardenwindow",
      "Texture": "garden_window",
      "NightTexture": "garden_window_night",
      "TimeOfDay": "Any",
      "HasSpriteRenderer": true,
      "Position": { "X": -310, "Y": -312, "Z": 0 },
      "Scale": { "X": 1, "Y": 1, "Z": 1 },
      "SortingOrder": -400,
      "Active": true
    }
  ]
}
```

#### Example: Night-Only Prop (e.g., Lit Lantern or Window Glow)
```json
{
  "vk14_00": [
    {
      "Name": "night_lantern_glow",
      "Texture": "lantern_glow",
      "TimeOfDay": "Night",
      "HasSpriteRenderer": true,
      "Position": { "X": 120, "Y": -250, "Z": 0 },
      "Scale": { "X": 1, "Y": 1, "Z": 1 },
      "SortingOrder": 200,
      "Active": true
    }
  ]
}
```

### Option B: Separate Night Prefabs
If a map uses a completely different HD prefab at night, you can also give each prefab its own top-level key in `CustomObjectTexture.json` (e.g., `"xx00_00"` for morning and `"xx00_01"` for night).

---

## Field Reference

### Visual Properties

| Field | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `Name` | `string` | *(required)* | GameObject name inside the scene's `object/Custom` folder. |
| `Texture` | `string` | `null` | Texture filename (extension optional: `.png`, `.dds`, `.tga`, `.jpg`, `.jpeg`). Special values: `"DEBUG_MAGENTA"`, `"none"`, `"Native"`. |
| `NightTexture` | `string` | `null` | Optional alternate texture used when `MapBGManagerHD.IsNight` is `true`. Falls back to `Texture` if omitted. |
| `TimeOfDay` | `string` | `"Any"` | Visibility filter: `"Day"`, `"Morning"`, `"Night"`, or `"Any"`. Case-insensitive. |
| `HasSpriteRenderer` | `bool` | `false` | Forces creation of a `SpriteRenderer` even if `Texture` is empty. Automatically implied if `Texture` or `NightTexture` is set. |
| `Position` | `{ X, Y, Z }` | `{ 0, 0, 0 }` | Local position under `object/Custom`. `Z` is normalized to `0` to match native 2D HD map sprites. |
| `Scale` | `{ X, Y, Z }` | `{ 1, 1, 1 }` | Local scale. Any axis set to `0` is automatically clamped to `1` to avoid invisible objects. |
| `Rotation` | `float` | `0` | Z-axis rotation in degrees. |
| `SortingOrder` | `int` | `0` | **`0` = Auto Y-Sort** (registered with `MapBGManagerHD.sprites` so characters walk in front/behind naturally). **Non-zero = Fixed Sorting Order** (negative draws further behind, positive draws in front; skips `MapBGManagerHD.sprites` so the engine does not overwrite it). |
| `Active` | `bool` | `false` | Base active state of the GameObject. Set `true` for visible objects. Combined with `TimeOfDay` (`Active && timeMatches`). |
| `FilterMode` | `string` | `"Bilinear"` | Texture filtering: `"Bilinear"`, `"Point"`, or `"Trilinear"`. Readable `RGBA32`/`ARGB32` textures automatically receive 1-pixel alpha edge bleeding to prevent white halos under bilinear filtering. |

### Native `EVENT_OBJ` Properties (Optional / Advanced)

When a map's `MACHICON.EventInit` runs and its `CurrentMapId` matches a key in `CustomObjectTexture.json`, these optional fields populate injected native `EVENT_OBJ` entries in `MACHIDAT.eventdata.mapeventdat`:

| Field | Type | Default | Native Field | Description |
| :--- | :--- | :--- | :--- | :--- |
| `NativeIndex` | `int` | `-1` | — | Index in native `eventobj` array (`-1` for purely visual objects). |
| `NativeX`, `NativeY` | `int` | `0` | `x`, `y` | Native grid/pixel coordinates. If `0`, falls back to `Position.X` / `Position.Y`. |
| `NativeW`, `NativeH` | `int` | `0` | `w`, `h` | Trigger zone width/height in tile space (`0` for point objects). |
| `ObjectType` | `byte` | `1` | `otyp` | `1` = NPC/Human (`EVENT_HUMAN`), `2–4` = props/chests/triggers. |
| `Disp` | `byte` | `0` | `disp` | Display flag (`1` = visible on map load). |
| `WalkType` | `byte` | `0` | `wt` | Idle/movement behavior type. |
| `Speed` | `byte` | `0` | `spd` | Movement speed. |
| `FaceNo` | `ushort` | `0` | `fpno` | Sprite/portrait ID. |
| `AnimationNo` | `byte` | `0` | `ano` | Initial animation / facing index. |
| `InteractType` | `byte` | `0` | `ityp` | Interaction mode (`0` = none, `1` = talk/inspect). |

---

## Sorting & Rendering Notes

- **Hierarchy Placement:** Spawned objects are placed under `<SceneRoot>/.../object/Custom/<Name>` (or `<SceneRoot>/Custom/<Name>` if no `object` folder exists).
- **Layer & Material Inheritance:** Each custom `SpriteRenderer` automatically copies the Unity `layer`, `sortingLayerID`, and `material` from an existing sibling `SpriteRenderer` in the map so it renders on the map camera and matches the scene's shader pipeline.
- **Auto Y-Sort vs. Fixed Depth:**
  - Leave `"SortingOrder": 0` for ground props/furniture that characters should walk behind and in front of.
  - Set a negative value (e.g., `-400`) to draw behind characters, or a positive value (e.g., `500`) to draw in front of characters as foreground architecture.

---

## Troubleshooting

1. **Object doesn't appear:**
   - Check `BepInEx/LogOutput.log` for `[Custom Objects]` messages.
   - Verify `"Active": true` is set.
   - Verify the map key matches the scene prefab name (shown in the log when `DetailedLogs = true`).
   - If using `TimeOfDay`, check that `isNight` in the spawn log matches your expectation.
2. **Texture is missing or blank:**
   - Set `"Texture": "DEBUG_MAGENTA"` temporarily to verify position, scale, and `SortingOrder` independently of the image file.
   - Make sure your texture file is inside PKCore's indexed texture directories and its filename matches `Texture` / `NightTexture` (case-insensitive, without extension).
3. **White outline around transparent edges:**
   - Ensure your PNG is saved as standard 32-bit RGBA (`RGBA32`). PKCore automatically bleeds adjacent opaque RGB values into transparent border pixels to eliminate bilinear fringes.
   - For crisp pixel art, set `"FilterMode": "Point"`.
