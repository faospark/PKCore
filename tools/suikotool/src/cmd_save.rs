use crate::config;
use anyhow::Result;
use chrono::{DateTime, Local};
use clap::{Args, ValueEnum};
use serde_json::Value;
use std::collections::BTreeSet;
use std::fs;
use std::path::{Path, PathBuf};
use std::time::SystemTime;

#[derive(Copy, Clone, ValueEnum)]
pub enum GameEdition {
    S1,
    S2,
}

impl GameEdition {
    fn as_sub(&self) -> &'static str {
        match self {
            GameEdition::S1 => "gsd1",
            GameEdition::S2 => "gsd2",
        }
    }
    fn label(&self) -> &'static str {
        match self {
            GameEdition::S1 => "S1",
            GameEdition::S2 => "S2",
        }
    }
}

#[derive(Args)]
pub struct SaveArgs {
    /// Game edition (s1 or s2)
    #[arg(long, value_enum, default_value_t = GameEdition::S2)]
    pub game: GameEdition,

    /// Save file path, filename, or slot number (e.g. 155)
    #[arg(long)]
    pub save: Option<String>,

    /// List recent decrypted saves
    #[arg(long)]
    pub list: bool,

    /// Specific flag byte indices to inspect
    #[arg(long, num_args = 1..)]
    pub flags: Option<Vec<usize>>,

    /// List all non-zero flags
    #[arg(long)]
    pub active_flags: bool,

    /// Compare two save files
    #[arg(long, num_args = 2, value_names = ["SAVE1", "SAVE2"])]
    pub diff: Option<Vec<String>>,

    /// Print save file summary
    #[arg(long)]
    pub summary: bool,
}

fn get_save_dir(game: GameEdition) -> PathBuf {
    PathBuf::from(config::DEFAULT_DECRYPTED_SAVES).join(game.as_sub())
}

fn collect_save_files(sdir: &Path) -> Vec<(PathBuf, SystemTime, u64)> {
    let Ok(entries) = fs::read_dir(sdir) else {
        return Vec::new();
    };
    let mut files: Vec<(PathBuf, SystemTime, u64)> = entries
        .filter_map(|e| e.ok())
        .map(|e| e.path())
        .filter(|p| {
            p.is_file()
                && p.extension()
                    .and_then(|s| s.to_str())
                    .map(|s| s.eq_ignore_ascii_case("json"))
                    .unwrap_or(false)
        })
        .filter_map(|p| {
            let meta = fs::metadata(&p).ok()?;
            let mtime = meta.modified().unwrap_or(SystemTime::UNIX_EPOCH);
            Some((p, mtime, meta.len()))
        })
        .collect();
    files.sort_by(|a, b| b.1.cmp(&a.1));
    files
}

fn resolve_save_file(specifier: Option<&str>, game: GameEdition) -> Option<PathBuf> {
    let sdir = get_save_dir(game);
    let Some(spec) = specifier else {
        return collect_save_files(&sdir).into_iter().next().map(|x| x.0);
    };

    let direct = PathBuf::from(spec);
    if direct.is_file() {
        return Some(direct);
    }

    if spec.chars().all(|c| c.is_ascii_digit()) {
        let target = sdir.join(format!("Data{}.json", spec));
        if target.is_file() {
            return Some(target);
        }
    }

    let target = sdir.join(spec);
    if target.is_file() {
        return Some(target);
    }
    if !spec.to_ascii_lowercase().ends_with(".json") {
        let with_ext = sdir.join(format!("{}.json", spec));
        if with_ext.is_file() {
            return Some(with_ext);
        }
    }
    None
}

fn load_save(path: &Path) -> Option<Value> {
    let raw = match fs::read_to_string(path) {
        Ok(s) => s,
        Err(e) => {
            println!("Error loading '{}': {}", path.display(), e);
            return None;
        }
    };
    let clean = raw.trim_start_matches('\u{feff}');
    match serde_json::from_str::<Value>(clean) {
        Ok(v) => Some(v),
        Err(e) => {
            println!("Error loading '{}': {}", path.display(), e);
            None
        }
    }
}

