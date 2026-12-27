mod cmd_aliases;
mod cmd_bundle;
mod cmd_disasm;
mod cmd_index;
mod cmd_meta;
mod cmd_mobo;
mod cmd_save;
mod cmd_scan;
mod cmd_sym;
mod cmd_unused_text;
mod config;
mod pe;
mod symbol_db;

use anyhow::Result;
use clap::{Parser, Subcommand};

#[derive(Parser)]
#[command(
    name = "suikotool",
    version,
    about = "Native Rust CLI suite for Suikoden I & II HD Remaster modding"
)]
pub struct Cli {
    #[command(subcommand)]
    pub command: Commands,
}

#[derive(Subcommand)]
pub enum Commands {
    /// Query decompiled C# symbols, native IL2CPP symbols, maps, and game entities
    Sym(cmd_sym::SymArgs),
    /// Disassemble GameAssembly.dll x86_64 instructions with symbol annotations
    Disasm(cmd_disasm::DisasmArgs),
    /// Scan GameAssembly.dll for relative calls and hex/wildcard byte patterns
    Scan(cmd_scan::ScanArgs),
    /// Query Mobobehaviour map JSONs, flags, opcodes, and dialogue text
    Mobo(cmd_mobo::MoboArgs),
    /// Query IL2CPP script.json methods and stringliteral.json literals
    Meta(cmd_meta::MetaArgs),
    /// Inspect and diff decrypted Suikoden I & II save files
    Save(cmd_save::SaveArgs),
    /// Build or rebuild the symbols.db SQLite index
    Index(cmd_index::IndexArgs),
    /// Generate cross-language PortraitNameAliases.json from extracted TextAsset tables
    Aliases(cmd_aliases::AliasesArgs),
    /// Static analysis of unused Suikoden II English map dialogue IDs
    UnusedText(cmd_unused_text::UnusedTextArgs),
    /// Resolve Unity Addressables keys to .bundle filenames from catalog.json
    Bundle(cmd_bundle::BundleArgs),
}

fn main() -> Result<()> {
    let cli = Cli::parse();
    match cli.command {
        Commands::Sym(args) => cmd_sym::run(args),
        Commands::Disasm(args) => cmd_disasm::run(args),
        Commands::Scan(args) => cmd_scan::run(args),
        Commands::Mobo(args) => cmd_mobo::run(args),
        Commands::Meta(args) => cmd_meta::run(args),
        Commands::Save(args) => cmd_save::run(args),
        Commands::Index(args) => cmd_index::run(args),
        Commands::Aliases(args) => cmd_aliases::run(args),
        Commands::UnusedText(args) => cmd_unused_text::run(args),
        Commands::Bundle(args) => cmd_bundle::run(args),
    }
}
