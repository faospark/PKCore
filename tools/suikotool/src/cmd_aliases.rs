use anyhow::{Context, Result};
use clap::Args;
use serde::Deserialize;
use std::collections::{BTreeMap, HashMap};
use std::fs;
use std::path::{Path, PathBuf};

const LANGUAGES: &[&str] = &["ja", "fr", "it", "de", "es", "zh-hans", "zh-hant"];

#[derive(Args)]
pub struct AliasesArgs {
    /// Directory containing extracted TextAsset files (text_gsd1_*, text_gsd2_*, text_add_*)
    #[arg(long, default_value = r"D:\Modding\suikodum\TextAsset")]
    pub text_dir: PathBuf,

    /// Output JSON path for PortraitNameAliases.json
    #[arg(long, default_value = r"D:\Appz\SuikodenModding\PKCore\Resources\PortraitNameAliases.json")]
    pub out: PathBuf,
}

#[derive(Deserialize)]
struct TextFile {
    #[serde(rename = "textList")]
    text_list: Vec<TextEntry>,
}

#[derive(Deserialize)]
struct TextEntry {
    id: i64,
    text: String,
}

fn load_text_table(path: &Path) -> Result<HashMap<i64, String>> {
    let raw = fs::read_to_string(path)
        .with_context(|| format!("Failed to read {}", path.display()))?;
    let parsed: TextFile = serde_json::from_str(&raw)
        .with_context(|| format!("Failed to parse JSON in {}", path.display()))?;
    let mut map = HashMap::with_capacity(parsed.text_list.len());
    for entry in parsed.text_list {
        map.insert(entry.id, entry.text);
    }
    Ok(map)
}

fn is_plausible_english_name(s: &str) -> bool {
    let trimmed = s.trim();
    if trimmed.is_empty() {
        return false;
    }
    let char_count = trimmed.chars().count();
    if char_count > 36 {
        return false;
    }
    if !trimmed.chars().any(|c| c.is_ascii_alphabetic()) {
        return false;
    }
    // Exclude multi-line, control codes, punctuation that doesn't belong in speaker names
    const FORBIDDEN: &[char] = &[
        '∠', '\n', '\r', '\t', '♂', '♀', '■', '…', '?', '!', '"', '“', '”',
        ':', ';', '(', ')', '[', ']', '<', '>', '/', '%', '+', '=', ',', '·', '･', '*',
    ];
    if trimmed.chars().any(|c| FORBIDDEN.contains(&c)) {
        return false;
    }
    if trimmed.ends_with("...") {
        return false;
    }
    // Reject sentences ending in a period unless it's a single-letter initial (e.g., "Freed Y.")
    if let Some(without_dot) = trimmed.strip_suffix('.') {
        let last_word = without_dot.split_whitespace().last().unwrap_or("");
        let is_initial = last_word.len() == 1 && last_word.chars().all(|c| c.is_ascii_uppercase());
        let is_title = matches!(last_word, "Jr" | "Sr" | "Mr" | "Mrs" | "Ms" | "Dr" | "St");
        if !is_initial && !is_title {
            return false;
        }
    }
    // Speaker names have at most 4 words (e.g., "Schtolteheim Reinbach III" = 3, "Village of the Elves" = 4)
    if trimmed.split_whitespace().count() > 4 {
        return false;
    }
    true
}

fn is_plausible_localized_name(s: &str) -> bool {
    let trimmed = s.trim();
    if trimmed.is_empty() || trimmed.chars().count() > 40 {
        return false;
    }
    const FORBIDDEN: &[char] = &['∠', '\n', '\r', '\t', '♂', '♀', '■'];
    !trimmed.chars().any(|c| FORBIDDEN.contains(&c))
}

fn build_section(text_dir: &Path, prefix: &str) -> Result<BTreeMap<String, String>> {
    let en_path = text_dir.join(format!("{}_en", prefix));
    if !en_path.exists() {
        return Ok(BTreeMap::new());
    }
    let en_table = load_text_table(&en_path)?;

    // Track localized_name -> (english_name -> count)
    let mut candidates: HashMap<String, HashMap<String, usize>> = HashMap::new();

    for lang in LANGUAGES {
        let lang_path = text_dir.join(format!("{}_{}", prefix, lang));
        if !lang_path.exists() {
            continue;
        }
        let lang_table = load_text_table(&lang_path)?;

        for (id, en_raw) in &en_table {
            let en = en_raw.trim();
            if !is_plausible_english_name(en) {
                continue;
            }
            if let Some(loc_raw) = lang_table.get(id) {
                let loc = loc_raw.trim();
                if !is_plausible_localized_name(loc) {
                    continue;
                }
                if loc.eq_ignore_ascii_case(en) {
                    continue;
                }
                let entry = candidates.entry(loc.to_string()).or_default();
                *entry.entry(en.to_string()).or_insert(0) += 1;
            }
        }
    }

    let mut resolved = BTreeMap::new();
    for (loc, counts) in candidates {
        // Pick highest frequency; break ties by shortest English name, then lexicographical
        if let Some((best_en, _)) = counts.into_iter().max_by(|(en_a, cnt_a), (en_b, cnt_b)| {
            cnt_a
                .cmp(cnt_b)
                .then_with(|| en_b.len().cmp(&en_a.len()))
                .then_with(|| en_b.cmp(en_a))
        }) {
            resolved.insert(loc, best_en);
        }
    }

    Ok(resolved)
}

pub fn run(args: AliasesArgs) -> Result<()> {
    let gsd1 = build_section(&args.text_dir, "text_gsd1")?;
    let gsd2 = build_section(&args.text_dir, "text_gsd2")?;
    let shared = build_section(&args.text_dir, "text_add")?;

    let mut root = BTreeMap::new();
    root.insert("GSD1", gsd1);
    root.insert("GSD2", gsd2);
    root.insert("Shared", shared);

    if let Some(parent) = args.out.parent() {
        fs::create_dir_all(parent)?;
    }

    let json = serde_json::to_string_pretty(&root)?;
    fs::write(&args.out, json)
        .with_context(|| format!("Failed to write {}", args.out.display()))?;

    println!(
        "Generated {} (GSD1: {}, GSD2: {}, Shared: {})",
        args.out.display(),
        root["GSD1"].len(),
        root["GSD2"].len(),
        root["Shared"].len()
    );
    Ok(())
}
