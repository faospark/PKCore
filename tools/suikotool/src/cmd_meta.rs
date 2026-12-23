use crate::config;
use crate::symbol_db;
use anyhow::Result;
use clap::Args;
use rusqlite::{params, Connection};
use serde::Deserialize;
use std::collections::HashMap;
use std::fs::File;
use std::io::{BufReader, BufWriter, Write};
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

    /// Export full IL2CPP symbols, prototypes, TypeInfo, MethodInfo, and StringLiterals to Zword CSV (auto-sharded <=25k rows/part for Zword's 64 MiB batch limit)
    #[arg(long)]
    pub export_zword: Option<PathBuf>,

    /// Max rows per Zword CSV shard (0 = single file)
    #[arg(long, default_value_t = 25000)]
    pub zword_chunk_rows: usize,

    /// Optional Zword 64-hex binary_id header for --export-zword
    #[arg(long)]
    pub zword_binary_id: Option<String>,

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
    #[serde(rename = "ScriptString", default)]
    script_string: Vec<ScriptStringEntry>,
    #[serde(rename = "ScriptMetadata", default)]
    script_metadata: Vec<ScriptMetadataEntry>,
    #[serde(rename = "ScriptMetadataMethod", default)]
    script_metadata_method: Vec<ScriptMetadataMethodEntry>,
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

#[derive(Deserialize)]
struct ScriptStringEntry {
    #[serde(rename = "Address")]
    address: u64,
    #[serde(rename = "Value")]
    value: String,
}

#[derive(Deserialize)]
struct ScriptMetadataEntry {
    #[serde(rename = "Address")]
    address: u64,
    #[serde(rename = "Name")]
    name: String,
    #[serde(rename = "Signature")]
    signature: Option<String>,
}

