// HC P2 플랫포머 진입점. 빈 씬에서 Play를 누르면 이 컴포넌트가 스스로 만들어져 스테이지 전체를 코드로 조립한다.
// (씬·프리팹 없이 돌아가게 해서, 프로젝트를 열자마자 바로 확인할 수 있게 했다.)
// 자동 시작을 막으려면 씬에 "HC_NoAutoBoot"라는 이름의 오브젝트를 두면 된다.
using System.Collections.Generic;
using HC.Core;
using UnityEngine;

namespace HC
{
    public class Game : MonoBehaviour
    {
        public const int ViewW = 320, ViewH = 180;
        public static readonly Color Amber = new Color(1f, 0.72f, 0.29f), Cream = new Color(0.95f, 0.93f, 0.9f),
            Red = new Color(0.93f, 0.24f, 0.34f), Blue = new Color(0.28f, 0.52f, 1f), Dim = new Color(0.7f, 0.65f, 0.77f);

        static readonly Dictionary<char, string> SignText = new Dictionary<char, string>
        {
            { '1', "←→ 이동    X 점프 (길게 누르면 더 높이)" },
            { '2', "Z 베기: 바라보는 쪽 반원 안의 탄을 쳐낸다. 터렛은 박자에 맞춰 쏜다" },
            { '3', "발판은 박자에 맞춰 움직인다. 두 박 쉬고, 두 박 움직인다" },
            { '4', "↑ 상호작용: 체크포인트 저장(HP 회복) · 상자 열기" },
            { '5', "위아래 두 터렛이 박마다 번갈아 쏜다. 매 박 Z" },
            { '6', "전방 광장에서 경비 드론 반응. 전투가 시작되면 Z 파랑 · X 빨강으로 막는다" },
        };

        // ---------- 상태 ----------
        public Level Lv;
        public Player Player;
        public SongClock Clock;
        public Combat Combat;
        public double OffsetSec => offsetMs / 1000.0;
        readonly List<MovingPlatform> plats = new List<MovingPlatform>();
        readonly List<Turret> turrets = new List<Turret>();
        readonly List<Bullet> bullets = new List<Bullet>();
        readonly List<HealBox> heals = new List<HealBox>();
        readonly List<Checkpoint> cps = new List<Checkpoint>();
        readonly List<Sign> signs = new List<Sign>();
        readonly List<Fx> fxs = new List<Fx>();
        readonly List<(Vector2 pos, string text, Color col)> worldTexts = new List<(Vector2, string, Color)>();
        Goal goal;
        Vector2 respawn;
        bool cleared, debug;
        float startTime, clearTime;
        float offsetMs;
        readonly List<float> errs = new List<float>();

        Transform world;
        Camera cam;
        RenderTexture rt;
        AudioSource sfx;
        Vector2 camPos;
        SpriteRenderer[] far = new SpriteRenderer[2], mid = new SpriteRenderer[2];
        Sprite bulletSprite;

        string toast; float toastT;
        string judge; Color judgeCol; float judgeT;
        Color flashCol; float flashT, flashDur;
        GUIStyle style;
        Texture2D white;

        // ---------- 자동 시작 ----------
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (GameObject.Find("HC_NoAutoBoot") != null) return;
            new GameObject("HC_Game").AddComponent<Game>();
        }

        void Restart()
        {
            Destroy(gameObject);
            new GameObject("HC_Game").AddComponent<Game>();
        }