fn list_saves(game: GameEdition, count: usize) {
    let sdir = get_save_dir(game);
    if !sdir.is_dir() {
        println!("Save directory not found: {}", sdir.display());
        return;
    }
    let files = collect_save_files(&sdir);
    println!(
        "\nRecent {} Decrypted Saves in {}:",
        game.label(),
        sdir.display()
    );
    for (p, mtime, len) in files.into_iter().take(count) {
        let dt: DateTime<Local> = DateTime::from(mtime);
        let time_str = dt.format("%Y-%m-%d %H:%M:%S");
        let size_kb = (len as f64) / 1024.0;
        let name = p
            .file_name()
            .map(|s| s.to_string_lossy().into_owned())
            .unwrap_or_default();
        println!("  {:18} | {:6.1} KB | Modified: {}", name, size_kb, time_str);
    }
}

fn val_display(v: &Value) -> String {
    match v {
        Value::String(s) => s.clone(),
        Value::Null => "None".to_string(),
        other => other.to_string(),
    }
}

fn dump_summary(filepath: &Path, data: &Value) {
    let fname = filepath
        .file_name()
        .map(|s| s.to_string_lossy().into_owned())
        .unwrap_or_default();
    println!("\n=======================================================");
    println!("Save: {}", fname);
    if let Some(gd) = data.get("game_data").and_then(|v| v.as_object()) {
        let hero = gd
            .get("bozu_name")
            .map(val_display)
            .unwrap_or_else(|| "Unknown".to_string());
        let castle = gd
            .get("base_name")
            .map(val_display)
            .unwrap_or_else(|| "Unknown".to_string());
        let base_lv = gd
            .get("base_lv")
            .map(val_display)
            .unwrap_or_else(|| "N/A".to_string());
        let hon_time = gd
            .get("hon_time")
            .map(val_display)
            .unwrap_or_else(|| "N/A".to_string());
        println!("  Hero Name   : {}", hero);
        println!("  Castle Name : {} (Level: {})", castle, base_lv);
        println!("  Play Time   : {} frames", hon_time);
        if let Some(potch) = gd.get("potch").or_else(|| gd.get("money")) {
            println!("  Potch       : {}", val_display(potch));
        }
    }
    let ef_len = data
        .get("event_flag")
        .and_then(|v| v.as_array())
        .map(|a| a.len())
        .unwrap_or(0);
    let cf_len = data
        .get("chara_flag")
        .and_then(|v| v.as_array())
        .map(|a| a.len())
        .unwrap_or(0);
    println!(
        "  Flags Array : event_flag len={}, chara_flag len={}",
        ef_len, cf_len
    );
    println!("=======================================================");
}

fn extract_u8_flags(data: &Value) -> Vec<u8> {
    data.get("event_flag")
        .and_then(|v| v.as_array())
        .map(|arr| {
            arr.iter()
                .map(|v| v.as_i64().unwrap_or(0) as u8)
                .collect()
        })
        .unwrap_or_default()
}

fn inspect_flags(data: &Value, flag_indices: &[usize]) {
    let ef = extract_u8_flags(data);
    if ef.is_empty() {
        println!("No event_flag array found in save.");
        return;
    }
    println!("\nEvent Flag Inspection:");
    for &idx in flag_indices {
        if idx < ef.len() {
            let val = ef[idx];
            println!(
                "  Flag [{:3}]: Val = {:3} (0x{:02X}) | Bits: [{:08b}]",
                idx, val, val, val
            );
        } else {
            println!("  Flag [{:3}]: Out of bounds (len={})", idx, ef.len());
        }
    }
}

fn inspect_active_flags(data: &Value, limit: usize) {
    let ef = extract_u8_flags(data);
    println!("\nActive (Non-Zero) Event Flags ({} total flags):", ef.len());
    let active: Vec<(usize, u8)> = ef
        .iter()
        .copied()
        .enumerate()
        .filter(|&(_, v)| v != 0)
        .collect();
    for &(idx, val) in active.iter().take(limit) {
        println!("  Flag [{:3}]: {:3} (0x{:02X}) [{:08b}]", idx, val, val, val);
    }
    println!("Total non-zero flags: {}", active.len());
}

