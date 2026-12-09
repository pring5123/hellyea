// HC 리듬 전투 판정 코어 (엔진 독립)
// - 시간 단위는 모두 "곡 시간(초)". 화면 프레임과 무관하며, 호출하는 쪽이 오디오 시계로 계산해 넘긴다.
//   (Unity로 옮길 때는 AudioSettings.dspTime 기반 곡 시간을 그대로 넘기면 된다.)
// - 사양서 7장 추천안을 기본값으로 반영했다. 모든 수치는 cfg로 덮어쓸 수 있다.
(function (root) {
  'use strict';

  const DEFAULTS = {
    perfect: 0.045,        // ±45ms (7장 #5)
    good: 0.095,           // ±95ms (7장 #5)
    dualGap: 0.040,        // 동시 입력 인정 간격 40ms (7장 #5)
    baseDamage: 5,
    goodDamageRatio: 0.1,  // Good 피해 = 기본 피해의 10%, HP는 float (7장 #6)
    maxHP: 100,
    gaugeMax: 100,
  };

  const LANES = ['blue', 'red']; // blue = Z, red = X

  // 노트별 과부하 스택 (사양서 3장 + 7장 #1~#4)
  const STACKS = { tap: 1, dual: 2, holdHead: 1, holdTail: 1, mash: 2, highlight: 0 };

  class Battle {
    constructor(chart, cfg) {
      this.cfg = Object.assign({}, DEFAULTS, cfg || {});
      this.chart = chart;
      this.spb = 60 / chart.bpm;
      this.bpb = chart.beatsPerBar || 4;
      this.loopLen = chart.loop ? chart.loop.lengthBeats : Infinity;
      this.hp = this.cfg.maxHP;
      this.gauge = 0;
      this.combo = 0;
      this.maxCombo = 0;
      this.counts = { perfect: 0, good: 0, miss: 0, drop: 0 };
      this.state = 'fighting'; // fighting | overload | defeated | failed
      this.killBeat = null;
      this.notes = [];
      this.nextLoop = 0;
      this.nextId = 0;
      this.events = [];
      this.ensureNotes(0);
    }

    beatToTime(beat) { return (this.chart.offset || 0) + beat * this.spb; }
    timeToBeat(t) { return (t - (this.chart.offset || 0)) / this.spb; }

    // 루프 구간을 반복 전개해서 "절대 박" 노트 목록을 만든다.
    ensureNotes(uptoBeat) {
      const L = this.loopLen;
      const start = (this.chart.loop && this.chart.loop.startBeat) || 0;
      while (this.nextLoop === 0 || (L !== Infinity && this.nextLoop * L <= uptoBeat + L)) {
        const base = this.nextLoop * (L === Infinity ? 0 : L);
        for (const src of this.chart.notes) {
          const beat = base + (src.beat - start);
          const n = {
            id: this.nextId++, type: src.type, color: src.color || null,
            beat, t: this.beatToTime(beat),
            highlight: !!src.highlight,
            status: 'pending', // pending | holding | mashing | done | cancelled
            result: null, presses: {}, hits: 0, count: src.count || 0,
          };
          if (src.type === 'hold' || src.type === 'mash') {
            n.endBeat = beat + (src.length || 1);
            n.tEnd = this.beatToTime(n.endBeat);
          }
          this.notes.push(n);
        }
        this.nextLoop++;
        if (L === Infinity) break;
      }
      // 끝난 노트는 너무 쌓이지 않게 정리 (화면 연출용으로 2초는 남김)
      if (this.notes.length > 400) {
        const cut = this.beatToTime(uptoBeat) - 2;
        this.notes = this.notes.filter(n => !(n.status === 'done' || n.status === 'cancelled') || (n.tEnd || n.t) > cut);
      }
    }

    lanesOf(n) { return n.type === 'dual' ? LANES : [n.color]; }
    active() { return this.state === 'fighting' || this.state === 'overload'; }

    grade(err) {
      const a = Math.abs(err);
      if (a <= this.cfg.perfect) return 'perfect';
      if (a <= this.cfg.good) return 'good';
      return 'miss';
    }

    // 판정 하나를 HP/콤보/게이지에 반영
    apply(n, grade, stacks, err, t, part) {
      let dmg = 0;
      if (grade === 'perfect') { this.combo++; this.counts.perfect++; }
      else if (grade === 'good') { this.combo++; this.counts.good++; dmg = this.cfg.baseDamage * this.cfg.goodDamageRatio; }
      else if (grade === 'miss') { this.combo = 0; this.counts.miss++; dmg = this.cfg.baseDamage; stacks = 0; }
      else if (grade === 'drop') { this.counts.drop++; stacks = 0; } // 홀드 중간에 뗌: 피해 없음, 스택만 잃음
      this.maxCombo = Math.max(this.maxCombo, this.combo);
      this.hp = Math.max(0, this.hp - dmg);
      this.events.push({ type: 'judge', note: n, grade, err, stacks, dmg, t, part: part || null });
      if (stacks > 0) this.addGauge(stacks, t);
      if (this.hp <= 0 && this.active()) {
        this.state = 'failed';
        this.events.push({ type: 'fail', t });
      }
    }

    addGauge(stacks, t) {
      if (this.state !== 'fighting') return;
      this.gauge = Math.min(this.cfg.gaugeMax, this.gauge + stacks);
      if (this.gauge >= this.cfg.gaugeMax) {
        // 7장 추천안: 게이지가 다 찬 뒤 "다음 마디 끝"에서 격파. 그로기 동안 새 공격은 없다.
        this.state = 'overload';
        const beat = this.timeToBeat(t);
        this.killBeat = (Math.floor(beat / this.bpb) + 2) * this.bpb;
        for (const n of this.notes) if (n.status === 'pending' && n.beat > beat) n.status = 'cancelled';
        this.events.push({ type: 'overload', t, killBeat: this.killBeat });
      }
    }

    finaleGrade() {
      const c = this.counts;
      if (c.miss === 0 && c.good === 0 && c.drop === 0) return 'All Perfect';
      if (c.miss === 0) return 'Full Combo';
      return 'Clear';
    }

    // 키를 누른 순간. t = 입력 시각(곡 시간)
    press(lane, t) {
      if (!this.active()) return;
      const g = this.cfg.good;

      // 1) 진행 중인 연타 노트가 있으면 우선 카운트
      for (const n of this.notes) {
        if (n.type !== 'mash' || n.color !== lane) continue;
        if ((n.status === 'pending' || n.status === 'mashing') && t >= n.t - g && t <= n.tEnd) {
          n.status = 'mashing';
          n.hits++;
          this.events.push({ type: 'mashHit', note: n, t });
          if (n.hits >= n.count) { n.status = 'done'; n.result = 'perfect'; this.apply(n, 'perfect', STACKS.mash, 0, t); }
          return;
        }
      }

      // 2) 판정 범위 안의 가장 이른 대기 노트
      let best = null;
      for (const n of this.notes) {
        if (n.status !== 'pending' || n.type === 'mash') continue;
        if (!this.lanesOf(n).includes(lane)) continue;
        if (n.type === 'dual' && n.presses[lane] !== undefined) continue;
        if (Math.abs(t - n.t) > g) continue;
        if (!best || n.t < best.t) best = n;
      }
      if (!best) { this.events.push({ type: 'empty', lane, t }); return; } // 허공 입력: 페널티 없음
      const n = best, err = t - n.t;

      if (n.type === 'tap') {
        n.status = 'done'; n.result = this.grade(err);
        this.apply(n, n.result, STACKS.tap, err, t);
      } else if (n.type === 'hold') {
        n.result = this.grade(err);
        n.headErr = err;
        n.status = 'holding';
        this.apply(n, n.result, STACKS.holdHead, err, t, 'head');
      } else if (n.type === 'dual') {
        n.presses[lane] = t;
        const other = lane === 'blue' ? 'red' : 'blue';
        if (n.presses[other] !== undefined) this.resolveDual(n, t);
      }
    }

    resolveDual(n, t) {
      const tb = n.presses.blue, tr = n.presses.red;
      n.status = 'done';
      if (Math.abs(tb - tr) > this.cfg.dualGap) {
        n.result = 'miss';
        this.apply(n, 'miss', 0, Math.max(tb, tr) - n.t, t, 'gap');
        return;
      }
      const eb = tb - n.t, er = tr - n.t;
      const err = Math.abs(eb) > Math.abs(er) ? eb : er; // 더 어긋난 쪽 기준
      n.result = this.grade(err);
      this.apply(n, n.result, n.highlight ? STACKS.highlight : STACKS.dual, err, t);
    }

    // 키를 뗀 순간
    release(lane, t) {
      if (!this.active()) return;
      for (const n of this.notes) {
        if (n.type !== 'hold' || n.status !== 'holding' || n.color !== lane) continue;
        n.status = 'done';
        if (t >= n.tEnd - this.cfg.good) this.apply(n, 'perfect', STACKS.holdTail, t - n.tEnd, t, 'tail');
        else this.apply(n, 'drop', 0, t - n.tEnd, t, 'tail');
      }
    }

    // 매 프레임: 지나간 노트 Miss 처리, 홀드 자동 인정, 연타 실패, 격파 시점 확인
    update(t) {
      const g = this.cfg.good;
      const beat = this.timeToBeat(t);
      this.ensureNotes(beat + 8);
      if (!this.active()) return;
      for (const n of this.notes) {
        if (n.status === 'pending' && n.type !== 'mash' && t > n.t + g) {
          n.status = 'done'; n.result = 'miss';
          this.apply(n, 'miss', 0, null, t, n.type === 'hold' ? 'head' : null);
        } else if (n.status === 'holding' && t >= n.tEnd) {
          n.status = 'done';
          this.apply(n, 'perfect', STACKS.holdTail, 0, t, 'tail');
        } else if ((n.status === 'pending' || n.status === 'mashing') && n.type === 'mash' && t > n.tEnd) {
          n.status = 'done'; n.result = 'miss';
          this.apply(n, 'miss', 0, null, t);
        }
        if (!this.active()) return;
      }
      if (this.state === 'overload' && beat >= this.killBeat) {
        this.state = 'defeated';
        this.events.push({ type: 'defeat', t, grade: this.finaleGrade() });
      }
    }

    drainEvents() { const e = this.events; this.events = []; return e; }
  }

  // 한 루프에서 전부 막았을 때 쌓이는 스택 (전투 길이 추정용, 7장 #8)
  function stacksPerLoop(chart) {
    let s = 0;
    for (const n of chart.notes) {
      if (n.type === 'tap') s += STACKS.tap;
      else if (n.type === 'dual') s += n.highlight ? 0 : STACKS.dual;
      else if (n.type === 'hold') s += STACKS.holdHead + STACKS.holdTail;
      else if (n.type === 'mash') s += STACKS.mash;
    }
    return s;
  }

  const api = { Battle, DEFAULTS, STACKS, stacksPerLoop };
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.HC = api;
})(typeof window !== 'undefined' ? window : globalThis);