        void Start()
        {
            Application.runInBackground = true; // 창이 포커스를 잃어도 오디오 시계와 화면이 어긋나지 않게
            foreach (var c in FindObjectsByTypeCompat<Camera>()) if (c.gameObject != gameObject && !c.transform.IsChildOf(transform)) c.gameObject.SetActive(false);
            HCInput.Init();
            offsetMs = PlayerPrefs.GetFloat("hc_offset_ms", 0f);
            white = Texture2D.whiteTexture;

            world = new GameObject("World").transform; world.SetParent(transform, false);
            SetupCamera();
            gameObject.AddComponent<AudioListener>();
            sfx = gameObject.AddComponent<AudioSource>(); sfx.playOnAwake = false;

            var mapText = Resources.Load<TextAsset>("HC/Data/p2_map");
            var chartText = Resources.Load<TextAsset>("HC/Data/drone_chart");
            if (mapText == null || chartText == null) { Res.Problems.Add("맵 또는 보면 파일이 없습니다 (Resources/HC/Data)"); return; }
            var chart = JsonUtility.FromJson<Chart>(chartText.text);

            Lv = new Level(mapText.text);
            Lv.Build(world);
            BuildBackground();
            bulletSprite = Res.One("Sprites/bullet", new Vector2(0.5f, 0.5f));

            Vector2 start = new Vector2(32, 48);
            foreach (var s in Lv.Spawns)
            {
                var px = s.Px;
                switch (s.C)
                {
                    case 'P': start = px + new Vector2(8, 0); break;
                    case 'T': turrets.Add(new Turret(world, px, 0)); break;
                    case 'U': turrets.Add(new Turret(world, px, 1)); break;
                    case 'M': plats.Add(new MovingPlatform(world, px, px + new Vector2(5 * 16, 0))); break;
                    case 'V': plats.Add(new MovingPlatform(world, px, px + new Vector2(0, 4 * 16))); break;
                    case 'H': heals.Add(new HealBox(world, px)); break;
                    case 'C': cps.Add(new Checkpoint(world, px)); break;
                    case 'G': goal = new Goal(world, px); break;
                    case 'r': Spr.Place(Spr.Make(world, "Rubble", Res.One("Sprites/rubble", Vector2.zero), -10), px); break;
                    case 'i': Spr.Place(Spr.Make(world, "Pillar", Res.One("Sprites/pillar", Vector2.zero), -12), px); break;
                    case 'l': Spr.Place(Spr.Make(world, "Lamp", Res.Sheet("Sprites/lamp", 16, Vector2.zero)[(s.Cx % 3 == 0) ? 1 : 0], -11), px); break;
                    default:
                        if (SignText.TryGetValue(s.C, out var text)) signs.Add(new Sign(world, px, text));
                        break;
                }
            }
            respawn = start;
            Player = new Player(this, world, start);
            Clock = new SongClock(gameObject, Res.Clip("stage_bass"), Res.Clip("stage_layers"), chart.bpm, chart.beatsPerBar);
            Combat = new Combat(this, world, chart);
            camPos = start + new Vector2(0, 40);
            startTime = Time.time;
        }

        static T[] FindObjectsByTypeCompat<T>() where T : Object
        {
#if UNITY_2023_1_OR_NEWER
            return Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#else
            return Object.FindObjectsOfType<T>();
#endif
        }

        void SetupCamera()
        {
            rt = new RenderTexture(ViewW, ViewH, 16) { filterMode = FilterMode.Point, name = "HC_View" };
            var cgo = new GameObject("PixelCamera"); cgo.transform.SetParent(transform, false);
            cam = cgo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = ViewH / 2f / Res.PPU;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(13, 8, 22, 255);
            cam.targetTexture = rt;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
            // 화면 바깥(레터박스)을 지우는 카메라. 그리는 것은 OnGUI에서 정수 배율로 확대한 화면뿐이다.
            var bgo = new GameObject("ScreenClear"); bgo.transform.SetParent(transform, false);
            var b = bgo.AddComponent<Camera>();
            b.cullingMask = 0; b.clearFlags = CameraClearFlags.SolidColor; b.backgroundColor = Color.black; b.depth = -100;
        }

        void BuildBackground()
        {
            var f = Res.One("Sprites/bg_far", new Vector2(0.5f, 0.5f));
            var m = Res.One("Sprites/bg_mid", new Vector2(0.5f, 0f));
            for (int i = 0; i < 2; i++)
            {
                far[i] = Spr.Make(transform, "BgFar", f, -100);
                mid[i] = Spr.Make(transform, "BgMid", m, -90);
            }
        }

