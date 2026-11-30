use crate::config;
use crate::pe::PeImage;
use crate::symbol_db;
use anyhow::{bail, Context, Result};
use clap::Args;
use memmap2::Mmap;
use rayon::prelude::*;
use std::fs::File;
use std::path::PathBuf;

#[derive(Args)]
pub struct ScanArgs {
    /// Path to GameAssembly.dll
    #[arg(long)]
    pub dll: Option<PathBuf>,

    /// Path to symbols.db
    #[arg(long)]
    pub db: Option<PathBuf>,

    /// Target VA to find 0xE8 relative calls to (e.g. 0x1818bb190)
    #[arg(long)]
    pub calls_to: Option<String>,

    /// Hex byte pattern to search (supports ?? wildcards, e.g. '48 83 EC ?? E8')
    #[arg(long)]
    pub hex: Option<String>,

    /// Maximum results to display
    #[arg(long, default_value_t = 50)]
    pub limit: usize,
}

fn find_relative_calls(
    mmap: &[u8],
    pe: &PeImage,
    conn: Option<&rusqlite::Connection>,
    target_va: u64,
    limit: usize,
) {
    let sym_desc = conn
        .and_then(|c| symbol_db::resolve_va_exact_or_containing(c, target_va))
        .map(|s| format!(" ({})", s))
        .unwrap_or_default();

    println!(
        "\nScanning GameAssembly.dll for calls to 0x{:09X}{}...",
        target_va, sym_desc
    );

    let exec_secs = pe.executable_sections();
    let target_i64 = target_va as i64;
    let image_base = pe.image_base;

    let mut hits: Vec<(u64, String, usize)> = exec_secs
        .par_iter()
        .flat_map(|sec| {
            let start = sec.raw_ptr as usize;
            let end = start.saturating_add(sec.raw_size as usize).min(mmap.len());
            if end <= start + 5 {
                return Vec::new();
            }
            let slice = &mmap[start..end];
            let sec_base_va = image_base + sec.virtual_address as u64;
            let mut local = Vec::new();

            // Chunk inside large sections for multi-core scan
            let chunk_size = 512 * 1024;
            let len = slice.len() - 4;
            let chunks: Vec<(usize, usize)> = (0..len)
                .step_by(chunk_size)
                .map(|c_start| (c_start, (c_start + chunk_size).min(len)))
                .collect();

            let chunk_hits: Vec<(u64, String, usize)> = chunks
                .into_par_iter()
                .flat_map(|(c_start, c_end)| {
                    let mut ch = Vec::new();
                    for i in c_start..c_end {
                        if slice[i] == 0xE8 {
                            let rel = i32::from_le_bytes([
                                slice[i + 1],
                                slice[i + 2],
                                slice[i + 3],
                                slice[i + 4],
                            ]) as i64;
                            let call_site_va = sec_base_va + i as u64;
                            let dest_va = (call_site_va as i64) + 5 + rel;
                            if dest_va == target_i64 {
                                ch.push((call_site_va, sec.name.clone(), i));
                            }
                        }
                    }
                    ch
                })
                .collect();
            local.extend(chunk_hits);
            local
        })
        .collect();

    hits.sort_by_key(|h| h.0);
    let shown = hits.len().min(limit);
    for (call_site_va, sec_name, sec_off) in hits.iter().take(shown) {
        let caller_desc = conn
            .and_then(|c| symbol_db::resolve_va_exact_or_containing(c, *call_site_va))
            .map(|s| format!(" [{}]", s))
            .unwrap_or_default();
        println!(
            "  Call from VA: 0x{:09X} (sec {} +0x{:06X}){}",
            call_site_va, sec_name, sec_off, caller_desc
        );
    }

    if hits.is_empty() {
        println!("  No relative calls found.");
    } else if hits.len() > shown {
        println!("Found {} call sites (showing first {}).", hits.len(), shown);
    } else {
        println!("Found {} call sites.", hits.len());
    }
}

