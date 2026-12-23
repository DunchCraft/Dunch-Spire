using UnityEngine;

namespace Spire.View
{
    /// <summary>Sends the children round in a flat ellipse, still facing the camera (stars over a dazed head).</summary>
    public sealed class VfxOrbit : MonoBehaviour
    {
        public float radius = 0.42f;
        public float depth = 0.16f;
        public float turns = 0.85f;            // per second
        private float _age;

        private void Update()
        {
            _age += Time.deltaTime;
            int n = transform.childCount;
            for (int i = 0; i < n; i++)
            {
                float a = (_age * turns + i / (float)n) * Mathf.PI * 2f;
                var child = transform.GetChild(i);
                child.localPosition = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * depth, Mathf.Sin(a) * radius * 0.5f);
            }
        }
    }
}
