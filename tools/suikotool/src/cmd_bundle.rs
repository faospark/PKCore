use crate::config;
use anyhow::{anyhow, Context, Result};
use clap::Args;
use serde::Deserialize;
use std::collections::{BTreeSet, HashMap};
use std::fs;
use std::path::PathBuf;

#[derive(Args)]
pub struct BundleArgs {
    /// Addressables key substring (or bundle hash/filename with --reverse)
    pub query: String,

    /// Path to Addressables catalog.json
    #[arg(long)]
    pub catalog: Option<PathBuf>,

    /// Show all dependency .bundle filenames for each match
    #[arg(long)]
    pub deps: bool,

    /// Reverse lookup: match query against .bundle filenames and list keys
    #[arg(long)]
    pub reverse: bool,

    /// Maximum results to display
    #[arg(long, default_value_t = 50)]
    pub limit: usize,
}

#[derive(Deserialize)]
struct CatalogJson {
    #[serde(rename = "m_InternalIds")]
    internal_ids: Vec<String>,
    #[serde(rename = "m_KeyDataString")]
    key_data_string: String,
    #[serde(rename = "m_BucketDataString")]
    bucket_data_string: String,
    #[serde(rename = "m_EntryDataString")]
    entry_data_string: String,
}

struct Entry {
    internal_id_idx: usize,
    provider_idx: i32,
    dep_key_idx: i32,
}

struct Bucket {
    data_offset: usize,
    entry_indices: Vec<usize>,
}

fn b64_val(b: u8) -> Option<u32> {
    match b {
        b'A'..=b'Z' => Some((b - b'A') as u32),
        b'a'..=b'z' => Some((b - b'a' + 26) as u32),
        b'0'..=b'9' => Some((b - b'0' + 52) as u32),
        b'+' => Some(62),
        b'/' => Some(63),
        _ => None,
    }
}

fn base64_decode(input: &str) -> Result<Vec<u8>> {
    let mut out = Vec::with_capacity(input.len() * 3 / 4);
    let mut buf = 0u32;
    let mut bits = 0u8;
    for &b in input.as_bytes() {
        if b == b'=' || b == b'\r' || b == b'\n' || b == b' ' || b == b'\t' {
            continue;
        }
        let v = b64_val(b).ok_or_else(|| anyhow!("Invalid base64 byte: {}", b as char))?;
        buf = (buf << 6) | v;
        bits += 6;
        if bits >= 8 {
            bits -= 8;
            out.push(((buf >> bits) & 0xFF) as u8);
        }
    }
    Ok(out)
}

fn read_i32_le(bytes: &[u8], off: usize) -> Result<i32> {
    let slice = bytes
        .get(off..off + 4)
        .ok_or_else(|| anyhow!("Unexpected EOF reading i32 at offset {}", off))?;
    Ok(i32::from_le_bytes([slice[0], slice[1], slice[2], slice[3]]))
}

fn read_key_string(key_bytes: &[u8], offset: usize) -> Option<String> {
    let tag = *key_bytes.get(offset)?;
    match tag {
        0 => {
            // UTF-8 string with i32 byte length
            let len = read_i32_le(key_bytes, offset + 1).ok()?;
            if len <= 0 || len > 4096 {
                return None;
            }
            let start = offset + 5;
            let end = start.checked_add(len as usize)?;
            let s = std::str::from_utf8(key_bytes.get(start..end)?).ok()?;
            Some(s.to_string())
        }
        1 => {
            // UTF-16LE string with i32 byte length
            let len = read_i32_le(key_bytes, offset + 1).ok()?;
            if len <= 0 || len > 8192 || len % 2 != 0 {
                return None;
            }
            let start = offset + 5;
            let end = start.checked_add(len as usize)?;
            let slice = key_bytes.get(start..end)?;
            let units: Vec<u16> = slice
                .chunks_exact(2)
                .map(|c| u16::from_le_bytes([c[0], c[1]]))
                .collect();
            String::from_utf16(&units).ok()
        }
        _ => None,
    }
}

