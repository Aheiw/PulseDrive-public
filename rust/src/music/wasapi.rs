//! Default render endpoint only. No audio buffers leave this worker thread.
use super::spectrum::{Spectrum, FFT_SIZE};
use super::{Bands, Monitor, Settings};
use anyhow::{ensure, Context, Result};
use std::mem::size_of;
use std::ptr;
use std::time::{Duration, Instant};
use windows::Win32::Media::{
    Audio::{
        eMultimedia, eRender, Endpoints::IAudioMeterInformation, IAudioCaptureClient, IAudioClient,
        IMMDevice, IMMDeviceEnumerator, MMDeviceEnumerator, AUDCLNT_BUFFERFLAGS_SILENT,
        AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK, WAVEFORMATEX, WAVEFORMATEXTENSIBLE,
    },
    KernelStreaming::WAVE_FORMAT_EXTENSIBLE,
    Multimedia::{KSDATAFORMAT_SUBTYPE_IEEE_FLOAT, WAVE_FORMAT_IEEE_FLOAT},
};
use windows::Win32::System::Com::{
    CoCreateInstance, CoInitializeEx, CoTaskMemFree, CoUninitialize, CLSCTX_ALL,
    COINIT_MULTITHREADED,
};

struct Apartment;

impl Drop for Apartment {
    fn drop(&mut self) {
        // SAFETY: constructed after a successful CoInitializeEx on this worker.
        unsafe { CoUninitialize() }
    }
}

pub(super) struct Output {
    devices: IMMDeviceEnumerator,
    active: Endpoint,
    settings: Settings,
    checked: Instant,
    // Drop the COM interfaces before uninitializing their apartment.
    _apartment: Apartment,
}

impl Output {
    pub(super) fn open(settings: Settings) -> Result<Self> {
        // SAFETY: all COM access stays on this thread until Output drops.
        unsafe { CoInitializeEx(None, COINIT_MULTITHREADED).ok()? };
        let apartment = Apartment;
        let devices: IMMDeviceEnumerator =
            unsafe { CoCreateInstance(&MMDeviceEnumerator, None, CLSCTX_ALL)? };
        let (device, id) = default_device(&devices)?;
        let active = Endpoint::open(device, id, settings)?;
        Ok(Self {
            devices,
            active,
            settings,
            checked: Instant::now(),
            _apartment: apartment,
        })
    }

    pub(super) fn read(&mut self) -> Result<Monitor> {
        if self.checked.elapsed() >= Duration::from_secs(1) {
            let (device, id) = default_device(&self.devices)?;
            if id != self.active.id {
                self.active = Endpoint::open(device, id, self.settings)?;
            }
            self.checked = Instant::now();
        }
        let peak = unsafe { self.active.meter.GetPeakValue() }.context("无法读取系统输出峰值")?;
        ensure!((0.0..=1.0).contains(&peak), "系统音量读数异常");
        let bands = self
            .active
            .loopback
            .as_mut()
            .map(Loopback::read)
            .transpose()?;
        Ok(Monitor { peak, bands })
    }
}

fn default_device(devices: &IMMDeviceEnumerator) -> Result<(IMMDevice, String)> {
    let device = unsafe { devices.GetDefaultAudioEndpoint(eRender, eMultimedia) }
        .context("无法打开默认播放设备")?;
    // SAFETY: GetId allocates a null-terminated UTF-16 string with CoTaskMemAlloc.
    let raw = unsafe { device.GetId()? };
    let id = unsafe { raw.to_string() };
    unsafe { CoTaskMemFree(Some(raw.0.cast())) };
    Ok((device, id?))
}

struct Endpoint {
    id: String,
    meter: IAudioMeterInformation,
    loopback: Option<Loopback>,
}

impl Endpoint {
    fn open(device: IMMDevice, id: String, settings: Settings) -> Result<Self> {
        let meter = unsafe { device.Activate(CLSCTX_ALL, None) }.context("系统输出峰值不可用")?;
        // Devices without a compatible loopback stream still expose peak levels.
        let loopback = Loopback::open(&device, settings).ok();
        Ok(Self {
            id,
            meter,
            loopback,
        })
    }
}

