use anyhow::{anyhow, Result};
use std::path::{Path, PathBuf};

pub const DEFAULT_IMAGE_BASE: u64 = 0x180000000;

pub const DEFAULT_GAME_ASSEMBLY: &str =
    r"D:\SteamLibrary\steamapps\common\Suikoden I and II HD Remaster\GameAssembly.dll";
pub const DEFAULT_DECRYPTED_SAVES: &str =
    r"D:\SteamLibrary\steamapps\common\Suikoden I and II HD Remaster\SuikodenFix\Decrypted";
pub const DEFAULT_MOBO_DIR: &str = r"D:\Modding\suikodum\Mobobehaviour\Suikoden2";
pub const DEFAULT_TEXT_FILE: &str = r"D:\Modding\suikodum\TextAsset\text_gsd2_en";
pub const DEFAULT_ADDRESSABLES_CATALOG: &str =
    r"D:\SteamLibrary\steamapps\common\Suikoden I and II HD Remaster\Suikoden I and II HD Remaster_Data\StreamingAssets\aa\catalog.json";

pub fn tools_dir() -> PathBuf {
    if let Ok(exe) = std::env::current_exe() {
        let mut cur: Option<&Path> = exe.parent();
        while let Some(dir) = cur {
            if dir.join("symbol_indexer").is_dir() {
                return dir.to_path_buf();
            }
            cur = dir.parent();
        }
    }
    let fallback = PathBuf::from(r"D:\Appz\SuikodenModding\PKCore\tools");
    if fallback.is_dir() {
        return fallback;
    }
    PathBuf::from(".")
}

pub fn default_symbols_db() -> PathBuf {
    tools_dir().join("symbol_indexer").join("symbols.db")
}

pub fn default_suisource_dir() -> PathBuf {
    let p1 = PathBuf::from(r"D:\Appz\SuikodenModding\Suisource");
    if p1.is_dir() {
        return p1;
    }
    let p2 = PathBuf::from(r"D:\Appz\Suisource");
    if p2.is_dir() {
        return p2;
    }
    p1
}

pub fn default_dump_dir() -> PathBuf {
    default_suisource_dir().join("Il2CppDump")
}

pub fn parse_hex_or_dec(s: &str) -> Result<u64> {
    let trimmed = s.trim();
    if let Some(hex) = trimmed
        .strip_prefix("0x")
        .or_else(|| trimmed.strip_prefix("0X"))
    {
        u64::from_str_radix(hex, 16).map_err(|e| anyhow!("Invalid hex address '{}': {}", s, e))
    } else {
        trimmed
            .parse::<u64>()
            .map_err(|e| anyhow!("Invalid address '{}': {}", s, e))
    }
}
