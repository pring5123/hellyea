// 실행: node --test
const test = require('node:test');
const assert = require('node:assert');
const { Battle } = require('./core.js');

const spb = 60 / 120; // 120 BPM → 1박 0.5초
const mk = (notes, loopLen = 1000) => new Battle({ bpm: 120, offset: 0, beatsPerBar: 4, loop: { startBeat: 0, lengthBeats: loopLen }, notes });
const judges = b => b.drainEvents().filter(e => e.type === 'judge');

test('단타: 오차에 따라 Perfect/Good, 피해 0 / 0.5', () => {
  const b = mk([{ beat: 2, type: 'tap', color: 'blue' }, { beat: 4, type: 'tap', color: 'red' }]);
  b.press('blue', 1.0 + 0.030); b.press('red', 2.0 - 0.080);
  const j = judges(b);
  assert.deepStrictEqual(j.map(e => e.grade), ['perfect', 'good']);
  assert.strictEqual(b.hp, 99.5);
  assert.strictEqual(b.gauge, 2);
  assert.strictEqual(b.combo, 2);
});

test('단타: 색이 다른 키나 범위 밖 입력은 허공 처리, 지나가면 Miss 피해 5', () => {
  const b = mk([{ beat: 2, type: 'tap', color: 'blue' }]);
  b.press('red', 1.0); b.press('blue', 1.2);
  b.update(1.2);
  const j = judges(b);
  assert.strictEqual(j[0].grade, 'miss');
  assert.strictEqual(b.hp, 95); assert.strictEqual(b.combo, 0); assert.strictEqual(b.gauge, 0);
});

test('동시: 40ms 이내 두 입력 → 2스택, 더 어긋난 쪽으로 판정', () => {
  const b = mk([{ beat: 2, type: 'dual' }]);
  b.press('blue', 1.0 - 0.010); b.press('red', 1.0 + 0.020);
  const j = judges(b);
  assert.strictEqual(j[0].grade, 'perfect'); assert.strictEqual(b.gauge, 2);
});

test('동시: 한쪽만 누르면 Miss 피해 5, 간격이 벌어져도 Miss', () => {
  const b = mk([{ beat: 2, type: 'dual' }, { beat: 4, type: 'dual' }]);
  b.press('blue', 1.0); b.update(1.2);
  b.press('blue', 2.0 - 0.050); b.press('red', 2.0 + 0.020);
  const j = judges(b);
  assert.deepStrictEqual(j.map(e => e.grade), ['miss', 'miss']);
  assert.strictEqual(b.hp, 90);
});

test('홀드: 끝까지 누르면 끝 박에 자동 인정, 총 2스택', () => {
  const b = mk([{ beat: 2, type: 'hold', color: 'red', length: 2 }]);
  b.press('red', 1.0); b.update(1.5); b.update(2.0);
  const j = judges(b);
  assert.deepStrictEqual(j.map(e => e.part), ['head', 'tail']);
  assert.strictEqual(b.gauge, 2);
});

test('홀드: 중간에 떼면 스택만 잃고 피해 없음, 콤보는 유지', () => {
  const b = mk([{ beat: 2, type: 'hold', color: 'red', length: 2 }]);
  b.press('red', 1.0); b.release('red', 1.4);
  const j = judges(b);
  assert.strictEqual(j[1].grade, 'drop');
  assert.strictEqual(b.gauge, 1); assert.strictEqual(b.hp, 100); assert.strictEqual(b.combo, 1);
});

test('홀드: 끝 박 Good 범위 안에서 떼면 인정', () => {
  const b = mk([{ beat: 2, type: 'hold', color: 'red', length: 2 }]);
  b.press('red', 1.0); b.release('red', 2.0 - 0.080);
  assert.strictEqual(judges(b)[1].grade, 'perfect');
});

test('연타: 길이 안에 횟수를 채우면 2스택, 못 채우면 Miss 피해 5', () => {
  const b = mk([{ beat: 2, type: 'mash', color: 'blue', length: 2, count: 4 }, { beat: 6, type: 'mash', color: 'blue', length: 1, count: 4 }]);
  for (const t of [1.0, 1.2, 1.4, 1.6]) b.press('blue', t);
  b.press('blue', 3.0); b.update(3.6);
  const j = judges(b);
  assert.deepStrictEqual(j.map(e => e.grade), ['perfect', 'miss']);
  assert.strictEqual(b.gauge, 2); assert.strictEqual(b.hp, 95);
});

test('과부하: 게이지가 차면 이후 노트 취소, 다음 마디 끝에서 격파', () => {
  const notes = [0, 1, 2].map(i => ({ beat: 4 + i, type: 'tap', color: 'blue' }));
  const b = new Battle({ bpm: 120, offset: 0, beatsPerBar: 4, loop: { startBeat: 0, lengthBeats: 16 }, notes }, { gaugeMax: 2 });
  b.press('blue', 2.0); b.press('blue', 2.5); // 4박, 5박 → 게이지 2
  assert.strictEqual(b.state, 'overload');
  assert.strictEqual(b.killBeat, 12); // 5박이 속한 2마디(4~7박) 다음 마디의 끝
  b.update(3.0); // 6박 노트는 취소돼 Miss가 나오지 않음
  assert.strictEqual(b.counts.miss, 0);
  b.update(12 * spb);
  const d = b.drainEvents().find(e => e.type === 'defeat');
  assert.strictEqual(d.grade, 'All Perfect');
});

test('HP 0 → 실패, 이후 입력 무시', () => {
  const notes = Array.from({ length: 25 }, (_, i) => ({ beat: i + 1, type: 'tap', color: 'red' }));
  const b = mk(notes);
  b.update(30);
  assert.strictEqual(b.state, 'failed'); assert.strictEqual(b.hp, 0);
  assert.strictEqual(b.counts.miss, 20);
});

test('루프 전개: 루프 길이만큼 박을 더해 반복 생성', () => {
  const b = new Battle({ bpm: 120, offset: 0, loop: { startBeat: 0, lengthBeats: 8 }, notes: [{ beat: 1, type: 'tap', color: 'blue' }] });
  b.update(9 * spb);
  const beats = b.notes.map(n => n.beat);
  assert.ok(beats.includes(1) && beats.includes(9) && beats.includes(17));
});

test('피날레 등급: Good이 있으면 Full Combo, Miss가 있으면 Clear', () => {
  const b = mk([]);
  b.counts = { perfect: 3, good: 1, miss: 0, drop: 0 }; assert.strictEqual(b.finaleGrade(), 'Full Combo');
  b.counts.miss = 1; assert.strictEqual(b.finaleGrade(), 'Clear');
});
