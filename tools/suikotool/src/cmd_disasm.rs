use crate::config;
use crate::pe::PeImage;
use crate::symbol_db;
use anyhow::{bail, Context, Result};
use clap::Args;
use iced_x86::{Decoder, DecoderOptions, Formatter, IntelFormatter};
use memmap2::Mmap;
use std::fs::File;
use std::path::PathBuf;

#[derive(Args)]
pub struct DisasmArgs {
    /// Virtual address in hex (e.g. 0x1818bb190) or decimal
    pub address: String,

    /// Number of bytes to disassemble
    #[arg(default_value_t = 256)]
    pub num_bytes: usize,

    /// Path to GameAssembly.dll
    #[arg(long)]
    pub dll: Option<PathBuf>,

    /// Path to symbols.db
    #[arg(long)]
    pub db: Option<PathBuf>,

    /// Disable symbol and string literal annotations
    #[arg(long)]
    pub no_symbols: bool,
}

pub fn run(args: DisasmArgs) -> Result<()> {
    let va = config::parse_hex_or_dec(&args.address)?;
    let dll_path = args
        .dll
        .unwrap_or_else(|| PathBuf::from(config::DEFAULT_GAME_ASSEMBLY));
    if !dll_path.is_file() {
        bail!("GameAssembly.dll not found at '{}'", dll_path.display());
    }

    let file = File::open(&dll_path).with_context(|| format!("Failed to open {}", dll_path.display()))?;
    let mmap = unsafe { Mmap::map(&file)? };
    let pe = PeImage::parse(&mmap)?;

    let Some(file_offset) = pe.va_to_file_offset(va) else {
        bail!(
            "VA 0x{:X} does not map to any section in {} (ImageBase 0x{:X})",
            va,
            dll_path.display(),
            pe.image_base
        );
    };

    if file_offset >= mmap.len() {
        bail!(
            "Computed file offset 0x{:X} is out of file bounds (size: 0x{:X})",
            file_offset,
            mmap.len()
        );
    }

    let end = file_offset.saturating_add(args.num_bytes).min(mmap.len());
    let code = &mmap[file_offset..end];

    let db_conn = if args.no_symbols {
        None
    } else {
        let db_path = args.db.unwrap_or_else(config::default_symbols_db);
        symbol_db::open_readonly(&db_path).ok().flatten()
    };

    if let Some(ref conn) = db_conn {
        if let Some(sym) = symbol_db::resolve_va_exact_or_containing(conn, va) {
            println!("Symbol: {}", sym);
        }
    }
    println!(
        "Disassembly at VA 0x{:X} (File Offset 0x{:X}):",
        va, file_offset
    );
    println!("{}", "-".repeat(60));

    let mut decoder = Decoder::with_ip(64, code, va, DecoderOptions::NONE);
    let mut formatter = IntelFormatter::new();
    formatter.options_mut().set_hex_prefix("0x");
    formatter.options_mut().set_hex_suffix("");
    formatter.options_mut().set_first_operand_char_index(11);

    let mut output = String::with_capacity(64);
    for insn in &mut decoder {
        output.clear();
        formatter.format(&insn, &mut output);

        let mut comment = String::new();
        if let Some(ref conn) = db_conn {
            let target = insn.near_branch_target();
            if target != 0 {
                if let Some(sym) = symbol_db::resolve_va_exact_or_containing(conn, target) {
                    comment = format!("  ; {}", sym);
                }
            } else if insn.is_ip_rel_memory_operand() {
                let mem_va = insn.ip_rel_memory_address();
                if let Some(lit) = symbol_db::resolve_string_literal(conn, mem_va, pe.image_base) {
                    let preview: String = lit.chars().take(60).collect();
                    let escaped = preview.replace('\n', "\\n").replace('\r', "\\r");
                    comment = format!("  ; str: \"{}\"", escaped);
                } else if let Some(sym) = symbol_db::resolve_va_exact_or_containing(conn, mem_va) {
                    comment = format!("  ; {}", sym);
                }
            }
        }

        println!("0x{:09x}: {}{}", insn.ip(), output, comment);
    }

    Ok(())
}
