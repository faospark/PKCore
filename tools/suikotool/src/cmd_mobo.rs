use crate::config;
use anyhow::Result;
use clap::Args;
use rayon::prelude::*;
use serde::{Deserialize, Deserializer};
use std::fs;
use std::path::{Path, PathBuf};

#[derive(Args)]
pub struct MoboArgs {
    /// Map name or glob pattern (e.g. vk30, 'vk*', '*')
    #[arg(long, default_value = "*")]
    pub map: String,

    /// Mobobehaviour directory path
    #[arg(long)]
    pub dir: Option<PathBuf>,

    /// Path to text_gsd2_en
    #[arg(long)]
    pub text_file: Option<PathBuf>,

    /// Search for flag byte index (e.g. 61, 148)
    #[arg(long)]
    pub flag: Option<i64>,

    /// Search for bytecode opcode in eventCom
    #[arg(long)]
    pub op: Option<i64>,

    /// Search text in dialogue assets
    #[arg(long)]
    pub text: Option<String>,

    /// Print summary of matched map(s)
    #[arg(long)]
    pub summary: bool,

    /// Dump map objects for matched map(s)
    #[arg(long)]
    pub mobj: bool,

    /// Dump event metadata for matched map(s)
    #[arg(long)]
    pub events: bool,

    /// Include raw bytecode when dumping events
    #[arg(long)]
    pub bytecode: bool,

    /// Max results to print
    #[arg(long, default_value_t = 100)]
    pub limit: usize,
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
struct MoboFile {
    #[serde(default, deserialize_with = "de_null_default")]
    eventdata: EventData,
}

#[derive(Deserialize, Default)]
struct EventData {
    #[serde(default, deserialize_with = "de_null_default")]
    mapeventdat: Vec<Submap>,
    #[serde(default, deserialize_with = "de_null_default")]
    sce_msg: Vec<serde_json::Value>,
}

#[derive(Deserialize, Default)]
struct Submap {
    mapno: Option<i64>,
    okaz: Option<i64>,
    evkaz: Option<i64>,
    batlno: Option<i64>,
    #[serde(default, deserialize_with = "de_null_default")]
    eventobj: Vec<EventObj>,
    #[serde(default, deserialize_with = "de_null_default")]
    eventdat: Vec<EventDat>,
}

#[derive(Deserialize, Default)]
struct EventObj {
    otyp: Option<i64>,
    ano: Option<i64>,
    fpno: Option<i64>,
    x: Option<i64>,
    y: Option<i64>,
    disp: Option<i64>,
    spd: Option<i64>,
    wt: Option<i64>,
}

#[derive(Deserialize, Default)]
struct EventDat {
    etyp: Option<i64>,
    #[serde(rename = "eventForm", default, deserialize_with = "de_null_default")]
    event_form: Vec<i64>,
    #[serde(rename = "eventCom", default, deserialize_with = "de_null_default")]
    event_com: Vec<i64>,
}

#[derive(Deserialize, Default)]
struct TextAssetFile {
    #[serde(rename = "textList", default, deserialize_with = "de_null_default")]
    text_list: Vec<TextEntry>,
}

#[derive(Deserialize)]
struct TextEntry {
    id: Option<serde_json::Value>,
    #[serde(default, deserialize_with = "de_null_default")]
    text: String,
}

fn opcode_name(op: i64) -> Option<&'static str> {
    Some(match op {
        0 => "NOP",
        1 => "ECMapCut",
        2 => "ECMapDouki",
        3 => "ECKeyCut",
        4 => "ECKeyRet",
        5 => "ECTimWait",
        6 => "ECRenzokOn",
        7 => "ECRenzokOff",
        8 => "ECVramPosSet",
        9 => "ECDmSrnMake",
        10 => "ECEvFlgSet",
        11 => "ECEvFlgOff",
        12 => "ECTkFlgSet",
        13 => "ECTkFlgOff",
        14 => "ECTwFlgSet",
        15 => "ECTwFlgOff",
        16 => "ECTwFlgWait",
        17 => "ECTwGFlgSet",
        18 => "ECTwGFlgOff",
        19 => "ECHonFlgSet",
        20 => "ECHonFlgOff",
        21 => "ECEvFlgWait",
        22 => "ECWkEvFlgSet",
        23 => "ECWkEvFlgOff",
        24 => "ECWkEvFlgWait",
        25 => "ECWinEvFlgSet",
        26 => "ECWinEvFlgOff",
        27 => "ECWinEvFlgWait",
        28 => "ECCharEvFlgSet",
        29 => "ECSrnBWIO",
        30 => "ECFIOControll",
        31 => "ECMachiStControll",
        32 => "ECSMapChenge",
        33 => "ECMapChenge",
        34 => "ECMemMapChenge",
        35 => "ECMachiChenge",
        36 => "ECMachiChengeM",
        37 => "ECWarEventGo",
        38 => "ECEventBattleGo",
        39 => "ECRndBatCut",
        40 => "ECSaveGo",
        46 => "ECOverlayPset2",
        47 => "ECOverlayPset",
        48 => "ECOverlayGo",
        49 => "ECYMOverlayGo",
        50 => "ECBGfreeOverlayGo",
        51 => "ECMfreeOverlayGo",
        52 => "ECMfree640Go",
        56 => "ECPartySet",
        57 => "ECLPartySet",
        58 => "ECInitPartySet",
        59 => "ECPartyClear",
        130 => "MsgCall",
        131 => "MsgWait",
        148 => "ECSpecial148",
        _ => return None,
    })
}