        // ---------- 서비스 ----------
        public void Sfx(string name, float vol = 1f) { var c = Res.Clip("sfx_" + name); if (c != null) sfx.PlayOneShot(c, vol); }
        public void Toast(string t, float dur) { toast = t; toastT = dur; }
        public void Judge(string t, Color c) { judge = t; judgeCol = c; judgeT = 0.5f; }
        public void Flash(Color c, float dur) { flashCol = c; flashT = dur; flashDur = dur; }
        public void WorldText(Vector2 pos, string t, Color c) => worldTexts.Add((pos, t, c));
        public void RecordError(double ms) { errs.Add((float)ms); if (errs.Count > 16) errs.RemoveAt(0); }
        public BattleConfig BattleCfg() => new BattleConfig();

        public void FireBullet(Vector2 pos, Vector2 vel)
        {
            Bullet b = null;
            foreach (var x in bullets) if (!x.Alive) { b = x; break; }
            if (b == null) { b = new Bullet(world, bulletSprite); bullets.Add(b); }
            b.Alive = true; b.Pos = pos; b.Vel = vel; b.Life = 0; b.Sr.enabled = true;
            Spr.Place(b.Sr, pos);
        }

        public void Spark(string sheet, Vector2 pos)
        {
            var a = Res.Frames("Sprites/" + sheet, 16, new Vector2(0.5f, 0.5f), 0.05f, false);
            Fx fx = null;
            foreach (var x in fxs) if (!x.Alive) { fx = x; break; }
            if (fx == null) { fx = new Fx(); fx.Sr = Spr.Make(world, "Fx", null, 20); fx.Fp = new FramePlayer(fx.Sr); fxs.Add(fx); }
            fx.Alive = true; fx.Sr.enabled = true; fx.Fp.Play(a, true);
            Spr.Place(fx.Sr, pos);
        }

        // ---------- 루프 ----------
        void Update()
        {
            HCInput.Poll();
            if (Lv == null) return;
            Clock.Tick();
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            double beat = Clock.Beat;
            worldTexts.Clear();

            if (HCInput.Down(K.R)) { Restart(); return; }
            if (HCInput.Down(K.F1)) debug = !debug;
            if (HCInput.Down(K.LBracket)) SetOffset(offsetMs - 5);
            if (HCInput.Down(K.RBracket)) SetOffset(offsetMs + 5);

            foreach (var p in plats) p.Tick(beat);
            if (!Combat.Busy) foreach (var t in turrets) t.Tick(dt, beat, Clock.Spb, Player, this);
            goal?.Tick(beat);

            if (!cleared)
            {
                Player.Tick(dt, Lv, plats, bullets, Clock.Spb);
                TickBullets(dt);
                Interact();
                if (!Combat.Busy && Combat.Ph != Combat.Phase.Cleared && Lv.EncounterCx >= 0 && Player.Grounded && !Player.Dead
                    && Player.Pos.x >= Lv.EncounterCx * Level.T)
                {
                    foreach (var b in bullets) { b.Alive = false; b.Sr.enabled = false; }
                    Combat.Start();
                }
                Combat.Tick(dt);
                if (Player.Dead && Player.DeadT > 1.8f)
                {
                    if (Combat.Busy) Combat.Reset();
                    Player.Respawn(respawn);
                    Toast("마지막 체크포인트로", 1.2f);
                }
            }
            else Player.Draw();

            foreach (var fx in fxs) if (fx.Alive) { fx.Fp.Tick(dt); if (fx.Fp.Done) { fx.Alive = false; fx.Sr.enabled = false; } }
            toastT -= dt; judgeT -= dt; flashT -= dt;
            MoveCamera(dt);
        }

        void SetOffset(float ms)
        {
            offsetMs = Mathf.Clamp(ms, -200, 200);
            PlayerPrefs.SetFloat("hc_offset_ms", offsetMs);
            Toast($"입력 오프셋 {offsetMs:+0;-0;0}ms", 0.8f);
        }

