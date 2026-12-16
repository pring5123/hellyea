// 인카운터: 광장에 들어서면 경비 드론이 기습하고, 다음 마디부터 리듬 전투(P1과 같은 판정)로 넘어간다.
// 위치는 고정, 탄은 드론 포구에서 판정점까지 날아온다. 격파하면 다음 마디에 플랫포머 BGM으로 돌아간다.
using System.Collections.Generic;
using HC.Core;
using UnityEngine;

namespace HC
{
    public class Combat
    {
        public enum Phase { Idle, Ambush, Fight, Finisher, Failed, Cleared }
        public Phase Ph = Phase.Idle;
        public Battle Battle;
        public float Approach = 0.5f; // 탄 도달 시간 (사양서 4장 기본값)
        public string Finale;
        public Vector2 DronePos;

        readonly Game g;
        readonly Chart chart;
        readonly Transform layer;
        SpriteRenderer drone;
        Sprite[] droneF;
        Vector2 droneFrom, droneTo;
        double startBeat;
        float phT, overloadT = -1;
        Lane lastLane = Lane.Blue;
        readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();
        int used;
        Sprite noteBlue, noteRed, pixel;

        public Combat(Game g, Transform parent, Chart chart)
        {
            this.g = g; this.chart = chart;
            layer = new GameObject("Combat").transform; layer.SetParent(parent, false);
            noteBlue = Res.One("Sprites/note_blue", new Vector2(0.5f, 0.5f));
            noteRed = Res.One("Sprites/note_red", new Vector2(0.5f, 0.5f));
            pixel = Res.One("Sprites/pixel", new Vector2(0f, 0.5f));
            droneF = Res.Sheet("Sprites/drone", 40, new Vector2(0.5f, 0.5f));
        }

        public double FirstNoteBeat => startBeat + chart.beatsPerBar;
        public bool Busy => Ph == Phase.Ambush || Ph == Phase.Fight || Ph == Phase.Finisher || Ph == Phase.Failed;

        public void Start()
        {
            var p = g.Player;
            Ph = Phase.Ambush; phT = 0; overloadT = -1; Finale = null;
            p.Locked = true; p.Vel = Vector2.zero; p.Facing = 1;
            p.Fp.Play(Res.MoT1("combat_idle_blue"), true); // 쌍수 응원봉을 꺼내 드는 연출 자리 (9장 추천)
            if (drone == null) drone = Spr.Make(layer, "Drone", droneF[0], 8);
            drone.enabled = true;
            droneTo = p.Pos + new Vector2(128, 26);
            droneFrom = droneTo + new Vector2(30, 120);
            DronePos = droneFrom;
            g.Sfx("alarm");
            g.Toast("경비 드론 기습!", 1.2f);
            // 7장 #10 추천: 기습 연출 후 다음 마디부터 전투 BGM. 노트는 그다음 마디부터.
            startBeat = g.Clock.NextBar(2.0);
            g.Clock.SetLayersAt(true, startBeat);
            Battle = new Battle(chart, g.BattleCfg(), startBeat + chart.beatsPerBar, p.HP);
        }

        public void Reset()
        {
            Ph = Phase.Idle; Battle = null;
            if (drone != null) drone.enabled = false;
            Clear();
            g.Clock.SetLayersAt(false, g.Clock.NextBar(0.01));
        }

        Vector2 J(Lane l) => g.Player.Pos + new Vector2(22, l == Lane.Blue ? 20 : 9);
        Vector2 Muzzle => DronePos + new Vector2(-20, -7);

