// 플랫포머 오브젝트: 박자 이동 발판, 박자 터렛과 탄, 회복 상자, 체크포인트, 안내 단말기, 신호탑, 장식.
// 박자에 맞는 것은 모두 SongClock의 박(beat)으로 위치·발사 시각을 계산한다.
using UnityEngine;

namespace HC
{
    static class Spr
    {
        public static SpriteRenderer Make(Transform parent, string name, Sprite s, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s; sr.sortingOrder = order;
            return sr;
        }
        public static void Place(SpriteRenderer sr, Vector2 px) =>
            sr.transform.localPosition = new Vector3(Mathf.Round(px.x) / 16f, Mathf.Round(px.y) / 16f, 0);
    }

    /// <summary>8박 주기: 2박 정지 → 2박 이동 → 2박 정지 → 2박 복귀. 박자에 맞춰 움직인다.</summary>
    public class MovingPlatform
    {
        public Vector2 A, B, Cur, Delta;
        public const float Width = 48f;
        readonly SpriteRenderer sr;
        public float Top => Cur.y + 8f;
        public float X0 => Cur.x;
        public float X1 => Cur.x + Width;

        public MovingPlatform(Transform parent, Vector2 a, Vector2 b)
        {
            A = a; B = b; Cur = a;
            sr = Spr.Make(parent, "Platform", Res.One("Sprites/platform", Vector2.zero), 4);
            Spr.Place(sr, Cur);
        }

        public static float Ease(float x) => x * x * (3 - 2 * x);

        public void Tick(double beat)
        {
            double ph = ((beat % 8) + 8) % 8;
            float k;
            if (ph < 2) k = 0;
            else if (ph < 4) k = Ease((float)(ph - 2) / 2f);
            else if (ph < 6) k = 1;
            else k = 1 - Ease((float)(ph - 6) / 2f);
            var next = Vector2.Lerp(A, B, k);
            Delta = next - Cur;
            Cur = next;
            Spr.Place(sr, Cur);
        }
    }

    public class Bullet
    {
        public Vector2 Pos, Vel;
        public bool Alive = true;
        public float Life;
        public readonly SpriteRenderer Sr;
        public Bullet(Transform parent, Sprite s)
        {
            Sr = Spr.Make(parent, "Bullet", s, 15);
        }
        public void Parry() { Alive = false; }
    }

    /// <summary>박자 터렛: 2박마다 한 발. parity로 짝수 박/홀수 박을 고른다.</summary>
    public class Turret
    {
        public readonly Vector2 Muzzle;
        public readonly int Parity, Every = 2;
        public const float BulletSpeed = 64f, Range = 15 * 16f;
        readonly SpriteRenderer sr;
        readonly Sprite[] frames;
        int lastBeat = int.MinValue;
        float flash;
        readonly Vector2 tilePos;

        public Turret(Transform parent, Vector2 tile, int parity)
        {
            tilePos = tile; Parity = parity;
            frames = Res.Sheet("Sprites/turret", 16, Vector2.zero);
            sr = Spr.Make(parent, "Turret", frames[0], 6);
            Spr.Place(sr, tile);
            Muzzle = tile + new Vector2(0, 7.5f);
        }

        public void Tick(float dt, double beat, double spb, Player p, Game game)
        {
            flash -= dt;
            sr.sprite = frames[flash > 0 ? 1 : 0];
            int bi = (int)System.Math.Floor(beat);
            if (bi == lastBeat) return;
            int prev = lastBeat; lastBeat = bi;
            if (prev == int.MinValue || bi % Every != Parity) return;
            float dx = Muzzle.x - p.Pos.x;
            if (p.Dead || p.Locked || dx < 8f || dx > Range || Mathf.Abs(p.Pos.y + 12 - Muzzle.y) > 64f) return;
            // 박을 지난 만큼 앞으로 보내서, 탄의 위치가 정확히 박자 기준이 되게 한다
            float late = (float)((beat - bi) * spb);
            game.FireBullet(Muzzle + new Vector2(-BulletSpeed * late, 0), new Vector2(-BulletSpeed, 0));
            flash = 0.1f;
            if (dx < 10 * 16f) game.Sfx("turret");
        }
    }

    public class HealBox
    {
        public readonly Vector2 Pos; public bool Opened;
        readonly SpriteRenderer sr; readonly Sprite[] f;
        public const float Amount = 30f; // 사양 미정: 30 회복
        public HealBox(Transform parent, Vector2 pos)
        {
            Pos = pos; f = Res.Sheet("Sprites/healbox", 16, Vector2.zero);
            sr = Spr.Make(parent, "HealBox", f[0], 5); Spr.Place(sr, pos);
        }
        public bool Near(Player p) => Mathf.Abs(p.Pos.x - (Pos.x + 8)) < 14 && Mathf.Abs(p.Pos.y - Pos.y) < 12;
        public void Open() { Opened = true; sr.sprite = f[1]; }
    }

    public class Checkpoint
    {
        public readonly Vector2 Pos; public bool On;
        readonly SpriteRenderer sr; readonly Sprite[] f;
        public Checkpoint(Transform parent, Vector2 pos)
        {
            Pos = pos; f = Res.Sheet("Sprites/checkpoint", 16, Vector2.zero);
            sr = Spr.Make(parent, "Checkpoint", f[0], 5); Spr.Place(sr, pos);
        }
        public bool Near(Player p) => Mathf.Abs(p.Pos.x - (Pos.x + 8)) < 14 && Mathf.Abs(p.Pos.y - Pos.y) < 12;
        public void Set(bool on) { On = on; sr.sprite = f[on ? 1 : 0]; }
        public Vector2 RespawnAt => Pos + new Vector2(8 + 14, 0);
    }

    public class Sign
    {
        public readonly Vector2 Pos; public readonly string Text;
        public Sign(Transform parent, Vector2 pos, string text)
        {
            Pos = pos; Text = text;
            Spr.Place(Spr.Make(parent, "Sign", Res.One("Sprites/sign", Vector2.zero), 3), pos);
        }
        public bool Near(Player p) => Mathf.Abs(p.Pos.x - (Pos.x + 8)) < 28 && Mathf.Abs(p.Pos.y - Pos.y) < 40;
    }

    public class Goal
    {
        public readonly Vector2 Pos;
        readonly SpriteRenderer sr; readonly Sprite[] f;
        public Goal(Transform parent, Vector2 pos)
        {
            Pos = pos; f = Res.Sheet("Sprites/tower", 32, Vector2.zero);
            sr = Spr.Make(parent, "Tower", f[0], 2); Spr.Place(sr, pos + new Vector2(-8, 0));
        }
        public void Tick(double beat) { sr.sprite = f[(beat % 1) < 0.5 ? 0 : 1]; }
        public bool Near(Player p) => Mathf.Abs(p.Pos.x - (Pos.x + 8)) < 16 && Mathf.Abs(p.Pos.y - Pos.y) < 12;
    }

    /// <summary>짧게 재생하고 사라지는 효과</summary>
    public class Fx
    {
        public FramePlayer Fp; public SpriteRenderer Sr; public bool Alive = true;
    }
}
