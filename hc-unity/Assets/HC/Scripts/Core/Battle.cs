// HC 리듬 전투 판정 코어 (UnityEngine 의존 없음).
// 브라우저 P1 프로토타입의 core.js를 옮긴 것이다. 시간 단위는 모두 "곡 시간(초)"이며,
// 호출하는 쪽이 오디오 시계(AudioSettings.dspTime)로 계산해 넘긴다.
using System;
using System.Collections.Generic;

namespace HC.Core
{
    // ---------- 보면 (사양서 6장 JSON 형식, JsonUtility로 읽는다) ----------
    [Serializable] public class ChartLoop { public float startBeat; public float lengthBeats; }
    [Serializable] public class ChartNote
    {
        public float beat;
        public string type;   // tap | dual | hold | mash
        public string color;  // blue | red
        public float length;  // hold, mash
        public int count;     // mash
        public bool highlight;
    }
    [Serializable] public class Chart
    {
        public string song;
        public float bpm;
        public float offset;
        public int beatsPerBar = 4;
        public ChartLoop loop;
        public List<ChartNote> notes = new List<ChartNote>();
    }

    public class BattleConfig
    {
        public double Perfect = 0.045;   // ±45ms (7장 #5)
        public double Good = 0.095;      // ±95ms
        public double DualGap = 0.040;   // 동시 입력 인정 간격
        public float BaseDamage = 5f;
        public float GoodDamageRatio = 0.1f;
        public float MaxHP = 100f;
        public int GaugeMax = 100;
    }

    public enum Lane { Blue, Red }
    public enum NoteType { Tap, Dual, Hold, Mash }
    public enum NoteStatus { Pending, Holding, Mashing, Done, Cancelled }
    public enum Grade { None, Perfect, Good, Miss, Drop }
    public enum BattleState { Fighting, Overload, Defeated, Failed }

    public class Note
    {
        public int Id;
        public NoteType Type;
        public Lane Color;
        public double Beat, T, EndBeat, TEnd;
        public bool Highlight;
        public int Count, Hits;
        public NoteStatus Status = NoteStatus.Pending;
        public Grade Result = Grade.None;
        public double? PressBlue, PressRed;
        public bool HasLane(Lane l) => Type == NoteType.Dual || Color == l;
    }

    public enum EvType { Judge, MashHit, Empty, Overload, Defeat, Fail }
    public struct BattleEvent
    {
        public EvType Type;
        public Note Note;
        public Grade Grade;
        public double? Err;      // 초. Miss·자동 인정이면 null
        public int Stacks;
        public float Damage;
        public double T;
        public string Part;      // head | tail | gap | null
        public Lane Lane;
        public string Finale;    // Defeat일 때 등급
    }

    public class Battle
    {
        public const int StackTap = 1, StackDual = 2, StackHoldHead = 1, StackHoldTail = 1, StackMash = 2, StackHighlight = 0;

        public readonly BattleConfig Cfg;
        public readonly Chart Chart;
        public readonly double Spb;
        public readonly int Bpb;
        readonly double loopLen;
        readonly double minBeat;
        public float HP;
        public int Gauge, Combo, MaxCombo;
        public int Perfects, Goods, Misses, Drops;
        public BattleState State = BattleState.Fighting;
        public double KillBeat = double.NaN;
        public readonly List<Note> Notes = new List<Note>();
        readonly List<BattleEvent> events = new List<BattleEvent>();
        int nextLoop, nextId;

        /// <param name="minBeat">이 박 이전의 노트는 만들지 않는다 (곡 중간에 전투가 시작될 때)</param>
        /// <param name="startHP">플랫포머에서 깎인 HP 그대로 시작한다 (사양서 7장)</param>
        public Battle(Chart chart, BattleConfig cfg = null, double minBeat = 0, float? startHP = null)
        {
            Chart = chart;
            Cfg = cfg ?? new BattleConfig();
            Spb = 60.0 / chart.bpm;
            Bpb = chart.beatsPerBar > 0 ? chart.beatsPerBar : 4;
            loopLen = chart.loop != null && chart.loop.lengthBeats > 0 ? chart.loop.lengthBeats : double.PositiveInfinity;
            this.minBeat = minBeat;
            HP = startHP ?? Cfg.MaxHP;
            nextLoop = double.IsInfinity(loopLen) ? 0 : (int)Math.Floor(minBeat / loopLen);
            EnsureNotes(minBeat);
        }

        public double BeatToTime(double beat) => Chart.offset + beat * Spb;
        public double TimeToBeat(double t) => (t - Chart.offset) / Spb;
        bool Active => State == BattleState.Fighting || State == BattleState.Overload;

