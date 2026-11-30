use crate::config;
use crate::symbol_db;
use anyhow::Result;
use clap::Args;
use rusqlite::{params, types::Value, Connection};
use serde::Serialize;
use std::path::PathBuf;
use std::time::Instant;

#[derive(Args)]
pub struct SymArgs {
    /// Symbol name, Type.Member, or hex address (e.g. EventInit, MACHICON.mstep, 0x1818bb190, Banner, vc18)
    pub query: String,

    /// Path to symbols.db
    #[arg(long)]
    pub db: Option<PathBuf>,

    /// Dump all members of the specified type
    #[arg(short = 'm', long = "members")]
    pub members: bool,

    /// Maximum number of results
    #[arg(short = 'n', long = "limit", default_value_t = 50)]
    pub limit: usize,

    /// Scope search to GSD1 only
    #[arg(long)]
    pub gsd1: bool,

    /// Scope search to GSD2 only
    #[arg(long)]
    pub gsd2: bool,

    /// Scope search to GSDShare only
    #[arg(long)]
    pub share: bool,

    /// Scope search to ShareUI only
    #[arg(long)]
    pub shareui: bool,

    /// Search types only
    #[arg(long)]
    pub types: bool,

    /// Search methods only
    #[arg(long)]
    pub methods: bool,

    /// Search fields only
    #[arg(long)]
    pub fields: bool,

    /// Search properties only
    #[arg(long)]
    pub props: bool,

    /// Search native IL2CPP symbols only
    #[arg(long)]
    pub native: bool,

    /// Search maps and world areas only
    #[arg(long)]
    pub maps: bool,

    /// Search game entities (characters, food, items, runes, gear) only
    #[arg(long)]
    pub entities: bool,

    /// One-line brief output
    #[arg(long)]
    pub brief: bool,

    /// Output results in JSON format
    #[arg(long)]
    pub json: bool,
}

#[derive(Serialize)]
struct CsMatch {
    game: String,
    signature: Option<String>,
    location: String,
}

#[derive(Serialize)]
struct AddrResult {
    source: &'static str,
    address: String,
    type_name: Option<String>,
    member_name: Option<String>,
    symbol: String,
    cs_match: Option<CsMatch>,
}

#[derive(Serialize)]
struct TypeHit {
    game: String,
    namespace: Option<String>,
    name: String,
    full_name: String,
    kind: String,
    token: Option<String>,
    location: String,
}

#[derive(Serialize)]
struct MemberHit {
    game: String,
    type_name: String,
    name: String,
    kind: String,
    signature: Option<String>,
    address: Option<String>,
    location: String,
}

#[derive(Serialize)]
struct NativeHit {
    address: String,
    type_name: Option<String>,
    member_name: Option<String>,
    symbol: String,
}

#[derive(Serialize)]
struct MapHit {
    game: String,
    map_id: String,
    name: String,
    region: String,
    handler_class: String,
    handler_location: String,
    doc_path: String,
    description: String,
}

#[derive(Serialize)]
struct EntityHit {
    game: String,
    category: String,
    entity_id: i64,
    name: String,
    attrs: Option<String>,
    internal_symbol: Option<String>,
    description: Option<String>,
}

#[derive(Serialize, Default)]
struct SearchResults {
    types: Vec<TypeHit>,
    members: Vec<MemberHit>,
    native: Vec<NativeHit>,
    maps: Vec<MapHit>,
    entities: Vec<EntityHit>,
}

fn format_location(file_path: &str, line_number: i64) -> String {
    format!("file:///{}#L{}", file_path.replace('\\', "/"), line_number)
}

fn is_hex_address(q: &str) -> Option<(u64, String)> {
    let clean = q.trim().to_ascii_lowercase();
    if let Some(rest) = clean.strip_prefix("0x") {
        if !rest.is_empty() && rest.chars().all(|c| c.is_ascii_hexdigit()) {
            if let Ok(v) = u64::from_str_radix(rest, 16) {
                return Some((v, clean));
            }
        }
    } else if clean.len() >= 6 && clean.chars().all(|c| c.is_ascii_hexdigit()) {
        if let Ok(v) = u64::from_str_radix(&clean, 16) {
            return Some((v, format!("0x{}", clean)));
        }
    }
    None
}

