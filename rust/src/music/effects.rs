use super::{Bands, Monitor, Settings, FIXED_RGB};
use crate::aula::KEYS;
use std::sync::LazyLock;

const PALETTE: [u32; 7] = [
    0x0000FF, 0xFF00FF, 0x00FFFF, 0xFFFF00, 0xFF0000, 0x00FF00, 0x0080FF,
];

// Zones follow the original F87Music layout definitions, using canonical
// key labels. Each colon advances one step up a bar. Some steps overlap.
type Zone = Vec<usize>;
fn zone(labels: &str) -> Zone {
    labels
        .split_ascii_whitespace()
        .map(|name| {
            KEYS.iter()
                .find(|key| key.label == name)
                .unwrap_or_else(|| panic!("F87 灯光区域键名无效：{name}"))
                .slot
        })
        .collect()
}

static BARS: LazyLock<[Vec<Zone>; 11]> = LazyLock::new(|| {
    [
        "LCtrl LWin:LShift:CapsLock:Tab Q:` 1:Esc",
        "LAlt:Z X:A S:Q W:2 3:F1 F2",
        "C V:D F:E R:4 5:F3 F4",
        "Space:B:G H:T Y:6 7:F5 F6",
        "N M:J K:U I:8 9:F7",
        "RAlt:, .:L:O P:0:F8",
        "FN:/:; ':P [:- =:F9 F10",
        "App RCtrl:RShift:Enter:] \\:Backspace:F11 F12",
        "Left:Left:Left:Delete:Insert:PrtSc",
        "Down:Up:Up:End:Home:SrcLock",
        "Right:Right:Right:PgDn:PgUp:Pause",
    ]
    .map(|column| column.split(':').map(zone).collect())
});

static RINGS: LazyLock<[Zone; 9]> = LazyLock::new(|| {
    [
        "U",
        "7 8 Y I H J",
        "F6 6 T G B N M K O 9",
        "F5 5 R F V Space , L P 0 F7",
        "F4 4 E D C . ; [ - F8",
        "F3 3 W S X RAlt / ' ] = F9",
        "F2 2 Q A Z LAlt FN App RCtrl RShift Enter \\ Backspace F10 F11",
        "F1 Left Up End Home Insert F12 PrtSc",
        "1 Down Right PgDn PgUp SrcLock Pause",
    ]
    .map(zone)
});

static COLUMNS: LazyLock<[Zone; 16]> = LazyLock::new(|| {
    [
        "Esc ` Tab CapsLock LShift LCtrl LWin",
        "1 Q A Z LAlt",
        "F1 2 W S X",
        "F2 3 E D C",
        "F3 4 R F V",
        "F4 5 T G B Space",
        "6 Y H N",
        "F5 7 U J M",
        "F6 8 I K ,",
        "F7 9 O L . RAlt",
        "F8 0 P ; / FN",
        "F9 - [ ' App F10 = ]",
        "F11 F12 Backspace \\ Enter RShift RCtrl",
        "PrtSc Insert Delete Left",
        "SrcLock Home End Up Down",
        "Pause PgUp PgDn Right",
    ]
    .map(zone)
});

/// An LED can occur in several zones. Overpainting changes its color but
/// preserves its original position within the ordered command-08 groups.
struct Frame {
    positions: [u8; 128],
    pixels: Vec<(u8, u32)>,
}

impl Frame {
    fn new() -> Self {
        Self {
            positions: [0; 128],
            pixels: Vec::with_capacity(KEYS.len()),
        }
    }

    fn set(&mut self, slot: usize, rgb: u32) {
        let position = &mut self.positions[slot];
        if *position == 0 {
            self.pixels.push((slot as u8, rgb));
            *position = self.pixels.len() as u8;
        } else {
            self.pixels[*position as usize - 1].1 = rgb;
        }
    }