struct Loopback {
    capture: IAudioCaptureClient,
    client: IAudioClient,
    channels: usize,
    samples: Vec<f32>,
    spectrum: Spectrum,
}

impl Loopback {
    fn open(device: &IMMDevice, settings: Settings) -> Result<Self> {
        let client: IAudioClient = unsafe { device.Activate(CLSCTX_ALL, None)? };
        let format = unsafe { client.GetMixFormat()? };
        ensure!(!format.is_null(), "播放设备未返回混音格式");
        // SAFETY: GetMixFormat owns a WAVEFORMATEX and cbSize bytes of extension.
        // Initialize borrows this buffer only for the duration of the call.
        let header = unsafe { *format };
        let extended = u32::from(header.wFormatTag) == WAVE_FORMAT_EXTENSIBLE
            && usize::from(header.cbSize)
                >= size_of::<WAVEFORMATEXTENSIBLE>() - size_of::<WAVEFORMATEX>();
        let is_float = u32::from(header.wFormatTag) == WAVE_FORMAT_IEEE_FLOAT
            || (extended && {
                let subformat = unsafe { (*format.cast::<WAVEFORMATEXTENSIBLE>()).SubFormat };
                subformat == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT
            });
        let channels = usize::from(header.nChannels);
        let compatible = is_float
            && header.wBitsPerSample == 32
            && (1..=32).contains(&channels)
            && usize::from(header.nBlockAlign) == channels * size_of::<f32>()
            && header.nSamplesPerSec > 0;
        let initialized = compatible.then(|| unsafe {
            client.Initialize(
                AUDCLNT_SHAREMODE_SHARED,
                AUDCLNT_STREAMFLAGS_LOOPBACK,
                10_000_000,
                0,
                format,
                None,
            )
        });
        unsafe { CoTaskMemFree(Some(format.cast())) };
        initialized.context("播放设备混音格式不支持频谱分析")??;
        let capture = unsafe { client.GetService()? };
        let spectrum = Spectrum::new(settings, header.nSamplesPerSec);
        unsafe { client.Start()? };
        Ok(Self {
            capture,
            client,
            channels,
            samples: vec![0.0; FFT_SIZE * channels],
            spectrum,
        })
    }

    fn read(&mut self) -> Result<Bands> {
        // Limit the drain to the packets already available. A busy output
        // endpoint must not indefinitely delay keyboard stop or verification.
        let mut count = 0;
        for _ in 0..128 {
            if unsafe { self.capture.GetNextPacketSize()? } == 0 {
                break;
            }
            let mut data = ptr::null_mut();
            let mut frames = 0;
            let mut flags = 0;
            unsafe {
                self.capture
                    .GetBuffer(&mut data, &mut frames, &mut flags, None, None)?
            };
            if frames == 0 {
                break;
            }
            let silent = flags & AUDCLNT_BUFFERFLAGS_SILENT.0 as u32 != 0;
            count = 0;
            if !silent && !data.is_null() {
                count = (frames as usize).min(FFT_SIZE) * self.channels;
                // SAFETY: the validated mix format is interleaved float32. Copy
                // bytes to avoid assuming alignment of the WASAPI buffer. No
                // borrowed pointer survives ReleaseBuffer.
                unsafe {
                    ptr::copy_nonoverlapping(
                        data,
                        self.samples.as_mut_ptr().cast::<u8>(),
                        count * size_of::<f32>(),
                    );
                }
            }
            unsafe { self.capture.ReleaseBuffer(frames)? };
            ensure!(silent || !data.is_null(), "播放设备返回无效音频缓冲区");
        }
        Ok(self.spectrum.process(&self.samples[..count], self.channels))
    }
}

impl Drop for Loopback {
    fn drop(&mut self) {
        let _ = unsafe { self.client.Stop() };
    }
}