        // 루프 구간을 반복 전개해서 "절대 박" 노트를 만든다.
        void EnsureNotes(double uptoBeat)
        {
            double start = Chart.loop != null ? Chart.loop.startBeat : 0;
            bool once = double.IsInfinity(loopLen);
            while (once ? nextLoop == 0 : nextLoop * loopLen <= uptoBeat + loopLen)
            {
                double basis = once ? 0 : nextLoop * loopLen;
                foreach (var src in Chart.notes)
                {
                    double beat = basis + (src.beat - start);
                    if (beat < minBeat) continue;
                    var n = new Note
                    {
                        Id = nextId++, Type = ParseType(src.type), Color = src.color == "red" ? Lane.Red : Lane.Blue,
                        Beat = beat, T = BeatToTime(beat), Highlight = src.highlight, Count = Math.Max(1, src.count),
                    };
                    if (n.Type == NoteType.Hold || n.Type == NoteType.Mash)
                    {
                        n.EndBeat = beat + (src.length > 0 ? src.length : 1);
                        n.TEnd = BeatToTime(n.EndBeat);
                    }
                    Notes.Add(n);
                }
                nextLoop++;
                if (once) break;
            }
            if (Notes.Count > 400)
            {
                double cut = BeatToTime(uptoBeat) - 2;
                Notes.RemoveAll(n => (n.Status == NoteStatus.Done || n.Status == NoteStatus.Cancelled) && Math.Max(n.T, n.TEnd) < cut);
            }
        }

        static NoteType ParseType(string s)
        {
            switch (s)
            {
                case "dual": return NoteType.Dual;
                case "hold": return NoteType.Hold;
                case "mash": return NoteType.Mash;
                default: return NoteType.Tap;
            }
        }

        public Grade GradeOf(double err)
        {
            double a = Math.Abs(err);
            if (a <= Cfg.Perfect) return Grade.Perfect;
            if (a <= Cfg.Good) return Grade.Good;
            return Grade.Miss;
        }

        void Apply(Note n, Grade g, int stacks, double? err, double t, string part = null)
        {
            float dmg = 0;
            switch (g)
            {
                case Grade.Perfect: Combo++; Perfects++; break;
                case Grade.Good: Combo++; Goods++; dmg = Cfg.BaseDamage * Cfg.GoodDamageRatio; break;
                case Grade.Miss: Combo = 0; Misses++; dmg = Cfg.BaseDamage; stacks = 0; break;
                case Grade.Drop: Drops++; stacks = 0; break; // 홀드 중간에 뗌: 피해 없음, 스택만 잃음
            }
            MaxCombo = Math.Max(MaxCombo, Combo);
            HP = Math.Max(0f, HP - dmg);
            events.Add(new BattleEvent { Type = EvType.Judge, Note = n, Grade = g, Err = err, Stacks = stacks, Damage = dmg, T = t, Part = part });
            if (stacks > 0) AddGauge(stacks, t);
            if (HP <= 0 && Active)
            {
                State = BattleState.Failed;
                events.Add(new BattleEvent { Type = EvType.Fail, T = t });
            }
        }

        void AddGauge(int stacks, double t)
        {
            if (State != BattleState.Fighting) return;
            Gauge = Math.Min(Cfg.GaugeMax, Gauge + stacks);
            if (Gauge < Cfg.GaugeMax) return;
            // 게이지가 다 차면 "다음 마디 끝"에서 격파. 그로기 동안 새 공격은 없다.
            State = BattleState.Overload;
            double beat = TimeToBeat(t);
            KillBeat = (Math.Floor(beat / Bpb) + 2) * Bpb;
            foreach (var n in Notes) if (n.Status == NoteStatus.Pending && n.Beat > beat) n.Status = NoteStatus.Cancelled;
            events.Add(new BattleEvent { Type = EvType.Overload, T = t });
        }

        public string FinaleGrade()
        {
            if (Misses == 0 && Goods == 0 && Drops == 0) return "All Perfect";
            if (Misses == 0) return "Full Combo";
            return "Clear";
        }

