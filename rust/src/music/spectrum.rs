use super::{Bands, Settings, BANDS_HZ};
use rustfft::{num_complex::Complex64, Fft, FftPlanner};
use std::f64::consts::TAU;
use std::sync::Arc;

pub(super) const FFT_SIZE: usize = 2048;
const PCM_SCALE: f64 = 32767.0;

/// FFT, Hann coefficients and the smoothing window are reused for the whole
/// stream. A short audio packet is zero-padded at the end, as in F87Music.
pub(super) struct Spectrum {
    gain: f64,
    bins: [usize; BANDS_HZ.len()],
    window: Vec<f64>,
    fft: Arc<dyn Fft<f64>>,
    data: Vec<Complex64>,
    scratch: Vec<Complex64>,
    history: Vec<Bands>,
    index: usize,
    filled: usize,
}

impl Spectrum {
    pub(super) fn new(settings: Settings, sample_rate: u32) -> Self {
        let fft = FftPlanner::new().plan_fft_forward(FFT_SIZE);
        let window = (0..FFT_SIZE)
            .map(|i| 0.5 * (1.0 - (TAU * i as f64 / (FFT_SIZE - 1) as f64).cos()))
            .collect();
        let bins = BANDS_HZ.map(|hz| {
            let bin = (hz as f64 * FFT_SIZE as f64 / sample_rate as f64).round_ties_even();
            (bin as usize).clamp(1, FFT_SIZE / 2 - 1)
        });
        let frames = 1 + (settings.smooth * 10.0).round_ties_even() as usize;
        Self {
            gain: settings.gain.into(),
            bins,
            window,
            scratch: vec![Complex64::default(); fft.get_inplace_scratch_len()],
            fft,
            data: vec![Complex64::default(); FFT_SIZE],
            history: vec![[0; 23]; frames],
            index: 0,
            filled: 0,
        }
    }

    pub(super) fn process(&mut self, samples: &[f32], channels: usize) -> Bands {
        self.data.fill(Complex64::default());
        for (i, frame) in samples.chunks_exact(channels).take(FFT_SIZE).enumerate() {
            let sum: f64 = frame.iter().copied().map(f64::from).sum();
            self.data[i].re = sum / channels as f64 * PCM_SCALE * self.window[i];
        }
        self.fft
            .process_with_scratch(&mut self.data, &mut self.scratch);

        // Preserve the driver's 20*log10 of the squared magnitude.
        self.history[self.index] = self.bins.map(|bin| {
            let power = self.data[bin].norm_sqr().max(1.0);
            let db = 20.0 * (power / (PCM_SCALE * PCM_SCALE)).log10();
            let level = (db + 60.0) * (100.0 / 60.0) * self.gain;
            level.clamp(0.0, 100.0).round_ties_even() as u8
        });
        self.index = (self.index + 1) % self.history.len();
        self.filled = (self.filled + 1).min(self.history.len());
        std::array::from_fn(|i| {
            let sum: usize = self.history[..self.filled]
                .iter()
                .map(|row| row[i] as usize)
                .sum();
            (sum / self.filled) as u8
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn stereo_fft_and_ring_decay_on_silence() {
        let settings = Settings {
            smooth: 0.1,
            gain: 1.5,
            ..Settings::default()
        };
        let mut spectrum = Spectrum::new(settings, 48_000);
        let samples: Vec<_> = (0..FFT_SIZE)
            .flat_map(|i| [(TAU * 1000.0 * i as f64 / 48_000.0).sin() as f32 * 0.6; 2])
            .collect();
        let bands = spectrum.process(&samples, 2);
        assert_eq!(bands[12], 100);
        assert!(bands[12] > bands[0] && bands[12] > bands[22]);
        assert!(bands.iter().all(|&x| x <= 100));
        assert_eq!(spectrum.process(&[], 2)[12], 50);
        assert_eq!(spectrum.process(&[], 2), [0; 23]);
    }

    #[test]
    fn downmix_cancels_opposite_channels_and_discards_partial_frames() {
        let mut spectrum = Spectrum::new(Settings::default(), 44_100);
        assert_eq!(spectrum.process(&[1.0, -1.0, 0.8, -0.8, 0.5], 2), [0; 23]);
    }
}