fn flag_form_op_name(op: i64) -> Option<&'static str> {
    Some(match op {
        1 => "FlgOn",
        2 => "FlgOff",
        3 => "FlgOnAnd",
        4 => "FlgOffAnd",
        9 => "FlgChk",
        10 => "FlgChkAlt",
        _ => return None,
    })
}

fn flag_com_op_name(op: i64) -> Option<&'static str> {
    Some(match op {
        10 => "ECEvFlgSet",
        11 => "ECEvFlgOff",
        21 => "ECEvFlgWait",
        _ => return None,
    })
}

fn glob_match_ci(pattern: &str, text: &str) -> bool {
    let p: Vec<char> = pattern.to_ascii_lowercase().chars().collect();
    let t: Vec<char> = text.to_ascii_lowercase().chars().collect();
    let (mut pi, mut ti) = (0usize, 0usize);
    let (mut star_pi, mut star_ti) = (None, 0usize);

    while ti < t.len() {
        if pi < p.len() && (p[pi] == '?' || p[pi] == t[ti]) {
            pi += 1;
            ti += 1;
        } else if pi < p.len() && p[pi] == '*' {
            star_pi = Some(pi);
            star_ti = ti;
            pi += 1;
        } else if let Some(sp) = star_pi {
            pi = sp + 1;
            star_ti += 1;
            ti = star_ti;
        } else {
            return false;
        }
    }
    while pi < p.len() && p[pi] == '*' {
        pi += 1;
    }
    pi == p.len()
}

fn get_map_files(mobo_dir: &Path, pattern: &str) -> Vec<PathBuf> {
    if !mobo_dir.is_dir() {
        return Vec::new();
    }
    let pattern_file = if pattern.to_ascii_lowercase().ends_with(".json") {
        pattern.to_string()
    } else {
        format!("{}.json", pattern)
    };
    let Ok(entries) = fs::read_dir(mobo_dir) else {
        return Vec::new();
    };
    let mut matched: Vec<PathBuf> = entries
        .filter_map(|e| e.ok())
        .map(|e| e.path())
        .filter(|p| {
            p.is_file()
                && p.extension()
                    .and_then(|s| s.to_str())
                    .map(|s| s.eq_ignore_ascii_case("json"))
                    .unwrap_or(false)
                && p.file_name()
                    .and_then(|s| s.to_str())
                    .map(|name| glob_match_ci(&pattern_file, name))
                    .unwrap_or(false)
        })
        .collect();
    matched.sort();
    matched
}

fn opt_str(v: Option<i64>) -> String {
    v.map(|n| n.to_string()).unwrap_or_else(|| "None".to_string())
}