fn parse_hex_pattern(pattern_str: &str) -> Result<Vec<Option<u8>>> {
    let mut pat = Vec::new();
    for tok in pattern_str.split_whitespace() {
        if tok == "??" || tok == "?" {
            pat.push(None);
        } else {
            let b = u8::from_str_radix(tok, 16)
                .map_err(|e| anyhow::anyhow!("Invalid hex byte '{}': {}", tok, e))?;
            pat.push(Some(b));
        }
    }
    if pat.is_empty() {
        bail!("Hex pattern is empty");
    }
    Ok(pat)
}

fn search_hex(
    mmap: &[u8],
    pe: &PeImage,
    conn: Option<&rusqlite::Connection>,
    pattern_str: &str,
    limit: usize,
) -> Result<()> {
    let pat = parse_hex_pattern(pattern_str)?;
    println!("\nSearching GameAssembly.dll for pattern: {}...", pattern_str);

    // Find first fixed byte for fast pre-filter
    let first_fixed = pat.iter().enumerate().find_map(|(i, b)| b.map(|v| (i, v)));
    let plen = pat.len();
    if mmap.len() < plen {
        println!("  Pattern not found.");
        return Ok(());
    }

    let max_start = mmap.len() - plen + 1;
    let chunk_size = 1024 * 1024;
    let ranges: Vec<(usize, usize)> = (0..max_start)
        .step_by(chunk_size)
        .map(|s| (s, (s + chunk_size).min(max_start)))
        .collect();

    let mut offsets: Vec<usize> = ranges
        .into_par_iter()
        .flat_map(|(start, end)| {
            let mut local = Vec::new();
            for pos in start..end {
                if let Some((fi, fv)) = first_fixed {
                    if mmap[pos + fi] != fv {
                        continue;
                    }
                }
                let mut ok = true;
                for (j, want) in pat.iter().enumerate() {
                    if let Some(b) = want {
                        if mmap[pos + j] != *b {
                            ok = false;
                            break;
                        }
                    }
                }
                if ok {
                    local.push(pos);
                }
            }
            local
        })
        .collect();

    offsets.sort_unstable();
    let shown = offsets.len().min(limit);
    for &idx in offsets.iter().take(shown) {
        let (va, sec_info) = match pe.file_offset_to_va(idx) {
            Some((v, sname)) => (v, format!("sec {}", sname)),
            None => (pe.image_base + idx as u64, "raw".to_string()),
        };
        let sym_desc = conn
            .and_then(|c| symbol_db::resolve_va_exact_or_containing(c, va))
            .map(|s| format!(" ({})", s))
            .unwrap_or_default();
        println!(
            "  Found at offset 0x{:08X} (VA 0x{:09X}, {}){}",
            idx, va, sec_info, sym_desc
        );
    }

    if offsets.is_empty() {
        println!("  Pattern not found.");
    } else if offsets.len() > shown {
        println!("Found {} occurrences (showing first {}).", offsets.len(), shown);
    } else {
        println!("Found {} occurrences.", offsets.len());
    }
    Ok(())
}

pub fn run(args: ScanArgs) -> Result<()> {
    if args.calls_to.is_none() && args.hex.is_none() {
        use clap::CommandFactory;
        let mut cmd = crate::Cli::command();
        if let Some(sub) = cmd.find_subcommand_mut("scan") {
            sub.print_help()?;
        }
        return Ok(());
    }

    let dll_path = args
        .dll
        .unwrap_or_else(|| PathBuf::from(config::DEFAULT_GAME_ASSEMBLY));
    if !dll_path.is_file() {
        bail!("GameAssembly.dll not found: {}", dll_path.display());
    }

    let file = File::open(&dll_path).with_context(|| format!("Failed to open {}", dll_path.display()))?;
    let mmap = unsafe { Mmap::map(&file)? };
    let pe = PeImage::parse(&mmap)?;

    let db_path = args.db.unwrap_or_else(config::default_symbols_db);
    let conn = symbol_db::open_readonly(&db_path).ok().flatten();

    if let Some(ref target_str) = args.calls_to {
        let target_va = config::parse_hex_or_dec(target_str)?;
        find_relative_calls(&mmap, &pe, conn.as_ref(), target_va, args.limit);
    } else if let Some(ref hex_str) = args.hex {
        search_hex(&mmap, &pe, conn.as_ref(), hex_str, args.limit)?;
    }

    Ok(())
}