    fn pack(mut self) -> Vec<u8> {
        const MAX_PAYLOAD: usize = 200;
        if self.pixels.is_empty() {
            return vec![0; 3];
        }
        self.pixels.sort_by_key(|pixel| pixel.1);
        let mut payload = Vec::with_capacity(MAX_PAYLOAD);
        for group in self.pixels.chunk_by(|a, b| a.1 == b.1) {
            let count = group
                .len()
                .min(MAX_PAYLOAD.saturating_sub(payload.len() + 4));
            if count == 0 {
                break;
            }
            payload.extend_from_slice(&group[0].1.to_be_bytes()[1..]);
            payload.push(count as u8);
            payload.extend(group[..count].iter().map(|pixel| pixel.0));
        }
        payload
    }
}

fn dim(rgb: u32, ratio: f64) -> u32 {
    let mut bytes = rgb.to_be_bytes();
    for channel in &mut bytes[1..] {
        *channel = (f64::from(*channel) * ratio).round_ties_even() as u8;
    }
    u32::from_be_bytes(bytes)
}

/// Fade only the fractional part of a column's last step.
fn steps(level: u8, size: usize) -> impl Iterator<Item = (usize, f64)> {
    let exact = level as f64 * size as f64 / 100.0;
    let lit = (exact.ceil() as usize).min(size);
    let fraction = exact.fract();
    (0..lit).map(move |step| {
        let partial = step + 1 == lit && fraction > 0.01 && fraction < 0.99;
        (step, if partial { fraction } else { 1.0 })
    })
}

pub(super) struct Animation {
    settings: Settings,
    color: Option<u32>,
    tick: usize,
    palette_phase: usize,
    scalar_level: f64,
    decay: u8,
    previous: u8,
    rising: bool,
    flash: u8,
    bloom: [u16; 4],
    bloom_color: u32,
    drops: [Option<usize>; 16],
    history: Bands,
    angle: i16,
    marquee: usize,
}

impl Animation {
    pub(super) fn new(settings: Settings) -> Self {
        Self {
            settings,
            color: settings.color.checked_sub(1).map(|i| FIXED_RGB[i]),
            tick: 0,
            palette_phase: 0,
            scalar_level: 0.0,
            decay: 0,
            previous: 0,
            rising: false,
            flash: 0,
            bloom: [0; 4],
            bloom_color: 0,
            drops: [None; 16],
            history: [0; 23],
            angle: 360,
            marquee: 0,
        }
    }

    fn rgb(&self, seed: usize) -> u32 {
        self.color
            .unwrap_or(PALETTE[(seed + self.palette_phase) % PALETTE.len()])
    }

    fn peak_bands(&mut self, peak: f32) -> Bands {
        let smooth = f64::from(self.settings.smooth);
        let target = (f64::from(peak) * f64::from(self.settings.gain)).min(1.0);
        self.scalar_level = smooth * self.scalar_level + (1.0 - smooth) * target;
        let level = (self.scalar_level * 100.0).round_ties_even();
        std::array::from_fn(|i| (level * (1.0 - i as f64 * 0.025)).round_ties_even() as u8)
    }

    pub(super) fn frame(&mut self, monitor: Monitor) -> Vec<u8> {
        let bands = monitor
            .bands
            .unwrap_or_else(|| self.peak_bands(monitor.peak));
        self.tick = (self.tick + 1) % 86400;
        if self.tick % 5 == 0 {
            self.palette_phase = (self.palette_phase + 1) % PALETTE.len();
        }
        let mut frame = Frame::new();
        match self.settings.mode + 1 {
            1 => self.bars(&mut frame, &bands, 0),
            2 => {
                self.decay = bands[1].max(self.decay.saturating_sub(5));
                self.column(&mut frame, &RINGS[..], self.decay, 0);
            }
            3 => {
                for (col, keys) in COLUMNS.iter().enumerate() {
                    for (row, brightness) in steps(bands[col], keys.len()) {
                        frame.set(keys[row], dim(self.rgb(col + row), brightness));
                    }
                }
            }
            4 => self.whole_field(&mut frame, &bands),
            5 => {
                self.history.rotate_right(1);
                self.history[0] = bands[1];
                self.bars(&mut frame, &self.history, 1);
            }
            6 => self.bloom(&mut frame, bands[1]),
            7 => self.bars(&mut frame, &bands, 2),
            8 => self.rain(&mut frame, &bands),
            9 => self.wave(&mut frame, &bands),
            10 => self.ray(&mut frame, bands[1]),
            11 => {
                frame.set(KEYS[self.marquee].slot, self.color.unwrap_or(0x00FF00));
                self.marquee = (self.marquee + 1) % KEYS.len();
            }
            _ => unreachable!("validated music mode"),
        }
        frame.pack()
    }

