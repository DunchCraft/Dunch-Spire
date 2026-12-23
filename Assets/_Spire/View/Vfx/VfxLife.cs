using UnityEngine;

namespace Spire.View
{
    /// <summary>Removes an effect once it has played out.</summary>
    public sealed class VfxLife : MonoBehaviour
    {
        public float seconds = 1.5f;
        private float _age;

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= seconds) Destroy(gameObject);
        }
    }
}
