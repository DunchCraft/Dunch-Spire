using UnityEngine;

namespace Spire.View
{
    /// <summary>A sustained ray between two points that wavers, or crackles when jitter is high.</summary>
    [RequireComponent(typeof(LineRenderer))]
    public sealed class VfxBeam : MonoBehaviour
    {
        private const int Points = 18;

        public float width = 0.22f;
        public float jitter = 0.06f;
        public float rate = 24f;               // how often the shape changes, per second

        private LineRenderer _line;
        private Transform _source;
        private Vector3 _from, _to;
        private float _duration = 0.5f, _age, _next;

        public void Set(Vector3 from, Vector3 to, float duration, Color color, Transform follow = null)
        {
            _line = GetComponent<LineRenderer>();
            _from = from;
            _to = to;
            _source = follow;
            _duration = duration;
            _age = 0f;
            _next = 0f;
            _line.positionCount = Points;
            _line.startColor = color;
            _line.endColor = color;
            Shape();
        }

        private void Update()
        {
            if (_line == null) return;
            _age += Time.deltaTime;
            if (_age >= _duration)
            {
                Destroy(gameObject);
                return;
            }
            if (_age >= _next)
            {
                _next = _age + 1f / rate;
                Shape();
            }
        }

        private void Shape()
        {
            var from = _source != null ? _source.position + Vector3.back * 0.5f : _from;
            var along = _to - from;
            var across = new Vector3(-along.y, along.x, 0f).normalized;
            for (int i = 0; i < Points; i++)
            {
                float u = i / (Points - 1f);
                float pinned = Mathf.Sin(u * Mathf.PI);              // the ends stay where they are
                _line.SetPosition(i, from + along * u + across * (Random.Range(-jitter, jitter) * (0.3f + pinned) * 2f));
            }
            float life = Mathf.Clamp01(_age / _duration);
            float swell = Mathf.Clamp01(_age / 0.08f) * Mathf.Clamp01((1f - life) / 0.2f);
            _line.widthMultiplier = width * swell * Random.Range(0.85f, 1.15f);
        }
    }
}
