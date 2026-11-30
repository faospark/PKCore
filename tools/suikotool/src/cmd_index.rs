use crate::config;
use anyhow::{Context, Result};
use clap::Args;
use rayon::prelude::*;
use regex::Regex;
use rusqlite::{params, Connection};
use serde::Deserialize;
use std::collections::{HashMap, HashSet};
use std::fs::{self, File};
use std::io::{BufRead, BufReader};
use std::path::{Path, PathBuf};
use std::sync::OnceLock;
use std::time::Instant;
use walkdir::WalkDir;

#[derive(Args)]
pub struct IndexArgs {
    /// Output SQLite database path
    #[arg(long)]
    pub db: Option<PathBuf>,

    /// Skip indexing Il2CppDump script.json and stringliteral.json
    #[arg(long)]
    pub skip_meta: bool,
}

struct ParsedType {
    game: &'static str,
    namespace: String,
    name: String,
    full_name: String,
    kind: String,
    file_path: String,
    line_number: i64,
    token: Option<String>,
}

struct ParsedMember {
    local_type_idx: Option<usize>,
    game: &'static str,
    type_name: String,
    name: String,
    kind: &'static str,
    visibility: String,
    signature: String,
    file_path: String,
    line_number: i64,
}

#[derive(Deserialize)]
struct MapDataJson {
    s2_areas: Vec<(String, String, String, Vec<String>, String)>,
    s1_regions: Vec<(String, String, String, Vec<String>, String)>,
    s1_map_details: HashMap<String, (String, String)>,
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

#[derive(Deserialize)]
struct StringLiteralEntry {
    address: String,
    value: String,
}

struct CsRegexes {
    ns: Regex,
    token: Regex,
    ty: Regex,
    method: Regex,
    prop: Regex,
    prop_oneline: Regex,
    field: Regex,
}

static CS_REGEXES: OnceLock<CsRegexes> = OnceLock::new();

fn cs_regexes() -> &'static CsRegexes {
    CS_REGEXES.get_or_init(|| CsRegexes {
        ns: Regex::new(r"^\s*namespace\s+([A-Za-z0-9_.]+)").unwrap(),
        token: Regex::new(r"^\s*//\s*Token:\s*(0x[0-9A-Fa-f]+)").unwrap(),
        ty: Regex::new(
            r"^\s*(?:\[[^\]]*\]\s*)*(?:public|private|protected|internal)?\s*(?:(?:static|abstract|sealed|partial)\s+)*(class|struct|interface|enum)\s+([A-Za-z0-9_`]+)",
        )
        .unwrap(),
        method: Regex::new(
            r"^\s*(?:\[[^\]]*\]\s*)*(public|private|protected|internal)\s+(?:(?:static|virtual|override|abstract|sealed|unsafe|async|extern)\s+)*([A-Za-z0-9_<>\[\]?:,\.\s]+?)\s+([A-Za-z0-9_]+)\s*\((.*?)\)",
        )
        .unwrap(),
        prop: Regex::new(
            r"^\s*(?:\[[^\]]*\]\s*)*(public|private|protected|internal)\s+(?:(?:static|virtual|override|abstract|sealed|unsafe|readonly|const)\s+)*([A-Za-z0-9_<>\[\]?:,\.\s]+?)\s+([A-Za-z0-9_]+)\s*$",
        )
        .unwrap(),
        prop_oneline: Regex::new(
            r"^\s*(?:\[[^\]]*\]\s*)*(public|private|protected|internal)\s+(?:(?:static|virtual|override|abstract|sealed|unsafe|readonly|const)\s+)*([A-Za-z0-9_<>\[\]?:,\.\s]+?)\s+([A-Za-z0-9_]+)\s*\{\s*(?:get|set)",
        )
        .unwrap(),
        field: Regex::new(
            r"^\s*(?:\[[^\]]*\]\s*)*(public|private|protected|internal)\s+(?:(?:static|virtual|override|abstract|sealed|unsafe|readonly|const|volatile)\s+)*([A-Za-z0-9_<>\[\]?:,\.\s]+?)\s+([A-Za-z0-9_]+)\s*;",
        )
        .unwrap(),
    })
}

fn is_ignored_keyword(s: &str) -> bool {
    matches!(
        s,
        "if" | "while"
            | "for"
            | "foreach"
            | "switch"
            | "catch"
            | "lock"
            | "using"
            | "return"
            | "throw"
            | "new"
            | "sizeof"
            | "typeof"
            | "default"
    )
}