fn dump_summary(map_path: &Path, data: &MoboFile) {
    let fname = map_path
        .file_name()
        .map(|s| s.to_string_lossy().into_owned())
        .unwrap_or_default();
    let mname = map_path
        .file_stem()
        .map(|s| s.to_string_lossy().to_ascii_uppercase())
        .unwrap_or_default();
    let submaps = &data.eventdata.mapeventdat;
    let msgs = &data.eventdata.sce_msg;

    println!("\n=======================================================");
    println!("Map: {} ({})", mname, fname);
    println!("Submaps: {} | Message Banks: {}", submaps.len(), msgs.len());
    for (s_idx, sub) in submaps.iter().enumerate() {
        println!(
            "  [Submap {}] mapno={}, okaz={} (objs: {}), evkaz={} (events: {}), batlno={}",
            s_idx,
            opt_str(sub.mapno),
            opt_str(sub.okaz),
            sub.eventobj.len(),
            opt_str(sub.evkaz),
            sub.eventdat.len(),
            opt_str(sub.batlno)
        );
    }
    println!("=======================================================");
}

fn dump_mobj(map_path: &Path, data: &MoboFile, limit: usize) {
    let mname = map_path
        .file_stem()
        .map(|s| s.to_string_lossy().into_owned())
        .unwrap_or_default();
    for (s_idx, sub) in data.eventdata.mapeventdat.iter().enumerate() {
        println!(
            "\n--- {} Submap {} Objects ({} total) ---",
            mname,
            s_idx,
            sub.eventobj.len()
        );
        for (o_idx, o) in sub.eventobj.iter().take(limit).enumerate() {
            println!(
                "  Obj [{:2}]: otyp={} ano={} fpno={} pos=({}, {}) disp={} spd={} wt={}",
                o_idx,
                opt_str(o.otyp),
                opt_str(o.ano),
                opt_str(o.fpno),
                opt_str(o.x),
                opt_str(o.y),
                opt_str(o.disp),
                opt_str(o.spd),
                opt_str(o.wt)
            );
        }
    }
}

fn dump_events(map_path: &Path, data: &MoboFile, show_bytecode: bool, limit: usize) {
    let mname = map_path
        .file_stem()
        .map(|s| s.to_string_lossy().into_owned())
        .unwrap_or_default();
    for (s_idx, sub) in data.eventdata.mapeventdat.iter().enumerate() {
        println!(
            "\n--- {} Submap {} Events ({} total) ---",
            mname,
            s_idx,
            sub.eventdat.len()
        );
        for (e_idx, ev) in sub.eventdat.iter().take(limit).enumerate() {
            println!(
                "  Ev [{:2}]: etyp={} | eventForm len={} | eventCom len={}",
                e_idx,
                opt_str(ev.etyp),
                ev.event_form.len(),
                ev.event_com.len()
            );
            if show_bytecode {
                if !ev.event_form.is_empty() {
                    let mut s: Vec<String> = ev
                        .event_form
                        .iter()
                        .take(32)
                        .map(|b| format!("{:02X}", (*b) & 0xFF))
                        .collect();
                    if ev.event_form.len() > 32 {
                        s.push("...".to_string());
                    }
                    println!("       eventForm: [{}]", s.join(" "));
                }
                if !ev.event_com.is_empty() {
                    let mut s: Vec<String> = ev
                        .event_com
                        .iter()
                        .take(32)
                        .map(|b| format!("{:02X}", (*b) & 0xFF))
                        .collect();
                    if ev.event_com.len() > 32 {
                        s.push("...".to_string());
                    }
                    println!("       eventCom : [{}]", s.join(" "));
                }
            }
        }
    }
}

struct FlagHit {
    mname: String,
    sub_idx: usize,
    ev_idx: usize,
    kind_order: u8,
    offset: usize,
    line: String,
}

