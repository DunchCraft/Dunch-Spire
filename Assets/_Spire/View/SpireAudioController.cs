using System;
using UnityEngine;

namespace Spire.View
{
    /// <summary>
    /// The two music loops and the one-shot effects. Each music file holds its loop with half a second of its own end in
    /// front and of its own beginning behind, so one pass is played from 0.5 s for exactly the loop's length and the next
    /// is scheduled on the audio clock to start the sample the last one stops.
    /// </summary>
    public sealed class SpireAudioController : MonoBehaviour
    {
        public const double Pad = 0.5;
        private const double FightLength = 3386880.0 / 44100, BossLength = 3067826.0 / 44100;
        private const float BossLift = 1.3f;   // the boss track is mastered a little quieter
        private static readonly float[] Levels = { 0f, 0.14f, 0.34f };

        public GameArt art;

        private readonly AudioSource[] passes = new AudioSource[2];
        private AudioSource effects;
        private string playing;               // "fight", "boss" or null
        private double nextStart, loopLength;
        private int nextPass;
        private float gain, gainTarget;
        private int level = 2;

        /// <summary>0 off, 1 quiet, 2 on.</summary>
        public int Level
        {
            get => level;
            set { level = Mathf.Clamp(value, 0, 2); PlayerPrefs.SetInt("spire.music", level); }
        }

        /// <summary>How loud the one-shot sounds are, 0 to 1.</summary>
        public float EffectsLevel
        {
            get => effectsLevel;
            set { effectsLevel = Mathf.Clamp01(value); PlayerPrefs.SetFloat("spire.sfx", effectsLevel); }
        }

        private float effectsLevel = 1f;

        public string Playing => playing;
        /// <summary>The audio-clock time at which the next pass of the loop is due to start.</summary>
        public double NextStart => nextStart;
        public string LastEffect { get; private set; }

        private void Awake()
        {
            level = PlayerPrefs.GetInt("spire.music", 2);
            effectsLevel = PlayerPrefs.GetFloat("spire.sfx", 1f);
            for (int i = 0; i < 2; i++)
            {
                passes[i] = gameObject.AddComponent<AudioSource>();
                passes[i].playOnAwake = false;
                passes[i].loop = false;
            }
            effects = gameObject.AddComponent<AudioSource>();
            effects.playOnAwake = false;
        }

        public void Want(string track)
        {
            if (level == 0) track = null;
            if (track == playing) return;
            foreach (var p in passes) p.Stop();
            playing = track;
            gain = 0f;
            if (track == null) return;
            var clip = track == "boss" ? art.musicBoss : art.musicFight;
            if (clip == null) { playing = null; return; }
            loopLength = track == "boss" ? BossLength : FightLength;
            loopLength = Math.Min(loopLength, clip.length - Pad);
            nextStart = AudioSettings.dspTime + 0.1;
            nextPass = 0;
            Schedule();
        }

        private void Schedule()
        {
            var clip = playing == "boss" ? art.musicBoss : art.musicFight;
            var source = passes[nextPass];
            source.clip = clip;
            source.volume = gain;
            source.timeSamples = (int)Math.Round(Pad * clip.frequency);
            source.PlayScheduled(nextStart);
            source.SetScheduledEndTime(nextStart + loopLength);
            nextStart += loopLength;
            nextPass = 1 - nextPass;
        }

        private void Update()
        {
            if (playing == null) return;
            gainTarget = Levels[level] * (playing == "boss" ? BossLift : 1f);
            gain = Mathf.MoveTowards(gain, gainTarget, Time.unscaledDeltaTime * 0.3f);
            foreach (var p in passes) p.volume = gain;
            if (AudioSettings.dspTime > nextStart - 4.0) Schedule();   // the pass now playing is in its last seconds
        }

        public void Effect(string key, float volume = 1f)
        {
            var clip = art != null ? art.Clip(key) : null;
            if (clip == null) return;
            LastEffect = key;
            effects.PlayOneShot(clip, volume * effectsLevel);
        }
    }
}
