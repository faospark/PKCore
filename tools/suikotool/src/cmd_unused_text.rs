use crate::config;
use anyhow::Result;
use clap::Args;
use rayon::prelude::*;
use serde::{Deserialize, Deserializer};
use std::collections::{BTreeMap, HashMap, HashSet};
use std::fs;
use std::path::{Path, PathBuf};

#[derive(Args)]
pub struct UnusedTextArgs {
    /// Mobobehaviour/Suikoden2 directory path
    #[arg(long)]
    pub dir: Option<PathBuf>,

    /// Path to text_gsd2_en JSON file
    #[arg(long)]
    pub text_file: Option<PathBuf>,

    /// Optional map filter prefix (e.g. va12, vk, '*')
    #[arg(long, default_value = "*")]
    pub map: String,

    /// Also include Tier 2 (in sce_msg but unreferenced by op 23/24)
    #[arg(long)]
    pub include_tier2: bool,

    /// Max entries to print per tier (0 = all)
    #[arg(long, default_value_t = 150)]
    pub limit: usize,

    /// Optional path to write full markdown report
    #[arg(long)]
    pub out: Option<PathBuf>,
}

fn de_null_default<'de, D, T>(deserializer: D) -> std::result::Result<T, D::Error>
where
    T: Default + Deserialize<'de>,
    D: Deserializer<'de>,
{
    let opt = Option::deserialize(deserializer)?;
    Ok(opt.unwrap_or_default())
}

#[derive(Deserialize, Default)]
struct TextAssetFile {
    #[serde(rename = "textList", default, deserialize_with = "de_null_default")]
    text_list: Vec<TextEntry>,
}

#[derive(Deserialize)]
struct TextEntry {
    id: i64,
    #[serde(default, deserialize_with = "de_null_default")]
    text: String,
}

#[derive(Deserialize, Default)]
struct MoboFile {
    #[serde(default, deserialize_with = "de_null_default")]
    eventdata: EventData,
}

#[derive(Deserialize, Default)]
struct EventData {
    #[serde(default, deserialize_with = "de_null_default")]
    mapeventdat: Vec<Submap>,
    #[serde(default, deserialize_with = "de_null_default")]
    sce_msg: Vec<MsgBank>,
}

#[derive(Deserialize, Default)]
struct MsgBank {
    #[serde(default, deserialize_with = "de_null_default")]
    msg_index: Vec<i64>,
}

#[derive(Deserialize, Default)]
struct Submap {
    #[serde(default, deserialize_with = "de_null_default")]
    eventdat: Vec<EventDat>,
}

#[derive(Deserialize, Default)]
struct EventDat {
    #[serde(rename = "eventCom", default, deserialize_with = "de_null_default")]
    event_com: Vec<i64>,
}

fn map_stem_to_base_id(stem: &str) -> Option<(String, i64)> {
    let lower = stem.to_ascii_lowercase();
    let key = if lower.len() > 4 && lower.as_bytes()[4] == b'_' {
        &lower[..4]
    } else {
        lower.as_str()
    };
    if key.len() != 4 {
        return None;
    }
    let bytes = key.as_bytes();
    if bytes[0] != b'v' || !(b'a'..=b'z').contains(&bytes[1]) {
        return None;
    }
    let map_num: i64 = key[2..4].parse().ok()?;
    let area_num = (bytes[1] - b'a') as i64 + 1;
    let base_id = 1_000_000_000 + area_num * 1_000_000 + map_num * 10_000;
    Some((key.to_string(), base_id))
}

fn base_id_to_map_name(id: i64) -> String {
    if !(1_001_000_000..=1_026_999_999).contains(&id) {
        return "other".to_string();
    }
    let rem = id - 1_000_000_000;
    let area = rem / 1_000_000;
    let map_num = (rem % 1_000_000) / 10_000;
    if !(1..=26).contains(&area) {
        return "other".to_string();
    }
    let ch = (b'a' + (area as u8 - 1)) as char;
    format!("v{}{:02}", ch, map_num)
}

fn matches_map_filter(filter: &str, map_name: &str) -> bool {
    let f = filter.trim().to_ascii_lowercase();
    if f.is_empty() || f == "*" {
        return true;
    }
    if let Some(prefix) = f.strip_suffix('*') {
        map_name.starts_with(prefix)
    } else {
        map_name == f
    }
}

fn sanitize_text(s: &str) -> String {
    s.replace('∠', " / ")
        .replace('∨', " // ")
        .replace('|', "\\|")
        .replace('\n', " ")
        .replace('\r', "")
}

struct MapScanResult {
    map_key: String,
    in_sce_msg: HashSet<i64>,
    in_evcom: HashSet<i64>,
}

