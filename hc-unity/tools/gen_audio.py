"""HC P2 임시 사운드 생성기.
스테이지 곡 하나를 스템 2개로 나눈다 (사양: 플랫포머 = 베이스만, 전투 = 루프에 악기 레이어 추가).
128 BPM, 64박 = 정확히 30초. 두 스템 길이가 샘플 단위로 같아야 루프 싱크가 유지된다.
실행: python3 tools/gen_audio.py
"""
import os, wave
import numpy as np

SR = 44100
BPM = 128
BEATS = 64
SPB = 60 / BPM
N = int(round(BEATS * SPB * SR))  # 1,323,000
OUT = os.path.join(os.path.dirname(__file__), '..', 'Assets', 'HC', 'Resources', 'HC', 'Audio')
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(3)

def mtof(m): return 440.0 * 2 ** ((m - 69) / 12)
def t_(d): return np.arange(int(d * SR)) / SR
def env(d, a=0.003, k=8.0):
    t = t_(d); e = np.exp(-t * k); n = max(1, int(a * SR)); e[:n] *= np.linspace(0, 1, n); return e

def add(buf, start_s, sig):
    i = int(round(start_s * SR))
    end = i + len(sig)
    if end <= len(buf): buf[i:end] += sig
    else:
        cut = len(buf) - i; buf[i:] += sig[:cut]; buf[:len(sig) - cut] += sig[cut:]

def saw(f, d): t = t_(d); return 2 * ((t * f) % 1.0) - 1
def lp(x, a):  # 1차 저역 필터
    y = np.empty_like(x); acc = 0.0
    for i in range(len(x)): acc += a * (x[i] - acc); y[i] = acc
    return y
def noise(d): return rng.uniform(-1, 1, int(d * SR))
def hp(x): return np.concatenate([[0], np.diff(x)])

CH = [[45, 57, 60, 64], [41, 57, 60, 65], [48, 55, 60, 64], [43, 55, 59, 62]]  # Am F C G
STEP = SPB / 4

def write(name, x, gain=0.9):
    x = x / max(1e-9, np.max(np.abs(x))) * gain
    with wave.open(os.path.join(OUT, name + '.wav'), 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((x * 32767).astype('<i2').tobytes())

# ---------- 스템 1: 베이스 (플랫포머에서 단독 재생) ----------
bass = np.zeros(N)
bass_cache = {}
for s in range(BEATS * 4):
    st, bar = s % 16, s // 16
    if st in (0, 3, 6, 8, 11, 14):
        m = CH[bar % 4][0] + (12 if st == 11 else 0)
        d = STEP * 1.7
        if m not in bass_cache:
            sig = 0.6 * saw(mtof(m), d) + 0.4 * np.sin(2 * np.pi * mtof(m) * t_(d))
            bass_cache[m] = lp(sig, 0.08) * env(d, 0.004, 5)
        add(bass, s * STEP, bass_cache[m] * (1.0 if st in (0, 8) else 0.75))
write('stage_bass', bass, 0.8)

# ---------- 스템 2: 전투 레이어 (드럼 + 화음 + 아르페지오) ----------
lay = np.zeros(N)
kick = np.sin(2 * np.pi * np.cumsum(np.linspace(140, 42, int(0.28 * SR))) / SR) * env(0.28, 0.001, 11)
snare = hp(noise(0.16)) * env(0.16, 0.001, 18) * 0.7 + np.sin(2 * np.pi * 190 * t_(0.16)) * env(0.16, 0.001, 30) * 0.4
hat = hp(hp(noise(0.05))) * env(0.05, 0.001, 70) * 0.35
for s in range(BEATS * 4):
    st, bar = s % 16, s // 16
    c = CH[bar % 4]; t0 = s * STEP
    if st % 4 == 0: add(lay, t0, kick * 0.95)
    if st in (4, 12): add(lay, t0, snare)
    if st % 2 == 1: add(lay, t0, hat * (0.5 if st % 4 == 1 else 0.35))
    if st % 4 == 2: add(lay, t0, hat * 0.7)
    if st % 2 == 0:
        m = c[1 + (s // 2) % 3] + 12; d = STEP * 1.8
        add(lay, t0, np.sign(np.sin(2 * np.pi * mtof(m) * t_(d))) * 0.05 * env(d, 0.002, 9))
    if st == 0:
        d = SPB * 3.5
        pad = sum(saw(mtof(m), d) for m in c[1:]) / 3
        add(lay, t0, lp(pad, 0.05) * 0.22 * env(d, 0.05, 1.2))
write('stage_layers', lay, 0.85)

# ---------- 효과음 ----------
def sfx(name, x, gain=0.8): write('sfx_' + name, x, gain)
def seq(midis, gap, d, k):
    total = gap * (len(midis) - 1) + d
    x = np.zeros(int(total * SR) + 1)
    for i, m in enumerate(midis):
        sig = np.sin(2 * np.pi * mtof(m) * t_(d)) * env(d, 0.002, k); j = int(i * gap * SR); x[j:j + len(sig)] += sig
    return x
def tone(f, d, k=10, wave_='sin'):
    t = t_(d); s = np.sin(2 * np.pi * f * t) if wave_ == 'sin' else np.sign(np.sin(2 * np.pi * f * t)); return s * env(d, 0.002, k)
sfx('slash', hp(noise(0.12)) * env(0.12, 0.01, 25) * np.linspace(0.3, 1, int(0.12 * SR)), 0.5)
sfx('parry', tone(1760, 0.25, 14) + 0.4 * tone(4857, 0.25, 25))
sfx('block_blue', tone(1568, 0.22, 16) + 0.35 * tone(4327, 0.22, 30))
sfx('block_red', tone(1175, 0.22, 16) + 0.35 * tone(3243, 0.22, 30))
sfx('miss', lp(noise(0.25), 0.1) * env(0.25, 0.001, 12) + 0.4 * tone(90, 0.25, 10, 'sq'))
sfx('jump', np.sin(2 * np.pi * np.cumsum(np.linspace(300, 700, int(0.09 * SR))) / SR) * env(0.09, 0.002, 20), 0.35)
sfx('hurt', np.sign(np.sin(2 * np.pi * np.cumsum(np.linspace(500, 120, int(0.22 * SR))) / SR)) * env(0.22, 0.002, 9), 0.45)
sfx('heal', seq([72, 76, 79, 84], 0.07, 0.25, 9), 0.5)
sfx('save', seq([69, 73, 76], 0.1, 0.35, 6), 0.5)
sfx('turret', tone(2400, 0.03, 80, 'sq'), 0.15)
sfx('alarm', np.concatenate([tone(880, 0.12, 2, 'sq'), tone(660, 0.12, 2, 'sq')] * 3), 0.35)
sfx('finisher', lp(noise(1.5), 0.15) * env(1.5, 0.001, 4) + 0.3 * np.resize(seq([69, 73, 76, 81, 85], 0.06, 1.2, 3), int(1.5 * SR)), 0.8)
sfx('open', np.sin(2 * np.pi * np.cumsum(np.linspace(200, 500, int(0.12 * SR))) / SR) * env(0.12, 0.002, 15), 0.4)
print('audio ->', os.path.abspath(OUT), 'loop samples', N)
