use crate::config;
use crate::symbol_db;
use anyhow::Result;
use clap::Args;
use rusqlite::{params, Connection};
use serde::Deserialize;
use std::fs::File;
use std::io::BufReader;
use std::path::{Path, PathBuf};

#[derive(Args)]
pub struct MetaArgs {
    /// Path to Il2CppDump directory
    #[arg(long)]
    pub dir: Option<PathBuf>,

    /// Path to symbols.db
    #[arg(long)]
    pub db: Option<PathBuf>,

    /// Search string literal text
    #[arg(long)]
    pub string: Option<String>,

    /// Lookup string literal by address (e.g. 0x37F7200)
    #[arg(long)]
    pub string_addr: Option<String>,

    /// Search method by name
    #[arg(long)]
    pub method: Option<String>,

    /// Lookup method by VA (0x18...) or RVA (0x...)
    #[arg(long)]
    pub method_addr: Option<String>,

    /// Max results to display
    #[arg(long, default_value_t = 50)]
    pub limit: usize,
}

#[derive(Deserialize)]
struct StringLiteralEntry {
    address: String,
    value: String,
}

#[derive(Deserialize)]
struct ScriptJson {
    #[serde(rename = "ScriptMethod", default)]
    script_method: Vec<ScriptMethodEntry>,
}

#[derive(Deserialize)]
struct ScriptMethodEntry {
    #[serde(rename = "Address")]
    address: u64,
    #[serde(rename = "Name")]
    name: String,
    #[serde(rename = "Signature")]
    signature: Option<String>,
}

fn db_table_count(conn: &Connection, table: &str) -> i64 {
    conn.query_row(&format!("SELECT count(*) FROM {}", table), [], |r| r.get(0))
        .unwrap_or(0)
}

fn query_strings_db(
    conn: &Connection,
    query: Option<&str>,
    addr: Option<&str>,
    limit: usize,
) -> Result<()> {
    let total = db_table_count(conn, "string_literals");
    println!("Loaded {} string literals from symbols.db", total);

    let mut matches: Vec<(String, String)> = Vec::new();
    if let Some(a) = addr {
        let parsed = config::parse_hex_or_dec(a)?;
        let rva = parsed.checked_sub(config::DEFAULT_IMAGE_BASE).unwrap_or(parsed);
        let mut stmt = conn.prepare(
            "SELECT address, value FROM string_literals WHERE address_int = ?1 OR address_int = ?2 LIMIT ?3",
        )?;
        let mut rows = stmt.query(params![parsed as i64, rva as i64, limit as i64])?;
        while let Some(r) = rows.next()? {
            matches.push((r.get(0)?, r.get(1)?));
        }
    } else if let Some(q) = query {
        let like_q = format!("%{}%", q);
        let mut stmt = conn.prepare(
            "SELECT address, value FROM string_literals WHERE value LIKE ?1 LIMIT ?2",
        )?;
        let mut rows = stmt.query(params![like_q, limit as i64])?;
        while let Some(r) = rows.next()? {
            matches.push((r.get(0)?, r.get(1)?));
        }
    }

    println!("Found {} matching string literals:", matches.len());
    for (a, v) in matches {
        println!("  [{}]: \"{}\"", a, v);
    }
    Ok(())
}

fn query_strings_json(
    dump_dir: &Path,
    query: Option<&str>,
    addr: Option<&str>,
    limit: usize,
) -> Result<()> {
    let path = dump_dir.join("stringliteral.json");
    if !path.is_file() {
        println!("File not found: {}", path.display());
        return Ok(());
    }
    let reader = BufReader::new(File::open(&path)?);
    let data: Vec<StringLiteralEntry> = serde_json::from_reader(reader)?;
    println!("Loaded {} string literals from stringliteral.json", data.len());

    let mut matches: Vec<&StringLiteralEntry> = Vec::new();
    if let Some(a) = addr {
        let target = a.trim().to_ascii_lowercase().trim_start_matches("0x").trim_start_matches('0').to_string();
        for item in &data {
            let item_clean = item
                .address
                .trim()
                .to_ascii_lowercase()
                .trim_start_matches("0x")
                .trim_start_matches('0')
                .to_string();
            if item_clean == target {
                matches.push(item);
            }
        }
    } else if let Some(q) = query {
        let q_lower = q.to_ascii_lowercase();
        for item in &data {
            if item.value.to_ascii_lowercase().contains(&q_lower) {
                matches.push(item);
                if matches.len() >= limit {
                    break;
                }
            }
        }
    }

    println!("Found {} matching string literals:", matches.len());
    for m in matches {
        println!("  [{}]: \"{}\"", m.address, m.value);
    }
    Ok(())
}

