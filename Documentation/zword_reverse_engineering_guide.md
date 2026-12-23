# Zword Reverse Engineering Guide (`GameAssembly.dll` & PS1 Binaries)

## Overview

**Zword** (`zword`, `zword-mcp`, and `zword-gui`) is a self-contained, pure-Rust reverse-engineering engine built specifically for fast whole-binary analysis and AI-agent workflows.

In the Suikoden I & II HD Remaster modding stack, Zword solves a long-standing bottleneck: traditional headless decompilers like Ghidra stall or consume gigabytes of RAM when trying to auto-analyze the 63 MB IL2CPP `GameAssembly.dll`, whereas Zword answers on-demand queries in milliseconds and decompiles huge x86_64 IL2CPP methods into clean, typed C pseudocode with recovered struct layouts and byte-level provenance in seconds.

All Zword tools—CLI, Antigravity MCP server, and the Desktop GUI—share a single content-addressed store (`D:\Appz\Zword-Store`) pre-seeded with **171,995 IL2CPP annotations** exported by [`suikotool.exe`](../tools/starthere.md):
- **104,060** C# methods (`75,869` promoted directly to Win64 typed C signatures)
- **19,880** `*_TypeInfo` and static field metadata globals
- **28,468** `Method$*` generic/method descriptor globals
- **19,587** `StringLiteral_*` pointers with inline string-value comments

---

## 1. Tooling Synergy & Workflow Architecture

Zword complements [`suikotool.exe`](../tools/starthere.md) rather than replacing it. Use `suikotool.exe` first to anchor addresses, flags, maps, and metadata in `<10 ms`, then pass the target symbol or virtual address (`0x18...`) to Zword when you need full C pseudocode, struct field offsets, caller arguments, or interactive GUI inspection.

```mermaid
flowchart LR
    A["1. Anchor Symbol or Map\nsuikotool (sym / mobo / meta / save)"] -->|"Resolved VA or Method Name\n(e.g. 0x1818bb190)"| B["2. Deep Native Decompilation\nZword (MCP / CLI / zword-gui)"]
    B -->|"Typed C Pseudocode,\nCaller Args, Struct Offsets"| C["3. Harmony Implementation\nPKCore / Mod Projects (dotnet build)"]
    B -.-|"Optional Side-by-Side Check"| D["Original PS1 Binary\n(MIPS32 SLUS / SLPS)"]
```

### When to Use Which Tool

| Task | Tool to Use | Why |
| :--- | :--- | :--- |
| Find a C# class, method, field, map ID, or RVA | `sym.bat` / `meta_query.bat` | Instant (`<5 ms`) SQLite lookup across `Suisource` and `symbols.db` |
| Search map `eventForm` / `eventCom` opcodes, flags, or dialogue | `mobo_query.bat` | Purpose-built Suikoden event bytecode & `TextAsset` parser |
| Diff two decrypted save files (`Data*.json`) | `save_inspector.bat` | Exact flag-bit transition and game-variable diffing |
| Quick 10–30 instruction x86_64 snippet | `disasm.bat` | Instant terminal disassembly with `symbols.db` call/string labels |
| **Full typed C pseudocode & struct layout recovery** | **Zword (`decompile`)** | Reconstructs loops, `if`/`switch` blocks, local structs, and `TypeInfo` globals in seconds |
| **Inspect what values every caller passes to a function** | **Zword (`callers` / `caller_args`)** | Extracts concrete constants/arguments passed at every call site |
| **Interactive click-to-bytes GUI + live agent co-browsing** | **Zword Desktop (`zword-gui.exe`)** | Click any C pseudocode line to highlight exact x86_64 instructions; share selection with Antigravity |
| **Compare HD Remaster logic against original PS1 code** | **Zword (MIPS32 PS1 support)** | Natively decompiles PS1 executables and PlayStation disc images |

---

## 2. Local Installation & Directory Layout