fn search_flags(map_files: &[PathBuf], target_flag: i64, limit: usize) {
    println!(
        "\nSearching for Flag Byte {} (0x{:02X}) across {} maps...",
        target_flag,
        target_flag & 0xFF,
        map_files.len()
    );

    let mut hits: Vec<FlagHit> = map_files
        .par_iter()
        .flat_map(|mf| {
            let mname = mf
                .file_stem()
                .map(|s| s.to_string_lossy().into_owned())
                .unwrap_or_default();
            let Ok(bytes) = fs::read(mf) else {
                return Vec::new();
            };
            let Ok(data) = serde_json::from_slice::<MoboFile>(&bytes) else {
                return Vec::new();
            };
            let mut local = Vec::new();
            for (s_idx, sub) in data.eventdata.mapeventdat.iter().enumerate() {
                for (e_idx, ev) in sub.eventdat.iter().enumerate() {
                    if ev.event_form.len() >= 3 {
                        for i in 0..=ev.event_form.len() - 3 {
                            if let Some(op_name) = flag_form_op_name(ev.event_form[i]) {
                                let b = ev.event_form[i + 1];
                                let bit = ev.event_form[i + 2];
                                if b == target_flag {
                                    local.push(FlagHit {
                                        mname: mname.clone(),
                                        sub_idx: s_idx,
                                        ev_idx: e_idx,
                                        kind_order: 0,
                                        offset: i,
                                        line: format!(
                                            "  [{}] Sub {} Ev {} Form (offset {}): {}(flag={}, bit={}/0x{:02X})",
                                            mname, s_idx, e_idx, i, op_name, b, bit, bit & 0xFF
                                        ),
                                    });
                                }
                            }
                        }
                    }
                    if ev.event_com.len() >= 3 {
                        for i in 0..=ev.event_com.len() - 3 {
                            if let Some(op_name) = flag_com_op_name(ev.event_com[i]) {
                                let b = ev.event_com[i + 1];
                                let bit = ev.event_com[i + 2];
                                if b == target_flag {
                                    local.push(FlagHit {
                                        mname: mname.clone(),
                                        sub_idx: s_idx,
                                        ev_idx: e_idx,
                                        kind_order: 1,
                                        offset: i,
                                        line: format!(
                                            "  [{}] Sub {} Ev {} Com  (offset {}): {}(flag={}, bit={}/0x{:02X})",
                                            mname, s_idx, e_idx, i, op_name, b, bit, bit & 0xFF
                                        ),
                                    });
                                }
                            }
                        }
                    }
                }
            }
            local
        })
        .collect();

    hits.sort_by(|a, b| {
        a.mname
            .cmp(&b.mname)
            .then(a.sub_idx.cmp(&b.sub_idx))
            .then(a.ev_idx.cmp(&b.ev_idx))
            .then(a.kind_order.cmp(&b.kind_order))
            .then(a.offset.cmp(&b.offset))
    });

    let shown = hits.len().min(limit);
    for h in hits.iter().take(shown) {
        println!("{}", h.line);
    }
    if hits.is_empty() {
        println!("  No matches found.");
    } else {
        println!("Found {} occurrences.", shown);
    }
}

struct OpHit {
    mname: String,
    sub_idx: usize,
    ev_idx: usize,
    offset: usize,
    line: String,
}