        void TickBullets(float dt)
        {
            foreach (var b in bullets)
            {
                if (!b.Alive) { b.Sr.enabled = false; continue; }
                b.Pos += b.Vel * dt; b.Life += dt;
                int cx = Mathf.FloorToInt(b.Pos.x / Level.T), cy = Mathf.FloorToInt(b.Pos.y / Level.T);
                if (b.Life > 6f || Lv.Solid(cx, cy)) { b.Alive = false; b.Sr.enabled = false; continue; }
                if (!Player.Dead && !Player.Invulnerable && Player.Box.Contains(b.Pos))
                {
                    Player.Hurt(5f, b.Pos.x); // 사양서 5장: 탄 피해 5, 피격 후 무적 1초
                    b.Alive = false; b.Sr.enabled = false; continue;
                }
                Spr.Place(b.Sr, b.Pos);
            }
        }

        void Interact()
        {
            if (Player.Dead || Player.Locked) return;
            bool up = HCInput.Down(K.Up);
            foreach (var h in heals)
            {
                if (h.Opened || !h.Near(Player)) continue;
                WorldText(h.Pos + new Vector2(8, 26), "↑", Amber);
                if (up) { h.Open(); Player.Heal(HealBox.Amount); Sfx("heal"); Toast("+30 HP", 1f); Spark("spark_amber", h.Pos + new Vector2(8, 12)); }
            }
            foreach (var c in cps)
            {
                if (!c.Near(Player)) continue;
                if (!c.On || Player.HP < Player.MaxHP) WorldText(c.Pos + new Vector2(8, 38), "↑", Amber);
                if (up)
                {
                    foreach (var o in cps) o.Set(false);
                    c.Set(true); respawn = c.RespawnAt; Player.HP = Player.MaxHP;
                    Sfx("save"); Toast("저장 · HP 최대", 1.2f);
                }
            }
            if (goal != null && goal.Near(Player))
            {
                WorldText(goal.Pos + new Vector2(8, 100), "↑", Amber);
                if (up) { cleared = true; clearTime = Time.time - startTime; Sfx("save"); Player.Fp.Play(Res.MoT1("idle")); }
            }
        }

        void MoveCamera(float dt)
        {
            Vector2 target = Player.Pos + new Vector2(Player.Facing * 24, 40);
            if (Combat.Busy) target = (Player.Pos + Combat.DronePos) * 0.5f + new Vector2(0, 10);
            float k = 1 - Mathf.Exp(-dt * 6f), ky = 1 - Mathf.Exp(-dt * 3.5f);
            camPos.x += (target.x - camPos.x) * k;
            camPos.y += (target.y - camPos.y) * ky;
            camPos.x = Mathf.Clamp(camPos.x, ViewW / 2f, Lv.W * Level.T - ViewW / 2f);
            camPos.y = Mathf.Clamp(camPos.y, ViewH / 2f, Lv.H * Level.T - ViewH / 2f);
            var snapped = new Vector2(Mathf.Round(camPos.x), Mathf.Round(camPos.y));
            cam.transform.position = new Vector3(snapped.x / 16f, snapped.y / 16f, -10);

            // 배경 시차: 먼 하늘은 카메라의 10%, 가까운 폐허는 35%만 따라 움직인다
            float mf = Mathf.Repeat(snapped.x * 0.1f, ViewW), mm = Mathf.Repeat(snapped.x * 0.35f, ViewW);
            float midBottom = snapped.y - ViewH / 2f + 18 - (snapped.y - 120) * 0.3f;
            for (int i = 0; i < 2; i++)
            {
                far[i].transform.position = new Vector3((snapped.x - mf + ViewW / 2f + i * ViewW) / 16f, snapped.y / 16f, 0);
                mid[i].transform.position = new Vector3(Mathf.Round(snapped.x - mm + ViewW / 2f + i * ViewW) / 16f, Mathf.Round(midBottom) / 16f, 0);
            }
        }

