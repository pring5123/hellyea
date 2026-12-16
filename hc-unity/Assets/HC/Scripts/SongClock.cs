// 스테이지 곡 시계. 스템 2개(베이스 / 전투 레이어)를 같은 dspTime에 예약 재생해 샘플 단위로 맞물린다.
// 게임의 모든 박자(터렛, 발판, 노트 판정)는 이 시계만 본다. 화면 프레임 시간은 쓰지 않는다.
using UnityEngine;

namespace HC
{
    public class SongClock
    {
        public readonly double Bpm, Spb;
        public readonly int BeatsPerBar;
        readonly AudioSource bass, layers;
        readonly double dspStart;
        double lastDsp = -1, realAtDsp, now;
        double layerSwitchBeat = double.NaN; bool layerTarget;
        public bool LayersOn { get; private set; }

        public SongClock(GameObject host, AudioClip bassClip, AudioClip layerClip, double bpm, int beatsPerBar = 4)
        {
            Bpm = bpm; Spb = 60.0 / bpm; BeatsPerBar = beatsPerBar;
            bass = host.AddComponent<AudioSource>();
            layers = host.AddComponent<AudioSource>();
            foreach (var s in new[] { bass, layers }) { s.loop = true; s.playOnAwake = false; s.spatialBlend = 0; }
            bass.clip = bassClip; layers.clip = layerClip;
            layers.volume = 0f;
            dspStart = AudioSettings.dspTime + 0.3;
            bass.PlayScheduled(dspStart);
            layers.PlayScheduled(dspStart);
            if (bassClip != null && layerClip != null && bassClip.samples != layerClip.samples)
                Debug.LogWarning($"[HC] 스템 길이가 다릅니다 ({bassClip.samples} / {layerClip.samples}). 루프가 어긋납니다.");
        }

        /// <summary>이번 프레임의 곡 시간(초). 시작 전에는 음수.</summary>
        public double Now => now;
        public double Beat => now / Spb;
        public double BeatToTime(double beat) => beat * Spb;

        /// <summary>프레임 시작에 한 번 호출. dspTime은 오디오 버퍼 단위로 계단식으로 바뀌므로 실시간으로 보간한다.</summary>
        public void Tick()
        {
            double dsp = AudioSettings.dspTime;
            double real = Time.realtimeSinceStartupAsDouble;
            if (dsp != lastDsp) { lastDsp = dsp; realAtDsp = real; }
            double extra = System.Math.Min(real - realAtDsp, 0.1); // 오디오가 멈췄을 때 끝없이 앞서가지 않게
            double t = lastDsp + extra - dspStart;
            if (t > now || now == 0) now = t; // 단조 증가 유지

            if (!double.IsNaN(layerSwitchBeat) && Beat >= layerSwitchBeat)
            {
                LayersOn = layerTarget;
                layers.volume = layerTarget ? 1f : 0f;
                layerSwitchBeat = double.NaN;
            }
        }

        /// <summary>다음 마디 경계 박 (최소 minLead박 뒤)</summary>
        public double NextBar(double minLead = 0)
        {
            double b = System.Math.Ceiling((Beat + minLead) / BeatsPerBar) * BeatsPerBar;
            return b;
        }

        /// <summary>레이어 전환은 마디 경계에 맞춘다 (사양서 6장)</summary>
        public void SetLayersAt(bool on, double beat) { layerTarget = on; layerSwitchBeat = beat; }

        public void SetVolume(float v) { bass.volume = v; if (LayersOn) layers.volume = v; }

        public string DebugInfo()
        {
            AudioSettings.GetDSPBufferSize(out int len, out int num);
            int sr = AudioSettings.outputSampleRate;
            return $"DSP 버퍼 {len}×{num} @ {sr}Hz (약 {1000.0 * len * num / System.Math.Max(1, sr):0}ms)";
        }
    }
}
