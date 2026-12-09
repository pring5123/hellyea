{
'use strict';
const { Battle, DEFAULTS, stacksPerLoop } = HC;
const CHART = HC_CHART;
const W = 960, H = 540;
const cv = document.getElementById('cv'), g = cv.getContext('2d');
const fit = () => { const d = Math.min(window.devicePixelRatio || 1, 2); cv.width = W * d; cv.height = H * d; g.setTransform(d, 0, 0, d, 0, 0); };
fit(); addEventListener('resize', fit);

// ---------- 설정 (브라우저 저장) ----------
const DEF = { offsetMs: 0, approach: 0.5, vol: 0.7, perfectMs: 45, goodMs: 95, dualMs: 40 };
let S = Object.assign({}, DEF);
try { Object.assign(S, JSON.parse(localStorage.getItem('hc-p1') || '{}')); } catch (e) {}
const save = () => { try { localStorage.setItem('hc-p1', JSON.stringify(S)); } catch (e) {} };
const $ = id => document.getElementById(id);
const cfgFromS = () => ({ perfect: S.perfectMs / 1000, good: S.goodMs / 1000, dualGap: S.dualMs / 1000 });

function syncUI() {
  $('off').value = S.offsetMs; $('offO').textContent = (S.offsetMs > 0 ? '+' : '') + S.offsetMs + 'ms';
  $('app').value = S.approach; $('appO').textContent = S.approach.toFixed(2) + '초';
  $('vol').value = S.vol; $('volO').textContent = Math.round(S.vol * 100) + '%';
  $('pf').value = S.perfectMs; $('gd').value = S.goodMs; $('du').value = S.dualMs;
  if (master) master.gain.value = S.vol;
  if (battle) Object.assign(battle.cfg, cfgFromS());
  save();
}
$('off').oninput = e => { S.offsetMs = +e.target.value; syncUI(); };
$('app').oninput = e => { S.approach = +e.target.value; syncUI(); };
$('vol').oninput = e => { S.vol = +e.target.value; syncUI(); };
for (const [id, k] of [['pf', 'perfectMs'], ['gd', 'goodMs'], ['du', 'dualMs']])
  $(id).onchange = e => { const v = +e.target.value; if (v > 0) S[k] = v; syncUI(); };
$('reset').onclick = () => { S = Object.assign({}, DEF, { offsetMs: S.offsetMs, vol: S.vol }); syncUI(); };
const errs = [];
$('applyAvg').onclick = () => {
  if (!errs.length) return;
  S.offsetMs = Math.max(-150, Math.min(150, Math.round(S.offsetMs + avg(errs))));
  errs.length = 0; showErr(null); syncUI();
};
const avg = a => a.reduce((s, v) => s + v, 0) / a.length;
function showErr(ms) {
  $('lastO').textContent = ms == null ? '–' : (ms > 0 ? '+' : '') + ms.toFixed(0) + 'ms';
  $('avgO').textContent = errs.length ? (avg(errs) > 0 ? '+' : '') + avg(errs).toFixed(1) + 'ms (' + errs.length + ')' : '–';
}
const spl = stacksPerLoop(CHART), loopSec = CHART.loop.lengthBeats * 60 / CHART.bpm;
$('chartO').textContent = `보면: ${CHART.bpm} BPM · 루프 ${loopSec.toFixed(0)}초 · 전부 막으면 약 ${Math.round(DEFAULTS.gaugeMax / spl * loopSec)}초`;

// ---------- 오디오: 합성 루프 + 오디오 시계 ----------
let ac = null, master = null, noiseBuf = null, songStart = 0, step = 0, timer = null;
const SPB = 60 / CHART.bpm, STEP = SPB / 4;
const mtof = m => 440 * Math.pow(2, (m - 69) / 12);
function initAudio() {
  if (!ac) {
    ac = new (window.AudioContext || window.webkitAudioContext)({ latencyHint: 'interactive' });
    master = ac.createGain(); master.gain.value = S.vol; master.connect(ac.destination);
    noiseBuf = ac.createBuffer(1, ac.sampleRate, ac.sampleRate);
    const d = noiseBuf.getChannelData(0); for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
  }
  return ac.resume();
}
// 지금 스피커로 나오고 있는 오디오 시각. perf = performance.now() 기준 시각(이벤트 timeStamp 포함)
function audible(perf) {
  if (ac.getOutputTimestamp) {
    const ts = ac.getOutputTimestamp();
    if (ts.contextTime > 0 && ts.performanceTime > 0) return ts.contextTime + (perf - ts.performanceTime) / 1000;
  }
  return ac.currentTime - (ac.outputLatency || ac.baseLatency || 0) - (performance.now() - perf) / 1000;
}
const songTime = perf => audible(perf) - songStart;

function env(t, peak, dur, node) { const gn = ac.createGain(); gn.gain.setValueAtTime(peak, t); gn.gain.exponentialRampToValueAtTime(0.001, t + dur); node.connect(gn); gn.connect(master); return gn; }
function osc(t, type, f, peak, dur, f2) {
  const o = ac.createOscillator(); o.type = type; o.frequency.setValueAtTime(f, t);
  if (f2) o.frequency.exponentialRampToValueAtTime(f2, t + dur * 0.5);
  env(t, peak, dur, o); o.start(t); o.stop(t + dur + 0.02);
}
function noise(t, ftype, freq, peak, dur) {
  const s = ac.createBufferSource(); s.buffer = noiseBuf;
  const f = ac.createBiquadFilter(); f.type = ftype; f.frequency.value = freq; s.connect(f);
  env(t, peak, dur, f); s.start(t, Math.random() * 0.5); s.stop(t + dur + 0.02);
}
function bassNote(t, m, dur) {
  const o = ac.createOscillator(); o.type = 'sawtooth'; o.frequency.value = mtof(m);
  const f = ac.createBiquadFilter(); f.type = 'lowpass'; f.frequency.setValueAtTime(900, t); f.frequency.exponentialRampToValueAtTime(180, t + dur);
  o.connect(f); env(t, 0.22, dur, f); o.start(t); o.stop(t + dur + 0.02);
}
// Am - F - C - G
const CH = [[45, 57, 60, 64], [41, 57, 60, 65], [48, 55, 60, 64], [43, 55, 59, 62]];
function playStep(s, t) {
  const st = s % 16, bar = Math.floor(s / 16), c = CH[bar % 4];
  if (st % 4 === 0) osc(t, 'sine', 140, 0.9, 0.28, 42);
  if (st === 4 || st === 12) { noise(t, 'bandpass', 1800, 0.45, 0.14); osc(t, 'triangle', 190, 0.25, 0.08); }
  if (st % 2 === 1) noise(t, 'highpass', 7500, st % 4 === 2 ? 0.12 : 0.06, 0.035);
  if (st % 4 === 2) noise(t, 'highpass', 7500, 0.14, 0.05);
  if ([0, 3, 6, 8, 11, 14].includes(st)) bassNote(t, c[0] + (st === 11 ? 12 : 0), STEP * 1.6);
  if (st % 2 === 0) osc(t, 'triangle', mtof(c[1 + (s / 2) % 3] + 12), 0.06, STEP * 1.8);
  if (st === 0) for (const m of c.slice(1)) osc(t, 'square', mtof(m), 0.025, SPB * 1.5);
}
function schedule() { const until = ac.currentTime + 0.2; while (songStart + step * STEP < until) { playStep(step, songStart + step * STEP); step++; } }
function stopMusic() { clearInterval(timer); timer = null; }
function sfxBlock(lane, grade) {
  const t = ac.currentTime, f = lane === 'blue' ? 1568 : 1175, k = grade === 'perfect' ? 1 : 0.6;
  osc(t, 'sine', f, 0.28 * k, 0.2); osc(t, 'sine', f * 2.76, 0.1 * k, 0.12); noise(t, 'highpass', 5000, 0.12 * k, 0.04);
}
const sfxMiss = () => { const t = ac.currentTime; noise(t, 'lowpass', 500, 0.5, 0.22); osc(t, 'square', 120, 0.15, 0.2, 60); };
const sfxTick = () => osc(ac.currentTime, 'square', 2400, 0.05, 0.03);
function sfxFinale(win) {
  const t = ac.currentTime;
  if (win) { noise(t, 'lowpass', 1200, 0.7, 0.9); [57, 61, 64, 69, 73].forEach((m, i) => osc(t + i * 0.06, 'triangle', mtof(m + 12), 0.12, 1.4)); }
  else [60, 56, 53].forEach((m, i) => osc(t + i * 0.25, 'triangle', mtof(m), 0.15, 0.5));
}

// ---------- 게임 상태 ----------
let battle = null, phase = 'title', startedAt = 0, result = null;
const fx = { parts: [], texts: [], shake: 0, flash: 0, flashCol: '#fff', hurt: 0, stick: { blue: 0, red: 0 }, overloadAt: -1, defeatAt: -1 };
const LANE_Y = { blue: 312, red: 366 }, LINE_X = 290, MUZZLE_X = 730, ENEMY_X = 800;
const COL = { blue: '#3aa6ff', red: '#ff4d63', yel: '#ffc23a', cream: '#f3eee6' };

async function start() {
  await initAudio();
  stopMusic();
  battle = new Battle(CHART, cfgFromS());
  songStart = ac.currentTime + 0.6; step = 0;
  schedule(); timer = setInterval(schedule, 25);
  phase = 'play'; result = null; startedAt = performance.now();
  Object.assign(fx, { parts: [], texts: [], shake: 0, flash: 0, hurt: 0, overloadAt: -1, defeatAt: -1 });
  const lat = (ac.outputLatency || 0) + (ac.baseLatency || 0);
  $('latO').textContent = lat ? (lat * 1000).toFixed(0) + 'ms' : '보고 없음';
}

function press(lane, ts) {
  fx.stick[lane] = 1;
  if (phase === 'play') battle.press(lane, songTime(ts) - S.offsetMs / 1000);
}
function release(lane, ts) { if (phase === 'play') battle.release(lane, songTime(ts) - S.offsetMs / 1000); }

const KEY = { KeyZ: 'blue', KeyX: 'red' };
addEventListener('keydown', e => {
  if (KEY[e.code]) { e.preventDefault(); if (!e.repeat) press(KEY[e.code], e.timeStamp); return; } // 자동 반복은 모든 노트에서 무시
  if (e.target.tagName === 'INPUT') return;
  if ((e.code === 'Space' || e.code === 'Enter') && phase !== 'play') { e.preventDefault(); start(); }
  else if (e.code === 'Space') e.preventDefault();
  else if (e.code === 'KeyR') start();
});
addEventListener('keyup', e => { if (KEY[e.code]) release(KEY[e.code], e.timeStamp); });
addEventListener('blur', () => { if (phase === 'play') { const p = performance.now(); release('blue', p); release('red', p); } });
for (const [id, lane] of [['padZ', 'blue'], ['padX', 'red']]) {
  const b = $(id);
  b.addEventListener('pointerdown', e => { e.preventDefault(); if (phase !== 'play') start(); else press(lane, e.timeStamp); });
  b.addEventListener('pointerup', e => release(lane, e.timeStamp));
  b.addEventListener('pointercancel', e => release(lane, e.timeStamp));
}
cv.addEventListener('pointerdown', () => { if (phase !== 'play') start(); });

function burst(x, y, col, n, sp) {
  for (let i = 0; i < n; i++) {
    const a = Math.random() * Math.PI * 2, v = (0.3 + Math.random()) * sp;
    fx.parts.push({ x, y, vx: Math.cos(a) * v, vy: Math.sin(a) * v, life: 1, col, r: 2 + Math.random() * 3 });
  }
}
function text(t, col, size, y) { fx.texts.push({ t, col, size, y: y || 236, life: 1 }); }

function handle(evts, now) {
  for (const e of evts) {
    if (e.type === 'judge') {
      const n = e.note, lanes = n.type === 'dual' ? ['blue', 'red'] : [n.color];
      if (e.grade === 'perfect' || e.grade === 'good') {
        sfxBlock(lanes[0], e.grade);
        for (const l of lanes) burst(LINE_X, LANE_Y[l], e.grade === 'perfect' ? COL[l] : '#c9bfd8', e.grade === 'perfect' ? 16 : 8, 4);
        const ms = e.err == null || e.part === 'tail' || n.type === 'mash' ? null : e.err * 1000;
        if (ms != null) { errs.push(ms); if (errs.length > 16) errs.shift(); showErr(ms); }
        if (e.part !== 'tail' || n.type !== 'hold') text(e.grade === 'perfect' ? 'PERFECT' : 'GOOD', e.grade === 'perfect' ? COL.yel : COL.cream, e.grade === 'perfect' ? 30 : 26);
        if (n.type === 'mash') text('BREAK!', COL.yel, 34, 200);
      } else if (e.grade === 'drop') {
        text('놓침', '#b3a6c4', 24);
      } else {
        sfxMiss(); fx.shake = 8; fx.hurt = 1; fx.flash = 0.35; fx.flashCol = '#ff2040';
        text('MISS', COL.red, 30);
        burst(200, 340, '#ff8090', 10, 3);
      }
    } else if (e.type === 'mashHit') { sfxTick(); burst(LINE_X + 20, LANE_Y[e.note.color], COL[e.note.color], 5, 3); fx.stick[e.note.color] = 1; }
    else if (e.type === 'overload') { fx.overloadAt = now; text('OVERLOAD!', COL.yel, 44, 190); fx.flash = 0.3; fx.flashCol = '#ffc23a'; }
    else if (e.type === 'defeat') { finish(true, e.grade, now); }
    else if (e.type === 'fail') { finish(false, null, now); }
  }
}
function finish(win, grade, now) {
  stopMusic(); sfxFinale(win); phase = 'result';
  result = { win, grade, counts: Object.assign({}, battle.counts), maxCombo: battle.maxCombo, hp: battle.hp, sec: (performance.now() - startedAt) / 1000 };
  if (win) { fx.defeatAt = now; fx.flash = grade === 'All Perfect' ? 1 : 0.7; fx.flashCol = '#fff'; fx.shake = grade === 'Clear' ? 10 : 18;
    burst(ENEMY_X, 330, COL.yel, grade === 'All Perfect' ? 120 : 60, 9); burst(ENEMY_X, 330, '#fff', 40, 6); }
}

// ---------- 배경 (고정 시드) ----------
let seed = 7; const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
const city = [];
for (const layer of [0, 1]) { let x = -20; while (x < W + 20) { const w = 40 + rnd() * 70, h = (layer ? 90 : 150) + rnd() * (layer ? 120 : 170);
  const win = []; for (let i = 0; i < 10; i++) win.push([rnd() * (w - 12) + 4, rnd() * (h - 30) + 10, rnd() < 0.5]);
  city.push({ layer, x, w, h, cut: rnd() * 30, win }); x += w + rnd() * 10; } }

// ---------- 그리기 ----------
const font = (s, f) => `${s}px ${f === 'd' ? '"Black Han Sans"' : '"Gothic A1"'}, sans-serif`;
function rr(x, y, w, h, r) { g.beginPath(); g.roundRect ? g.roundRect(x, y, w, h, r) : g.rect(x, y, w, h); }

function drawBg(now, pulse) {
  const sky = g.createLinearGradient(0, 0, 0, 430);
  sky.addColorStop(0, '#120a22'); sky.addColorStop(0.6, '#33183f'); sky.addColorStop(1, '#6e2a43');
  g.fillStyle = sky; g.fillRect(0, 0, W, H);
  g.fillStyle = `rgba(255,120,150,${0.08 + pulse * 0.1})`; g.fillRect(0, 330, W, 100);
  for (const b of city) {
    const base = 430, top = base - b.h;
    g.fillStyle = b.layer ? '#1a0f26' : '#2a1838';
    g.beginPath(); g.moveTo(b.x, base); g.lineTo(b.x, top + b.cut); g.lineTo(b.x + b.w * 0.6, top); g.lineTo(b.x + b.w, top + b.cut * 0.4); g.lineTo(b.x + b.w, base); g.fill();
    if (b.layer) for (const [wx, wy, on] of b.win) if (wy > b.cut + 8) { g.fillStyle = on ? `rgba(255,207,107,${0.5 + pulse * 0.4})` : '#2a1d36'; g.fillRect(b.x + wx, top + wy, 5, 7); }
  }
  g.fillStyle = '#0e0916'; g.fillRect(0, 430, W, H - 430);
  g.fillStyle = `rgba(255,194,58,${0.25 + pulse * 0.5})`; g.fillRect(0, 430, W, 2);
}

function drawPlayer(now, pulse) {
  const x = 175, y = 300, hurt = fx.hurt > 0;
  g.save(); if (hurt) g.translate((Math.random() - 0.5) * 6, 0);
  g.fillStyle = '#0006'; g.beginPath(); g.ellipse(x + 30, 432, 46, 8, 0, 0, Math.PI * 2); g.fill();
  g.fillStyle = '#c9c2b5'; rr(x + 8, 390, 14, 38, 6); g.fill(); rr(x + 40, 390, 14, 38, 6); g.fill();
  g.strokeStyle = '#d8d1c4'; g.lineWidth = 3; g.beginPath(); g.moveTo(x + 31, y); g.lineTo(x + 31, y - 26); g.stroke();
  g.fillStyle = `rgba(255,194,58,${0.5 + pulse * 0.5})`; g.beginPath(); g.arc(x + 31, y - 30, 6 + pulse * 3, 0, Math.PI * 2); g.fill();
  const body = g.createLinearGradient(x, y, x + 62, y + 95); body.addColorStop(0, '#fffaf0'); body.addColorStop(1, '#cfc6b6');
  g.fillStyle = body; rr(x, y, 62, 95, 20); g.fill();
  g.fillStyle = '#1b1427'; rr(x + 8, y + 12, 46, 32, 9); g.fill();
  g.strokeStyle = hurt ? COL.red : '#7ff0ff'; g.lineWidth = 3; g.lineCap = 'round';
  for (const ex of [x + 21, x + 41]) {
    g.beginPath();
    if (hurt) { g.moveTo(ex - 5, y + 23); g.lineTo(ex + 5, y + 33); g.moveTo(ex + 5, y + 23); g.lineTo(ex - 5, y + 33); }
    else g.arc(ex, y + 31, 5, Math.PI * 1.1, Math.PI * 1.9);
    g.stroke();
  }
  g.fillStyle = '#ff8fb1'; g.beginPath(); g.arc(x + 31, y + 66, 7, 0, Math.PI * 2); g.fill(); // 가슴 하트 램프
  for (const lane of ['blue', 'red']) {
    const hx = x + 56, hy = lane === 'blue' ? y + 54 : y + 70, k = fx.stick[lane];
    const a = (lane === 'blue' ? -1.25 : -0.85) + k * (lane === 'blue' ? 1.05 : 0.95), L = 74;
    g.strokeStyle = COL[lane]; g.lineWidth = 9; g.shadowColor = COL[lane]; g.shadowBlur = 10 + k * 20;
    g.beginPath(); g.moveTo(hx, hy); g.lineTo(hx + Math.cos(a) * L, hy + Math.sin(a) * L); g.stroke();
    g.shadowBlur = 0; g.fillStyle = '#e8e2d6'; g.beginPath(); g.arc(hx, hy, 7, 0, Math.PI * 2); g.fill();
  }
  g.restore();
}

function drawEnemy(now, beatPh) {
  if (fx.defeatAt >= 0 && now - fx.defeatAt > 0.5) {
    const k = Math.min(1, (now - fx.defeatAt - 0.5) / 1.2);
    g.globalAlpha = 1 - k; g.fillStyle = '#2b2f3a'; rr(ENEMY_X - 50, 380 + k * 40, 100, 30, 8); g.fill(); g.globalAlpha = 1; return;
  }
  const over = fx.overloadAt >= 0, bob = Math.sin(now * 2.4) * 6;
  let x = ENEMY_X, y = 330 + bob;
  if (over) { x += (Math.random() - 0.5) * 8; y += (Math.random() - 0.5) * 6 + 10; }
  let recoil = 0;
  if (battle) for (const n of battle.notes) { const d = S.approach - (n.t - now); if (n.status !== 'cancelled' && d >= 0 && d < 0.1) recoil = Math.max(recoil, 1 - d / 0.1); }
  g.fillStyle = '#0006'; g.beginPath(); g.ellipse(ENEMY_X, 432, 60, 8, 0, 0, Math.PI * 2); g.fill();
  g.fillStyle = '#3a3f4d'; rr(x - 70 + recoil * 8, y - 9, 40, 18, 5); g.fill();
  g.fillStyle = '#ff4d63'; g.fillRect(x - 72 + recoil * 8, y - 5, 4, 10);
  const grd = g.createLinearGradient(x, y - 60, x, y + 60); grd.addColorStop(0, '#5b6274'); grd.addColorStop(1, '#23262f');
  g.fillStyle = grd; g.beginPath();
  for (let i = 0; i < 6; i++) { const a = Math.PI / 6 + i * Math.PI / 3; g.lineTo(x + Math.cos(a) * 58, y + Math.sin(a) * 58); }
  g.closePath(); g.fill(); g.strokeStyle = '#8a93a8'; g.lineWidth = 2; g.stroke();
  const eyeCol = over ? (Math.random() < 0.5 ? COL.yel : '#fff') : '#ff3050';
  g.fillStyle = '#120c18'; rr(x - 38, y - 14, 60, 24, 10); g.fill();
  g.fillStyle = eyeCol; g.shadowColor = eyeCol; g.shadowBlur = 18;
  g.beginPath(); g.ellipse(x - 14 - recoil * 4, y - 2, 13 + (1 - beatPh) * 3, 7, 0, 0, Math.PI * 2); g.fill(); g.shadowBlur = 0;
  g.strokeStyle = '#8a93a8'; g.lineWidth = 2; g.beginPath(); g.moveTo(x + 10, y - 58); g.lineTo(x + 18, y - 82); g.stroke();
  g.fillStyle = COL.red; g.beginPath(); g.arc(x + 18, y - 84, 4, 0, Math.PI * 2); g.fill();
  if (over && Math.random() < 0.5) burst(x + (Math.random() - 0.5) * 90, y + (Math.random() - 0.5) * 80, COL.yel, 2, 3);
}

const xAt = (t, now) => LINE_X + (MUZZLE_X - LINE_X) * (t - now) / S.approach;
function shot(lane, x, y, r, alpha) {
  g.globalAlpha = alpha; g.fillStyle = COL[lane]; g.shadowColor = COL[lane]; g.shadowBlur = 16;
  g.beginPath();
  if (lane === 'blue') g.arc(x, y, r, 0, Math.PI * 2); // 색약 대응: 파랑 = 원, 빨강 = 마름모
  else { g.moveTo(x, y - r * 1.25); g.lineTo(x + r * 1.25, y); g.lineTo(x, y + r * 1.25); g.lineTo(x - r * 1.25, y); }
  g.fill(); g.shadowBlur = 0; g.fillStyle = '#fff'; g.beginPath(); g.arc(x, y, r * 0.4, 0, Math.PI * 2); g.fill(); g.globalAlpha = 1;
}
function drawNotes(now) {
  if (!battle) return;
  for (const n of battle.notes) {
    if (n.status === 'cancelled') continue;
    const ahead = n.t - now;
    if (ahead > S.approach) continue;
    const missed = n.status === 'done' && n.result === 'miss';
    if (n.status === 'done' && !missed) continue;
    if (missed && now - Math.max(n.t, n.tEnd || 0) > 0.35) continue;
    const alpha = missed ? Math.max(0, 1 - (now - n.t) / 0.35) * 0.7 : 1;
    let x = xAt(n.t, now);
    if (n.type === 'hold') {
      const y = LANE_Y[n.color], x0 = n.status === 'holding' ? LINE_X : x, x1 = Math.min(MUZZLE_X, xAt(n.tEnd, now));
      g.globalAlpha = alpha; g.fillStyle = COL[n.color] + (n.status === 'holding' ? 'cc' : '77');
      rr(x0, y - 8, Math.max(0, x1 - x0), 16, 8); g.fill(); g.globalAlpha = 1;
      if (n.status !== 'holding') shot(n.color, x, y, 14, alpha);
      if (x1 < MUZZLE_X) shot(n.color, x1, y, 9, alpha);
    } else if (n.type === 'mash') {
      x = Math.max(LINE_X + 26, x);
      const y = LANE_Y[n.color], left = n.count - n.hits, r = 22 + left * 2 + (n.status === 'mashing' ? Math.sin(now * 40) * 2 : 0);
      shot(n.color, x, y, r, alpha);
      g.fillStyle = '#140e1c'; g.font = font(20, 'd'); g.textAlign = 'center'; g.textBaseline = 'middle'; g.fillText(left, x, y + 1);
    } else if (n.type === 'dual') {
      g.globalAlpha = alpha; g.strokeStyle = n.presses.blue !== undefined || n.presses.red !== undefined ? '#fff' : '#ffffffaa'; g.lineWidth = 4;
      g.beginPath(); g.moveTo(x, LANE_Y.blue); g.lineTo(x, LANE_Y.red); g.stroke(); g.globalAlpha = 1;
      if (n.presses.blue === undefined) shot('blue', x, LANE_Y.blue, 13, alpha);
      if (n.presses.red === undefined) shot('red', x, LANE_Y.red, 13, alpha);
    } else shot(n.color, x, LANE_Y[n.color], 13, alpha);
  }
}

function bar(x, y, w, h, k, col, label, val) {
  g.fillStyle = '#0009'; rr(x, y, w, h, h / 2); g.fill();
  g.fillStyle = col; rr(x + 2, y + 2, Math.max(0, (w - 4) * k), h - 4, (h - 4) / 2); g.fill();
  g.fillStyle = COL.cream; g.font = font(14); g.textBaseline = 'bottom';
  g.textAlign = 'left'; g.fillText(label, x + 2, y - 4); g.textAlign = 'right'; g.fillText(val, x + w, y - 4);
}

function drawHud(now, beat) {
  const hp = battle ? battle.hp : 100, gauge = battle ? battle.gauge : 0;
  bar(24, 36, 270, 16, hp / 100, hp < 30 ? COL.red : COL.cream, '응원 로봇 HP', hp.toFixed(1));
  const over = fx.overloadAt >= 0;
  bar(W - 294, 36, 270, 16, gauge / 100, over && Math.floor(now * 8) % 2 ? '#fff' : COL.yel, '경비 드론 · 과부하', Math.floor(gauge) + '%');
  g.textAlign = 'center'; g.textBaseline = 'middle';
  if (battle && battle.combo >= 2) {
    g.fillStyle = COL.cream; g.font = font(46, 'd'); g.fillText(battle.combo, W / 2, 62);
    g.font = font(13); g.fillStyle = '#d8cde8'; g.fillText('COMBO', W / 2, 94);
  }
  // 판정선
  g.setLineDash([6, 6]); g.strokeStyle = '#ffffff66'; g.lineWidth = 2;
  g.beginPath(); g.moveTo(LINE_X, 280); g.lineTo(LINE_X, 398); g.stroke(); g.setLineDash([]);
  for (const l of ['blue', 'red']) { g.strokeStyle = COL[l] + (battle && fx.stick[l] > 0.2 ? 'ff' : '66'); g.lineWidth = 3; g.beginPath(); g.arc(LINE_X, LANE_Y[l], 18, 0, Math.PI * 2); g.stroke(); }
  // 첫 마디 카운트
  if (phase === 'play' && beat < 4) {
    g.fillStyle = COL.cream; g.font = font(64, 'd');
    g.fillText(beat < 0 ? 'READY' : beat < 3 ? String(Math.floor(beat) + 1) : 'BLOCK!', W / 2, 200);
  }
  for (const t of fx.texts) {
    g.globalAlpha = Math.min(1, t.life * 2); g.fillStyle = t.col; g.font = font(t.size, 'd');
    g.fillText(t.t, LINE_X + (t.size > 36 ? 190 : 0), t.y - (1 - t.life) * 24);
  }
  g.globalAlpha = 1;
}

function overlay(lines) {
  g.fillStyle = '#0a0612cc'; g.fillRect(0, 0, W, H);
  g.textAlign = 'center'; g.textBaseline = 'middle';
  for (const [t, size, col, y, f] of lines) { g.fillStyle = col; g.font = font(size, f); g.fillText(t, W / 2, y); }
}
function drawScreens(now) {
  if (phase === 'title') overlay([
    ['HOMECOMING · P1', 18, COL.yel, 150], ['막아 내면, 이긴다', 56, COL.cream, 210, 'd'],
    ['Z  파란 공격 막기        X  빨간 공격 막기', 20, '#e6dcf2', 290],
    ['동시 = Z+X  ·  긴 막대 = 누르고 유지  ·  숫자 = 그만큼 연타', 17, '#b3a6c4', 326],
    ['Space 또는 화면을 눌러 시작', 22, COL.yel, 400, 'd'],
  ]);
  if (phase === 'result' && result) {
    const k = fx.defeatAt >= 0 ? Math.min(1, (now - fx.defeatAt - 1.2) / 0.4) : 1;
    if (k <= 0) return;
    g.globalAlpha = k;
    const c = result.counts, line = `Perfect ${c.perfect}  ·  Good ${c.good}  ·  Miss ${c.miss}  ·  놓친 홀드 ${c.drop}`;
    if (result.win) overlay([
      ['격파', 26, COL.cream, 150, 'd'], [result.grade.toUpperCase(), result.grade === 'Clear' ? 56 : 66, result.grade === 'Clear' ? COL.cream : COL.yel, 215, 'd'],
      [line, 18, '#e6dcf2', 290], [`최대 콤보 ${result.maxCombo}  ·  남은 HP ${result.hp.toFixed(1)}  ·  전투 ${result.sec.toFixed(0)}초`, 18, '#e6dcf2', 322],
      ['R 또는 화면을 눌러 다시', 20, COL.yel, 400, 'd'],
    ]);
    else overlay([
      ['HP 0', 60, COL.red, 190, 'd'], ['마지막 체크포인트로 돌아갑니다', 22, COL.cream, 250],
      [line, 17, '#b3a6c4', 300], ['R 또는 화면을 눌러 다시', 20, COL.yel, 400, 'd'],
    ]);
    g.globalAlpha = 1;
  }
}

let lastPerf = performance.now(), frozenNow = 0;
function frame(perf) {
  requestAnimationFrame(frame);
  const dt = Math.min(0.05, (perf - lastPerf) / 1000); lastPerf = perf;
  let now = frozenNow;
  if (ac && battle && phase !== 'title') now = songTime(perf);
  if (phase === 'play') { battle.update(now - S.offsetMs / 1000); handle(battle.drainEvents(), now); }
  frozenNow = now;
  const beat = now / SPB, beatPh = ((beat % 1) + 1) % 1, pulse = phase === 'play' && beat >= 0 ? Math.pow(1 - beatPh, 3) : 0;
  for (const l of ['blue', 'red']) fx.stick[l] = Math.max(0, fx.stick[l] - dt * 7);
  fx.hurt = Math.max(0, fx.hurt - dt * 3); fx.shake = Math.max(0, fx.shake - dt * 30); fx.flash = Math.max(0, fx.flash - dt * 1.6);
  for (const p of fx.parts) { p.x += p.vx; p.y += p.vy; p.vy += 0.12; p.life -= dt * 1.6; }
  fx.parts = fx.parts.filter(p => p.life > 0);
  for (const t of fx.texts) t.life -= dt * 1.5;
  fx.texts = fx.texts.filter(t => t.life > 0);

  g.save();
  if (fx.shake) g.translate((Math.random() - 0.5) * fx.shake, (Math.random() - 0.5) * fx.shake);
  drawBg(now, pulse); drawEnemy(now, beatPh); drawPlayer(now, pulse); drawNotes(now);
  for (const p of fx.parts) { g.globalAlpha = Math.max(0, p.life); g.fillStyle = p.col; g.fillRect(p.x - p.r / 2, p.y - p.r / 2, p.r, p.r); }
  g.globalAlpha = 1;
  drawHud(now, beat);
  g.restore();
  if (fx.flash > 0) { g.globalAlpha = Math.min(0.8, fx.flash); g.fillStyle = fx.flashCol; g.fillRect(0, 0, W, H); g.globalAlpha = 1; }
  drawScreens(now);
}
// 자동 테스트·디버그용 창구
window.HC_DEBUG = { get battle() { return battle; }, get phase() { return phase; }, songTime: p => songTime(p) };
syncUI();
let looping = false;
const go = () => { if (!looping) { looping = true; requestAnimationFrame(frame); } };
(document.fonts ? document.fonts.ready : Promise.resolve()).then(go);
setTimeout(go, 1500);
}