fn scan_map_file(path: &Path) -> Option<MapScanResult> {
    let stem = path.file_stem()?.to_str()?;
    let (map_key, base_id) = map_stem_to_base_id(stem)?;
    let bytes = fs::read(path).ok()?;
    let data: MoboFile = serde_json::from_slice(&bytes).ok()?;

    let mut in_sce_msg = HashSet::new();
    let mut in_evcom = HashSet::new();

    for bank in &data.eventdata.sce_msg {
        for &offset in &bank.msg_index {
            if offset > 0 {
                in_sce_msg.insert(base_id + offset);
            }
        }
    }

    let banks = &data.eventdata.sce_msg;
    for sub in &data.eventdata.mapeventdat {
        for ev in &sub.eventdat {
            let com = &ev.event_com;
            let len = com.len();
            for i in 0..len {
                let op = com[i];
                // opcode 23: ECWindowSerifu(bank, slot)
                if op == 23 && i + 2 < len {
                    let b = com[i + 1];
                    let s = com[i + 2];
                    if b >= 0 && s >= 0 {
                        if let Some(bank) = banks.get(b as usize) {
                            if let Some(&offset) = bank.msg_index.get(s as usize) {
                                if offset > 0 {
                                    in_evcom.insert(base_id + offset);
                                }
                            }
                        }
                    }
                }
                // opcode 24: ECWindowNameSerifu(ehuman, bank, slot)
                if op == 24 && i + 3 < len {
                    let b = com[i + 2];
                    let s = com[i + 3];
                    if b >= 0 && s >= 0 {
                        if let Some(bank) = banks.get(b as usize) {
                            if let Some(&offset) = bank.msg_index.get(s as usize) {
                                if offset > 0 {
                                    in_evcom.insert(base_id + offset);
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    Some(MapScanResult {
        map_key,
        in_sce_msg,
        in_evcom,
    })
}

pub fn run(args: UnusedTextArgs) -> Result<()> {
    let mobo_dir = args
        .dir
        .unwrap_or_else(|| PathBuf::from(config::DEFAULT_MOBO_DIR));
    let text_file = args
        .text_file
        .unwrap_or_else(|| PathBuf::from(config::DEFAULT_TEXT_FILE));

    let raw_text = fs::read_to_string(&text_file)?;
    let parsed: TextAssetFile = serde_json::from_str(raw_text.trim_start_matches('\u{feff}'))?;

    let mut all_map_files: Vec<PathBuf> = Vec::new();
    for entry in fs::read_dir(&mobo_dir)? {
        let p = entry?.path();
        if p.is_file()
            && p.extension()
                .and_then(|s| s.to_str())
                .map(|s| s.eq_ignore_ascii_case("json"))
                .unwrap_or(false)
        {
            if let Some(stem) = p.file_stem().and_then(|s| s.to_str()) {
                if let Some((map_key, _)) = map_stem_to_base_id(stem) {
                    if matches_map_filter(&args.map, &map_key) {
                        all_map_files.push(p);
                    }
                }
            }
        }
    }
    all_map_files.sort();

    let scan_results: Vec<MapScanResult> = all_map_files
        .par_iter()
        .filter_map(|p| scan_map_file(p))
        .collect();

    let mut maps_present: HashSet<String> = HashSet::new();
    let mut in_sce_msg: HashSet<i64> = HashSet::new();
    let mut in_evcom: HashSet<i64> = HashSet::new();
    for r in scan_results {
        maps_present.insert(r.map_key);
        in_sce_msg.extend(r.in_sce_msg);
        in_evcom.extend(r.in_evcom);
    }

    let mut total_en = 0usize;
    let mut total_map_en = 0usize;
    let mut blank_or_placeholder = 0usize;
    let mut tier1_missing_sce: Vec<(String, i64, String)> = Vec::new();
    let mut tier1_no_map_file: Vec<(String, i64, String)> = Vec::new();
    let mut tier2_no_evcom: Vec<(String, i64, String)> = Vec::new();
    let mut tier1_by_map: BTreeMap<String, usize> = BTreeMap::new();
    let mut tier2_by_map: BTreeMap<String, usize> = BTreeMap::new();

    for entry in &parsed.text_list {
        total_en += 1;
        let id = entry.id;
        if !(1_001_000_000..=1_011_999_999).contains(&id) {
            continue;
        }
        let map_name = base_id_to_map_name(id);
        if !matches_map_filter(&args.map, &map_name) {
            continue;
        }
        total_map_en += 1;

        let trimmed = entry.text.trim();
        if trimmed.is_empty() || trimmed == "■" {
            blank_or_placeholder += 1;
            continue;
        }

        if !maps_present.contains(&map_name) {
            tier1_no_map_file.push((map_name, id, entry.text.clone()));
            continue;
        }

        if !in_sce_msg.contains(&id) {
            *tier1_by_map.entry(map_name.clone()).or_insert(0) += 1;
            tier1_missing_sce.push((map_name, id, entry.text.clone()));
        } else if !in_evcom.contains(&id) {
            *tier2_by_map.entry(map_name.clone()).or_insert(0) += 1;
            tier2_no_evcom.push((map_name, id, entry.text.clone()));
        }
    }

    let mut summary_lines = Vec::new();
    summary_lines.push(format!("=== Suikoden II English Unused Dialogue Static Analysis ==="));
    summary_lines.push(format!("Text file          : {}", text_file.display()));
    summary_lines.push(format!("Mobobehaviour dir  : {}", mobo_dir.display()));
    summary_lines.push(format!("Map files scanned  : {} ({} distinct base maps)", all_map_files.len(), maps_present.len()));
    summary_lines.push(format!("Total textList IDs : {}", total_en));
    summary_lines.push(format!("Map dialogue IDs   : {} (blank/■ skipped: {})", total_map_en, blank_or_placeholder));
    summary_lines.push(format!(
        "Tier 1a (not in any sce_msg bank)        : {} across {} maps",
        tier1_missing_sce.len(),
        tier1_by_map.len()
    ));
    summary_lines.push(format!(
        "Tier 1b (no matching map JSON found)     : {}",
        tier1_no_map_file.len()
    ));
    summary_lines.push(format!(
        "Tier 2  (in sce_msg, no op 23/24 match)  : {} across {} maps",
        tier2_no_evcom.len(),
        tier2_by_map.len()
    ));

    for l in &summary_lines {
        println!("{}", l);
    }

    let mut report = String::new();
    report.push_str("# Suikoden II English Unused Dialogue Static Analysis\n\n");
    report.push_str("## Summary\n\n");
    report.push_str("```text\n");
    for l in &summary_lines {
        report.push_str(l);
        report.push('\n');
    }
    report.push_str("```\n\n");

    let print_limit = if args.limit == 0 { usize::MAX } else { args.limit };

    if !tier1_by_map.is_empty() {
        let mut counts: Vec<(&String, &usize)> = tier1_by_map.iter().collect();
        counts.sort_by(|a, b| b.1.cmp(a.1).then(a.0.cmp(b.0)));
        println!("\n--- Tier 1a Counts by Map (top 25) ---");
        for (m, c) in counts.iter().take(25) {
            println!("  {}: {}", m, c);
        }
    }

    if !tier1_missing_sce.is_empty() {
        println!("\n--- Tier 1a: English Map Lines NOT in Any sce_msg Bank ({} total) ---", tier1_missing_sce.len());
        report.push_str(&format!(
            "## Tier 1a: Not in Any `sce_msg` Bank ({} entries)\n\n",
            tier1_missing_sce.len()
        ));
        report.push_str("| Map | Text ID | English Text |\n| :--- | :--- | :--- |\n");
        for (idx, (m, id, text)) in tier1_missing_sce.iter().enumerate() {
            let clean = sanitize_text(text);
            if idx < print_limit {
                println!("  [{}] {}: {}", m, id, clean);
            }
            report.push_str(&format!("| `{}` | `{}` | {} |\n", m, id, clean));
        }
        report.push('\n');
    }

    if !tier1_no_map_file.is_empty() {
        println!("\n--- Tier 1b: No Matching Map JSON ({} total) ---", tier1_no_map_file.len());
        report.push_str(&format!(
            "## Tier 1b: No Matching Map JSON ({} entries)\n\n",
            tier1_no_map_file.len()
        ));
        report.push_str("| Map | Text ID | English Text |\n| :--- | :--- | :--- |\n");
        for (idx, (m, id, text)) in tier1_no_map_file.iter().enumerate() {
            let clean = sanitize_text(text);
            if idx < print_limit {
                println!("  [{}] {}: {}", m, id, clean);
            }
            report.push_str(&format!("| `{}` | `{}` | {} |\n", m, id, clean));
        }
        report.push('\n');
    }

    if args.include_tier2 && !tier2_no_evcom.is_empty() {
        println!("\n--- Tier 2: In sce_msg, No op 23/24 Match ({} total) ---", tier2_no_evcom.len());
        report.push_str(&format!(
            "## Tier 2: In `sce_msg`, No Opcode 23/24 Match ({} entries)\n\n",
            tier2_no_evcom.len()
        ));
        report.push_str("| Map | Text ID | English Text |\n| :--- | :--- | :--- |\n");
        for (idx, (m, id, text)) in tier2_no_evcom.iter().enumerate() {
            let clean = sanitize_text(text);
            if idx < print_limit {
                println!("  [{}] {}: {}", m, id, clean);
            }
            report.push_str(&format!("| `{}` | `{}` | {} |\n", m, id, clean));
        }
    }

    if let Some(out_path) = args.out {
        fs::write(&out_path, report)?;
        println!("\nWrote report to: {}", out_path.display());
    }

    // Keep unused HashMap import from triggering warnings if future enhancements add C# lookup
    let _: HashMap<i64, String> = HashMap::new();

    Ok(())
}