Everything is installed on `D:\Appz\` and added to your user `PATH`:

| Component | Path | Purpose |
| :--- | :--- | :--- |
| **Engine CLI & MCP** | `D:\Appz\Zword-Engine-0.2.4\zword.exe`<br>`D:\Appz\Zword-Engine-0.2.4\zword-mcp.exe` | Command-line analysis tool, bundled docs (`docs/`), and MCP server |
| **Desktop GUI** | `D:\Appz\Zword-Windows\zword-gui.exe`<br>`D:\Appz\Zword-Windows\zword-mcp.exe` | Native `egui` desktop client paired with `zword-mcp.exe` `0.2.4` |
| **Shared Store** | `D:\Appz\Zword-Store` | Content-addressed cache of binary indexes, decompilations, and all 171,995 IL2CPP annotations |
| **Import Root 1 (Samples)** | `D:\Appz\Zword-Samples` | Drop extra binaries (e.g. PS1 `SLUS` files, patched DLLs) here for MCP path access |
| **Import Root 2 (Game Dir)** | `D:\SteamLibrary\steamapps\common\Suikoden I and II HD Remaster` | Direct read-only MCP access to `GameAssembly.dll` and game binaries |
| **Antigravity MCP Config** | `C:\Users\thefao\.gemini\config\mcp_config.json` | Registers the `zword` server (`--tools compact`) with local GUI session sharing enabled |
| **Antigravity Skill** | `C:\Users\thefao\.gemini\config\skills\zword\SKILL.md` | Teaches Antigravity agents Zword paging, status handling, and byte-provenance citations |

### Pre-Indexed `GameAssembly.dll` Identity

> [!TIP]
> Passing the 64-character `binary_id` instead of the file path skips re-hashing the 63 MB `GameAssembly.dll` on read-only queries!

- **Binary Path**: `D:\SteamLibrary\steamapps\common\Suikoden I and II HD Remaster\GameAssembly.dll`
- **Zword `binary_id`**: `e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a`
- **Image Base**: `0x180000000`

---

## 3. Using Zword Inside Antigravity (Agent MCP)

Because `zword` is registered in `mcp_config.json`, you can ask Antigravity directly in plain English—or reference addresses discovered with `suikotool`:

### Example Prompts for Antigravity
- *"Decompile `MACHICON$$EventInit` (`0x1818bb190`) in Zword and explain how `mdat` and `EVENTCON` are initialized."*
- *"Use Zword to check all callers of `0x181a46050` in `GameAssembly.dll` and show what constant each caller passes in argument 1."*
- *"Open `0x1818bb190` in the Zword desktop GUI for me."*
- *"Look at the function I currently have selected in `zword-gui` and tell me which Harmony hook signature we need."*

### Core MCP Tools Available

The server runs `--tools compact` (22 direct tools totaling only ~32 KB of context, plus `discover_tools` + `invoke_tool` / `invoke_read_tool` for all 171 specialist tools):

| MCP Tool | What It Does | Example Arguments |
| :--- | :--- | :--- |
| `list_store` | Lists binaries, function indexes, and sweeps already in `D:\Appz\Zword-Store` | `{}` |
| `find_function` | Finds a function or imported IL2CPP annotation by exact/substring name | `{"binary_id":"e093f175...","name":"MACHICON$$EventInit"}` |
| `function_at` | Resolves which function contains an arbitrary instruction VA | `{"binary_id":"e093f175...","address":"0x1818bb210"}` |
| `decompile` | Decompiles a function by VA or name into typed C pseudocode | `{"binary_id":"e093f175...","address":"0x1818bb190"}` |
| `instructions_at` | Disassembles exact instructions and raw bytes at an address | `{"binary_id":"e093f175...","address":"0x1818bb190","count":24}` |
| `callers` / `callees` | Lists incoming callers or outgoing callees (optionally with inline pseudocode) | `{"binary_id":"e093f175...","address":"0x1818bb190","decompile_rows":2}` |
| `caller_args` | Extracts argument values passed at every call site (`arg`: 1-based) | `{"binary_id":"e093f175...","address":"0x181a46050","arg":1}` |
| `xrefs` | Lists code and data cross-references to a function or `.data` global | `{"binary_id":"e093f175...","address":"0x183849a68"}` |
| `emulate_function` | Safely interprets lifted IR on test inputs without executing native code | `{"binary_id":"e093f175...","address":"0x18...","args":["0x10","0"]}` |
| `discover_tools` | Discovers specialist tools (`annotate`, `define_types`, `session_info`, `show_in_gui`, `diff_binaries`, etc.) | `{"query":"gui"}` |

---

## 4. Using Zword Desktop (`zword-gui.exe`)

Launch `D:\Appz\Zword-Windows\zword-gui.exe` (or run `zword-gui` from a terminal).

### Mode A: Live Co-Browsing with Antigravity (Recommended)
Because `mcp_config.json` uses explicit `--import-root` directories (rather than `--allow-path-open`, which disables named-pipe session sharing), Antigravity's `zword-mcp` publishes a live local session:

1. Start `zword-gui.exe`.
2. Click **File → Attach to Agent Session** (or pick the active session on the start screen).
3. You and Antigravity now share the **exact same store and live cursor state**:
   - Select any function or pseudocode line in the GUI and ask Antigravity: *"Explain the function I have open in Zword."* (Antigravity reads your selection via `session_info`).
   - Click **Ask Agent** in the GUI to copy a ready-made prompt with the exact address/context to your clipboard.
   - Ask Antigravity to navigate your GUI window (`show_in_gui`) or rename variables/functions—edits appear live in the GUI.

### Mode B: Standalone Desktop Use
1. Start `zword-gui.exe`.
2. Under **File → Settings**, ensure the store directory points to `D:\Appz\Zword-Store` so it reuses all 171,995 pre-imported IL2CPP annotations without re-importing.
3. Click **Open a binary** and pick `D:\SteamLibrary\steamapps\common\Suikoden I and II HD Remaster\GameAssembly.dll` (or reopen it from the store).
4. Click any line of C pseudocode to highlight the exact underlying x86_64 instructions and raw file bytes.

---

## 5. Terminal CLI Recipes (PowerShell)

> [!WARNING]
> **PowerShell `$$` Quoting Trap**: IL2CPP method names contain `$$` (e.g. `MACHICON$$EventInit`). In PowerShell, double quotes (`"..."`) expand `$$` as an automatic shell variable! **Always wrap IL2CPP symbol names in single quotes (`'MACHICON$$EventInit'`)** or pass the hex VA (`0x1818bb190`).

Set a short variable for the store and `GameAssembly.dll` binary ID in PowerShell:

```powershell
$STORE = "D:\Appz\Zword-Store"
$GA    = "e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a"
```

### Common Commands

```powershell
# 0. List all imported binaries, indexes, and sweeps in the shared store
zword catalog --store $STORE