fn query_by_address(conn: &Connection, addr_int: u64, hex_val: &str, limit: usize) -> Result<Vec<AddrResult>> {
    let mut stmt = conn.prepare(
        "SELECT address, type_name, member_name, full_symbol
         FROM native_symbols
         WHERE address_int = ?1 OR address = ?2 COLLATE NOCASE
         LIMIT ?3",
    )?;
    let mut rows = stmt.query(params![addr_int as i64, hex_val, limit as i64])?;
    let mut results = Vec::new();
    while let Some(row) = rows.next()? {
        let address: String = row.get(0)?;
        let type_name: Option<String> = row.get(1)?;
        let member_name: Option<String> = row.get(2)?;
        let symbol: String = row.get(3)?;

        let cs_match = if let (Some(tn), Some(mn)) = (type_name.as_deref(), member_name.as_deref()) {
            let mname = if mn == ".ctor" || mn == ".cctor" { tn } else { mn };
            conn.query_row(
                "SELECT game, signature, file_path, line_number
                 FROM members
                 WHERE type_name = ?1 COLLATE NOCASE AND name = ?2 COLLATE NOCASE
                 LIMIT 1",
                params![tn, mname],
                |r| {
                    let game: String = r.get(0)?;
                    let signature: Option<String> = r.get(1)?;
                    let file_path: String = r.get(2)?;
                    let line_number: i64 = r.get(3)?;
                    Ok(CsMatch {
                        game,
                        signature,
                        location: format_location(&file_path, line_number),
                    })
                },
            )
            .ok()
        } else {
            None
        };

        results.push(AddrResult {
            source: "native",
            address,
            type_name,
            member_name,
            symbol,
            cs_match,
        });
    }
    Ok(results)
}

fn query_type_members(
    conn: &Connection,
    type_name: &str,
    kind_filter: Option<&str>,
    game_filter: Option<&str>,
    limit: usize,
) -> Result<Vec<MemberHit>> {
    let mut sql = String::from(
        "SELECT m.game, m.type_name, m.name, m.kind, m.signature, m.file_path, m.line_number, n.address
         FROM members m
         LEFT JOIN native_symbols n ON n.type_name = m.type_name COLLATE NOCASE AND n.member_name = m.name COLLATE NOCASE
         WHERE m.type_name = ? COLLATE NOCASE",
    );
    let mut p: Vec<Value> = vec![Value::from(type_name.to_string())];
    if let Some(k) = kind_filter {
        sql.push_str(" AND m.kind = ?");
        p.push(Value::from(k.to_string()));
    }
    if let Some(g) = game_filter {
        sql.push_str(" AND m.game = ?");
        p.push(Value::from(g.to_string()));
    }
    sql.push_str(" ORDER BY m.kind, m.line_number LIMIT ?");
    p.push(Value::from(limit as i64));

    let mut stmt = conn.prepare(&sql)?;
    let mut rows = stmt.query(rusqlite::params_from_iter(p.iter()))?;
    let mut out = Vec::new();
    while let Some(r) = rows.next()? {
        let file_path: String = r.get(5)?;
        let line_number: i64 = r.get(6)?;
        out.push(MemberHit {
            game: r.get(0)?,
            type_name: r.get(1)?,
            name: r.get(2)?,
            kind: r.get(3)?,
            signature: r.get(4)?,
            address: r.get(7)?,
            location: format_location(&file_path, line_number),
        });
    }
    Ok(out)
}

