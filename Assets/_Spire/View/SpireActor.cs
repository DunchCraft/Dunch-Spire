using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Spire.View
{
    /// <summary>
    /// Plays a character's clips: a looping idle, one-shot actions that fall back to it, and the hit events inside them.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class SpireActor : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public CharacterDefinition definition;
        public SkinnedMeshRenderer skin;

        /// <summary>An action reached one of its impact frames: the clip's name and the number of the hit.</summary>
        public event Action<SpireActor, string, int> Hit;
        /// <summary>A one-shot clip ran to its end.</summary>
        public event Action<SpireActor, string> Finished;

        private PlayableGraph _graph;
        private AnimationMixerPlayable _mixer;
        private MaterialPropertyBlock _block;
        private string _current = "";
        private string _stance = "";
        private string _after;                 // what follows the running one-shot
        private float _fade, _fadeTime, _length, _elapsed, _freeze, _flashLeft, _flashTime;
        private Color _flashColor;
        private bool _loop, _done, _hold;

        public string CurrentClip => _current;
        public string Stance => _stance;
        public bool Busy => !_loop && !_done;
        public bool Down => _hold;
        public float Elapsed => _elapsed;
        public int Facing => definition != null ? definition.facing : 1;
        public float Height => definition != null ? definition.height : 1.8f;

        public Transform Socket(string socket)
        {
            var found = FindDeep(transform, socket);
            return found != null ? found : transform;
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var f = FindDeep(t.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        private void OnEnable()
        {
            var animator = GetComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _graph = PlayableGraph.Create(name);
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _mixer = AnimationMixerPlayable.Create(_graph, 2);
            AnimationPlayableOutput.Create(_graph, "body", animator).SetSourcePlayable(_mixer);
            _graph.Play();
            _current = "";
            _hold = false;
            if (definition != null) PlayIdle(0f);
        }

        private void OnDisable()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }

        /// <summary>Starts a clip over a short blend. Returns its length in seconds, or 0 if the body has no such clip.</summary>
        public float Play(string clipName, float fade = 0.08f)
        {
            var clip = definition != null ? definition.Find(clipName) : null;
            if (clip == null) return 0f;

            var previous = _mixer.GetInput(1);
            var older = _mixer.GetInput(0);
            _mixer.DisconnectInput(0);
            _mixer.DisconnectInput(1);
            if (older.IsValid()) older.Destroy();

            var next = AnimationClipPlayable.Create(_graph, clip);
            next.SetApplyFootIK(false);
            bool blend = previous.IsValid() && fade > 0f;
            if (previous.IsValid())
            {
                if (blend) _mixer.ConnectInput(0, previous, 0);
                else previous.Destroy();
            }
            _mixer.ConnectInput(1, next, 0);
            _fadeTime = blend ? fade : 0f;
            _fade = 0f;
            _mixer.SetInputWeight(0, blend ? 1f : 0f);
            _mixer.SetInputWeight(1, blend ? 0f : 1f);

            _current = clipName;
            _length = clip.length;
            _elapsed = 0f;
            _loop = clip.isLooping;
            _done = false;
            _hold = clipName == ActionClips.Death;
            _after = null;
            return clip.length;
        }

        public void PlayIdle(float fade = 0.15f)
        {
            string idle = string.IsNullOrEmpty(_stance) ? ActionClips.Idle : ActionClips.StanceIdle(_stance);
            if (Play(idle, fade) <= 0f) Play(ActionClips.Idle, fade);
        }

        /// <summary>Plays a clip, then loops another instead of the idle (a charge, a wind-up).</summary>
        public float PlayThen(string clipName, string next, float fade = 0.08f)
        {
            float length = Play(clipName, fade);
            _after = next;
            return length;
        }

        public void SetStance(string stance)
        {
            _stance = stance ?? "";
            if (_stance.Length == 0 || Play(ActionClips.StanceEnter(_stance), 0.1f) <= 0f) PlayIdle();
        }

        /// <summary>Holds the current pose for a moment (hit-stop).</summary>
        public void Freeze(float seconds) => _freeze = Mathf.Max(_freeze, seconds);

        public void Flash(Color color, float seconds = 0.18f)
        {
            _flashColor = color;
            _flashTime = _flashLeft = seconds;
        }

        private void Update()
        {
            if (!_graph.IsValid()) return;
            float dt = Time.deltaTime;
            float speed = 1f;
            if (_freeze > 0f) { _freeze -= dt; speed = 0f; }
            for (int i = 0; i < 2; i++)
            {
                var p = _mixer.GetInput(i);
                if (p.IsValid()) p.SetSpeed(speed);
            }

            if (_fadeTime > 0f)
            {
                _fade += dt;
                float w = Mathf.Clamp01(_fade / _fadeTime);
                _mixer.SetInputWeight(0, 1f - w);
                _mixer.SetInputWeight(1, w);
                if (w >= 1f) _fadeTime = 0f;
            }

            if (_flashLeft > 0f && skin != null)
            {
                _flashLeft -= dt;
                _block ??= new MaterialPropertyBlock();
                float k = Mathf.Clamp01(_flashLeft / _flashTime);
                _block.SetColor(BaseColor, Color.Lerp(Color.white, _flashColor, k));
                skin.SetPropertyBlock(_flashLeft > 0f ? _block : null);
            }

            if (_loop || _done) return;
            _elapsed += dt * speed;
            if (_elapsed < _length) return;
            _done = true;
            string finished = _current, after = _after;
            Finished?.Invoke(this, finished);
            if (_current != finished || _hold) return;   // a listener already chose what is next, or the body stays down
            if (after != null) Play(after, 0.15f); else PlayIdle();
        }

        /// <summary>Called by the animation events the clips carry.</summary>
        public void OnHit(AnimationEvent e)
        {
            // A clip that is blending out must not land its blow.
            if (e.stringParameter == _current) Hit?.Invoke(this, _current, e.intParameter);
        }
    }
}