# 1. Print clean C pseudocode directly to the terminal (--text)
zword decompile $GA 'MACHICON$$EventInit' --store $STORE --text

# 2. Decompile by hex VA and save as a standalone .c file (--emit-c)
zword decompile $GA 0x1818bb190 --store $STORE --emit-c > EventInit.inferred.c

# 3. Look up a function by name (use --contains for partial search)
zword find-function $GA 'EventInit' --contains --store $STORE

# 4. Find which function owns an interior instruction address
zword function-at $GA 0x1818bb24c --store $STORE

# 5. List who calls a function
zword callers $GA 0x1818bb190 --store $STORE

# 6. Inspect what argument 1 value each caller passes
zword caller-args $GA 0x1818bb190 --arg 1 --store $STORE

# 7. Save a custom comment or rename a helper function in the shared store
zword annotate $GA --store $STORE --kind function_comment --address 0x1818bb190 --value "S2 map initialization entry hooked by PKCore"

# 8. Define a custom C struct layout so Zword replaces field offsets with real field names
zword types-define $GA --store $STORE --c "struct MACHIDAT_o { void* klass; void* monitor; /* ... */ };"
```

> [!NOTE]
> If a first-time index build on a brand-new binary returns `"status": "preparing"`, simply re-run the same command or pass `--budget-ms 60000` to give Zword more indexing time.

---

## 6. Re-Seeding IL2CPP Symbols After a Game Update

If Konami releases a Steam patch that updates `GameAssembly.dll`, its SHA-256 `binary_id` will change. [`suikotool.exe`](../tools/suikotool/src/cmd_meta.rs) includes a dedicated Rust exporter (`suikotool meta --export-zword`) that converts `Il2CppDump/script.json` into Zword's CSV annotation format:

- Automatically deduplicates COMDAT-folded methods sharing an RVA (recording alias counts in `function_comment`).
- Prefixes custom IL2CPP pointer types with `struct ` (`struct MACHIDAT_o*`, `const struct MethodInfo*`) so Zword promotes them into active Win64 C function signatures without needing the 42 MB `il2cpp.h` parsed first.
- Automatically splits output into **25,000-row shards** (`*_part1.csv` .. `*_part7.csv`) so every batch stays comfortably under Zword's `64 MiB` per-revision serialization cap.

### Full Re-Seed Recipe (PowerShell)

```powershell
# 1. After updating Il2CppDump (script.json) and rebuilding symbols.db:
D:\Appz\SuikodenModding\PKCore\tools\index_symbols.bat

