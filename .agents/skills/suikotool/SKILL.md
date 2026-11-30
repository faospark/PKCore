---
name: suikotool
description: Use the native Rust CLI suikotool.exe (and its .bat wrappers) for all Suikoden I & II HD Remaster symbol lookups, x86_64 disassembly, GameAssembly.dll call/hex pattern scanning, Mobobehaviour map/flag/opcode/dialogue queries, IL2CPP script.json/stringliteral.json lookups, decrypted save inspection/diffing, and symbols.db rebuilding. Always use this tool instead of writing Python analysis scripts or running slow grep/Ghidra scans.
---

# `suikotool` — Suikoden I & II HD Remaster Native Rust CLI

`suikotool.exe` is the unified, zero-dependency Rust CLI for all Suikoden I & II HD Remaster reverse engineering, symbol resolution, map bytecode inspection, IL2CPP metadata lookup, and save diffing.

> [!IMPORTANT]
> **Zero Duplicate Python Scripts Rule**: NEVER write new or ad-hoc Python scripts (e.g. `check_vk*.py`, `find_flag*.py`, `inspect_save*.py`, `scan_*.py`, `disasm_*.py`) for any task covered below. Always run `suikotool.exe` or its `.bat` wrappers. If a genuinely new capability is needed, extend `d:\Appz\SuikodenModding\PKCore\tools\suikotool\` in Rust (`cargo build --release` and copy to `PKCore\tools\suikotool.exe`).

---

## 1. Invocation & Wrapper Locations

- **Direct executable**: `d:\Appz\SuikodenModding\PKCore\tools\suikotool.exe <subcommand> [args]`
- **Equivalent `.bat` wrappers** exist in all three locations:
  - `d:\Appz\SuikodenModding\` (`sym.bat`, `disasm.bat`, `binary_scanner.bat`, `mobo_query.bat`, `meta_query.bat`, `save_inspector.bat`, `index_symbols.bat`)
  - `d:\Appz\SuikodenModding\tools\`
  - `d:\Appz\SuikodenModding\PKCore\tools\`
- Inspect live CLI help anytime in <5ms: `suikotool.exe --help` or `suikotool.exe <subcommand> --help`.

---

## 2. Quick Decision Table

| Need | Wrapper | `suikotool` Command |
| :--- | :--- | :--- |
| Find C# type, method, field, property, map, or entity | `sym.bat` | `suikotool sym <QUERY>` |
| Dump all members of a C# class | `sym.bat` | `suikotool sym <TYPE> -m [--methods\|--fields\|--props]` |
| Reverse-resolve native VA (`0x18...`) to symbol & C# line | `sym.bat` | `suikotool sym 0x1818bb190` |
| Disassemble `GameAssembly.dll` with symbol & string comments | `disasm.bat` | `suikotool disasm <ADDR> [NUM_BYTES]` |
| Find all `0xE8` relative callers of a VA | `binary_scanner.bat` | `suikotool scan --calls-to <VA>` |
| Scan `GameAssembly.dll` for hex pattern (supports `??` wildcards) | `binary_scanner.bat` | `suikotool scan --hex "48 83 EC ?? E8"` |
| Search S2 `Mobobehaviour` maps for event flag checks/sets | `mobo_query.bat` | `suikotool mobo --flag 61 --map "vk*"` |
| Search S2 `Mobobehaviour` maps for `eventCom` opcodes | `mobo_query.bat` | `suikotool mobo --op 30 --map "v*"` |
| Inspect S2 map submaps, objects (`eventobj`), or events (`eventdat`) | `mobo_query.bat` | `suikotool mobo --map vk30 --summary [--mobj] [--events --bytecode]` |
| Search S2 English dialogue/system strings (`text_gsd2_en`) | `mobo_query.bat` | `suikotool mobo --text "Hai Yo"` |
| Search IL2CPP methods/signatures/RVAs (`script.json` / `symbols.db`) | `meta_query.bat` | `suikotool meta --method "MACHICON.EventInit"` |
| Reverse-lookup IL2CPP method by VA or RVA | `meta_query.bat` | `suikotool meta --method-addr 0x1818bb190` |
| Search or resolve IL2CPP string literals (`stringliteral.json` / `symbols.db`) | `meta_query.bat` | `suikotool meta --string "IsIPAExtensions"` |
| List recent decrypted S1/S2 saves | `save_inspector.bat` | `suikotool save --list [--game s1\|s2]` |
| Inspect save summary or specific `event_flag` bytes/bits | `save_inspector.bat` | `suikotool save --save Data0.json --flags 61 71 148` |
| Diff two decrypted saves (`event_flag` bits + `game_data` scalars) | `save_inspector.bat` | `suikotool save --diff Data147.json Data0.json` |
| Rebuild `symbols.db` from C#, native symbols, maps, entities, IL2CPP dumps | `index_symbols.bat` | `suikotool index [--skip-meta]` |

---

## 3. Complete Subcommand & Flag Reference

### `sym` (`sym.bat`)
Queries `PKCore\tools\symbol_indexer\symbols.db` in <5ms.
```text
suikotool sym <QUERY> [OPTIONS]
```
- `<QUERY>`: Symbol name (`EventInit`), `Type.Member` (`MACHICON.mstep`), map ID/name (`vc18`, `Banner`), entity name/ID, or hex VA (`0x1818bb190` or 6+ hex chars).
- `-m, --members`: Dump all members of `<QUERY>` treated as a type name.
- `-n, --limit <N>`: Max results (default `50`).
- Scope filters: `--gsd1`, `--gsd2`, `--share` (`GSDShare`), `--shareui` (`ShareUI`).
- Kind filters: `--types`, `--methods`, `--fields`, `--props`, `--native`, `--maps`, `--entities`.
- Output: `--brief` (one-line format), `--json` (machine-readable JSON), `--db <PATH>`.

### `disasm` (`disasm.bat`)
Disassembles `GameAssembly.dll` via `iced-x86` using PE64 section headers to map VA to file offset accurately, automatically annotating `CALL`/branch targets and RIP-relative `string_literals` from `symbols.db`.
```text
suikotool disasm <ADDRESS> [NUM_BYTES] [--dll <PATH>] [--db <PATH>] [--no-symbols]
```
- `<ADDRESS>`: Hex VA (`0x1818bb190`) or decimal.
- `[NUM_BYTES]`: Byte count (default `256`).
- `--no-symbols`: Skip SQLite symbol/string annotations.

### `scan` (`binary_scanner.bat`)
Parallel memory-mapped (`memmap2` + `rayon`) scanner over `GameAssembly.dll` with PE section mapping and `symbols.db` caller/containing-function resolution.
```text
suikotool scan [--calls-to <ADDR> | --hex "<PATTERN>"] [--limit <N>] [--dll <PATH>] [--db <PATH>]
```
- `--calls-to <ADDR>`: Scans executable sections for `0xE8` relative calls targeting `<ADDR>` and resolves caller symbols.
- `--hex "<PATTERN>"`: Space-separated hex bytes with `??` or `?` wildcards (e.g. `"48 83 EC ?? E8"`).
- `--limit <N>`: Max results (default `50`).

### `mobo` (`mobo_query.bat`)
Parallel `Mobobehaviour/*.json` map & event bytecode engine plus `text_gsd2_en` search.
```text
suikotool mobo [OPTIONS]
```
- `--map <PATTERN>`: Case-insensitive glob (e.g. `vk30`, `"vk*"`, `"*"`; default `*`).
- `--flag <INT>`: Search `eventForm` (1, 2, 3, 4, 9, 10) and `eventCom` (10, 11, 21) for flag byte `<INT>`.
- `--op <INT>`: Search `eventCom` for opcode `<INT>`.
- `--text "<QUERY>"`: Search `text_gsd2_en` (`textList`) dialogue/system strings.
- Inspection modes (first 10 matched maps): `--summary` (default), `--mobj`, `--events`, `--bytecode`.
- `--limit <N>`: Max hits/items (default `100`).
- Path overrides: `--dir <PATH>` (default `D:\Modding\suikodum\Mobobehaviour\Suikoden2`), `--text-file <PATH>` (default `D:\Modding\suikodum\TextAsset\text_gsd2_en`).

### `meta` (`meta_query.bat`)
Queries IL2CPP `ScriptMethod` and `stringliteral` entries. Uses `symbols.db` (<5ms) automatically unless `--dir` is overridden to a custom dump folder (in which case it falls back to `script.json` / `stringliteral.json`).
```text
suikotool meta [--method <NAME> | --method-addr <VA|RVA> | --string <TEXT> | --string-addr <ADDR>] [--limit <N>] [--dir <PATH>] [--db <PATH>]
```

### `save` (`save_inspector.bat`)
Inspects decrypted SuikodenFix JSON saves (`D:\SteamLibrary\steamapps\common\Suikoden I and II HD Remaster\SuikodenFix\Decrypted\<gsd1|gsd2>`), automatically stripping UTF-8 BOMs.
```text
suikotool save [OPTIONS]
```
- `--game <s1|s2>`: Edition (default `s2`).
- `--save <SPEC>`: Full path, `Data0.json`, slot number like `155`, or omit for newest save.
- `--list`: List 15 most recently modified saves.
- `--summary`: Hero, castle name/level, play time, flag array lengths.
- `--flags <IDX...>`: Inspect one or more `event_flag` byte indices (dec, hex, 8-bit binary).
- `--active-flags`: List non-zero `event_flag` entries (first 100 + total).
- `--diff <SAVE1> <SAVE2>`: Diff `event_flag` bits and scalar `game_data` fields.

### `index` (`index_symbols.bat`)
Rebuilds `symbols.db` (~12s) in parallel across native `symbols.txt`, C# sources (`GSD1`, `GSD2`, `GSDShare`, `ShareUI`), `map_data.json`, `gamedata.json`, `script.json`, and `stringliteral.json`, plus B-Tree and FTS5 indexes.
```text
suikotool index [--db <PATH>] [--skip-meta]
```

---

## 4. Canonical Workflows & Shell Quoting

### Standard Reverse-Engineering Workflow
1. **Anchor**: `sym.bat MACHICON.EventInit` or `meta_query.bat --method "Class.Method"` to get the VA and C# file/line.
2. **Disassemble**: `disasm.bat 0x1818bb190 128` to inspect instructions with inline `CALL` symbol and string-literal comments.
3. **Trace callers**: `binary_scanner.bat --calls-to 0x1818bb190` to locate every call site.
4. **Deeper decompilation (when needed)**: Hand only the anchored VA (`0x...`) to REA (`open_binary` -> `analyze_function` / `procedure_pseudo_code`), then feed any newly discovered call targets back into `sym.bat <0xAddress>`. Never run full Ghidra decompilation on `GameAssembly.dll`.
5. **Map & flag verification**: Use `mobo_query.bat --map <id> --events --bytecode` or `--flag <byte>` paired with `save_inspector.bat --diff <before> <after>`.

### PowerShell Quoting Tips
- Always quote glob patterns (`"vk*"`, `"*"`) and multi-word arguments (`"Hai Yo"`, `"48 83 EC ?? E8"`) so PowerShell does not expand `*` or split spaces before passing arguments to `suikotool.exe` or `.bat` wrappers.