        public void Tick(float dt)
        {
            if (Ph == Phase.Idle || Ph == Phase.Cleared) { Clear(); return; }
            var p = g.Player;
            double now = g.Clock.Now;
            double tIn = now - g.OffsetSec;
            phT += dt;

            if (Ph == Phase.Ambush)
            {
                float k = Mathf.Clamp01(phT / 0.9f);
                DronePos = Vector2.Lerp(droneFrom, droneTo, 1 - (1 - k) * (1 - k));
                if (g.Clock.Beat >= startBeat) { Ph = Phase.Fight; phT = 0; }
                p.Fp.Tick(dt);
            }
            else if (Ph == Phase.Fight)
            {
                foreach (var e in HCInput.Events)
                {
                    var lane = e.Key == K.Z ? Lane.Blue : Lane.Red;
                    double t = now - e.Ago - g.OffsetSec;
                    if (e.Down) Battle.Press(lane, t); else Battle.Release(lane, t);
                }
                Battle.Update(tIn);
                foreach (var ev in Battle.DrainEvents()) Handle(ev, now);
                p.HP = Battle.HP;
                if (Ph == Phase.Fight) AnimateFighter(dt);
                DronePos = droneTo + new Vector2(0, Mathf.Round(Mathf.Sin(phT * 2.6f) * 2f));
                if (overloadT >= 0) DronePos += new Vector2(Random.Range(-1, 2), Random.Range(-1, 1));
            }
            else if (Ph == Phase.Finisher)
            {
                p.Fp.Tick(dt);
                if (p.Fp.Frame >= 4 && drone.sprite != droneF[4])
                {
                    drone.sprite = droneF[4];
                    DronePos = new Vector2(droneTo.x, g.Lv.GroundBelow(droneTo.x, droneTo.y) + 20); // 잔해 프레임은 아래쪽에 그려져 있다
                    g.Sfx("finisher");
                    g.Flash(Color.white, Finale == "All Perfect" ? 0.9f : 0.6f);
                    for (int i = 0; i < 6; i++) g.Spark("spark_amber", droneTo + new Vector2(Random.Range(-16, 16), Random.Range(-14, 14)));
                }
                if (p.Fp.Done)
                {
                    Ph = Phase.Cleared; p.Locked = false;
                    g.Clock.SetLayersAt(false, g.Clock.NextBar(0.01));
                    g.Toast(Finale, 2.5f);
                    p.Fp.Play(Res.MoT1("idle"), true);
                }
            }
            else if (Ph == Phase.Failed) { /* 플레이어 사망 연출은 Game이 처리하고 체크포인트로 되돌린다 */ }

            if (drone != null && drone.enabled)
            {
                if (Ph == Phase.Fight || Ph == Phase.Ambush)
                {
                    int f = overloadT >= 0 ? 3 : (phT % 0.5f < 0.25f ? 0 : 1);
                    if (Ph == Phase.Fight && overloadT < 0 && Firing(now)) f = 2;
                    drone.sprite = droneF[f];
                }
                Spr.Place(drone, DronePos);
            }
            DrawNotes(now - g.OffsetSec);
        }

        bool Firing(double now)
        {
            foreach (var n in Battle.Notes)
            {
                if (n.Status == NoteStatus.Cancelled) continue;
                double d = Approach - (n.T - now);
                if (d >= 0 && d < 0.09) return true;
            }
            return false;
        }

        void Handle(BattleEvent e, double now)
        {
            var p = g.Player;
            switch (e.Type)
            {
                case EvType.Judge:
                {
                    var n = e.Note;
                    bool both = n.Type == NoteType.Dual;
                    if (e.Grade == Grade.Perfect || e.Grade == Grade.Good)
                    {
                        if (e.Part != "tail" && n.Type != NoteType.Mash)
                        {
                            lastLane = both ? lastLane : n.Color;
                            p.Fp.Play(Res.MoT1(both ? "attack_both" : n.Color == Lane.Blue ? "attack_blue" : "attack_red"), true);
                        }
                        g.Sfx(n.Color == Lane.Red && !both ? "block_red" : "block_blue");
                        if (both) { g.Spark("spark_blue", J(Lane.Blue)); g.Spark("spark_red", J(Lane.Red)); }
                        else g.Spark(n.Color == Lane.Blue ? "spark_blue" : "spark_red", J(n.Color));
                        if (e.Err.HasValue && e.Part != "tail" && n.Type != NoteType.Mash) g.RecordError(e.Err.Value * 1000);
                        if (e.Part != "tail") g.Judge(e.Grade == Grade.Perfect ? "PERFECT" : "GOOD", e.Grade == Grade.Perfect ? Game.Amber : Game.Cream);
                        if (n.Type == NoteType.Mash) g.Judge("BREAK!", Game.Amber);
                    }
                    else if (e.Grade == Grade.Drop) g.Judge("놓침", Game.Dim);
                    else
                    {
                        p.Fp.Play(Res.MoT1("hit"), true);
                        g.Sfx("miss");
                        g.Flash(new Color(1f, 0.2f, 0.3f), 0.3f);
                        g.Judge("MISS", Game.Red);
                    }
                    break;
                }
                case EvType.MashHit:
                    g.Sfx("turret");
                    g.Spark(e.Note.Color == Lane.Blue ? "spark_blue" : "spark_red", J(e.Note.Color) + new Vector2(6, 0));
                    break;
                case EvType.Overload:
                    overloadT = 0;
                    g.Toast("OVERLOAD!", 1.2f);
                    g.Flash(Game.Amber, 0.25f);
                    break;
                case EvType.Defeat:
                    Finale = e.Finale;
                    Ph = Phase.Finisher; phT = 0;
                    p.Fp.Play(Res.MoT1("finisher"), true);
                    Clear();
                    break;
                case EvType.Fail:
                    Ph = Phase.Failed;
                    p.HP = 0; p.Die();
                    Clear();
                    break;
            }
        }

        void AnimateFighter(float dt)
        {
            var p = g.Player;
            // 홀드·연타 중에는 회전 막기 자세
            Note spin = null;
            foreach (var n in Battle.Notes)
                if (n.Status == NoteStatus.Holding || n.Status == NoteStatus.Mashing) { spin = n; break; }
            var cur = p.Fp.Cur;
            bool acting = cur != null && !cur.Loop && !p.Fp.Done;
            if (spin != null && !acting) p.Fp.Play(Res.MoT1(spin.Color == Lane.Blue ? "spin_blue" : "spin_red"));
            else if (!acting && (spin == null)) p.Fp.Play(Res.MoT1(lastLane == Lane.Blue ? "combat_idle_blue" : "combat_idle_red"));
            p.Fp.Tick(dt);
        }