# 2. Import the new GameAssembly.dll once to get its new 64-hex binary_id:
$dll = "D:\SteamLibrary\steamapps\common\Suikoden I and II HD Remaster\GameAssembly.dll"
$imp = zword import $dll --store "D:\Appz\Zword-Store" | ConvertFrom-Json
$bid = $imp.binary_id
Write-Host "New GameAssembly binary_id: $bid"

# 3. Export auto-sharded Zword CSVs via suikotool:
$tmpDir = "$env:TEMP\zword_il2cpp_seed"
New-Item -ItemType Directory -Path $tmpDir -Force | Out-Null
D:\Appz\SuikodenModding\PKCore\tools\suikotool.exe meta `
  --export-zword "$tmpDir\GameAssembly_il2cpp.csv" `
  --zword-binary-id $bid

# 4. Import every shard into D:\Appz\Zword-Store:
Get-ChildItem "$tmpDir\GameAssembly_il2cpp_part*.csv" | Sort-Object Name | ForEach-Object {
    Write-Host "Importing $($_.Name)..."
    zword interop-import $bid $_.FullName `
      --store "D:\Appz\Zword-Store" `
      --format csv `
      --on-conflict overwrite `
      --budget-ms 180000
}

# 5. Clean up temporary CSV shards (optional: diff old vs new GameAssembly.dll!):
Remove-Item -Recurse -Force $tmpDir
```

If you still have the previous `GameAssembly.dll` in `D:\Appz\Zword-Store`, you can immediately diff what Konami changed between patches:

```powershell
zword diff <old_binary_id> <new_binary_id> --store "D:\Appz\Zword-Store"
```

---

## 7. Analyzing Original PS1 Binaries, TIM Textures & VAG/XA Audio

Zword natively supports **PS1 executables (`PS-X EXE` / `SLUS_*` / `SLPS_*`), PlayStation disc containers, PS1 TIM textures, and VAG / CD-XA audio** on MIPS32 (R3000A). When investigating whether a Suikoden I or II mechanic, sprite, or sound effect is an authentic PS1 asset/quirk or an HD Remaster port bug:

1. Copy the PS1 executable or `.bin`/archive into `D:\Appz\Zword-Samples\` (for example `D:\Appz\Zword-Samples\SLUS_009.58`).
2. Query functions or decompile MIPS32 code from Antigravity (`{"path":"SLUS_009.58", ...}`) or from the CLI:
   ```powershell
   zword inspect "D:\Appz\Zword-Samples\SLUS_009.58" --store "D:\Appz\Zword-Store"
   zword decompile "D:\Appz\Zword-Samples\SLUS_009.58" 0x80010000 --store "D:\Appz\Zword-Store" --text
   ```
3. Scan and extract embedded **PS1 TIM textures** (to RGBA8 PNG) or **VAG / CD-XA audio** (to PCM WAV) directly from PS1 data files:
   ```powershell
   zword scan-ps-tim "D:\Appz\Zword-Samples\AREA.BIN" --store "D:\Appz\Zword-Store"
   zword scan-ps-vag "D:\Appz\Zword-Samples\SOUND.BIN" --store "D:\Appz\Zword-Store"
   ```
4. Open the PS1 binary alongside `GameAssembly.dll` in `zword-gui.exe` to compare original MIPS32 C pseudocode directly against the HD Remaster's x86_64 C# port.
