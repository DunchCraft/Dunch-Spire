using System;
using UnityEngine;

namespace Spire.View
{
    /// <summary>Carries an effect from one point to another, then says it has arrived.</summary>
    public sealed class VfxFlight : MonoBehaviour
    {
        public bool pointAlongPath = true;
        public float spin;                    // degrees a second, for tumbling things
        public float lingering = 0.45f;       // how long the trail stays behind

        private Vector3 _from, _to;
        private float _duration, _arc, _age;
        private Action _arrived;
        private bool _flying;

        public void Launch(Vector3 from, Vector3 to, float duration, float arc, Action arrived = null)
        {
            _from = from;
            _to = to;
            _duration = Mathf.Max(0.02f, duration);
            _arc = arc;
            _arrived = arrived;
            _age = 0f;
            _flying = true;
            transform.position = from;
            Face(to - from);
            foreach (var trail in GetComponentsInChildren<TrailRenderer>()) trail.Clear();
        }

        private void Face(Vector3 heading)
        {
            if (pointAlongPath && spin == 0f && heading.sqrMagnitude > 1e-6f)
                transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg);
        }

        private void Update()
        {
            if (!_flying) return;
            _age += Time.deltaTime;
            float u = Mathf.Clamp01(_age / _duration);
            var next = Vector3.Lerp(_from, _to, u) + Vector3.up * (_arc * 4f * u * (1f - u));
            Face(next - transform.position);
            transform.position = next;
            if (spin != 0f) transform.Rotate(0f, 0f, spin * Time.deltaTime, Space.World);
            if (u < 1f) return;

            _flying = false;
            foreach (var particles in GetComponentsInChildren<ParticleSystem>())
                particles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            foreach (var body in GetComponentsInChildren<MeshRenderer>()) body.enabled = false;
            _arrived?.Invoke();
            Destroy(gameObject, lingering);
        }
    }
}