fn init_db(db_path: &Path) -> Result<Connection> {
    if let Some(parent) = db_path.parent() {
        fs::create_dir_all(parent)?;
    }
    if db_path.exists() {
        let _ = fs::remove_file(db_path);
    }

    let conn = Connection::open(db_path)?;
    conn.execute_batch(
        "
        PRAGMA synchronous = OFF;
        PRAGMA journal_mode = MEMORY;
        PRAGMA cache_size = -128000;

        CREATE TABLE types (
            id INTEGER PRIMARY KEY,
            game TEXT NOT NULL,
            namespace TEXT,
            name TEXT NOT NULL,
            full_name TEXT NOT NULL,
            kind TEXT NOT NULL,
            file_path TEXT NOT NULL,
            line_number INTEGER NOT NULL,
            token TEXT
        );

        CREATE TABLE members (
            id INTEGER PRIMARY KEY,
            type_id INTEGER,
            game TEXT NOT NULL,
            type_name TEXT NOT NULL,
            name TEXT NOT NULL,
            kind TEXT NOT NULL,
            visibility TEXT,
            signature TEXT,
            file_path TEXT NOT NULL,
            line_number INTEGER NOT NULL,
            FOREIGN KEY(type_id) REFERENCES types(id)
        );

        CREATE TABLE native_symbols (
            id INTEGER PRIMARY KEY,
            address TEXT NOT NULL,
            address_int INTEGER NOT NULL,
            type_name TEXT,
            member_name TEXT,
            full_symbol TEXT NOT NULL
        );

        CREATE TABLE maps (
            id INTEGER PRIMARY KEY,
            game TEXT NOT NULL,
            map_id TEXT NOT NULL,
            name TEXT NOT NULL,
            region TEXT NOT NULL,
            handler_class TEXT NOT NULL,
            handler_location TEXT NOT NULL,
            doc_path TEXT NOT NULL,
            description TEXT NOT NULL
        );

        CREATE TABLE game_entities (
            id INTEGER PRIMARY KEY,
            game TEXT NOT NULL,
            category TEXT NOT NULL,
            entity_id INTEGER NOT NULL,
            name TEXT NOT NULL,
            attrs TEXT,
            internal_symbol TEXT,
            description TEXT
        );

        CREATE TABLE il2cpp_methods (
            id INTEGER PRIMARY KEY,
            rva INTEGER NOT NULL,
            va INTEGER NOT NULL,
            name TEXT NOT NULL,
            signature TEXT
        );

        CREATE TABLE string_literals (
            id INTEGER PRIMARY KEY,
            address TEXT NOT NULL,
            address_int INTEGER NOT NULL,
            value TEXT NOT NULL
        );
        ",
    )?;
    Ok(conn)
}

fn index_native_symbols(conn: &mut Connection, suisource: &Path) -> Result<usize> {
    let p1 = suisource.join("Il2CppDump").join("symbols.txt");
    let p2 = suisource.join("GSD2").join("GSD2").join("symbols.txt");
    let path = if p1.is_file() { p1 } else { p2 };
    if !path.is_file() {
        println!("Native symbols file not found: {}", path.display());
        return Ok(0);
    }

    let t0 = Instant::now();
    let file = File::open(&path)?;
    let reader = BufReader::with_capacity(1 << 20, file);

    let tx = conn.transaction()?;
    let mut stmt = tx.prepare_cached(
        "INSERT INTO native_symbols (address, address_int, type_name, member_name, full_symbol) VALUES (?1, ?2, ?3, ?4, ?5)",
    )?;
    let mut count = 0usize;

    for line_res in reader.lines() {
        let line = match line_res {
            Ok(l) => l,
            Err(_) => continue,
        };
        let trimmed = line.trim();
        if trimmed.is_empty() {
            continue;
        }
        let Some((addr_str, sym)) = trimmed.split_once(' ') else {
            continue;
        };
        let Ok(addr_int) = config::parse_hex_or_dec(addr_str) else {
            continue;
        };

        let (type_name, member_name): (Option<&str>, Option<&str>) =
            if let Some((t, m)) = sym.split_once("$$") {
                (Some(t), Some(m))
            } else if let Some((t, m)) = sym.rsplit_once('.') {
                (Some(t), Some(m))
            } else {
                (None, Some(sym))
            };

        stmt.execute(params![
            addr_str,
            addr_int as i64,
            type_name,
            member_name,
            sym
        ])?;
        count += 1;
    }
    drop(stmt);
    tx.commit()?;
    println!(
        "Indexed {} native symbols from {} in {:.2}s",
        count,
        path.display(),
        t0.elapsed().as_secs_f64()
    );
    Ok(count)
}