    fn column(&self, frame: &mut Frame, zones: &[Zone], level: u8, seed: usize) {
        for (row, brightness) in steps(level, zones.len()) {
            let color = dim(self.rgb(seed + row), brightness);
            for &slot in &zones[row] {
                frame.set(slot, color);
            }
        }
    }

    fn bars(&self, frame: &mut Frame, bands: &Bands, shift: usize) {
        for (col, zones) in BARS.iter().enumerate() {
            self.column(frame, zones, bands[col], col + shift);
        }
    }

    fn whole_field(&mut self, frame: &mut Frame, bands: &Bands) {
        let level = if bands[2] == 0 { bands[12] } else { bands[2] };
        self.decay = level.max(self.decay.saturating_sub(10));
        if self.decay == 0 {
            return;
        }
        let color = self.color.unwrap_or(match self.decay {
            0..=40 => 0xFF0000,
            41..=50 => 0xFFFF00,
            51..=60 => 0x00FF00,
            61..=70 => 0x00FFFF,
            71..=80 => 0x0080FF,
            81..=90 => 0xFF00FF,
            _ => 0x0000FF,
        });
        let rgb = dim(color, f64::from(self.decay) / 100.0);
        for key in &KEYS {
            frame.set(key.slot, rgb);
        }
    }

    // The beat fires when the rising edge ends above the effect's threshold.
    fn beat(&mut self, level: u8, threshold: u8) -> bool {
        let rising = level > self.previous;
        let trigger = self.rising && !rising && level >= threshold;
        self.previous = level;
        self.rising = rising;
        trigger
    }

    fn bloom(&mut self, frame: &mut Frame, level: u8) {
        if self.beat(level, 50) {
            self.flash = 4.max(level / 12);
            let x = (self.tick * 37 % 300) as u16;
            let y = (self.tick * 17 % 120) as u16;
            let size = u16::from(level);
            self.bloom = [x, y, x + 160 + size * 2, y + 80 + size];
            self.bloom_color = self.color.unwrap_or(PALETTE[self.tick % PALETTE.len()]);
        }
        if self.flash > 0 {
            self.flash -= 1;
            let [left, top, right, bottom] = self.bloom;
            for key in &KEYS {
                if key.left >= left && key.right <= right && key.top >= top && key.bottom <= bottom
                {
                    frame.set(key.slot, self.bloom_color);
                }
            }
        } else if level > 5 {
            let col = self.tick * 3 % COLUMNS.len();
            let keys = &COLUMNS[col];
            frame.set(keys[self.tick % keys.len()], self.rgb(col));
        }
    }

    fn rain(&mut self, frame: &mut Frame, bands: &Bands) {
        if self.beat(bands[2], 60) && self.flash == 0 {
            self.flash = 2;
        }
        if self.flash > 0 {
            self.flash -= 1;
            for (i, key) in KEYS.iter().enumerate() {
                frame.set(key.slot, self.rgb(i + 1));
            }
            return;
        }
        for (col, keys) in COLUMNS.iter().enumerate() {
            let drop = self.drops[col].or_else(|| (bands[col] > 15).then_some(0));
            if let Some(row) = drop {
                frame.set(keys[row], self.rgb(col + row));
                self.drops[col] = (row + 1 < keys.len()).then_some(row + 1);
            }
        }
    }

    fn wave(&self, frame: &mut Frame, bands: &Bands) {
        for (col, keys) in COLUMNS.iter().enumerate() {
            let level = (f64::from(bands[col]) * 1.3).round_ties_even().min(100.0);
            let middle = keys.len() / 2;
            let span = (level * middle as f64 / 100.0).ceil() as usize;
            for d in 0..span {
                let rgb = self.rgb(col + d);
                frame.set(keys[middle - d], rgb);
                frame.set(keys[middle + d], rgb);
            }
        }
    }

