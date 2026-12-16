// 키 입력. 플랫포머는 프레임 단위 상태를 쓰고, 리듬 전투(Z·X)는 "누른 순간의 시각"을 쓴다.
// Input System이 켜져 있으면 이벤트 타임스탬프로 프레임과 무관한 입력 시각을 얻는다
// (60fps면 프레임 단위로는 최대 16.7ms가 밀린다. Perfect ±45ms의 3분의 1이 넘는다).
using System.Collections.Generic;
using UnityEngine;
#if HC_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace HC
{
    public enum K { Left, Right, Up, Down, Z, X, R, F1, Enter, LBracket, RBracket, Count }

    public struct KeyEvt
    {
        public K Key;
        public bool Down;
        public double Ago; // 이번 프레임 시점보다 몇 초 전에 일어났는가
    }

    public static class HCInput
    {
        static readonly bool[] held = new bool[(int)K.Count];
        static readonly bool[] prev = new bool[(int)K.Count];
        public static readonly List<KeyEvt> Events = new List<KeyEvt>();
        public static string Mode = "없음";

        public static bool Held(K k) => held[(int)k];
        public static bool Down(K k) => held[(int)k] && !prev[(int)k];
        public static bool Up(K k) => !held[(int)k] && prev[(int)k];

#if HC_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        static readonly Key[] map = { Key.LeftArrow, Key.RightArrow, Key.UpArrow, Key.DownArrow, Key.Z, Key.X, Key.R, Key.F1, Key.Enter, Key.LeftBracket, Key.RightBracket };
        static readonly bool[] evState = new bool[2];
        struct Raw { public K Key; public bool Down; public double Time; }
        static readonly List<Raw> pending = new List<Raw>();
        static bool hooked;

        public static void Init()
        {
            Mode = "Input System 이벤트 시각";
            if (hooked) return;
            hooked = true;
            InputSystem.onEvent += OnEvent;
        }

        static void OnEvent(InputEventPtr ev, InputDevice device)
        {
            var kb = device as Keyboard;
            if (kb == null || (!ev.IsA<StateEvent>() && !ev.IsA<DeltaStateEvent>())) return;
            for (int i = 0; i < 2; i++)
            {
                var ctl = kb[i == 0 ? Key.Z : Key.X];
                if (!ctl.ReadValueFromEvent(ev, out float v)) continue;
                bool d = v > 0.5f;
                if (d == evState[i]) continue; // 키 자동 반복은 상태가 바뀌지 않으므로 여기서 걸러진다
                evState[i] = d;
                pending.Add(new Raw { Key = i == 0 ? K.Z : K.X, Down = d, Time = ev.time });
            }
        }

        public static void Poll()
        {
            System.Array.Copy(held, prev, held.Length);
            var kb = Keyboard.current;
            for (int i = 0; i < map.Length; i++) held[i] = kb != null && kb[map[i]].isPressed;
            Events.Clear();
            double now = InputState.currentTime;
            foreach (var r in pending) Events.Add(new KeyEvt { Key = r.Key, Down = r.Down, Ago = System.Math.Max(0, now - r.Time) });
            pending.Clear();
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        static readonly KeyCode[] map = { KeyCode.LeftArrow, KeyCode.RightArrow, KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.Z, KeyCode.X, KeyCode.R, KeyCode.F1, KeyCode.Return, KeyCode.LeftBracket, KeyCode.RightBracket };

        public static void Init() { Mode = "기존 Input (프레임 단위)"; }

        public static void Poll()
        {
            System.Array.Copy(held, prev, held.Length);
            for (int i = 0; i < map.Length; i++) held[i] = Input.GetKey(map[i]);
            Events.Clear();
            foreach (var k in new[] { K.Z, K.X })
            {
                if (Down(k)) Events.Add(new KeyEvt { Key = k, Down = true, Ago = 0 });
                if (Up(k)) Events.Add(new KeyEvt { Key = k, Down = false, Ago = 0 });
            }
        }
#else
        public static void Init()
        {
            Mode = "입력 없음";
            Debug.LogError("[HC] 사용할 수 있는 입력 방식이 없습니다. Project Settings > Player > Active Input Handling을 확인하세요.");
        }
        public static void Poll() { Events.Clear(); }
#endif
    }
}