fn parse_cs_file(game: &'static str, file_path: &Path) -> (Vec<ParsedType>, Vec<ParsedMember>) {
    let re = cs_regexes();
    let mut types = Vec::new();
    let mut members = Vec::new();

    let Ok(bytes) = fs::read(file_path) else {
        return (types, members);
    };
    let text = String::from_utf8_lossy(&bytes);
    let lines: Vec<&str> = text.lines().collect();
    let file_str = file_path.to_string_lossy().into_owned();

    let mut namespace = String::new();
    let mut current_type_name = file_path
        .file_stem()
        .map(|s| s.to_string_lossy().into_owned())
        .unwrap_or_default();
    let mut current_type_idx: Option<usize> = None;
    let mut last_token: Option<String> = None;

    for (idx, &line) in lines.iter().enumerate() {
        let line_no = (idx + 1) as i64;
        let sline = line.trim();
        if sline.is_empty() || sline.starts_with("using ") || sline.starts_with('#') {
            continue;
        }
        if sline.starts_with("//") {
            if let Some(cap) = re.token.captures(line) {
                last_token = Some(cap[1].to_string());
            }
            continue;
        }
        if let Some(cap) = re.ns.captures(line) {
            namespace = cap[1].to_string();
            continue;
        }
        if line.contains("class ")
            || line.contains("struct ")
            || line.contains("interface ")
            || line.contains("enum ")
        {
            if let Some(cap) = re.ty.captures(line) {
                let kind = cap[1].to_string();
                let name = cap[2].to_string();
                let full_name = if namespace.is_empty() {
                    name.clone()
                } else {
                    format!("{}.{}", namespace, name)
                };
                let new_idx = types.len();
                types.push(ParsedType {
                    game,
                    namespace: namespace.clone(),
                    name: name.clone(),
                    full_name,
                    kind,
                    file_path: file_str.clone(),
                    line_number: line_no,
                    token: last_token.take(),
                });
                current_type_idx = Some(new_idx);
                current_type_name = name;
                continue;
            }
        }
        if line.contains('(') && line.contains(')') {
            if let Some(cap) = re.method.captures(line) {
                let m_vis = cap[1].to_string();
                let m_ret = cap[2].trim();
                let m_name = &cap[3];
                let m_params = cap[4].trim();
                if !is_ignored_keyword(m_name) {
                    let sig = format!("{} {} {}({})", m_vis, m_ret, m_name, m_params);
                    members.push(ParsedMember {
                        local_type_idx: current_type_idx,
                        game,
                        type_name: current_type_name.clone(),
                        name: m_name.to_string(),
                        kind: "method",
                        visibility: m_vis,
                        signature: sig,
                        file_path: file_str.clone(),
                        line_number: line_no,
                    });
                    continue;
                }
            }
        }
        if let Some(cap) = re.prop_oneline.captures(line) {
            let p_vis = cap[1].to_string();
            let p_type = cap[2].trim();
            let p_name = &cap[3];
            let sig = format!("{} {} {} {{ get; set; }}", p_vis, p_type, p_name);
            members.push(ParsedMember {
                local_type_idx: current_type_idx,
                game,
                type_name: current_type_name.clone(),
                name: p_name.to_string(),
                kind: "property",
                visibility: p_vis,
                signature: sig,
                file_path: file_str.clone(),
                line_number: line_no,
            });
            continue;
        }
        if idx + 1 < lines.len() && lines[idx + 1].trim_start().starts_with('{') {
            if let Some(cap) = re.prop.captures(line) {
                let p_vis = cap[1].to_string();
                let p_type = cap[2].trim();
                let p_name = &cap[3];
                if !is_ignored_keyword(p_name) {
                    let sig = format!("{} {} {}", p_vis, p_type, p_name);
                    members.push(ParsedMember {
                        local_type_idx: current_type_idx,
                        game,
                        type_name: current_type_name.clone(),
                        name: p_name.to_string(),
                        kind: "property",
                        visibility: p_vis,
                        signature: sig,
                        file_path: file_str.clone(),
                        line_number: line_no,
                    });
                    continue;
                }
            }
        }
        if line.contains(';') {
            if let Some(cap) = re.field.captures(line) {
                let f_vis = cap[1].to_string();
                let f_type = cap[2].trim();
                let f_name = &cap[3];
                if !is_ignored_keyword(f_name) {
                    let sig = format!("{} {} {}", f_vis, f_type, f_name);
                    members.push(ParsedMember {
                        local_type_idx: current_type_idx,
                        game,
                        type_name: current_type_name.clone(),
                        name: f_name.to_string(),
                        kind: "field",
                        visibility: f_vis,
                        signature: sig,
                        file_path: file_str.clone(),
                        line_number: line_no,
                    });
                    continue;
                }
            }
        }
    }

    (types, members)
}

