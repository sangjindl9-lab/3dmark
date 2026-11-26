// 효과음: 외부 음원 파일 없이 사인파·삼각파를 합성해 AudioClip으로 만듭니다.
using System.Collections.Generic;
using UnityEngine;

namespace Eum.Game
{
    public sealed class SoundFx : MonoBehaviour
    {
        public const int Click = 0, Build = 1, Complete = 2, Sale = 3, Month = 4, Error = 5;

        static SoundFx inst;
        AudioSource src;
        readonly List<AudioClip> clips = new List<AudioClip>();

        // [주파수 Hz, 시작 초, 길이 초]
        static readonly float[][][] Patterns =
        {
            new[] { new[] { 880f, 0f, 0.05f } },
            new[] { new[] { 330f, 0f, 0.08f }, new[] { 440f, 0.09f, 0.1f } },
            new[] { new[] { 523f, 0f, 0.1f }, new[] { 659f, 0.1f, 0.1f }, new[] { 784f, 0.2f, 0.18f } },
            new[] { new[] { 988f, 0f, 0.07f }, new[] { 1319f, 0.08f, 0.14f } },
            new[] { new[] { 392f, 0f, 0.12f }, new[] { 523f, 0.13f, 0.12f }, new[] { 659f, 0.26f, 0.2f } },
            new[] { new[] { 220f, 0f, 0.12f }, new[] { 180f, 0.13f, 0.16f } },
        };

        void Awake()
        {
            inst = this;
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            const int rate = 44100;
            for (int k = 0; k < Patterns.Length; k++)
            {
                float total = 0;
                foreach (var n in Patterns[k]) total = Mathf.Max(total, n[1] + n[2]);
                int len = Mathf.CeilToInt((total + 0.02f) * rate);
                var data = new float[len];
                foreach (var n in Patterns[k])
                {
                    int start = (int)(n[1] * rate), dur = (int)(n[2] * rate);
                    for (int i = 0; i < dur && start + i < len; i++)
                    {
                        float t = (float)i / rate;
                        float env = Mathf.Min(1f, i / (0.01f * rate)) * Mathf.Exp(-5f * i / dur);
                        float phase = t * n[0];
                        float wave = k == Error ? 2f * (phase - Mathf.Floor(phase + 0.5f)) : 2f * Mathf.Abs(2f * (phase - Mathf.Floor(phase + 0.5f))) - 1f;
                        data[start + i] += 0.25f * env * wave;
                    }
                }
                var clip = AudioClip.Create("eum-sfx-" + k, len, 1, rate, false);
                clip.SetData(data, 0);
                clips.Add(clip);
            }
        }

        public static void Play(int id)
        {
            var root = GameRoot.I;
            if (inst == null || root == null || !root.Settings.Sound) return;
            inst.src.PlayOneShot(inst.clips[id], root.Settings.Volume);
        }
    }
}