        // ---------- 화면 출력 + HUD ----------
        Rect view; float scale;

        Vector2 ToScreen(Vector2 worldPx)
        {
            var cp = new Vector2(Mathf.Round(camPos.x), Mathf.Round(camPos.y));
            return new Vector2(view.x + (worldPx.x - (cp.x - ViewW / 2f)) * scale, view.y + ((cp.y + ViewH / 2f) - worldPx.y) * scale);
        }

        void Box(Rect r, Color c) { var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = old; }
        void Text(Rect r, string t, Color c, int size, TextAnchor a = TextAnchor.UpperLeft, bool shadow = true)
        {
            style.fontSize = Mathf.Max(8, size); style.alignment = a;
            if (shadow) { style.normal.textColor = new Color(0, 0, 0, 0.8f * c.a); GUI.Label(new Rect(r.x + Mathf.Max(1, scale / 2), r.y + Mathf.Max(1, scale / 2), r.width, r.height), t, style); }
            style.normal.textColor = c; GUI.Label(r, t, style);
        }
        void Bar(float x, float y, float w, float h, float k, Color c)
        {
            Box(new Rect(x, y, w, h), new Color(0, 0, 0, 0.6f));
            Box(new Rect(x + scale, y + scale, Mathf.Max(0, (w - 2 * scale) * Mathf.Clamp01(k)), h - 2 * scale), c);
        }