fn query_symbols(
    conn: &Connection,
    query: &str,
    game_filter: Option<&str>,
    kind_filter: Option<&str>,
    limit: usize,
) -> Result<SearchResults> {
    let mut res = SearchResults::default();

    if let Some((t_name, m_name)) = query.split_once('.') {
        let mut sql = String::from(
            "SELECT m.game, m.type_name, m.name, m.kind, m.signature, m.file_path, m.line_number, n.address
             FROM members m
             LEFT JOIN native_symbols n ON n.type_name = m.type_name COLLATE NOCASE AND n.member_name = m.name COLLATE NOCASE
             WHERE m.type_name = ? COLLATE NOCASE AND m.name LIKE ?",
        );
        let mut p: Vec<Value> = vec![
            Value::from(t_name.to_string()),
            Value::from(format!("%{}%", m_name)),
        ];
        if let Some(g) = game_filter {
            sql.push_str(" AND m.game = ?");
            p.push(Value::from(g.to_string()));
        }
        sql.push_str(" LIMIT ?");
        p.push(Value::from(limit as i64));

        let mut stmt = conn.prepare(&sql)?;
        let mut rows = stmt.query(rusqlite::params_from_iter(p.iter()))?;
        while let Some(r) = rows.next()? {
            let file_path: String = r.get(5)?;
            let line_number: i64 = r.get(6)?;
            res.members.push(MemberHit {
                game: r.get(0)?,
                type_name: r.get(1)?,
                name: r.get(2)?,
                kind: r.get(3)?,
                signature: r.get(4)?,
                address: r.get(7)?,
                location: format_location(&file_path, line_number),
            });
        }
        return Ok(res);
    }

    // Types
    if kind_filter.is_none() || matches!(kind_filter, Some("class" | "struct" | "interface" | "enum" | "type")) {
        let mut sql = String::from(
            "SELECT game, namespace, name, full_name, kind, file_path, line_number, token
             FROM types
             WHERE (name = ? COLLATE NOCASE OR name LIKE ?)",
        );
        let mut p: Vec<Value> = vec![
            Value::from(query.to_string()),
            Value::from(format!("{}%", query)),
        ];
        if let Some(g) = game_filter {
            sql.push_str(" AND game = ?");
            p.push(Value::from(g.to_string()));
        }
        sql.push_str(" ORDER BY CASE WHEN name = ? COLLATE NOCASE THEN 0 ELSE 1 END, name LIMIT ?");
        p.push(Value::from(query.to_string()));
        p.push(Value::from(limit as i64));

        let mut stmt = conn.prepare(&sql)?;
        let mut rows = stmt.query(rusqlite::params_from_iter(p.iter()))?;
        while let Some(r) = rows.next()? {
            let file_path: String = r.get(5)?;
            let line_number: i64 = r.get(6)?;
            res.types.push(TypeHit {
                game: r.get(0)?,
                namespace: r.get(1)?,
                name: r.get(2)?,
                full_name: r.get(3)?,
                kind: r.get(4)?,
                token: r.get(7)?,
                location: format_location(&file_path, line_number),
            });
        }
    }

    // Members
    if kind_filter.is_none() || matches!(kind_filter, Some("method" | "property" | "field")) {
        let mut sql = String::from(
            "SELECT m.game, m.type_name, m.name, m.kind, m.signature, m.file_path, m.line_number, n.address
             FROM members m
             LEFT JOIN native_symbols n ON n.type_name = m.type_name COLLATE NOCASE AND n.member_name = m.name COLLATE NOCASE
             WHERE (m.name = ? COLLATE NOCASE OR m.name LIKE ?)",
        );
        let mut p: Vec<Value> = vec![
            Value::from(query.to_string()),
            Value::from(format!("{}%", query)),
        ];
        if let Some(k) = kind_filter {
            sql.push_str(" AND m.kind = ?");
            p.push(Value::from(k.to_string()));
        }
        if let Some(g) = game_filter {
            sql.push_str(" AND m.game = ?");
            p.push(Value::from(g.to_string()));
        }
        sql.push_str(" ORDER BY CASE WHEN m.name = ? COLLATE NOCASE THEN 0 ELSE 1 END, m.name LIMIT ?");
        p.push(Value::from(query.to_string()));
        p.push(Value::from(limit as i64));

        let mut stmt = conn.prepare(&sql)?;
        let mut rows = stmt.query(rusqlite::params_from_iter(p.iter()))?;
        while let Some(r) = rows.next()? {
            let file_path: String = r.get(5)?;
            let line_number: i64 = r.get(6)?;
            res.members.push(MemberHit {
                game: r.get(0)?,
                type_name: r.get(1)?,
                name: r.get(2)?,
                kind: r.get(3)?,
                signature: r.get(4)?,
                address: r.get(7)?,
                location: format_location(&file_path, line_number),
            });
        }
    }

    // Native Symbols
    if (game_filter.is_none() || game_filter == Some("GSD2"))
        && (kind_filter.is_none() || kind_filter == Some("native"))
    {
        let mut stmt = conn.prepare(
            "SELECT address, type_name, member_name, full_symbol
             FROM native_symbols
             WHERE member_name = ?1 COLLATE NOCASE
                OR member_name LIKE ?2
                OR full_symbol LIKE ?3
             ORDER BY CASE WHEN member_name = ?1 COLLATE NOCASE THEN 0 ELSE 1 END
             LIMIT ?4",
        )?;
        let p_prefix = format!("{}%", query);
        let p_any = format!("%{}%", query);
        let mut rows = stmt.query(params![query, p_prefix, p_any, limit as i64])?;
        while let Some(r) = rows.next()? {
            res.native.push(NativeHit {
                address: r.get(0)?,
                type_name: r.get(1)?,
                member_name: r.get(2)?,
                symbol: r.get(3)?,
            });
        }
    }

    // Maps
    if kind_filter.is_none() || kind_filter == Some("map") {
        let like_q = format!("%{}%", query);
        let mut sql = String::from(
            "SELECT game, map_id, name, region, handler_class, handler_location, doc_path, description
             FROM maps
             WHERE (map_id LIKE ? OR name LIKE ? OR region LIKE ? OR description LIKE ?)",
        );
        let mut p: Vec<Value> = vec![
            Value::from(like_q.clone()),
            Value::from(like_q.clone()),
            Value::from(like_q.clone()),
            Value::from(like_q),
        ];
        if let Some(g) = game_filter {
            sql.push_str(" AND game = ?");
            p.push(Value::from(g.to_string()));
        }
        sql.push_str(" ORDER BY CASE WHEN map_id = ? COLLATE NOCASE THEN 0 WHEN name LIKE ? THEN 1 ELSE 2 END LIMIT ?");
        p.push(Value::from(query.to_string()));
        p.push(Value::from(format!("{}%", query)));
        p.push(Value::from(limit as i64));

        let mut stmt = conn.prepare(&sql)?;
        let mut rows = stmt.query(rusqlite::params_from_iter(p.iter()))?;
        while let Some(r) = rows.next()? {
            res.maps.push(MapHit {
                game: r.get(0)?,
                map_id: r.get(1)?,
                name: r.get(2)?,
                region: r.get(3)?,
                handler_class: r.get(4)?,
                handler_location: r.get(5)?,
                doc_path: r.get(6)?,
                description: r.get(7)?,
            });
        }
    }

    // Game Entities
    if kind_filter.is_none()
        || matches!(
            kind_filter,
            Some("entity" | "entities" | "item" | "food" | "char" | "character" | "rune")
        )
    {
        let like_q = format!("%{}%", query);
        let mut sql = String::from(
            "SELECT game, category, entity_id, name, attrs, internal_symbol, description
             FROM game_entities
             WHERE (name LIKE ? OR internal_symbol LIKE ?",
        );
        let mut p: Vec<Value> = vec![Value::from(like_q.clone()), Value::from(like_q)];
        let num_id = query.parse::<i64>().ok();
        if let Some(n) = num_id {
            sql.push_str(" OR entity_id = ?");
            p.push(Value::from(n));
        }
        sql.push(')');
        if let Some(g) = game_filter {
            sql.push_str(" AND game = ?");
            p.push(Value::from(g.to_string()));
        }
        sql.push_str(" ORDER BY CASE WHEN name = ? COLLATE NOCASE THEN 0 WHEN entity_id = ? THEN 1 WHEN name LIKE ? THEN 2 ELSE 3 END LIMIT ?");
        p.push(Value::from(query.to_string()));
        p.push(Value::from(num_id.unwrap_or(-1)));
        p.push(Value::from(format!("{}%", query)));
        p.push(Value::from(limit as i64));

        let mut stmt = conn.prepare(&sql)?;
        let mut rows = stmt.query(rusqlite::params_from_iter(p.iter()))?;
        while let Some(r) = rows.next()? {
            res.entities.push(EntityHit {
                game: r.get(0)?,
                category: r.get(1)?,
                entity_id: r.get(2)?,
                name: r.get(3)?,
                attrs: r.get(4)?,
                internal_symbol: r.get(5)?,
                description: r.get(6)?,
            });
        }
    }

    Ok(res)
}

fn print_table(results: &SearchResults, query: &str, elapsed_ms: f64, brief: bool) {
    let total = results.types.len()
        + results.members.len()
        + results.native.len()
        + results.maps.len()
        + results.entities.len();
    println!(
        "\n[Search: '{}'] Found {} result(s) in {:.1}ms\n{}",
        query,
        total,
        elapsed_ms,
        "=".repeat(80)
    );

    if !results.types.is_empty() {
        println!("\n--- TYPES ({}) ---", results.types.len());
        for t in &results.types {
            let token_str = t
                .token
                .as_deref()
                .map(|tk| format!(" [Token: {}]", tk))
                .unwrap_or_default();
            if brief {
                println!("[{}] {} {}{} -> {}", t.game, t.kind, t.full_name, token_str, t.location);
            } else {
                println!("[{}] {} {}{}", t.game, t.kind, t.full_name, token_str);
                println!("  Location: {}", t.location);
            }
        }
    }

    if !results.members.is_empty() {
        println!("\n--- MEMBERS ({}) ---", results.members.len());
        for m in &results.members {
            let addr_str = m
                .address
                .as_deref()
                .map(|a| format!(" [Native: {}]", a))
                .unwrap_or_default();
            if brief {
                println!(
                    "[{}] {}.{} ({}){} -> {}",
                    m.game, m.type_name, m.name, m.kind, addr_str, m.location
                );
            } else {
                let sig = m.signature.as_deref().unwrap_or(&m.name);
                println!("[{}] {}{}", m.game, sig, addr_str);
                println!("  Type: {} | Kind: {}", m.type_name, m.kind);
                println!("  Location: {}", m.location);
            }
        }
    }

    if !results.native.is_empty() {
        println!("\n--- NATIVE / IL2CPP SYMBOLS ({}) ---", results.native.len());
        for n in &results.native {
            if brief {
                println!("{} -> {}", n.address, n.symbol);
            } else {
                println!("{}  {}", n.address, n.symbol);
            }
        }
    }

    if !results.maps.is_empty() {
        println!("\n--- MAPS & WORLD ENVIRONMENTS ({}) ---", results.maps.len());
        for mp in &results.maps {
            if brief {
                println!(
                    "[{}] {:8} - {} ({}) -> {}",
                    mp.game, mp.map_id, mp.name, mp.region, mp.doc_path
                );
            } else {
                println!("[{}] {} - {} [Region: {}]", mp.game, mp.map_id, mp.name, mp.region);
                println!("  Handler: {} ({})", mp.handler_class, mp.handler_location);
                println!("  Doc: {}", mp.doc_path);
                println!("  Details: {}", mp.description);
            }
        }
    }

    if !results.entities.is_empty() {
        println!("\n--- GAME ENTITIES ({}) ---", results.entities.len());
        for e in &results.entities {
            let attrs_str = e
                .attrs
                .as_deref()
                .filter(|s| !s.is_empty())
                .map(|a| format!(" [{}]", a))
                .unwrap_or_default();
            let sym_str = e
                .internal_symbol
                .as_deref()
                .filter(|s| !s.is_empty())
                .map(|s| format!(" [Symbol: {}]", s))
                .unwrap_or_default();
            let cat_upper = e.category.to_ascii_uppercase();
            if brief {
                println!(
                    "[{}] {} #{:3}: {}{}{}",
                    e.game, cat_upper, e.entity_id, e.name, attrs_str, sym_str
                );
            } else {
                println!("[{}] {} #{}: {}{}", e.game, cat_upper, e.entity_id, e.name, attrs_str);
                if let Some(sym) = e.internal_symbol.as_deref().filter(|s| !s.is_empty()) {
                    println!("  Engine Symbol: {}", sym);
                }
                if let Some(desc) = e.description.as_deref() {
                    println!("  Details: {}", desc);
                }
            }
        }
    }
}

pub fn run(args: SymArgs) -> Result<()> {
    let db_path = args.db.unwrap_or_else(config::default_symbols_db);
    let Some(conn) = symbol_db::open_readonly(&db_path)? else {
        eprintln!("Error: Symbol database not found at {}", db_path.display());
        eprintln!("Please run `suikotool index` first to generate the index.");
        std::process::exit(1);
    };

    let game_filter = if args.gsd1 {
        Some("GSD1")
    } else if args.gsd2 {
        Some("GSD2")
    } else if args.share {
        Some("GSDShare")
    } else if args.shareui {
        Some("ShareUI")
    } else {
        None
    };

    let kind_filter = if args.types {
        Some("type")
    } else if args.methods {
        Some("method")
    } else if args.fields {
        Some("field")
    } else if args.props {
        Some("property")
    } else if args.native {
        Some("native")
    } else if args.maps {
        Some("map")
    } else if args.entities {
        Some("entity")
    } else {
        None
    };

    let t0 = Instant::now();

    if let Some((addr_int, hex_val)) = is_hex_address(&args.query) {
        let addr_res = query_by_address(&conn, addr_int, &hex_val, args.limit)?;
        let elapsed_ms = t0.elapsed().as_secs_f64() * 1000.0;
        if args.json {
            let payload = serde_json::json!({
                "query": args.query,
                "elapsed_ms": elapsed_ms,
                "results": addr_res,
            });
            println!("{}", serde_json::to_string_pretty(&payload)?);
        } else {
            println!(
                "\n[Address: {}] Found {} result(s) in {:.1}ms\n{}",
                args.query,
                addr_res.len(),
                elapsed_ms,
                "=".repeat(80)
            );
            for r in &addr_res {
                println!("Address: {} -> {}", r.address, r.symbol);
                if let Some(cs) = &r.cs_match {
                    println!(
                        "  C# Match: [{}] {}",
                        cs.game,
                        cs.signature.as_deref().unwrap_or("")
                    );
                    println!("  Location: {}", cs.location);
                }
            }
        }
        return Ok(());
    }

    if args.members {
        let members_res =
            query_type_members(&conn, &args.query, kind_filter, game_filter, args.limit)?;
        let elapsed_ms = t0.elapsed().as_secs_f64() * 1000.0;
        if args.json {
            let payload = serde_json::json!({
                "type": args.query,
                "elapsed_ms": elapsed_ms,
                "members": members_res,
            });
            println!("{}", serde_json::to_string_pretty(&payload)?);
        } else {
            println!(
                "\n[Type Members: {}] Found {} member(s) in {:.1}ms\n{}",
                args.query,
                members_res.len(),
                elapsed_ms,
                "=".repeat(80)
            );
            for m in &members_res {
                let addr_str = m
                    .address
                    .as_deref()
                    .map(|a| format!(" [Native: {}]", a))
                    .unwrap_or_default();
                if args.brief {
                    println!(
                        "[{}] {:8} {}{} -> {}",
                        m.game, m.kind, m.name, addr_str, m.location
                    );
                } else {
                    println!(
                        "[{}] {}{}",
                        m.game,
                        m.signature.as_deref().unwrap_or(&m.name),
                        addr_str
                    );
                    println!("  Location: {}", m.location);
                }
            }
        }
        return Ok(());
    }

    let search_res = query_symbols(&conn, &args.query, game_filter, kind_filter, args.limit)?;
    let elapsed_ms = t0.elapsed().as_secs_f64() * 1000.0;
    if args.json {
        let payload = serde_json::json!({
            "query": args.query,
            "elapsed_ms": elapsed_ms,
            "types": search_res.types,
            "members": search_res.members,
            "native": search_res.native,
            "maps": search_res.maps,
            "entities": search_res.entities,
        });
        println!("{}", serde_json::to_string_pretty(&payload)?);
    } else {
        print_table(&search_res, &args.query, elapsed_ms, args.brief);
    }
    Ok(())
}