#[derive(Deserialize)]
struct ScriptMetadataMethodEntry {
    #[serde(rename = "Address")]
    address: u64,
    #[serde(rename = "Name")]
    name: String,
    #[serde(rename = "MethodAddress", default)]
    method_address: u64,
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

fn is_builtin_c_type(ident: &str) -> bool {
    matches!(
        ident,
        "void"
            | "bool"
            | "_Bool"
            | "char"
            | "short"
            | "int"
            | "long"
            | "float"
            | "double"
            | "signed"
            | "unsigned"
            | "int8_t"
            | "uint8_t"
            | "int16_t"
            | "uint16_t"
            | "int32_t"
            | "uint32_t"
            | "int64_t"
            | "uint64_t"
            | "intptr_t"
            | "uintptr_t"
            | "size_t"
            | "ssize_t"
            | "ptrdiff_t"
            | "wchar_t"
            | "char16_t"
            | "char32_t"
            | "struct"
            | "union"
            | "enum"
    )
}

fn qualify_pointer_type_decl(decl: &str) -> String {
    let trimmed = decl.trim();
    if trimmed.is_empty() || !trimmed.contains('*') {
        return trimmed.to_string();
    }
    let (const_prefix, rest) = if let Some(r) = trimmed.strip_prefix("const ") {
        ("const ", r.trim_start())
    } else {
        ("", trimmed)
    };
    if rest.starts_with("struct ") || rest.starts_with("union ") || rest.starts_with("enum ") {
        return trimmed.to_string();
    }
    if let Some(star_idx) = rest.find('*') {
        let type_ident = rest[..star_idx].trim();
        if !type_ident.is_empty()
            && type_ident
                .bytes()
                .all(|b| b.is_ascii_alphanumeric() || b == b'_')
            && !is_builtin_c_type(type_ident)
        {
            return format!("{}struct {}{}", const_prefix, type_ident, &rest[star_idx..]);
        }
    }
    trimmed.to_string()
}

fn rewrite_il2cpp_prototype_for_zword(sig: &str) -> String {
    let s = sig.trim();
    let Some(open_paren) = s.find('(') else {
        return s.to_string();
    };
    let Some(close_paren) = s.rfind(')') else {
        return s.to_string();
    };
    if close_paren <= open_paren {
        return s.to_string();
    }
    let head = qualify_pointer_type_decl(&s[..open_paren]);
    let params_raw = &s[open_paren + 1..close_paren];
    let tail = &s[close_paren + 1..];
    let params: Vec<String> = if params_raw.trim().is_empty() {
        Vec::new()
    } else {
        params_raw
            .split(',')
            .map(qualify_pointer_type_decl)
            .collect()
    };
    format!("{} ({}){}", head, params.join(", "), tail)
}

fn sanitize_single_line(s: &str, max_chars: usize) -> String {
    let mut out = String::with_capacity(s.len().min(max_chars + 8));
    for (count, ch) in s.chars().enumerate() {
        if count >= max_chars {
            out.push_str("...");
            break;
        }
        match ch {
            '\n' => out.push_str("\\n"),
            '\r' => out.push_str("\\r"),
            '\t' => out.push_str("\\t"),
            '\0' => {}
            c => out.push(c),
        }
    }
    out
}

fn write_csv_field<W: Write>(w: &mut W, field: &str) -> Result<()> {
    if field.is_empty() {
        return Ok(());
    }
    let needs_quotes = field
        .bytes()
        .any(|b| matches!(b, b',' | b'"' | b'\n' | b'\r' | b'#'))
        || field.starts_with(' ')
        || field.ends_with(' ');
    if !needs_quotes {
        w.write_all(field.as_bytes())?;
    } else {
        w.write_all(b"\"")?;
        for b in field.bytes() {
            if b == b'"' {
                w.write_all(b"\"\"")?;
            } else {
                w.write_all(&[b])?;
            }
        }
        w.write_all(b"\"")?;
    }
    Ok(())
}

fn write_zword_csv_row<W: Write>(
    w: &mut W,
    va: u64,
    name: &str,
    kind: &str,
    comment: &str,
    func_comment: &str,
    prototype: &str,
    data_type: &str,
) -> Result<()> {
    write!(w, "0x{:x},", va)?;
    write_csv_field(w, name)?;
    write!(w, ",{},,", kind)?;
    write_csv_field(w, comment)?;
    w.write_all(b",")?;
    write_csv_field(w, func_comment)?;
    w.write_all(b",")?;
    write_csv_field(w, prototype)?;
    w.write_all(b",")?;
    write_csv_field(w, data_type)?;
    w.write_all(b"\n")?;
    Ok(())
}

fn open_zword_shard(
    base_path: &Path,
    part_idx: usize,
    sharded: bool,
    binary_id: Option<&str>,
) -> Result<(PathBuf, BufWriter<File>)> {
    let target = if !sharded {
        base_path.to_path_buf()
    } else {
        let stem = base_path
            .file_stem()
            .and_then(|s| s.to_str())
            .unwrap_or("zword_il2cpp");
        let ext = base_path
            .extension()
            .and_then(|s| s.to_str())
            .unwrap_or("csv");
        let fname = format!("{}_part{}.{}", stem, part_idx, ext);
        match base_path.parent() {
            Some(p) if !p.as_os_str().is_empty() => p.join(fname),
            _ => PathBuf::from(fname),
        }
    };
    if let Some(parent) = target.parent() {
        if !parent.as_os_str().is_empty() {
            std::fs::create_dir_all(parent)?;
        }
    }
    let mut w = BufWriter::with_capacity(2 << 20, File::create(&target)?);
    writeln!(w, "# zword annotations: CSV")?;
    if let Some(bid) = binary_id {
        writeln!(w, "# zword-binary-id: {}", bid.trim())?;
    }
    writeln!(
        w,
        "# zword-image-base: 0x{:x}",
        config::DEFAULT_IMAGE_BASE
    )?;
    writeln!(
        w,
        "address,name,kind,end,comment,function_comment,prototype,data_type"
    )?;
    Ok((target, w))
}

fn export_zword_csv(
    dump_dir: &Path,
    out_path: &Path,
    binary_id: Option<&str>,
    chunk_rows: usize,
) -> Result<()> {
    let path = dump_dir.join("script.json");
    if !path.is_file() {
        anyhow::bail!("script.json not found at {}", path.display());
    }
    println!("Reading {}...", path.display());
    let reader = BufReader::with_capacity(4 << 20, File::open(&path)?);
    let data: ScriptJson = serde_json::from_reader(reader)?;

    let sharded = chunk_rows > 0;
    let mut part_idx = 1usize;
    let mut rows_in_part = 0usize;
    let (_, mut w) = open_zword_shard(out_path, part_idx, sharded, binary_id)?;

    let mut rotate_if_needed =
        |w: &mut BufWriter<File>, rows: &mut usize, part: &mut usize| -> Result<()> {
            if sharded && *rows >= chunk_rows {
                w.flush()?;
                *part += 1;
                *rows = 0;
                let (_, next_w) = open_zword_shard(out_path, *part, true, binary_id)?;
                *w = next_w;
            }
            Ok(())
        };

    // Group methods by RVA to deduplicate COMDAT-folded functions cleanly
    let mut method_groups: Vec<(u64, String, String, Vec<String>)> = Vec::new();
    let mut rva_to_idx: HashMap<u64, usize> = HashMap::with_capacity(data.script_method.len());
    for m in data.script_method {
        if m.address == 0 {
            continue;
        }
        if let Some(&idx) = rva_to_idx.get(&m.address) {
            method_groups[idx].3.push(m.name);
        } else {
            let idx = method_groups.len();
            rva_to_idx.insert(m.address, idx);
            let proto = m
                .signature
                .as_deref()
                .map(rewrite_il2cpp_prototype_for_zword)
                .unwrap_or_default();
            method_groups.push((m.address, m.name, proto, Vec::new()));
        }
    }

    let mut used_vas: HashMap<u64, &'static str> =
        HashMap::with_capacity(method_groups.len() + data.script_metadata.len());
    let mut fn_written = 0usize;
    for (rva, name, proto, aliases) in &method_groups {
        rotate_if_needed(&mut w, &mut rows_in_part, &mut part_idx)?;
        let va = config::DEFAULT_IMAGE_BASE + *rva;
        used_vas.insert(va, "function");
        let fcomment = if aliases.is_empty() {
            String::new()
        } else {
            let preview: Vec<&str> = aliases.iter().take(4).map(|s| s.as_str()).collect();
            if aliases.len() > 4 {
                format!(
                    "+{} COMDAT aliases: {}, ...",
                    aliases.len(),
                    preview.join(", ")
                )
            } else {
                format!("+{} COMDAT aliases: {}", aliases.len(), preview.join(", "))
            }
        };
        write_zword_csv_row(&mut w, va, name, "function", "", &fcomment, proto, "")?;
        fn_written += 1;
        rows_in_part += 1;
    }

    let mut meta_written = 0usize;
    for item in &data.script_metadata {
        if item.address == 0 {
            continue;
        }
        let va = config::DEFAULT_IMAGE_BASE + item.address;
        if used_vas.contains_key(&va) {
            continue;
        }
        rotate_if_needed(&mut w, &mut rows_in_part, &mut part_idx)?;
        used_vas.insert(va, "metadata");
        let dtype = item
            .signature
            .as_deref()
            .map(qualify_pointer_type_decl)
            .unwrap_or_default();
        write_zword_csv_row(&mut w, va, &item.name, "data", "", "", "", &dtype)?;
        meta_written += 1;
        rows_in_part += 1;
    }

    let mut meta_method_written = 0usize;
    for item in &data.script_metadata_method {
        if item.address == 0 {
            continue;
        }
        let va = config::DEFAULT_IMAGE_BASE + item.address;
        if used_vas.contains_key(&va) {
            continue;
        }
        rotate_if_needed(&mut w, &mut rows_in_part, &mut part_idx)?;
        used_vas.insert(va, "metadata_method");
        let comment = if item.method_address != 0 {
            format!(
                "MethodVA: 0x{:x}",
                config::DEFAULT_IMAGE_BASE + item.method_address
            )
        } else {
            String::new()
        };
        write_zword_csv_row(&mut w, va, &item.name, "data", &comment, "", "", "struct MethodInfo*")?;
        meta_method_written += 1;
        rows_in_part += 1;
    }

    let mut str_written = 0usize;
    for (idx, item) in data.script_string.iter().enumerate() {
        if item.address == 0 {
            continue;
        }
        let va = config::DEFAULT_IMAGE_BASE + item.address;
        if used_vas.contains_key(&va) {
            continue;
        }
        rotate_if_needed(&mut w, &mut rows_in_part, &mut part_idx)?;
        used_vas.insert(va, "string");
        let name = format!("StringLiteral_{}", idx + 1);
        let comment = sanitize_single_line(&item.value, 160);
        write_zword_csv_row(
            &mut w,
            va,
            &name,
            "data",
            &comment,
            "",
            "",
            "struct System_String_o*",
        )?;
        str_written += 1;
        rows_in_part += 1;
    }

    w.flush()?;
    println!(
        "Exported Zword CSV ({} part(s)) for {}: {} functions, {} TypeInfo/Field globals, {} MethodInfo globals, {} StringLiterals (total {} rows)",
        part_idx,
        out_path.display(),
        fn_written,
        meta_written,
        meta_method_written,
        str_written,
        fn_written + meta_written + meta_method_written + str_written
    );
    Ok(())
}

pub fn run(args: MetaArgs) -> Result<()> {
    if let Some(ref out_csv) = args.export_zword {
        let dump_dir = args.dir.unwrap_or_else(config::default_dump_dir);
        return export_zword_csv(
            &dump_dir,
            out_csv,
            args.zword_binary_id.as_deref(),
            args.zword_chunk_rows,
        );
    }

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
