using System;
using UnityEngine;

namespace Spire.View
{
    /// <summary>One character ready to fight: its prefab and its baked clips (stored inside this asset).</summary>
    [PreferBinarySerialization]
    public sealed class CharacterDefinition : ScriptableObject
    {
        public string key;
        public string displayName;
        public string group;
        public float height = 1.8f;
        public int facing = 1;          // +1 looks right (+X), -1 looks left, as the prefab stands
        public GameObject prefab;
        public AnimationClip[] clips = Array.Empty<AnimationClip>();

        public AnimationClip Find(string clipName)
        {
            foreach (var c in clips)
                if (c != null && string.Equals(c.name, clipName, StringComparison.Ordinal)) return c;
            return null;
        }
    }
}