        void OnGUI()
        {
            if (style == null) style = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
            float s = Mathf.Min(Screen.width / (float)ViewW, Screen.height / (float)ViewH);
            scale = s >= 1 ? Mathf.Floor(s) : s; // 정수 배율로 확대해야 픽셀이 고르게 보인다
            view = new Rect((Screen.width - ViewW * scale) / 2f, (Screen.height - ViewH * scale) / 2f, ViewW * scale, ViewH * scale);
            if (Event.current.type == EventType.Repaint && rt != null) GUI.DrawTexture(view, rt, ScaleMode.StretchToFill, false);
            int fs = Mathf.RoundToInt(6 * scale);

            if (flashT > 0) Box(view, new Color(flashCol.r, flashCol.g, flashCol.b, Mathf.Clamp01(flashT / Mathf.Max(0.01f, flashDur)) * 0.7f));

            if (Lv == null || Player == null)
            {
                Text(new Rect(20, 20, Screen.width - 40, 200), "HC: 리소스를 불러오지 못했습니다.\n" + string.Join("\n", Res.Problems), Red, 16);
                return;
            }

            float u = scale, x0 = view.x + 8 * u, y0 = view.y + 8 * u;
            Text(new Rect(x0, y0 - 1 * u, 120 * u, 10 * u), $"MO-T1  HP {Player.HP:0.#}", Cream, fs);
            Bar(x0, y0 + 8 * u, 90 * u, 6 * u, Player.HP / Player.MaxHP, Player.HP < 30 ? Red : Cream);

            if (Combat.Battle != null && Combat.Busy)
            {
                var bt = Combat.Battle;
                float gx = view.xMax - 98 * u;
                Text(new Rect(gx, y0 - 1 * u, 90 * u, 10 * u), $"경비 드론 · 과부하 {bt.Gauge}%", Cream, fs);
                Bar(gx, y0 + 8 * u, 90 * u, 6 * u, bt.Gauge / (float)bt.Cfg.GaugeMax, bt.State == BattleState.Overload && (Time.time * 8 % 2 < 1) ? Color.white : Amber);
                if (bt.Combo >= 2)
                {
                    Text(new Rect(view.x, y0, view.width, 20 * u), bt.Combo.ToString(), Cream, Mathf.RoundToInt(14 * u), TextAnchor.UpperCenter);
                    Text(new Rect(view.x, y0 + 15 * u, view.width, 10 * u), "COMBO", Dim, fs, TextAnchor.UpperCenter);
                }
                if (Combat.Ph == Combat.Phase.Ambush || (Combat.Ph == Combat.Phase.Fight && Clock.Beat < Combat.FirstNoteBeat - 1))
                    Text(new Rect(view.x, view.y + 40 * u, view.width, 20 * u), "READY", Cream, Mathf.RoundToInt(12 * u), TextAnchor.UpperCenter);
            }
            if (judgeT > 0)
            {
                var sp = ToScreen(Player.Pos + new Vector2(18, 56 + (0.5f - judgeT) * 16));
                Text(new Rect(sp.x - 60 * u, sp.y, 120 * u, 12 * u), judge, new Color(judgeCol.r, judgeCol.g, judgeCol.b, Mathf.Clamp01(judgeT * 3)), Mathf.RoundToInt(9 * u), TextAnchor.UpperCenter);
            }
            foreach (var w in worldTexts)
            {
                var sp = ToScreen(w.pos);
                Text(new Rect(sp.x - 30 * u, sp.y - 5 * u, 60 * u, 12 * u), w.text, w.col, Mathf.RoundToInt(8 * u), TextAnchor.UpperCenter);
            }
            if (toastT > 0)
                Text(new Rect(view.x, view.y + 30 * u, view.width, 20 * u), toast, new Color(Amber.r, Amber.g, Amber.b, Mathf.Clamp01(toastT * 2)), Mathf.RoundToInt(10 * u), TextAnchor.UpperCenter);

            if (!Combat.Busy)
                foreach (var sg in signs)
                    if (sg.Near(Player))
                    {
                        var r = new Rect(view.x + 20 * u, view.yMax - 30 * u, view.width - 40 * u, 22 * u);
                        Box(r, new Color(0.06f, 0.03f, 0.1f, 0.85f));
                        Text(new Rect(r.x + 6 * u, r.y + 4 * u, r.width - 12 * u, r.height - 6 * u), sg.Text, Amber, fs, TextAnchor.MiddleLeft, false);
                    }

            if (cleared)
            {
                Box(view, new Color(0.04f, 0.02f, 0.07f, 0.8f));
                Text(new Rect(view.x, view.y + 40 * u, view.width, 20 * u), "신호탑 도착", Amber, Mathf.RoundToInt(14 * u), TextAnchor.UpperCenter);
                Text(new Rect(view.x, view.y + 70 * u, view.width, 60 * u),
                    $"P2 클리어 · {clearTime:0}초\n탄 막기 {Player.Parries}회 · 피격 {Player.Hits}회\n드론 전투: {Combat.Finale ?? "-"}\n\nR 다시 하기",
                    Cream, fs + 1, TextAnchor.UpperCenter);
            }

            var problems = Res.Problems.Count > 0 ? "\n문제: " + string.Join(" / ", Res.Problems) : "";
            if (debug || problems.Length > 0)
            {
                string avg = errs.Count > 0 ? $"{Average(errs):+0.0;-0.0}ms ({errs.Count})" : "-";
                string info = debug
                    ? $"FPS {1f / Mathf.Max(0.0001f, Time.smoothDeltaTime):0}  곡 {Clock.Now:0.000}s  박 {Clock.Beat:0.00}  레이어 {(Clock.LayersOn ? "ON" : "OFF")}\n" +
                      $"입력: {HCInput.Mode}  오프셋 {offsetMs:+0;-0;0}ms ([ ]로 5ms씩)  평균 오차 {avg}\n{Clock.DebugInfo()}  위치 ({Player.Pos.x:0},{Player.Pos.y:0})"
                    : "";
                Text(new Rect(view.x + 4, view.yMax - 60 * u, view.width - 8, 60 * u), info + problems, problems.Length > 0 ? Red : Cream, Mathf.Max(11, fs - 2), TextAnchor.LowerLeft);
            }
        }

        static float Average(List<float> a) { float s = 0; foreach (var v in a) s += v; return s / a.Count; }

        void OnDestroy() { if (rt != null) rt.Release(); }
    }
}
