using UnityEngine;

namespace Spire.View
{
    /// <summary>A flat effect (a slash, a ring, a sigil) that grows, turns and fades away.</summary>
    public sealed class VfxQuad : MonoBehaviour
    {
        private static readonly int TintId = Shader.PropertyToID("_Tint");

        public float duration = 0.3f;
        public float startScale = 0.6f, endScale = 1.15f;
        public float turn;                     // degrees a second
        public float fadeFrom = 0.45f;         // share of the life after which it starts to fade

        private Vector3 _size;
        private float _age;
        private MaterialPropertyBlock _block;
        private Renderer _renderer;
        private Color _tint = Color.white;

        private void Awake()
        {
            _size = transform.localScale;
            _renderer = GetComponent<Renderer>();
            _block = new MaterialPropertyBlock();
            if (_renderer != null && _renderer.sharedMaterial != null) _tint = _renderer.sharedMaterial.GetColor(TintId);
            Show(0f);
        }

        /// <summary>Recolours this one effect without touching the material it shares.</summary>
        public void Tint(Color color)
        {
            _tint = color;
            Show(Mathf.Clamp01(_age / duration));
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float u = Mathf.Clamp01(_age / duration);
            Show(u);
            transform.Rotate(0f, 0f, turn * Time.deltaTime, Space.Self);
        }

        private void Show(float u)
        {
            float grow = 1f - (1f - u) * (1f - u) * (1f - u);
            transform.localScale = _size * Mathf.LerpUnclamped(startScale, endScale, grow);
            if (_renderer == null) return;
            var colour = _tint;
            colour.a *= 1f - Mathf.SmoothStep(0f, 1f, (u - fadeFrom) / Mathf.Max(0.01f, 1f - fadeFrom));
            _block.SetColor(TintId, colour);
            _renderer.SetPropertyBlock(_block);
            _renderer.enabled = u < 1f;
        }
    }
}
