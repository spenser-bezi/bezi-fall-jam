"""Makes feminine versions of the hunter voice callouts: SFX_HunterVoice_NN.wav -> SFX_HunterVoice_F_NN.wav.

Run with Blender's bundled Python (it has numpy; nothing else is needed):
    /Applications/Blender.app/Contents/Resources/<version>/python/bin/python3.13 scripts/audio/feminize_voice.py

Raises the pitch with a phase vocoder (same duration), aiming each clip's median pitch at TARGET_PITCH_HZ (ratio
kept within PITCH_RATIO_RANGE so deep lines and shouts both land in a female range without heavy artifacts), then
moves the formants back down so they end up raised by only FORMANT_RATIO: a male voice shifted up with its formants carried along sounds like a chipmunk,
while a female voice has a higher pitch and only somewhat higher formants. Formants are handled per frame with a
cepstrally smoothed spectral envelope. The originals are left untouched.
"""
import glob
import os
import sys
import wave

import numpy as np

SFX_DIR = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "..", "..",
                                        "bezi-fall-jam-unity", "Assets", "_Project", "Audio", "SFX"))
TARGET_PITCH_HZ = 190.0  # typical female speaking pitch
PITCH_RATIO_RANGE = (1.45, 1.8)   # about +6.4 to +10 semitones
FORMANT_RATIO = 1.16     # formants end up 16% higher
N_FFT = 2048
HOP = 256
LIFTER = 50              # cepstral coefficients kept for the envelope (well under the pitch period)
MAX_CUT = 8.0            # formant correction may attenuate a bin by up to this factor...
MAX_BOOST = 3.0          # ...but boost it by at most this much (so background noise is not pumped up)
QUIET_FRAME = 0.01       # frames below this share of the loudest frame's energy are left alone


def read_wav(path):
    with wave.open(path) as handle:
        if handle.getsampwidth() != 2 or handle.getnchannels() != 1:
            raise ValueError(f"{path}: expected 16-bit mono")
        rate = handle.getframerate()
        data = np.frombuffer(handle.readframes(handle.getnframes()), dtype=np.int16).astype(np.float64) / 32768.0
    return data, rate


def write_wav(path, data, rate):
    pcm = np.clip(np.round(data * 32767.0), -32768, 32767).astype(np.int16)
    with wave.open(path, "wb") as handle:
        handle.setnchannels(1)
        handle.setsampwidth(2)
        handle.setframerate(rate)
        handle.writeframes(pcm.tobytes())


WINDOW = np.hanning(N_FFT + 1)[:-1]


