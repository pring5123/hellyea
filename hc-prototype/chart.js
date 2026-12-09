// P1 테스트 보면: 일반 몹 1종, 128 BPM, 64박(16마디, 30초) 루프. 박 위치 기준(사양서 6장 형식).
(function (root) {
  const B = 'blue', R = 'red';
  const tap = (beat, color) => ({ beat, type: 'tap', color });
  const chart = {
    song: 'p1_loop', bpm: 128, offset: 0, beatsPerBar: 4,
    loop: { startBeat: 0, lengthBeats: 64 },
    notes: [
      // 1마디: 숨 고르기 (루프마다 반복)
      tap(4, B), tap(5, R), tap(6, B), tap(7, R),
      tap(8, B), tap(9, B), tap(10, R), tap(11, R),
      { beat: 12, type: 'dual' }, tap(14, B), tap(15, R),
      tap(16, B), tap(17, R), tap(17.5, R), tap(18, B), { beat: 19, type: 'dual' },
      { beat: 20, type: 'hold', color: R, length: 2 }, tap(23, B),
      tap(24, B), tap(25, R), tap(26, B), tap(26.5, R), tap(27, B),
      { beat: 28, type: 'mash', color: B, length: 2, count: 6 }, { beat: 31, type: 'dual' },
      tap(32, R), tap(33, B), tap(34, R), tap(35, B),
      { beat: 36, type: 'dual' }, { beat: 37, type: 'dual' }, tap(38, B), tap(39, R),
      { beat: 40, type: 'hold', color: B, length: 2 }, tap(42, R), tap(43, R),
      tap(44, B), tap(44.5, R), tap(45, B), { beat: 46, type: 'dual' },
      tap(48, R), tap(49, B), tap(50, R), tap(50.5, B), tap(51, R),
      { beat: 52, type: 'hold', color: R, length: 3 }, tap(55, B),
      tap(56, B), tap(57, R), tap(58, B), tap(59, R),
      { beat: 60, type: 'mash', color: R, length: 2, count: 6 }, { beat: 63, type: 'dual' },
    ],
  };
  if (typeof module !== 'undefined' && module.exports) module.exports = chart;
  else root.HC_CHART = chart;
})(typeof window !== 'undefined' ? window : globalThis);
