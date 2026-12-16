// MO-T1 플랫포머 조작. 물리 엔진 없이 타일 격자 충돌로 움직인다 (픽셀 단위, 박자 오브젝트와 같은 시간축).
using System.Collections.Generic;
using UnityEngine;

namespace HC
{
    public class Player
    {
        // 조작감 수치 (사양서 5장: 개발 중 임의 지정)
        public const float RunSpeed = 88f, AccelGround = 900f, AccelAir = 600f, Decel = 1400f;
        public const float Gravity = 820f, JumpVel = 292f, MaxFall = 330f, Coyote = 0.08f, JumpBuffer = 0.1f;
        public const float HalfW = 6f, Height = 26f;
        public const float SlashActive = 0.15f, SlashRadius = 26f, IFrames = 1f;
        public const float MaxHP = 100f;

        public Vector2 Pos, Vel;
        public int Facing = 1;
        public bool Grounded;
        public float HP = MaxHP;
        public bool Locked;        // 리듬 전투 중 (위치 고정)
        public bool Dead;
        public float DeadT;
        public Vector2 LastSafe;
        public MovingPlatform Riding;
        public int Parries, Hits;

        float coyoteT, bufferT, landT, hurtT = 99f, invuln;
        float slashT = 99f, slashLock;
        bool slashHit, slashResolved = true;
        public readonly GameObject Go;
        public readonly SpriteRenderer Sr;
        public readonly FramePlayer Fp;
        readonly Game game;

        public Player(Game game, Transform parent, Vector2 start)
        {
            this.game = game;
            Go = new GameObject("MO-T1");
            Go.transform.SetParent(parent, false);
            Sr = Go.AddComponent<SpriteRenderer>();
            Sr.sortingOrder = 10;
            Fp = new FramePlayer(Sr);
            Pos = start; LastSafe = start;
            Fp.Play(Res.MoT1("idle"));
        }

        public Vector2 Center => Pos + new Vector2(0, Height * 0.55f);
        public bool Invulnerable => invuln > 0;
        public bool Slashing => slashT < SlashActive;
        public Rect Box => new Rect(Pos.x - HalfW, Pos.y, HalfW * 2, Height);

        public void Hurt(float dmg, float fromX)
        {
            if (Dead || invuln > 0) return;
            HP = Mathf.Max(0, HP - dmg);
            Hits++;
            invuln = IFrames; hurtT = 0;
            if (!Locked) Fp.Play(Res.MoT1("hit"), true);
            game.Sfx("hurt");
            game.Flash(new Color(1f, 0.2f, 0.3f), 0.25f);
            if (!Locked) { Vel.x = Mathf.Sign(Pos.x - fromX) * 70f; if (Grounded) Vel.y = 110f; }
            if (HP <= 0) Die();
        }

        public void Die()
        {
            Dead = true; DeadT = 0; Vel = Vector2.zero;
            Fp.Play(Res.MoT1("death"), true);
        }

        public void Respawn(Vector2 at)
        {
            slashResolved = true; slashLock = 0;
            Dead = false; HP = MaxHP; Pos = at; LastSafe = at; Vel = Vector2.zero; invuln = 1f; hurtT = 99f; slashT = 99f;
            Locked = false; Riding = null;
            Fp.Play(Res.MoT1("idle"), true);
        }

        public void Heal(float v) { HP = Mathf.Min(MaxHP, HP + v); }