def stft(x):
    padded = np.pad(x, (N_FFT // 2, N_FFT // 2 + N_FFT))
    count = 1 + (len(padded) - N_FFT) // HOP
    frames = np.stack([padded[i * HOP:i * HOP + N_FFT] * WINDOW for i in range(count)], axis=1)
    return np.fft.rfft(frames, axis=0)


def istft(spectrum, length):
    frames = np.fft.irfft(spectrum, n=N_FFT, axis=0) * WINDOW[:, None]
    total = N_FFT + HOP * (spectrum.shape[1] - 1)
    out = np.zeros(total)
    norm = np.zeros(total)
    for i in range(spectrum.shape[1]):
        out[i * HOP:i * HOP + N_FFT] += frames[:, i]
        norm[i * HOP:i * HOP + N_FFT] += WINDOW ** 2
    out /= np.maximum(norm, 1e-8)
    return out[N_FFT // 2:N_FFT // 2 + length]


def phase_vocoder(spectrum, rate):
    """Time-stretches a spectrogram by 1/rate (rate < 1 makes it longer)."""
    bins = spectrum.shape[0]
    steps = np.arange(0, spectrum.shape[1] - 1, rate)
    expected = 2.0 * np.pi * HOP * np.arange(bins) / N_FFT
    phase = np.angle(spectrum[:, 0])
    out = np.zeros((bins, len(steps)), dtype=complex)
    for t, step in enumerate(steps):
        i = int(step)
        frac = step - i
        left, right = spectrum[:, i], spectrum[:, i + 1]
        magnitude = (1.0 - frac) * np.abs(left) + frac * np.abs(right)
        out[:, t] = magnitude * np.exp(1j * phase)
        delta = np.angle(right) - np.angle(left) - expected
        delta -= 2.0 * np.pi * np.round(delta / (2.0 * np.pi))
        phase += expected + delta
    return out


def resample(x, length):
    """Band-limited resampling to an exact length (ideal low-pass via the FFT)."""
    spectrum = np.fft.rfft(x)
    keep = length // 2 + 1
    if keep <= len(spectrum):
        spectrum = spectrum[:keep]
    else:
        spectrum = np.pad(spectrum, (0, keep - len(spectrum)))
    return np.fft.irfft(spectrum, n=length) * (length / len(x))


def envelope(magnitude):
    """Log spectral envelope per frame (cepstral liftering)."""
    cepstrum = np.fft.irfft(np.log(magnitude + 1e-9), n=N_FFT, axis=0)
    cepstrum[LIFTER:N_FFT - LIFTER] = 0.0
    return np.fft.rfft(cepstrum, n=N_FFT, axis=0).real


def median_pitch(x, rate):
    """Median fundamental frequency of the voiced 40 ms frames (autocorrelation), or None."""
    size, hop = int(0.04 * rate), int(0.01 * rate)
    window = np.hanning(size)
    pitches = []
    for start in range(0, len(x) - size, hop):
        frame = x[start:start + size] * window
        if np.sqrt(np.mean(frame ** 2)) < 0.02:
            continue
        corr = np.correlate(frame, frame, "full")[size - 1:]
        low, high = int(rate / 450), int(rate / 70)
        lag = low + int(np.argmax(corr[low:high]))
        if corr[lag] > 0.4 * corr[0]:
            pitches.append(rate / lag)
    return float(np.median(pitches)) if pitches else None


def feminize(x, rate):
    pitch = median_pitch(x, rate)
    ratio = PITCH_RATIO_RANGE[0] if pitch is None else float(np.clip(TARGET_PITCH_HZ / pitch, *PITCH_RATIO_RANGE))
    original = stft(x)
    stretched = istft(phase_vocoder(original, 1.0 / ratio), int(round(len(x) * ratio)))
    shifted = resample(stretched, len(x))  # pitch and formants both up by PITCH_RATIO, same duration

    shifted_spec = stft(shifted)
    frames = min(original.shape[1], shifted_spec.shape[1])
    original, shifted_spec = original[:, :frames], shifted_spec[:, :frames]
    env_original = envelope(np.abs(original))
    env_shifted = envelope(np.abs(shifted_spec))
    bins = np.arange(original.shape[0], dtype=float)
    target = np.stack([np.interp(bins / FORMANT_RATIO, bins, env_original[:, t]) for t in range(frames)], axis=1)
    gain = np.clip(np.exp(target - env_shifted), 1.0 / MAX_CUT, MAX_BOOST)
    energy = np.sum(np.abs(shifted_spec) ** 2, axis=0)
    gain[:, energy < QUIET_FRAME * np.max(energy)] = 1.0
    out = istft(shifted_spec * gain, len(x))

    # Match loudness (RMS) to the original rather than peaks: the shifted signal is less peaky, so peak
    # matching would make it louder. Never let it clip.
    rms_in, rms_out = np.sqrt(np.mean(x ** 2)), np.sqrt(np.mean(out ** 2))
    if rms_out > 0:
        out = out * (rms_in / rms_out)
    peak = np.max(np.abs(out))
    if peak > 0.98:
        out = out * (0.98 / peak)
    return out, ratio


def main():
    sources = sorted(p for p in glob.glob(os.path.join(SFX_DIR, "SFX_HunterVoice_*.wav")) if "_F_" not in p)
    if not sources:
        sys.exit(f"no hunter voice clips in {SFX_DIR}")
    for path in sources:
        data, rate = read_wav(path)
        out_path = path.replace("SFX_HunterVoice_", "SFX_HunterVoice_F_")
        result, ratio = feminize(data, rate)
        write_wav(out_path, result, rate)
        print(f"wrote {os.path.basename(out_path)} ({len(data) / rate:.2f} s, pitch x{ratio:.2f})")


if __name__ == "__main__":
    main()
