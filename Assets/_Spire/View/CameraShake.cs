using UnityEngine;

namespace Spire.View
{
    /// <summary>Camera trauma: blows add to it, the shake is its square, and it drains away.</summary>
    public sealed class CameraShake : MonoBehaviour
    {
        public float maxOffset = 0.28f;
        public float maxRoll = 1.1f;
        public float drain = 1.8f;

        private Vector3 _home;
        private Quaternion _level;
        private float _trauma;

        private void Awake()
        {
            _home = transform.localPosition;
            _level = transform.localRotation;
        }

        public void Add(float amount) => _trauma = Mathf.Clamp01(_trauma + amount);

        /// <summary>Moves where the camera rests; the shake is measured from there.</summary>
        public void Home(Vector3 position, Quaternion level)
        {
            _home = transform.parent != null ? transform.parent.InverseTransformPoint(position) : position;
            _level = level;
        }

        private void LateUpdate()
        {
            if (_trauma <= 0f)
            {
                transform.localPosition = _home;
                transform.localRotation = _level;
                return;
            }
            float power = _trauma * _trauma, t = Time.time * 26f;
            float x = Mathf.PerlinNoise(t, 0.3f) * 2f - 1f, y = Mathf.PerlinNoise(0.7f, t) * 2f - 1f;
            float roll = Mathf.PerlinNoise(t, t) * 2f - 1f;
            transform.localPosition = _home + new Vector3(x, y, 0f) * (maxOffset * power);
            transform.localRotation = _level * Quaternion.Euler(0f, 0f, roll * maxRoll * power);
            _trauma = Mathf.Max(0f, _trauma - drain * Time.deltaTime);
        }
    }
}