        public void Tick(float dt, Level lv, List<MovingPlatform> plats, List<Bullet> bullets, double spb)
        {
            invuln -= dt; hurtT += dt; slashT += dt; slashLock -= dt; landT += dt;
            if (Dead) { DeadT += dt; Fp.Tick(dt); Draw(); return; }
            if (Locked) { Draw(); return; } // 전투 중 애니메이션은 전투 쪽이 고른다

            // ---------- 입력 ----------
            float dir = (HCInput.Held(K.Right) ? 1 : 0) - (HCInput.Held(K.Left) ? 1 : 0);
            if (hurtT < 0.2f) dir = 0;
            if (dir != 0 && slashT > 0.12f) Facing = dir > 0 ? 1 : -1;
            if (HCInput.Down(K.X)) bufferT = JumpBuffer; else bufferT -= dt;
            if (HCInput.Down(K.Z) && slashLock <= 0) StartSlash();

            // ---------- 수평 ----------
            float target = dir * RunSpeed * (slashT < 0.25f ? 0.5f : 1f);
            float acc = dir != 0 ? (Grounded ? AccelGround : AccelAir) : Decel;
            Vel.x = Mathf.MoveTowards(Vel.x, target, acc * dt);

            // ---------- 점프 ----------
            coyoteT = Grounded ? Coyote : coyoteT - dt;
            if (bufferT > 0 && coyoteT > 0)
            {
                Vel.y = JumpVel; bufferT = 0; coyoteT = 0; Grounded = false; Riding = null;
                game.Sfx("jump");
            }
            if (!HCInput.Held(K.X) && Vel.y > 0) Vel.y *= Mathf.Pow(0.0005f, dt); // 일찍 떼면 낮게
            Vel.y = Mathf.Max(Vel.y - Gravity * dt, -MaxFall);

            // ---------- 이동 발판에 실려 가기 ----------
            if (Riding != null) Pos += Riding.Delta;

            // ---------- 충돌 (x 먼저, 그다음 y) ----------
            float nx = Pos.x + Vel.x * dt;
            if (lv.Overlaps(nx - HalfW, Pos.y, nx + HalfW, Pos.y + Height))
            {
                nx = Vel.x > 0 ? Mathf.Floor((nx + HalfW) / Level.T) * Level.T - HalfW - 0.01f
                               : Mathf.Ceil((nx - HalfW) / Level.T) * Level.T + HalfW + 0.01f;
                Vel.x = 0;
            }
            Pos.x = nx;

            float prevY = Pos.y;
            float ny = Pos.y + Vel.y * dt;
            bool wasGrounded = Grounded;
            Grounded = false;
            if (lv.Overlaps(Pos.x - HalfW, ny, Pos.x + HalfW, ny + Height))
            {
                if (Vel.y <= 0) { ny = Mathf.Ceil(ny / Level.T) * Level.T; Grounded = true; Riding = null; }
                else ny = Mathf.Floor((ny + Height) / Level.T) * Level.T - Height - 0.01f;
                Vel.y = 0;
            }
            // 이동 발판은 위에서만 밟힌다 (한 방향 발판)
            if (!Grounded && Vel.y <= 0)
            {
                foreach (var p in plats)
                {
                    float top = p.Top;
                    if (Pos.x + HalfW > p.X0 && Pos.x - HalfW < p.X1 && prevY >= top - 1.5f && ny <= top)
                    { ny = top; Vel.y = 0; Grounded = true; Riding = p; break; }
                }
            }
            if (Riding != null && (!Grounded || Pos.x + HalfW < Riding.X0 || Pos.x - HalfW > Riding.X1)) Riding = null;
            Pos.y = ny;
            if (Grounded && !wasGrounded) { landT = 0; }
            if (Grounded && Riding == null && lv.Solid(Mathf.FloorToInt((Pos.x - HalfW) / 16), Mathf.FloorToInt((Pos.y - 1) / 16))
                && lv.Solid(Mathf.FloorToInt((Pos.x + HalfW) / 16), Mathf.FloorToInt((Pos.y - 1) / 16))) LastSafe = Pos;

            // ---------- 구덩이 ----------
            if (Pos.y < -40)
            {
                Pos = LastSafe; Vel = Vector2.zero; Riding = null;
                Hurt(5f, Pos.x); // 사양 미정: 떨어지면 피해 5 후 마지막으로 밟은 땅으로
            }

            // ---------- 베기 판정 ----------
            if (Slashing)
            {
                var c = Center;
                foreach (var b in bullets)
                {
                    if (!b.Alive) continue;
                    var d = b.Pos - c;
                    if (d.sqrMagnitude <= SlashRadius * SlashRadius && d.x * Facing >= -3f) // 정면 180°
                    {
                        b.Parry(); slashHit = true; Parries++;
                        game.Sfx("parry");
                        game.Spark("spark_blue", b.Pos);
                    }
                }
            }
            else if (!slashResolved)
            {
                slashResolved = true;
                // 판정 창이 끝난 순간: 아무것도 못 베었으면 헛베기 딜레이 (7장 #9 추천: 반 박)
                slashLock = slashHit ? 0f : (float)(spb * 0.5);
            }

            Animate(dt);
            Draw();
        }

        void StartSlash()
        {
            slashT = 0; slashHit = false; slashResolved = false; slashLock = 99f;
            Fp.Play(Res.MoT1("attack_blue"), true);
            game.Sfx("slash");
        }

        void Animate(float dt)
        {
            if (hurtT < 0.45f) { Fp.Play(Res.MoT1("hit")); Fp.Tick(dt); return; }
            if (Fp.Cur != null && Fp.Cur.Name == "attack_blue" && !Fp.Done) { Fp.Tick(dt); return; }
            bool moving = Mathf.Abs(Vel.x) > 8f;
            if (!Grounded)
            {
                var a = Res.MoT1(moving ? "jump_move" : "jump_stand");
                int f = Vel.y > 170 ? 3 : Vel.y > 80 ? 4 : Vel.y > 20 ? 5 : Vel.y > -40 ? 6 : Vel.y > -120 ? 8 : 9;
                Fp.Show(a, f);
                return;
            }
            if (landT < 0.12f && !moving) { Fp.Show(Res.MoT1("jump_stand"), landT < 0.06f ? 10 : 11); return; }
            Fp.Play(Res.MoT1(moving ? "run" : "idle"));
            Fp.Tick(dt);
        }

        public void Draw()
        {
            Sr.flipX = Facing < 0;
            // 좌우 반전 시 몸 중심(x=33/64)이 어긋나지 않게 1px 보정
            float ox = Facing < 0 ? 1f : 0f;
            Go.transform.localPosition = new Vector3(Mathf.Round(Pos.x + ox) / 16f, Mathf.Round(Pos.y) / 16f, 0);
            Sr.enabled = !(invuln > 0 && !Dead && !Locked && Mathf.FloorToInt(invuln * 20) % 2 == 0);
        }
    }
}