fn index_csharp_files(conn: &mut Connection, suisource: &Path) -> Result<(usize, usize, usize)> {
    let t0 = Instant::now();
    let roots: Vec<(&'static str, PathBuf)> = vec![
        ("GSD1", suisource.join("GSD1")),
        ("GSD2", suisource.join("GSD2").join("GSD2")),
        ("GSDShare", suisource.join("GSDShare")),
        ("ShareUI", suisource.join("ShareUI")),
    ];

    let mut work_items: Vec<(&'static str, PathBuf)> = Vec::new();
    for (game, root) in roots {
        if !root.is_dir() {
            println!("Directory not found: {}", root.display());
            continue;
        }
        let mut count_game = 0usize;
        for entry in WalkDir::new(&root).into_iter().filter_map(|e| e.ok()) {
            if entry.file_type().is_file() {
                if let Some(ext) = entry.path().extension() {
                    if ext.eq_ignore_ascii_case("cs") {
                        work_items.push((game, entry.path().to_path_buf()));
                        count_game += 1;
                    }
                }
            }
        }
        println!("Found {} files in {} ({})", count_game, game, root.display());
    }

    let total_files = work_items.len();
    let parsed: Vec<(Vec<ParsedType>, Vec<ParsedMember>)> = work_items
        .par_iter()
        .map(|(game, path)| parse_cs_file(game, path))
        .collect();

    let tx = conn.transaction()?;
    let mut type_stmt = tx.prepare_cached(
        "INSERT INTO types (id, game, namespace, name, full_name, kind, file_path, line_number, token) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9)",
    )?;
    let mut member_stmt = tx.prepare_cached(
        "INSERT INTO members (type_id, game, type_name, name, kind, visibility, signature, file_path, line_number) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9)",
    )?;

    let mut current_type_id = 0i64;
    let mut total_types = 0usize;
    let mut total_members = 0usize;

    for (types, members) in parsed {
        let base_type_id = current_type_id;
        for t in &types {
            current_type_id += 1;
            let ns_opt = if t.namespace.is_empty() {
                None
            } else {
                Some(t.namespace.as_str())
            };
            type_stmt.execute(params![
                current_type_id,
                t.game,
                ns_opt,
                t.name,
                t.full_name,
                t.kind,
                t.file_path,
                t.line_number,
                t.token,
            ])?;
            total_types += 1;
        }
        for m in &members {
            let fk = m.local_type_idx.map(|i| base_type_id + (i as i64) + 1);
            member_stmt.execute(params![
                fk,
                m.game,
                m.type_name,
                m.name,
                m.kind,
                m.visibility,
                m.signature,
                m.file_path,
                m.line_number,
            ])?;
            total_members += 1;
        }
    }
    drop(type_stmt);
    drop(member_stmt);
    tx.commit()?;

    println!(
        "Parsed {} C# files in {:.2}s: Types={}, Members={}",
        total_files,
        t0.elapsed().as_secs_f64(),
        total_types,
        total_members
    );
    Ok((total_files, total_types, total_members))
}

fn index_maps(conn: &mut Connection, tools_dir: &Path, suisource: &Path) -> Result<usize> {
    let t0 = Instant::now();
    let map_json_path = tools_dir.join("symbol_indexer").join("map_data.json");
    if !map_json_path.is_file() {
        println!("map_data.json not found at {}", map_json_path.display());
        return Ok(0);
    }

    let raw = fs::read_to_string(&map_json_path)?;
    let data: MapDataJson = serde_json::from_str(&raw)?;

    let machicon_loc = suisource
        .join("GSD2")
        .join("GSD2")
        .join("MACHICON.cs")
        .to_string_lossy()
        .replace('\\', "/");
    let vm_loc = suisource
        .join("GSD1")
        .join("GSD1")
        .join("VillageManager.cs")
        .to_string_lossy()
        .replace('\\', "/");

    let tx = conn.transaction()?;
    let mut stmt = tx.prepare_cached(
        "INSERT INTO maps (game, map_id, name, region, handler_class, handler_location, doc_path, description) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8)",
    )?;
    let mut count = 0usize;

    for (slug, name, region, maps, desc) in &data.s2_areas {
        let doc_rel = format!("Documentation/areas/{}.md", slug);
        let maps_str = maps.join(", ");
        stmt.execute(params![
            "GSD2",
            maps_str,
            name,
            region,
            "MACHICON / EVENTCON",
            machicon_loc,
            doc_rel,
            desc
        ])?;
        count += 1;
        for m in maps {
            let sub_name = format!("{} ({})", name, m);
            let sub_desc = format!(
                "Submap {} of {}. JSON: {}.json, Submaps: mapeventdat, Entities: eventobj, Script bytecodes: eventdat. {}",
                m, name, m, desc
            );
            stmt.execute(params![
                "GSD2",
                m,
                sub_name,
                region,
                "MACHICON.EventInit",
                machicon_loc,
                doc_rel,
                sub_desc
            ])?;
            count += 1;
        }
    }

    let s1_doc = "Documentation/suikoden_1_map_ids_and_areas_breakdown.md";
    for (reg_id, reg_name, field_name, map_list, reg_desc) in &data.s1_regions {
        let maps_str = map_list.join(", ");
        let handler = format!("G1_fdata_c.{} / VillageManager", field_name);
        let desc = format!(
            "{} Registered in G1_fdata_c.{}. Background maps: {}.",
            reg_desc, field_name, maps_str
        );
        stmt.execute(params![
            "GSD1", reg_id, reg_name, reg_id, handler, vm_loc, s1_doc, desc
        ])?;
        count += 1;

        for bg in map_list {
            let (detail_title, detail_desc) = data
                .s1_map_details
                .get(bg)
                .map(|(t, d)| (t.clone(), d.clone()))
                .unwrap_or_else(|| (format!("{} ({})", reg_name, bg), reg_desc.clone()));
            let full_title = format!("{} ({})", detail_title, bg);
            let full_desc = format!(
                "{} Handled by VillageManager / Village_c. Event script bytecode executed via Event_c.eventCommandFunction.",
                detail_desc
            );
            stmt.execute(params![
                "GSD1",
                bg,
                full_title,
                reg_id,
                "VillageManager.GetVillageInfo",
                vm_loc,
                s1_doc,
                full_desc
            ])?;
            count += 1;
        }
    }

    drop(stmt);
    tx.commit()?;
    println!(
        "Indexed {} map and area entries in {:.2}s",
        count,
        t0.elapsed().as_secs_f64()
    );
    Ok(count)
}

fn extract_fields(path: &Path, pattern: &str) -> Vec<String> {
    let Ok(text) = fs::read_to_string(path) else {
        return Vec::new();
    };
    let re = Regex::new(pattern).unwrap();
    re.captures_iter(&text)
        .filter_map(|c| c.get(1).map(|m| m.as_str().to_string()))
        .collect()
}

fn val_str(v: &serde_json::Value) -> String {
    match v {
        serde_json::Value::String(s) => s.clone(),
        serde_json::Value::Number(n) => n.to_string(),
        serde_json::Value::Bool(b) => b.to_string(),
        other => other.to_string(),
    }
}

fn index_game_entities(conn: &mut Connection, tools_dir: &Path, suisource: &Path) -> Result<usize> {
    let t0 = Instant::now();
    let json_path = tools_dir.join("symbol_indexer").join("gamedata.json");
    if !json_path.is_file() {
        println!("Game data file not found: {}", json_path.display());
        return Ok(0);
    }

    let raw = fs::read_to_string(&json_path)?;
    let gd: serde_json::Value = serde_json::from_str(&raw)?;

    let g2_name_path = suisource.join("GSD2").join("GSD2").join("g2_name_h.cs");
    let char_fields = extract_fields(&g2_name_path, r"NativeFieldInfoPtr_([A-Za-z0-9_]+)\s*=");

    let g2_data_path = suisource.join("GSD2").join("GSD2").join("g2_data_h.cs");
    let di_fields = extract_fields(&g2_data_path, r"NativeFieldInfoPtr_(DI_[A-Za-z0-9_]+)\s*=");
    let it_fields = extract_fields(&g2_data_path, r"NativeFieldInfoPtr_(IT_[A-Za-z0-9_]+)\s*=");
    let tr_fields = extract_fields(&g2_data_path, r"NativeFieldInfoPtr_(TR_[A-Za-z0-9_]+)\s*=");

    let mut beasts_set: HashSet<i64> = HashSet::new();
    if let Some(arr) = gd.get("BEASTS").and_then(|v| v.as_array()) {
        for v in arr {
            if let Some(id) = v.as_i64() {
                beasts_set.insert(id);
            }
        }
    }

    let tx = conn.transaction()?;
    let mut stmt = tx.prepare_cached(
        "INSERT INTO game_entities (game, category, entity_id, name, attrs, internal_symbol, description) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7)",
    )?;
    let mut count = 0usize;

    // 1. CHARACTERS
    if let Some(obj) = gd.get("CHARACTERS").and_then(|v| v.as_object()) {
        for (cid_str, cdata) in obj {
            let Ok(cid) = cid_str.parse::<i64>() else { continue };
            let name = cdata
                .get("name")
                .and_then(|v| v.as_str())
                .map(|s| s.to_string())
                .unwrap_or_else(|| format!("Character {}", cid));
            let attrs: Vec<String> = cdata
                .get("attrs")
                .and_then(|v| v.as_array())
                .map(|a| a.iter().map(val_str).collect())
                .unwrap_or_default();
            let attrs_str = attrs.join(", ");
            let sym = if cid > 0 && (cid as usize) <= char_fields.len() {
                format!("g2_name_h.{}", char_fields[(cid - 1) as usize])
            } else {
                String::new()
            };
            let is_beast = if beasts_set.contains(&cid) || attrs.iter().any(|a| a == "Z") {
                " (Beast/Monster)"
            } else {
                ""
            };
            let mut desc = format!("Character #{}: {}{}. Attributes: [{}].", cid, name, is_beast, attrs_str);
            if !sym.is_empty() {
                desc.push_str(&format!(" Engine Symbol: {}.", sym));
            }
            stmt.execute(params!["GSD2", "character", cid, name, attrs_str, sym, desc])?;
            count += 1;
        }
    }

    // 2. FOOD
    if let Some(obj) = gd.get("FOOD").and_then(|v| v.as_object()) {
        for (fid_str, fdata) in obj {
            let Ok(fid) = fid_str.parse::<i64>() else { continue };
            let name = fdata
                .get("name")
                .and_then(|v| v.as_str())
                .map(|s| s.to_string())
                .unwrap_or_else(|| format!("Food {}", fid));
            let attrs_str = fdata
                .get("attrs")
                .and_then(|v| v.as_array())
                .and_then(|a| a.first())
                .map(|v| format!("use_cnt: {}", val_str(v)))
                .unwrap_or_else(|| "use_cnt: 101".to_string());
            let sym = if fid > 0 && (fid as usize) <= di_fields.len() {
                format!("g2_data_h.{}", di_fields[(fid - 1) as usize])
            } else {
                String::new()
            };
            let mut desc = format!("Food Recipe Dish #{}: {}. {}.", fid, name, attrs_str);
            if !sym.is_empty() {
                desc.push_str(&format!(" Engine Symbol: {}.", sym));
            }
            stmt.execute(params!["GSD2", "food", fid, name, attrs_str, sym, desc])?;
            count += 1;
        }
    }

    // 3. ITEMS
    if let Some(obj) = gd.get("ITEMS").and_then(|v| v.as_object()) {
        for (iid_str, idata) in obj {
            let Ok(iid) = iid_str.parse::<i64>() else { continue };
            let name = idata
                .get("name")
                .and_then(|v| v.as_str())
                .map(|s| s.to_string())
                .unwrap_or_else(|| format!("Item {}", iid));
            let attrs_str = idata
                .get("attrs")
                .and_then(|v| v.as_array())
                .and_then(|a| a.first())
                .map(|v| format!("use_cnt: {}", val_str(v)))
                .unwrap_or_else(|| "use_cnt: 0".to_string());
            let desc = format!("Item #{}: {}. {}.", iid, name, attrs_str);
            stmt.execute(params!["GSD2", "item", iid, name, attrs_str, "", desc])?;
            count += 1;
        }
    }

    // 4. RUNES
    if let Some(obj) = gd.get("RUNES").and_then(|v| v.as_object()) {
        for (rid_str, rdata) in obj {
            let Ok(rid) = rid_str.parse::<i64>() else { continue };
            let name = rdata
                .get("name")
                .and_then(|v| v.as_str())
                .map(|s| s.to_string())
                .unwrap_or_else(|| format!("Rune {}", rid));
            let attrs: Vec<String> = rdata
                .get("attrs")
                .and_then(|v| v.as_array())
                .map(|a| a.iter().map(val_str).collect())
                .unwrap_or_default();
            let attrs_str = attrs.join(", ");
            let desc = format!("Rune Orb #{}: {}. Slots/Attrs: [{}].", rid, name, attrs_str);
            stmt.execute(params!["GSD2", "rune", rid, name, attrs_str, "", desc])?;
            count += 1;
        }
    }

    // 5. HELMET & 6. ARMOR
    for (key, category, label) in [("HELMET", "helmet", "Helmet"), ("ARMOR", "armor", "Armor")] {
        if let Some(obj) = gd.get(key).and_then(|v| v.as_object()) {
            for (eid_str, edata) in obj {
                let Ok(eid) = eid_str.parse::<i64>() else { continue };
                let name = edata
                    .get("name")
                    .and_then(|v| v.as_str())
                    .map(|s| s.to_string())
                    .unwrap_or_else(|| format!("{} {}", label, eid));
                let attrs: Vec<String> = edata
                    .get("attrs")
                    .and_then(|v| v.as_array())
                    .map(|a| a.iter().map(val_str).collect())
                    .unwrap_or_default();
                let attrs_str = if attrs.is_empty() {
                    "use_cnt: 16".to_string()
                } else {
                    format!("use_cnt: 16, type: {}", attrs.join(", "))
                };
                let desc = format!("{} #{}: {}. [{}].", label, eid, name, attrs_str);
                stmt.execute(params!["GSD2", category, eid, name, attrs_str, "", desc])?;
                count += 1;
            }
        }
    }

    // 7. SHIELD
    if let Some(obj) = gd.get("SHIELD").and_then(|v| v.as_object()) {
        for (sid_str, sname) in obj {
            let Ok(sid) = sid_str.parse::<i64>() else { continue };
            let name = val_str(sname);
            let attrs_str = "use_cnt: 16, type: S";
            let desc = format!("Shield #{}: {}. [{}].", sid, name, attrs_str);
            stmt.execute(params!["GSD2", "shield", sid, name, attrs_str, "", desc])?;
            count += 1;
        }
    }

    // 8. OTHER_EQUIP_GEAR
    if let Some(obj) = gd.get("OTHER_EQUIP_GEAR").and_then(|v| v.as_object()) {
        for (oid_str, oname) in obj {
            let Ok(oid) = oid_str.parse::<i64>() else { continue };
            let name = val_str(oname);
            let attrs_str = "use_cnt: 16";
            let desc = format!("Accessory/Gear #{}: {}. [{}].", oid, name, attrs_str);
            stmt.execute(params!["GSD2", "accessory", oid, name, attrs_str, "", desc])?;
            count += 1;
        }
    }

    // 9. FARMING
    if let Some(obj) = gd.get("FARMING").and_then(|v| v.as_object()) {
        for (fid_str, fname) in obj {
            let Ok(fid) = fid_str.parse::<i64>() else { continue };
            let name = val_str(fname);
            let attrs_str = "use_cnt: 48";
            let desc = format!("Farm Seed/Animal #{}: {}. [{}].", fid, name, attrs_str);
            stmt.execute(params!["GSD2", "farming", fid, name, attrs_str, "", desc])?;
            count += 1;
        }
    }

    // 10. TRADE
    if let Some(obj) = gd.get("TRADE").and_then(|v| v.as_object()) {
        for (tid_str, tname) in obj {
            let Ok(tid) = tid_str.parse::<i64>() else { continue };
            let name = val_str(tname);
            let attrs_str = "use_cnt: 64";
            let sym = if tid > 0 && (tid as usize) <= tr_fields.len() {
                format!("g2_data_h.{}", tr_fields[(tid - 1) as usize])
            } else {
                String::new()
            };
            let mut desc = format!("Trade Good #{}: {}. [{}].", tid, name, attrs_str);
            if !sym.is_empty() {
                desc.push_str(&format!(" Engine Symbol: {}.", sym));
            }
            stmt.execute(params!["GSD2", "trade", tid, name, attrs_str, sym, desc])?;
            count += 1;
        }
    }

    // 11. BASE_ITEM
    if let Some(obj) = gd.get("BASE_ITEM").and_then(|v| v.as_object()) {
        for (bid_str, bname) in obj {
            let Ok(bid) = bid_str.parse::<i64>() else { continue };
            let name = val_str(bname);
            let attrs_str = "use_cnt: 80";
            let sym = if bid > 0 && (bid as usize) <= it_fields.len() {
                format!("g2_data_h.{}", it_fields[(bid - 1) as usize])
            } else {
                String::new()
            };
            let mut desc = format!("Castle Item #{}: {}. [{}].", bid, name, attrs_str);
            if !sym.is_empty() {
                desc.push_str(&format!(" Engine Symbol: {}.", sym));
            }
            stmt.execute(params!["GSD2", "base_item", bid, name, attrs_str, sym, desc])?;
            count += 1;
        }
    }

    drop(stmt);
    tx.commit()?;
    println!(
        "Indexed {} game entities in {:.2}s",
        count,
        t0.elapsed().as_secs_f64()
    );
    Ok(count)
}

fn index_il2cpp_meta(conn: &mut Connection, dump_dir: &Path) -> Result<()> {
    let script_path = dump_dir.join("script.json");
    if script_path.is_file() {
        let t0 = Instant::now();
        let file = File::open(&script_path)?;
        let reader = BufReader::with_capacity(1 << 20, file);
        let parsed: ScriptJson = serde_json::from_reader(reader)
            .with_context(|| format!("Failed parsing {}", script_path.display()))?;
        let tx = conn.transaction()?;
        let mut stmt = tx.prepare_cached(
            "INSERT INTO il2cpp_methods (rva, va, name, signature) VALUES (?1, ?2, ?3, ?4)",
        )?;
        for m in &parsed.script_method {
            let va = config::DEFAULT_IMAGE_BASE + m.address;
            stmt.execute(params![
                m.address as i64,
                va as i64,
                m.name,
                m.signature
            ])?;
        }
        drop(stmt);
        tx.commit()?;
        println!(
            "Indexed {} IL2CPP methods from script.json in {:.2}s",
            parsed.script_method.len(),
            t0.elapsed().as_secs_f64()
        );
    }

    let str_path = dump_dir.join("stringliteral.json");
    if str_path.is_file() {
        let t0 = Instant::now();
        let file = File::open(&str_path)?;
        let reader = BufReader::with_capacity(1 << 18, file);
        let parsed: Vec<StringLiteralEntry> = serde_json::from_reader(reader)
            .with_context(|| format!("Failed parsing {}", str_path.display()))?;
        let tx = conn.transaction()?;
        let mut stmt = tx.prepare_cached(
            "INSERT INTO string_literals (address, address_int, value) VALUES (?1, ?2, ?3)",
        )?;
        for s in &parsed {
            let addr_int = config::parse_hex_or_dec(&s.address).unwrap_or(0) as i64;
            stmt.execute(params![s.address, addr_int, s.value])?;
        }
        drop(stmt);
        tx.commit()?;
        println!(
            "Indexed {} string literals from stringliteral.json in {:.2}s",
            parsed.len(),
            t0.elapsed().as_secs_f64()
        );
    }

    Ok(())
}

fn create_indexes_and_fts(conn: &Connection) -> Result<()> {
    let t0 = Instant::now();
    println!("Creating B-Tree indexes...");
    conn.execute_batch(
        "
        CREATE INDEX idx_types_name ON types(name COLLATE NOCASE);
        CREATE INDEX idx_types_fullname ON types(full_name COLLATE NOCASE);
        CREATE INDEX idx_types_game ON types(game);

        CREATE INDEX idx_members_name ON members(name COLLATE NOCASE);
        CREATE INDEX idx_members_type ON members(type_name COLLATE NOCASE);
        CREATE INDEX idx_members_type_member ON members(type_name COLLATE NOCASE, name COLLATE NOCASE);
        CREATE INDEX idx_members_game ON members(game);

        CREATE INDEX idx_native_addr ON native_symbols(address COLLATE NOCASE);
        CREATE INDEX idx_native_addr_int ON native_symbols(address_int);
        CREATE INDEX idx_native_name ON native_symbols(member_name COLLATE NOCASE);
        CREATE INDEX idx_native_type ON native_symbols(type_name COLLATE NOCASE);
        CREATE INDEX idx_native_sym ON native_symbols(full_symbol COLLATE NOCASE);

        CREATE INDEX idx_maps_map_id ON maps(map_id COLLATE NOCASE);
        CREATE INDEX idx_maps_name ON maps(name COLLATE NOCASE);
        CREATE INDEX idx_maps_game ON maps(game);
        CREATE INDEX idx_maps_region ON maps(region COLLATE NOCASE);

        CREATE INDEX idx_entities_name ON game_entities(name COLLATE NOCASE);
        CREATE INDEX idx_entities_cat_id ON game_entities(category, entity_id);
        CREATE INDEX idx_entities_symbol ON game_entities(internal_symbol COLLATE NOCASE);
        CREATE INDEX idx_entities_id ON game_entities(entity_id);
        CREATE INDEX idx_entities_game ON game_entities(game);

        CREATE INDEX idx_il2cpp_rva ON il2cpp_methods(rva);
        CREATE INDEX idx_il2cpp_va ON il2cpp_methods(va);
        CREATE INDEX idx_il2cpp_name ON il2cpp_methods(name COLLATE NOCASE);

        CREATE INDEX idx_strlit_addr_int ON string_literals(address_int);
        CREATE INDEX idx_strlit_val ON string_literals(value COLLATE NOCASE);

        CREATE VIRTUAL TABLE fts_symbols USING fts5(
            name,
            parent,
            kind,
            detail,
            game,
            target_id UNINDEXED,
            target_table UNINDEXED,
            tokenize = 'unicode61 remove_diacritics 0'
        );

        INSERT INTO fts_symbols(name, parent, kind, detail, game, target_id, target_table)
        SELECT name, namespace, kind, full_name, game, id, 'types' FROM types;

        INSERT INTO fts_symbols(name, parent, kind, detail, game, target_id, target_table)
        SELECT name, type_name, kind, coalesce(signature, name), game, id, 'members' FROM members;

        INSERT INTO fts_symbols(name, parent, kind, detail, game, target_id, target_table)
        SELECT coalesce(member_name, full_symbol), coalesce(type_name, ''), 'native', address, 'GSD2', id, 'native_symbols'
        FROM native_symbols;

        INSERT INTO fts_symbols(name, parent, kind, detail, game, target_id, target_table)
        SELECT map_id, name, 'map', description, game, id, 'maps' FROM maps;

        INSERT INTO fts_symbols(name, parent, kind, detail, game, target_id, target_table)
        SELECT name, category || ' #' || entity_id, 'entity', coalesce(attrs, '') || ' ' || coalesce(internal_symbol, '') || ' ' || coalesce(description, ''), game, id, 'game_entities'
        FROM game_entities;
        ",
    )?;
    println!(
        "Indexes and FTS5 created in {:.2}s",
        t0.elapsed().as_secs_f64()
    );
    Ok(())
}

pub fn run(args: IndexArgs) -> Result<()> {
    let total_t0 = Instant::now();
    let db_path = args.db.unwrap_or_else(config::default_symbols_db);
    let tools_dir = config::tools_dir();
    let suisource = config::default_suisource_dir();
    let dump_dir = config::default_dump_dir();

    println!("Initializing database at: {}", db_path.display());
    let mut conn = init_db(&db_path)?;

    println!("\n--- Indexing Native Symbols (symbols.txt) ---");
    index_native_symbols(&mut conn, &suisource)?;

    println!("\n--- Indexing Decompiled C# Sources ---");
    index_csharp_files(&mut conn, &suisource)?;

    println!("\n--- Indexing Maps & Areas (GSD1 & GSD2) ---");
    index_maps(&mut conn, &tools_dir, &suisource)?;

    println!("\n--- Indexing Game Entities ---");
    index_game_entities(&mut conn, &tools_dir, &suisource)?;

    if !args.skip_meta {
        println!("\n--- Indexing IL2CPP Metadata (script.json & stringliteral.json) ---");
        index_il2cpp_meta(&mut conn, &dump_dir)?;
    }

    println!("\n--- Creating Indexes and Full-Text Search Tables ---");
    create_indexes_and_fts(&conn)?;
    drop(conn);

    let size_mb = fs::metadata(&db_path)?.len() as f64 / (1024.0 * 1024.0);
    println!(
        "\n[SUCCESS] Symbol indexing complete in {:.2}s!",
        total_t0.elapsed().as_secs_f64()
    );
    println!("Database size: {:.2} MB", size_mb);
    Ok(())
}
