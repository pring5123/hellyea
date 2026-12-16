// 리소스 로딩: Resources/HC 아래 PNG 스트립을 잘라 Sprite로 만들고, 애니메이션 프레임 시간을 붙인다.
using System.Collections.Generic;
using UnityEngine;

namespace HC
{
    public class Anim
    {
        public string Name;
        public Sprite[] F;
        public float[] D;   // 초
        public bool Loop;
        public float Total;
    }

    public static class Res
    {
        public const int PPU = 16;
        static readonly Dictionary<string, Sprite[]> sheets = new Dictionary<string, Sprite[]>();
        static readonly Dictionary<string, Anim> anims = new Dictionary<string, Anim>();
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        public static readonly List<string> Problems = new List<string>();

        /// <summary>가로 스트립을 frameW 폭으로 자른다. pivot은 0~1 정규화 좌표.</summary>
        public static Sprite[] Sheet(string path, int frameW, Vector2 pivot)
        {
            string key = path + "|" + frameW + "|" + pivot;
            if (sheets.TryGetValue(key, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>("HC/" + path);
            if (tex == null)
            {
                Problems.Add("없음: " + path);
                tex = Texture2D.whiteTexture;
            }
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            if (tex.width % frameW != 0)
                Problems.Add($"{path}: 폭 {tex.width}이 {frameW}로 나뉘지 않음. 메뉴 HC > Reimport Pixel Art 실행");
            int n = Mathf.Max(1, tex.width / frameW);
            var arr = new Sprite[n];
            for (int i = 0; i < n; i++)
                arr[i] = Sprite.Create(tex, new Rect(i * frameW, 0, Mathf.Min(frameW, tex.width), tex.height), pivot, PPU, 0, SpriteMeshType.FullRect);
            sheets[key] = arr;
            return arr;
        }

        public static Sprite One(string path, Vector2 pivot)
        {
            var tex = Resources.Load<Texture2D>("HC/" + path);
            int w = tex != null ? tex.width : 1;
            return Sheet(path, w, pivot)[0];
        }

        // MO-T1 프레임 시간 (ms). 스프라이트 원본(anims8.py)의 값을 그대로 옮겼다.
        static readonly Dictionary<string, int[]> MoT1Ms = new Dictionary<string, int[]>
        {
            { "idle", Rep(63, 8) }, { "run", Rep(75, 6) },
            { "jump_stand", new[] { 60, 40, 50, 50, 60, 80, 80, 60, 50, 50, 60, 90 } },
            { "jump_move", new[] { 50, 40, 50, 50, 60, 70, 70, 60, 50, 50, 60, 70 } },
            { "hit", new[] { 50, 70, 90, 90, 90, 120 } },
            { "combat_idle_blue", Rep(63, 8) }, { "combat_idle_red", Rep(63, 8) },
            { "attack_blue", new[] { 20, 20, 30, 30, 30, 40, 40, 40, 40, 50, 70 } },
            { "attack_red", new[] { 20, 20, 30, 30, 30, 40, 40, 40, 40, 50, 70 } },
            { "attack_both", new[] { 25, 35, 40, 50, 60, 80 } },
            { "spin_blue", Rep(40, 8) }, { "spin_red", Rep(40, 8) }, { "spin_both", Rep(40, 8) },
            { "finisher", new[] { 120, 220, 160, 40, 60, 80, 260, 120, 60, 80, 200, 140 } },
            { "death", new[] { 60, 60, 60, 60, 70, 60, 80, 240, 90, 90, 130, 600 } },
        };
        static int[] Rep(int v, int n) { var a = new int[n]; for (int i = 0; i < n; i++) a[i] = v; return a; }
        static readonly HashSet<string> Looping = new HashSet<string> { "idle", "run", "combat_idle_blue", "combat_idle_red", "spin_blue", "spin_red", "spin_both" };

        // MO-T1 프레임은 64x40, 발끝이 맨 아래 줄, 몸 중심이 x=33
        public static readonly Vector2 MoT1Pivot = new Vector2(33f / 64f, 0f);

        public static Anim MoT1(string name)
        {
            if (anims.TryGetValue(name, out var a)) return a;
            var f = Sheet("MO-T1/MO-T1_" + name + "_strip", 64, MoT1Pivot);
            var ms = MoT1Ms.TryGetValue(name, out var m) ? m : Rep(80, f.Length);
            a = new Anim { Name = name, F = f, D = new float[f.Length], Loop = Looping.Contains(name) };
            for (int i = 0; i < f.Length; i++) { a.D[i] = (i < ms.Length ? ms[i] : 80) / 1000f; a.Total += a.D[i]; }
            if (f.Length != ms.Length) Problems.Add($"MO-T1 {name}: 프레임 {f.Length}개, 시간표 {ms.Length}개");
            anims[name] = a;
            return a;
        }

        public static Anim Frames(string path, int frameW, Vector2 pivot, float frameSec, bool loop)
        {
            string key = "#" + path;
            if (anims.TryGetValue(key, out var a)) return a;
            var f = Sheet(path, frameW, pivot);
            a = new Anim { Name = path, F = f, D = new float[f.Length], Loop = loop };
            for (int i = 0; i < f.Length; i++) { a.D[i] = frameSec; a.Total += frameSec; }
            anims[key] = a;
            return a;
        }

        public static AudioClip Clip(string name)
        {
            if (clips.TryGetValue(name, out var c)) return c;
            c = Resources.Load<AudioClip>("HC/Audio/" + name);
            if (c == null) Problems.Add("소리 없음: " + name);
            clips[name] = c;
            return c;
        }
    }

    /// <summary>스프라이트 프레임 재생기 (Unity Animator 없이 시간표대로)</summary>
    public class FramePlayer
    {
        public Anim Cur;
        public float T;
        public int Frame;
        public bool Done;
        readonly SpriteRenderer sr;
        public FramePlayer(SpriteRenderer sr) { this.sr = sr; }

        public void Play(Anim a, bool restart = false)
        {
            if (a == Cur && !restart) return;
            Cur = a; T = 0; Frame = 0; Done = false;
            if (sr != null && a.F.Length > 0) sr.sprite = a.F[0];
        }

        public void Tick(float dt)
        {
            if (Cur == null || Cur.F.Length == 0) return;
            T += dt;
            while (T >= Cur.D[Frame])
            {
                T -= Cur.D[Frame];
                if (Frame + 1 < Cur.F.Length) Frame++;
                else if (Cur.Loop) Frame = 0;
                else { Done = true; T = 0; break; }
            }
            if (sr != null) sr.sprite = Cur.F[Frame];
        }

        /// <summary>시간 대신 프레임 번호를 직접 고른다 (점프처럼 물리 상태로 프레임을 정할 때)</summary>
        public void Show(Anim a, int frame)
        {
            Cur = a; Frame = Mathf.Clamp(frame, 0, a.F.Length - 1); T = 0; Done = false;
            if (sr != null) sr.sprite = a.F[Frame];
        }
    }
}