fn bundle_basename(internal_id: &str) -> &str {
    internal_id
        .rsplit(['\\', '/'])
        .next()
        .unwrap_or(internal_id)
}

fn is_bundle_path(s: &str) -> bool {
    s.ends_with(".bundle")
}

pub fn run(args: BundleArgs) -> Result<()> {
    let catalog_path = args
        .catalog
        .unwrap_or_else(|| PathBuf::from(config::DEFAULT_ADDRESSABLES_CATALOG));
    let raw = fs::read(&catalog_path)
        .with_context(|| format!("Failed to read catalog.json at {}", catalog_path.display()))?;
    let cat: CatalogJson = serde_json::from_slice(&raw)
        .with_context(|| format!("Failed to parse JSON in {}", catalog_path.display()))?;

    let key_bytes = base64_decode(&cat.key_data_string).context("Decoding m_KeyDataString")?;
    let bucket_bytes =
        base64_decode(&cat.bucket_data_string).context("Decoding m_BucketDataString")?;
    let entry_bytes =
        base64_decode(&cat.entry_data_string).context("Decoding m_EntryDataString")?;

    let entry_count = read_i32_le(&entry_bytes, 0)? as usize;
    let mut entries = Vec::with_capacity(entry_count);
    for i in 0..entry_count {
        let off = 4 + i * 28;
        let internal_id_idx = read_i32_le(&entry_bytes, off)? as usize;
        let provider_idx = read_i32_le(&entry_bytes, off + 4)?;
        let dep_key_idx = read_i32_le(&entry_bytes, off + 8)?;
        entries.push(Entry {
            internal_id_idx,
            provider_idx,
            dep_key_idx,
        });
    }

    let bucket_count = read_i32_le(&bucket_bytes, 0)? as usize;
    let mut buckets = Vec::with_capacity(bucket_count);
    let mut pos = 4usize;
    for _ in 0..bucket_count {
        let data_offset = read_i32_le(&bucket_bytes, pos)? as usize;
        pos += 4;
        let cnt = read_i32_le(&bucket_bytes, pos)? as usize;
        pos += 4;
        let mut entry_indices = Vec::with_capacity(cnt);
        for _ in 0..cnt {
            entry_indices.push(read_i32_le(&bucket_bytes, pos)? as usize);
            pos += 4;
        }
        buckets.push(Bucket {
            data_offset,
            entry_indices,
        });
    }

    let q = args.query.to_ascii_lowercase();

    if args.reverse {
        // Map each dep_key_idx bucket that contains a matching bundle filename
        let mut matched_bundles: HashMap<usize, Vec<String>> = HashMap::new();
        for (bi, b) in buckets.iter().enumerate() {
            let mut hit_names = BTreeSet::new();
            for &ei in &b.entry_indices {
                if let Some(e) = entries.get(ei) {
                    if let Some(id) = cat.internal_ids.get(e.internal_id_idx) {
                        if is_bundle_path(id) {
                            let name = bundle_basename(id);
                            if name.to_ascii_lowercase().contains(&q) {
                                hit_names.insert(name.to_string());
                            }
                        }
                    }
                }
            }
            if !hit_names.is_empty() {
                matched_bundles.insert(bi, hit_names.into_iter().collect());
            }
        }

        if matched_bundles.is_empty() {
            println!("No .bundle matching '{}' found in catalog.", args.query);
            return Ok(());
        }

        // Collect all keys whose entries reference any matched dep_key bucket
        let mut results: Vec<(String, String, bool)> = Vec::new();
        let mut seen = BTreeSet::new();
        for b in &buckets {
            let Some(key) = read_key_string(&key_bytes, b.data_offset) else {
                continue;
            };
            for &ei in &b.entry_indices {
                let Some(e) = entries.get(ei) else {
                    continue;
                };
                if e.dep_key_idx >= 0 {
                    if let Some(names) = matched_bundles.get(&(e.dep_key_idx as usize)) {
                        let is_primary = buckets
                            .get(e.dep_key_idx as usize)
                            .and_then(|db| db.entry_indices.first())
                            .and_then(|&dei| entries.get(dei))
                            .and_then(|de| cat.internal_ids.get(de.internal_id_idx))
                            .map(|id| bundle_basename(id).to_ascii_lowercase().contains(&q))
                            .unwrap_or(false);
                        let label = names.join(", ");
                        if seen.insert((key.clone(), label.clone())) {
                            results.push((key.clone(), label, is_primary));
                        }
                    }
                }
            }
        }

        results.sort_by(|a, b| b.2.cmp(&a.2).then_with(|| a.0.cmp(&b.0)));
        println!(
            "=== Reverse Bundle Lookup: '{}' ({} hit(s)) ===",
            args.query,
            results.len()
        );
        for (key, bundle, is_primary) in results.iter().take(args.limit) {
            let tag = if *is_primary { "primary" } else { "dep" };
            println!("  [{}] {} -> {}", tag, key, bundle);
        }
        if results.len() > args.limit {
            println!(
                "  ... ({} more; pass --limit 0 or larger to view)",
                results.len() - args.limit
            );
        }
        return Ok(());
    }

    // Forward lookup: key substring -> primary bundle (+ optional deps)
    let mut hits: Vec<(String, String, Vec<String>, i32, i32)> = Vec::new();
    let mut seen_keys = BTreeSet::new();
    for b in &buckets {
        let Some(key) = read_key_string(&key_bytes, b.data_offset) else {
            continue;
        };
        if !key.to_ascii_lowercase().contains(&q) {
            continue;
        }
        if !seen_keys.insert(key.clone()) {
            continue;
        }
        for &ei in &b.entry_indices {
            let Some(e) = entries.get(ei) else {
                continue;
            };
            let Some(iid) = cat.internal_ids.get(e.internal_id_idx) else {
                continue;
            };
            let mut dep_bundles = Vec::new();
            if e.dep_key_idx >= 0 {
                if let Some(db) = buckets.get(e.dep_key_idx as usize) {
                    for &dei in &db.entry_indices {
                        if let Some(de) = entries.get(dei) {
                            if let Some(did) = cat.internal_ids.get(de.internal_id_idx) {
                                if is_bundle_path(did) {
                                    dep_bundles.push(bundle_basename(did).to_string());
                                }
                            }
                        }
                    }
                }
            }
            hits.push((key.clone(), iid.clone(), dep_bundles, e.dep_key_idx, e.provider_idx));
            break;
        }
    }

    hits.sort_by(|a, b| a.0.cmp(&b.0));
    println!(
        "=== Addressables Bundle Lookup: '{}' ({} key(s)) ===",
        args.query,
        hits.len()
    );
    let max = if args.limit == 0 {
        hits.len()
    } else {
        args.limit.min(hits.len())
    };
    for (key, iid, deps, dep_key, _prov) in &hits[..max] {
        let primary = deps
            .first()
            .map(|s| s.as_str())
            .unwrap_or(if is_bundle_path(iid) {
                bundle_basename(iid)
            } else {
                "(none)"
            });
        if deps.len() > 1 {
            println!("  {} -> {}  (+{} deps, depKey={})", key, primary, deps.len() - 1, dep_key);
        } else {
            println!("  {} -> {}", key, primary);
        }
        if args.deps && deps.len() > 1 {
            for d in &deps[1..] {
                println!("      dep: {}", d);
            }
        }
    }
    if hits.len() > max {
        println!(
            "  ... ({} more; pass --limit 0 or larger to view)",
            hits.len() - max
        );
    }
    Ok(())
}
