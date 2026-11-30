use anyhow::Result;
use rusqlite::{params, Connection, OpenFlags};
use std::path::Path;

pub fn open_readonly(db_path: &Path) -> Result<Option<Connection>> {
    if !db_path.is_file() {
        return Ok(None);
    }
    let conn = Connection::open_with_flags(
        db_path,
        OpenFlags::SQLITE_OPEN_READ_ONLY | OpenFlags::SQLITE_OPEN_NO_MUTEX,
    )?;
    conn.execute_batch("PRAGMA mmap_size = 268435456; PRAGMA query_only = ON;")?;
    Ok(Some(conn))
}

pub fn resolve_va_exact_or_containing(conn: &Connection, va: u64) -> Option<String> {
    let va_i64 = va as i64;
    // Exact match in native_symbols
    if let Ok(sym) = conn.query_row(
        "SELECT full_symbol FROM native_symbols WHERE address_int = ?1 LIMIT 1",
        params![va_i64],
        |row| row.get::<_, String>(0),
    ) {
        return Some(sym);
    }

    // Exact match in il2cpp_methods (if present)
    if let Ok(sym) = conn.query_row(
        "SELECT name FROM il2cpp_methods WHERE va = ?1 LIMIT 1",
        params![va_i64],
        |row| row.get::<_, String>(0),
    ) {
        return Some(sym);
    }

    // Containing procedure in native_symbols (within 0x2000 bytes)
    if let Ok((base_va, sym)) = conn.query_row(
        "SELECT address_int, full_symbol FROM native_symbols WHERE address_int <= ?1 ORDER BY address_int DESC LIMIT 1",
        params![va_i64],
        |row| Ok((row.get::<_, i64>(0)?, row.get::<_, String>(1)?)),
    ) {
        let offset = va_i64 - base_va;
        if offset > 0 && offset < 0x2000 {
            return Some(format!("{}+0x{:X}", sym, offset));
        }
    }

    // Fallback containing procedure in il2cpp_methods
    if let Ok((base_va, sym)) = conn.query_row(
        "SELECT va, name FROM il2cpp_methods WHERE va <= ?1 ORDER BY va DESC LIMIT 1",
        params![va_i64],
        |row| Ok((row.get::<_, i64>(0)?, row.get::<_, String>(1)?)),
    ) {
        let offset = va_i64 - base_va;
        if offset > 0 && offset < 0x2000 {
            return Some(format!("{}+0x{:X}", sym, offset));
        }
    }

    None
}

pub fn resolve_string_literal(conn: &Connection, rva_or_va: u64, image_base: u64) -> Option<String> {
    let rva = if rva_or_va >= image_base {
        rva_or_va - image_base
    } else {
        rva_or_va
    };
    let rva_i64 = rva as i64;
    let va_i64 = (image_base + rva) as i64;
    conn.query_row(
        "SELECT value FROM string_literals WHERE address_int = ?1 OR address_int = ?2 LIMIT 1",
        params![rva_i64, va_i64],
        |row| row.get::<_, String>(0),
    )
    .ok()
}