fn diff_saves(p1: &Path, p2: &Path) {
    let Some(s1) = load_save(p1) else { return };
    let Some(s2) = load_save(p2) else { return };

    let n1 = p1.file_name().map(|s| s.to_string_lossy().into_owned()).unwrap_or_default();
    let n2 = p2.file_name().map(|s| s.to_string_lossy().into_owned()).unwrap_or_default();

    println!("\n=======================================================");
    println!("Diffing Saves:");
    println!("  [A]: {}", n1);
    println!("  [B]: {}", n2);
    println!("=======================================================");

    let ef1 = extract_u8_flags(&s1);
    let ef2 = extract_u8_flags(&s2);
    let max_len = ef1.len().max(ef2.len());
    let mut changed_flags = Vec::new();
    for i in 0..max_len {
        let v1 = *ef1.get(i).unwrap_or(&0);
        let v2 = *ef2.get(i).unwrap_or(&0);
        if v1 != v2 {
            changed_flags.push((i, v1, v2));
        }
    }

    println!("\n--- Event Flags Changed ({} total) ---", changed_flags.len());
    for (idx, v1, v2) in changed_flags.iter().take(100) {
        println!(
            "  Flag [{:3}]: 0x{:02X} ({:3}) -> 0x{:02X} ({:3})  [diff: {:08b} -> {:08b}]",
            idx, v1, v1, v2, v2, v1, v2
        );
    }

    let empty_map = serde_json::Map::new();
    let gd1 = s1
        .get("game_data")
        .and_then(|v| v.as_object())
        .unwrap_or(&empty_map);
    let gd2 = s2
        .get("game_data")
        .and_then(|v| v.as_object())
        .unwrap_or(&empty_map);

    let mut all_keys = BTreeSet::new();
    for k in gd1.keys() {
        all_keys.insert(k.as_str());
    }
    for k in gd2.keys() {
        all_keys.insert(k.as_str());
    }

    let mut changed_gd = Vec::new();
    for k in all_keys {
        let v1 = gd1.get(k);
        let v2 = gd2.get(k);
        let is_compound = v1
            .map(|v| v.is_array() || v.is_object())
            .unwrap_or(false)
            || v2.map(|v| v.is_array() || v.is_object()).unwrap_or(false);
        if !is_compound && v1 != v2 {
            changed_gd.push((k, v1, v2));
        }
    }

    if !changed_gd.is_empty() {
        println!(
            "\n--- Game Data Scalars Changed ({} fields) ---",
            changed_gd.len()
        );
        for (k, v1, v2) in changed_gd {
            let s_v1 = v1.map(val_display).unwrap_or_else(|| "None".to_string());
            let s_v2 = v2.map(val_display).unwrap_or_else(|| "None".to_string());
            println!("  {:20}: {} -> {}", k, s_v1, s_v2);
        }
    }

    println!("\nDiff complete.");
}

pub fn run(args: SaveArgs) -> Result<()> {
    if args.list {
        list_saves(args.game, 15);
        return Ok(());
    }

    if let Some(ref diff_pair) = args.diff {
        let p1 = resolve_save_file(Some(&diff_pair[0]), args.game);
        let p2 = resolve_save_file(Some(&diff_pair[1]), args.game);
        let Some(p1) = p1.filter(|p| p.is_file()) else {
            println!("Could not locate save [A]: {}", diff_pair[0]);
            return Ok(());
        };
        let Some(p2) = p2.filter(|p| p.is_file()) else {
            println!("Could not locate save [B]: {}", diff_pair[1]);
            return Ok(());
        };
        diff_saves(&p1, &p2);
        return Ok(());
    }

    let Some(resolved_path) = resolve_save_file(args.save.as_deref(), args.game) else {
        println!(
            "No save file found for '{}' in {}",
            args.save.as_deref().unwrap_or("None"),
            args.game.label()
        );
        return Ok(());
    };

    let Some(data) = load_save(&resolved_path) else {
        return Ok(());
    };

    if let Some(ref flags) = args.flags {
        inspect_flags(&data, flags);
        return Ok(());
    }

    if args.active_flags {
        inspect_active_flags(&data, 100);
        return Ok(());
    }

    dump_summary(&resolved_path, &data);
    Ok(())
}