fn search_opcodes(map_files: &[PathBuf], target_op: i64, limit: usize) {
    let op_name = opcode_name(target_op)
        .map(|s| s.to_string())
        .unwrap_or_else(|| format!("Opcode_{}", target_op));
    println!(
        "\nSearching for Opcode {} ({}) across {} maps...",
        target_op,
        op_name,
        map_files.len()
    );

    let mut hits: Vec<OpHit> = map_files
        .par_iter()
        .flat_map(|mf| {
            let mname = mf
                .file_stem()
                .map(|s| s.to_string_lossy().into_owned())
                .unwrap_or_default();
            let Ok(bytes) = fs::read(mf) else {
                return Vec::new();
            };
            let Ok(data) = serde_json::from_slice::<MoboFile>(&bytes) else {
                return Vec::new();
            };
            let mut local = Vec::new();
            for (s_idx, sub) in data.eventdata.mapeventdat.iter().enumerate() {
                for (e_idx, ev) in sub.eventdat.iter().enumerate() {
                    for (i, &op) in ev.event_com.iter().enumerate() {
                        if op == target_op {
                            let end = (i + 6).min(ev.event_com.len());
                            let ctx_str: Vec<String> =
                                ev.event_com[i..end].iter().map(|x| x.to_string()).collect();
                            local.push(OpHit {
                                mname: mname.clone(),
                                sub_idx: s_idx,
                                ev_idx: e_idx,
                                offset: i,
                                line: format!(
                                    "  [{}] Sub {} Ev {} Com offset {:3}: [{}]",
                                    mname,
                                    s_idx,
                                    e_idx,
                                    i,
                                    ctx_str.join(" ")
                                ),
                            });
                        }
                    }
                }
            }
            local
        })
        .collect();

    hits.sort_by(|a, b| {
        a.mname
            .cmp(&b.mname)
            .then(a.sub_idx.cmp(&b.sub_idx))
            .then(a.ev_idx.cmp(&b.ev_idx))
            .then(a.offset.cmp(&b.offset))
    });

    let shown = hits.len().min(limit);
    for h in hits.iter().take(shown) {
        println!("{}", h.line);
    }
    if hits.is_empty() {
        println!("  No matches found.");
    } else {
        println!("Found {} occurrences.", shown);
    }
}

pub fn run(args: MoboArgs) -> Result<()> {
    let mobo_dir = args
        .dir
        .unwrap_or_else(|| PathBuf::from(config::DEFAULT_MOBO_DIR));
    let text_file = args
        .text_file
        .unwrap_or_else(|| PathBuf::from(config::DEFAULT_TEXT_FILE));

    if let Some(ref query) = args.text {
        if !text_file.is_file() {
            println!("Searching text for: '{}' (Loaded 0 strings)", query);
            println!("Found 0 matching strings.");
            return Ok(());
        }
        let raw = fs::read_to_string(&text_file)?;
        let parsed: TextAssetFile = serde_json::from_str(raw.trim_start_matches('\u{feff}'))?;
        let total_loaded = parsed
            .text_list
            .iter()
            .filter(|t| t.id.is_some() && !t.text.is_empty())
            .count();
        println!(
            "Searching text for: '{}' (Loaded {} strings)",
            query, total_loaded
        );
        let q_lower = query.to_ascii_lowercase();
        let mut count = 0usize;
        for item in &parsed.text_list {
            if let Some(id) = &item.id {
                if !item.text.is_empty() && item.text.to_ascii_lowercase().contains(&q_lower) {
                    let id_str = match id {
                        serde_json::Value::String(s) => s.clone(),
                        other => other.to_string(),
                    };
                    println!("  [ID {}]: {}", id_str, item.text);
                    count += 1;
                    if count >= args.limit {
                        break;
                    }
                }
            }
        }
        println!("Found {} matching strings.", count);
        return Ok(());
    }

    let map_files = get_map_files(&mobo_dir, &args.map);
    if map_files.is_empty() {
        println!(
            "No map files found matching '{}' in '{}'",
            args.map,
            mobo_dir.display()
        );
        std::process::exit(1);
    }

    if let Some(flag) = args.flag {
        search_flags(&map_files, flag, args.limit);
        return Ok(());
    }

    if let Some(op) = args.op {
        search_opcodes(&map_files, op, args.limit);
        return Ok(());
    }

    for mf in map_files.iter().take(10) {
        match fs::read(mf).map_err(anyhow::Error::from).and_then(|b| {
            serde_json::from_slice::<MoboFile>(&b).map_err(anyhow::Error::from)
        }) {
            Ok(data) => {
                if args.summary || (!args.mobj && !args.events) {
                    dump_summary(mf, &data);
                }
                if args.mobj {
                    dump_mobj(mf, &data, args.limit);
                }
                if args.events {
                    dump_events(mf, &data, args.bytecode, args.limit);
                }
            }
            Err(e) => {
                println!("Error reading {}: {}", mf.display(), e);
            }
        }
    }

    Ok(())
}