    fn ray(&mut self, frame: &mut Frame, level: u8) {
        if level == 0 {
            return;
        }
        let radius = 320.0 * f64::from(level) / 100.0;
        let (sin, cos) = (f64::from(self.angle) * (std::f64::consts::PI / 360.0)).sin_cos();
        for (i, key) in KEYS.iter().enumerate() {
            let x = f64::from(key.left + key.right) * 0.5 - 310.0;
            let y = f64::from(key.top + key.bottom) * 0.5 - 115.0;
            let length = x * cos + y * sin;
            let distance = (-x * sin + y * cos).abs();
            if (0.0..=radius).contains(&length) && distance < 28.0 {
                frame.set(key.slot, self.rgb(i + 1));
            }
        }
        self.angle = if self.angle == 0 {
            720
        } else {
            self.angle - 20
        };
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use sha2::{Digest, Sha256};

    #[test]
    fn matches_original_application_for_all_eleven_modes() {
        // Reference outputs from PulseDrive.Core F87Music.RenderBands.
        // Hash length-prefixed frames so both group order and timing matter.
        let expected = [
            "64730782B436EDE5CFDBD5560E1F1463D2B8322987A61C8A8C3168D765407CF3",
            "B74F21B417979E944E1E956657D8050DE77BE2E18A480D513809641525EEB845",
            "82E27949E4BE668C1DE3DF3DAD888F845EB5016757160175F92C654C82EEF3FE",
            "26FAE1CE5E648E7A7F89EC6A23AF7E6E8243DDF9C35AB215D39BC544C47DAFFD",
            "2174A3C2B83C94083560B17783945EABC0C7F34CAE7DFA0C47C88771E61122C4",
            "051BB066849152A67B38DFDA28972EA08F9CC593D843E6DFD81E61E2976760AF",
            "5621B3B5E4CCA2F9C739F3FA32A42433F4FDDC9744AA25CBE3645FE50BA73422",
            "83349204491713ACAB5D20E53BDD7132A0A01D91E6F8408C4E3E1325CEA6C409",
            "7B76814142DFAA9C55E745D6AFA1CBBEBE51CA77AE9201E79766C8440ED8B962",
            "60A3EEC726A1C3A1A39BD33B4218E18CD6B6AFF8B3E8AB8056D771B4584257CB",
            "CA8092ADB768C9FAC9AD77DBCEC9476E2E0A3CFCFFF490C5F4CB8CE0BB2CE8B0",
        ];
        for (mode, expected) in expected.iter().enumerate() {
            let mut animation = Animation::new(Settings {
                mode,
                ..Settings::default()
            });
            let mut hash = Sha256::new();
            for step in 0..48 {
                let bands = std::array::from_fn(|i| {
                    if step % 13 == 0 {
                        0
                    } else {
                        ((step * 37 + i * 17) % 101) as u8
                    }
                });
                let payload = animation.frame(Monitor {
                    peak: 0.0,
                    bands: Some(bands),
                });
                assert!(payload.len() <= 200);
                hash.update([payload.len() as u8]);
                hash.update(&payload);
            }
            assert_eq!(
                format!("{:X}", hash.finalize()),
                *expected,
                "mode {}",
                mode + 1
            );
        }
    }

    #[test]
    fn peak_fallback_and_fixed_color_use_the_selected_gain() {
        let mut animation = Animation::new(Settings {
            mode: 3,
            color: 8,
            gain: 2.0,
            smooth: 0.0,
        });
        assert_eq!(animation.frame(Monitor::default()), [0; 3]);
        let frame = animation.frame(Monitor {
            peak: 0.25,
            bands: None,
        });
        // The 100 Hz band has a 0.95 tilt, rounded to 48% of white.
        assert_eq!(&frame[..4], &[122, 122, 122, 87]);
    }
}