        /// <summary>키를 누른 순간. t = 입력 시각(곡 시간)</summary>
        public void Press(Lane lane, double t)
        {
            if (!Active) return;
            double g = Cfg.Good;

            // 1) 진행 중인 연타 노트가 있으면 우선 카운트
            foreach (var n in Notes)
            {
                if (n.Type != NoteType.Mash || n.Color != lane) continue;
                if ((n.Status == NoteStatus.Pending || n.Status == NoteStatus.Mashing) && t >= n.T - g && t <= n.TEnd)
                {
                    n.Status = NoteStatus.Mashing;
                    n.Hits++;
                    events.Add(new BattleEvent { Type = EvType.MashHit, Note = n, T = t });
                    if (n.Hits >= n.Count) { n.Status = NoteStatus.Done; n.Result = Grade.Perfect; Apply(n, Grade.Perfect, StackMash, 0, t); }
                    return;
                }
            }

            // 2) 판정 범위 안의 가장 이른 대기 노트
            Note best = null;
            foreach (var n in Notes)
            {
                if (n.Status != NoteStatus.Pending || n.Type == NoteType.Mash || !n.HasLane(lane)) continue;
                if (n.Type == NoteType.Dual && (lane == Lane.Blue ? n.PressBlue : n.PressRed).HasValue) continue;
                if (Math.Abs(t - n.T) > g) continue;
                if (best == null || n.T < best.T) best = n;
            }
            if (best == null) { events.Add(new BattleEvent { Type = EvType.Empty, Lane = lane, T = t }); return; } // 허공 입력: 페널티 없음
            double err = t - best.T;

            switch (best.Type)
            {
                case NoteType.Tap:
                    best.Status = NoteStatus.Done; best.Result = GradeOf(err);
                    Apply(best, best.Result, StackTap, err, t);
                    break;
                case NoteType.Hold:
                    best.Result = GradeOf(err); best.Status = NoteStatus.Holding;
                    Apply(best, best.Result, StackHoldHead, err, t, "head");
                    break;
                case NoteType.Dual:
                    if (lane == Lane.Blue) best.PressBlue = t; else best.PressRed = t;
                    if (best.PressBlue.HasValue && best.PressRed.HasValue) ResolveDual(best, t);
                    break;
            }
        }

        void ResolveDual(Note n, double t)
        {
            double tb = n.PressBlue.Value, tr = n.PressRed.Value;
            n.Status = NoteStatus.Done;
            if (Math.Abs(tb - tr) > Cfg.DualGap)
            {
                n.Result = Grade.Miss;
                Apply(n, Grade.Miss, 0, Math.Max(tb, tr) - n.T, t, "gap");
                return;
            }
            double eb = tb - n.T, er = tr - n.T;
            double err = Math.Abs(eb) > Math.Abs(er) ? eb : er; // 더 어긋난 쪽 기준
            n.Result = GradeOf(err);
            Apply(n, n.Result, n.Highlight ? StackHighlight : StackDual, err, t);
        }

        /// <summary>키를 뗀 순간</summary>
        public void Release(Lane lane, double t)
        {
            if (!Active) return;
            foreach (var n in Notes)
            {
                if (n.Type != NoteType.Hold || n.Status != NoteStatus.Holding || n.Color != lane) continue;
                n.Status = NoteStatus.Done;
                if (t >= n.TEnd - Cfg.Good) Apply(n, Grade.Perfect, StackHoldTail, t - n.TEnd, t, "tail");
                else Apply(n, Grade.Drop, 0, t - n.TEnd, t, "tail");
            }
        }

        /// <summary>매 프레임: 지나간 노트 Miss, 홀드 자동 인정, 연타 실패, 격파 시점</summary>
        public void Update(double t)
        {
            double g = Cfg.Good;
            double beat = TimeToBeat(t);
            EnsureNotes(beat + 8);
            if (!Active) return;
            foreach (var n in Notes)
            {
                if (n.Status == NoteStatus.Pending && n.Type != NoteType.Mash && t > n.T + g)
                {
                    n.Status = NoteStatus.Done; n.Result = Grade.Miss;
                    Apply(n, Grade.Miss, 0, null, t, n.Type == NoteType.Hold ? "head" : null);
                }
                else if (n.Status == NoteStatus.Holding && t >= n.TEnd)
                {
                    n.Status = NoteStatus.Done;
                    Apply(n, Grade.Perfect, StackHoldTail, 0, t, "tail");
                }
                else if ((n.Status == NoteStatus.Pending || n.Status == NoteStatus.Mashing) && n.Type == NoteType.Mash && t > n.TEnd)
                {
                    n.Status = NoteStatus.Done; n.Result = Grade.Miss;
                    Apply(n, Grade.Miss, 0, null, t);
                }
                if (!Active) return;
            }
            if (State == BattleState.Overload && beat >= KillBeat)
            {
                State = BattleState.Defeated;
                events.Add(new BattleEvent { Type = EvType.Defeat, T = t, Finale = FinaleGrade() });
            }
        }

        public List<BattleEvent> DrainEvents()
        {
            var e = new List<BattleEvent>(events);
            events.Clear();
            return e;
        }

        /// <summary>한 루프를 전부 막았을 때 쌓이는 스택 (전투 길이 추정용)</summary>
        public static int StacksPerLoop(Chart c)
        {
            int s = 0;
            foreach (var n in c.notes)
            {
                switch (n.type)
                {
                    case "tap": s += StackTap; break;
                    case "dual": s += n.highlight ? StackHighlight : StackDual; break;
                    case "hold": s += StackHoldHead + StackHoldTail; break;
                    case "mash": s += StackMash; break;
                }
            }
            return s;
        }
    }
}