fn query_methods_db(
    conn: &Connection,
    query: Option<&str>,
    addr: Option<&str>,
    limit: usize,
) -> Result<()> {
    let total = db_table_count(conn, "il2cpp_methods");
    println!("Loaded {} methods from symbols.db", total);

    let mut matches: Vec<(u64, u64, String, Option<String>)> = Vec::new();
    if let Some(a) = addr {
        let raw_val = config::parse_hex_or_dec(a)?;
        let target_rva = raw_val
            .checked_sub(config::DEFAULT_IMAGE_BASE)
            .unwrap_or(raw_val);
        let mut stmt = conn.prepare(
            "SELECT rva, va, name, signature FROM il2cpp_methods WHERE rva = ?1 LIMIT ?2",
        )?;
        let mut rows = stmt.query(params![target_rva as i64, limit as i64])?;
        while let Some(r) = rows.next()? {
            matches.push((
                r.get::<_, i64>(0)? as u64,
                r.get::<_, i64>(1)? as u64,
                r.get(2)?,
                r.get(3)?,
            ));
        }
    } else if let Some(q) = query {
        let q_clean = format!("%{}%", q.replace('.', "$$"));
        let q_raw = format!("%{}%", q);
        let mut stmt = conn.prepare(
            "SELECT rva, va, name, signature FROM il2cpp_methods WHERE name LIKE ?1 OR name LIKE ?2 LIMIT ?3",
        )?;
        let mut rows = stmt.query(params![q_clean, q_raw, limit as i64])?;
        while let Some(r) = rows.next()? {
            matches.push((
                r.get::<_, i64>(0)? as u64,
                r.get::<_, i64>(1)? as u64,
                r.get(2)?,
                r.get(3)?,
            ));
        }
    }

    println!("Found {} matching methods:", matches.len());
    for (rva, va, name, sig) in matches {
        println!("  VA: 0x{:09X} (RVA: 0x{:08X}) | {}", va, rva, name);
        if let Some(s) = sig {
            println!("      Sig: {}", s);
        }
    }
    Ok(())
}

fn query_methods_json(
    dump_dir: &Path,
    query: Option<&str>,
    addr: Option<&str>,
    limit: usize,
) -> Result<()> {
    let path = dump_dir.join("script.json");
    if !path.is_file() {
        println!("File not found: {}", path.display());
        return Ok(());
    }
    let reader = BufReader::with_capacity(1 << 20, File::open(&path)?);
    let data: ScriptJson = serde_json::from_reader(reader)?;
    let methods = &data.script_method;
    println!("Loaded {} methods from script.json", methods.len());

    let mut matches: Vec<&ScriptMethodEntry> = Vec::new();
    if let Some(a) = addr {
        let raw_val = config::parse_hex_or_dec(a)?;
        let target_rva = raw_val
            .checked_sub(config::DEFAULT_IMAGE_BASE)
            .unwrap_or(raw_val);
        for m in methods {
            if m.address == target_rva {
                matches.push(m);
            }
        }
    } else if let Some(q) = query {
        let q_clean = q.to_ascii_lowercase().replace('.', "$$");
        let q_raw = q.to_ascii_lowercase();
        for m in methods {
            let name_lower = m.name.to_ascii_lowercase();
            if name_lower.contains(&q_clean) || name_lower.contains(&q_raw) {
                matches.push(m);
                if matches.len() >= limit {
                    break;
                }
            }
        }
    }

    println!("Found {} matching methods:", matches.len());
    for m in matches {
        let rva = m.address;
        let va = config::DEFAULT_IMAGE_BASE + rva;
        println!("  VA: 0x{:09X} (RVA: 0x{:08X}) | {}", va, rva, m.name);
        if let Some(ref sig) = m.signature {
            println!("      Sig: {}", sig);
        }
    }
    Ok(())
}

pub fn run(args: MetaArgs) -> Result<()> {
    if args.string.is_none()
        && args.string_addr.is_none()
        && args.method.is_none()
        && args.method_addr.is_none()
    {
        use clap::CommandFactory;
        let mut cmd = crate::Cli::command();
        if let Some(sub) = cmd.find_subcommand_mut("meta") {
            sub.print_help()?;
        }
        return Ok(());
    }

    let default_dump = config::default_dump_dir();
    let use_fast_db = match &args.dir {
        None => true,
        Some(d) => d == &default_dump,
    };
    let dump_dir = args.dir.unwrap_or(default_dump);

    let db_conn = if use_fast_db {
        let db_path = args.db.unwrap_or_else(config::default_symbols_db);
        symbol_db::open_readonly(&db_path).ok().flatten()
    } else {
        None
    };

    if args.string.is_some() || args.string_addr.is_some() {
        if let Some(ref conn) = db_conn {
            if db_table_count(conn, "string_literals") > 0 {
                return query_strings_db(
                    conn,
                    args.string.as_deref(),
                    args.string_addr.as_deref(),
                    args.limit,
                );
            }
        }
        return query_strings_json(
            &dump_dir,
            args.string.as_deref(),
            args.string_addr.as_deref(),
            args.limit,
        );
    }

    if let Some(ref conn) = db_conn {
        if db_table_count(conn, "il2cpp_methods") > 0 {
            return query_methods_db(
                conn,
                args.method.as_deref(),
                args.method_addr.as_deref(),
                args.limit,
            );
        }
    }
    query_methods_json(
        &dump_dir,
        args.method.as_deref(),
        args.method_addr.as_deref(),
        args.limit,
    )
}
