use anyhow::{bail, Result};

#[derive(Debug, Clone)]
pub struct PeSection {
    pub name: String,
    pub virtual_size: u32,
    pub virtual_address: u32,
    pub raw_size: u32,
    pub raw_ptr: u32,
    pub characteristics: u32,
}

#[derive(Debug, Clone)]
pub struct PeImage {
    pub image_base: u64,
    pub sections: Vec<PeSection>,
}

const IMAGE_SCN_MEM_EXECUTE: u32 = 0x20000000;

fn read_u16(data: &[u8], off: usize) -> Option<u16> {
    data.get(off..off + 2)
        .map(|b| u16::from_le_bytes([b[0], b[1]]))
}

fn read_u32(data: &[u8], off: usize) -> Option<u32> {
    data.get(off..off + 4)
        .map(|b| u32::from_le_bytes([b[0], b[1], b[2], b[3]]))
}

fn read_u64(data: &[u8], off: usize) -> Option<u64> {
    data.get(off..off + 8)
        .map(|b| u64::from_le_bytes([b[0], b[1], b[2], b[3], b[4], b[5], b[6], b[7]]))
}

impl PeImage {
    pub fn parse(data: &[u8]) -> Result<Self> {
        if data.len() < 0x40 || &data[0..2] != b"MZ" {
            bail!("Invalid PE file: missing MZ header");
        }
        let pe_off = read_u32(data, 0x3C).ok_or_else(|| anyhow::anyhow!("Truncated DOS header"))? as usize;
        if data.get(pe_off..pe_off + 4) != Some(b"PE\0\0") {
            bail!("Invalid PE signature at 0x{:X}", pe_off);
        }

        let coff_off = pe_off + 4;
        let num_sections =
            read_u16(data, coff_off + 2).ok_or_else(|| anyhow::anyhow!("Truncated COFF header"))? as usize;
        let opt_size =
            read_u16(data, coff_off + 16).ok_or_else(|| anyhow::anyhow!("Truncated COFF header"))? as usize;

        let opt_off = coff_off + 20;
        let magic = read_u16(data, opt_off).unwrap_or(0);
        let image_base = if magic == 0x20B {
            // PE32+
            read_u64(data, opt_off + 24).unwrap_or(crate::config::DEFAULT_IMAGE_BASE)
        } else if magic == 0x10B {
            // PE32
            read_u32(data, opt_off + 28)
                .map(|v| v as u64)
                .unwrap_or(crate::config::DEFAULT_IMAGE_BASE)
        } else {
            crate::config::DEFAULT_IMAGE_BASE
        };

        let sec_table_off = opt_off + opt_size;
        let mut sections = Vec::with_capacity(num_sections);
        for idx in 0..num_sections {
            let off = sec_table_off + idx * 40;
            let Some(hdr) = data.get(off..off + 40) else {
                break;
            };
            if hdr[0] == 0 {
                break;
            }
            let raw_name = &hdr[0..8];
            let end = raw_name.iter().position(|&b| b == 0).unwrap_or(8);
            let name = String::from_utf8_lossy(&raw_name[..end]).into_owned();
            let virtual_size = read_u32(hdr, 8).unwrap_or(0);
            let virtual_address = read_u32(hdr, 12).unwrap_or(0);
            let raw_size = read_u32(hdr, 16).unwrap_or(0);
            let raw_ptr = read_u32(hdr, 20).unwrap_or(0);
            let characteristics = read_u32(hdr, 36).unwrap_or(0);
            sections.push(PeSection {
                name,
                virtual_size,
                virtual_address,
                raw_size,
                raw_ptr,
                characteristics,
            });
        }

        Ok(Self {
            image_base,
            sections,
        })
    }

    pub fn executable_sections(&self) -> Vec<&PeSection> {
        self.sections
            .iter()
            .filter(|s| (s.characteristics & IMAGE_SCN_MEM_EXECUTE) != 0 && s.raw_size > 0)
            .collect()
    }

    pub fn va_to_file_offset(&self, va: u64) -> Option<usize> {
        let rva = va.checked_sub(self.image_base)?;
        for s in &self.sections {
            let sec_start = s.virtual_address as u64;
            let span = s.virtual_size.max(s.raw_size) as u64;
            if rva >= sec_start && rva < sec_start + span {
                let delta = rva - sec_start;
                if delta < s.raw_size as u64 {
                    return Some((s.raw_ptr as u64 + delta) as usize);
                }
            }
        }
        None
    }

    pub fn file_offset_to_va(&self, offset: usize) -> Option<(u64, &str)> {
        let off = offset as u64;
        for s in &self.sections {
            let start = s.raw_ptr as u64;
            let end = start + s.raw_size as u64;
            if off >= start && off < end {
                let va = self.image_base + s.virtual_address as u64 + (off - start);
                return Some((va, s.name.as_str()));
            }
        }
        None
    }
}