        // ---------- 노트 그리기 ----------
        SpriteRenderer Get()
        {
            if (used >= pool.Count) pool.Add(Spr.Make(layer, "n", null, 15));
            var sr = pool[used++];
            sr.enabled = true; sr.color = Color.white; sr.sortingOrder = 15;
            sr.transform.localScale = Vector3.one; sr.transform.localRotation = Quaternion.identity;
            return sr;
        }
        void Clear() { foreach (var s in pool) s.enabled = false; used = 0; }

        Vector2 At(Lane l, double t, double now)
        {
            float k = (float)((t - now) / Approach);
            return J(l) + (Muzzle - J(l)) * k;
        }

        void Dot(Sprite s, Vector2 pos, float alpha, float scale = 1f)
        {
            var sr = Get(); sr.sprite = s; sr.color = new Color(1, 1, 1, alpha);
            sr.transform.localScale = new Vector3(scale, scale, 1);
            Spr.Place(sr, pos);
        }

        void Beam(Vector2 a, Vector2 b, Color c, float thick)
        {
            var sr = Get(); sr.sprite = pixel; sr.color = c; sr.sortingOrder = 14;
            var d = b - a;
            sr.transform.localPosition = new Vector3(Mathf.Round(a.x) / 16f, Mathf.Round(a.y) / 16f, 0);
            sr.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            sr.transform.localScale = new Vector3(d.magnitude, thick, 1);
        }

        void DrawNotes(double now)
        {
            Clear();
            if (Battle == null || (Ph != Phase.Fight && Ph != Phase.Ambush)) return;
            // 판정점 표시 (리듬게임 스테이지 구성 유지)
            foreach (var l in new[] { Lane.Blue, Lane.Red })
            {
                var j = J(l);
                Beam(j + new Vector2(0, -5), j + new Vector2(0, 5), new Color(1, 1, 1, 0.35f), 1);
            }
            foreach (var n in Battle.Notes)
            {
                if (n.Status == NoteStatus.Cancelled) continue;
                double ahead = n.T - now;
                if (ahead > Approach) continue;
                bool missed = n.Status == NoteStatus.Done && n.Result == Grade.Miss;
                if (n.Status == NoteStatus.Done && !missed) continue;
                if (missed && now - System.Math.Max(n.T, n.TEnd) > 0.3) continue;
                float alpha = missed ? Mathf.Clamp01(1 - (float)(now - n.T) / 0.3f) * 0.6f : 1f;
                switch (n.Type)
                {
                    case NoteType.Tap:
                        Dot(n.Color == Lane.Blue ? noteBlue : noteRed, At(n.Color, n.T, now), alpha);
                        break;
                    case NoteType.Dual:
                    {
                        var a = At(Lane.Blue, n.T, now); var b = At(Lane.Red, n.T, now);
                        Beam(b, a, new Color(1, 1, 1, 0.6f * alpha), 1);
                        if (!n.PressBlue.HasValue) Dot(noteBlue, a, alpha);
                        if (!n.PressRed.HasValue) Dot(noteRed, b, alpha);
                        break;
                    }
                    case NoteType.Hold:
                    {
                        double tailT = System.Math.Min(n.TEnd, now + Approach);
                        var head = n.Status == NoteStatus.Holding ? J(n.Color) : At(n.Color, n.T, now);
                        var tail = At(n.Color, tailT, now);
                        var c = n.Color == Lane.Blue ? new Color(0.28f, 0.52f, 1f, 0.75f * alpha) : new Color(0.93f, 0.24f, 0.34f, 0.75f * alpha);
                        Beam(head, tail, c, 4);
                        if (n.Status != NoteStatus.Holding) Dot(n.Color == Lane.Blue ? noteBlue : noteRed, head, alpha);
                        if (n.TEnd <= now + Approach) Dot(n.Color == Lane.Blue ? noteBlue : noteRed, tail, alpha, 0.6f);
                        break;
                    }
                    case NoteType.Mash:
                    {
                        var pos = At(n.Color, n.T, now);
                        if (pos.x < J(n.Color).x + 10) pos = J(n.Color) + new Vector2(10, 0);
                        float wob = n.Status == NoteStatus.Mashing ? Mathf.Sin(Time.time * 40) * 0.08f : 0;
                        Dot(n.Color == Lane.Blue ? noteBlue : noteRed, pos, alpha, 1.6f + wob);
                        g.WorldText(pos + new Vector2(0, 14), (n.Count - n.Hits).ToString(), Game.Cream);
                        break;
                    }
                }
            }
            for (int i = used; i < pool.Count; i++) pool[i].enabled = false;
        }
    }
}
