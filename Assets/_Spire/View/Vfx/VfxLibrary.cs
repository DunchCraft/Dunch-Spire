using System;
using Spire.Data;
using UnityEngine;

namespace Spire.View
{
    /// <summary>The effect prefabs, one set per element plus the ones every element shares.</summary>
    public sealed class VfxLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Element
        {
            public VfxElement element;
            public Color color = Color.white;
            public GameObject cast;          // gathering at the caster
            public GameObject projectile;    // flies from caster to target
            public GameObject impact;        // lands on the target
            public GameObject falling;       // drops from the sky
            public GameObject curse;         // settles over the target
        }

        public Element[] elements = Array.Empty<Element>();

        [Header("Shared")]
        public GameObject slashArc;
        public GameObject knife;
        public GameObject beam;
        public GameObject shockwave;
        public GameObject blockSparks;
        public GameObject summonCircle;
        public GameObject heal;
        public GameObject buff;
        public GameObject stun;
        public GameObject death;
        public GameObject revive;
        public GameObject stoneShards;

        public Element Of(VfxElement element)
        {
            foreach (var e in elements)
                if (e.element == element) return e;
            throw new ArgumentOutOfRangeException(nameof(element), element, "no effects for this element");
        }
    }
}
