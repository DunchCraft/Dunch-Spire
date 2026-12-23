using System;
using UnityEngine;

namespace Spire.View
{
    /// <summary>Every character by catalog key.</summary>
    public sealed class CharacterLibrary : ScriptableObject
    {
        public CharacterDefinition[] characters = Array.Empty<CharacterDefinition>();

        public CharacterDefinition Find(string key)
        {
            foreach (var c in characters)
                if (c != null && string.Equals(c.key, key, StringComparison.Ordinal)) return c;
            return null;
        }

        public SpireActor Spawn(string key, Vector3 position, Transform parent = null)
        {
            var def = Find(key);
            if (def == null) throw new ArgumentException("No character with key '" + key + "'.");
            var go = Instantiate(def.prefab, position, Quaternion.identity, parent);
            go.name = key;
            return go.GetComponent<SpireActor>();
        }
    }
}
