using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Spire.EditorTools
{
    /// <summary>One bone as it stands at rest, with what the baker needs to move it.</summary>
    internal sealed class Joint
    {
        public string Name, Path;
        public Vector3 RestLocalPos, RestWorldPos, RestLocalScale, Direction;   // Direction: along the bone, world
        public Quaternion RestLocalRot, ParentWorldRot;
        public Matrix4x4 ParentWorldToLocal;
    }

    /// <summary>
    /// What a skeleton is made of, read from the imported prefab: which bones are arms, legs, wings and so on, which
    /// way the figure faces, and how it holds its weapon.
    /// </summary>
    internal sealed class RigModel
    {
        public string Key, Group;
        public float Height, Facing;                          // Facing: +1 looks right, -1 looks left
        public readonly Dictionary<string, Joint> Joints = new Dictionary<string, Joint>(StringComparer.Ordinal);
        public readonly List<Joint> Order = new List<Joint>();
        public HashSet<string> Attack = new HashSet<string>(StringComparer.Ordinal);
        public bool MainR, MainL, HasArms, Upright, TwoHanded, Flyer, IsTotem;
        public string FrontSide = "R";                        // which leg is planted ahead
        public readonly Dictionary<string, float> WeaponAngle = new Dictionary<string, float>(StringComparer.Ordinal);   // per hand: 0 ahead, 90 up
        private readonly Dictionary<string, Vector2> _extent = new Dictionary<string, Vector2>(StringComparer.Ordinal);

        public Joint Find(string name) => Joints.TryGetValue(name, out var j) ? j : null;

        /// <summary>What the hand on one side holds, if anything: "Weapon_R", or a plain "Weapon" hanging from that hand.</summary>
        public Joint Held(string side)
        {
            var sided = Find("Weapon_" + side);
            if (sided != null) return sided;
            var plain = Find("Weapon");
            return plain != null && plain.Path.Contains("/Hand_" + side + "/") ? plain : null;
        }
        public IEnumerable<Joint> Where(Func<string, bool> match) => Order.Where(j => match(j.Name));
        public IEnumerable<Joint> Starting(string prefix) => Where(n => n.StartsWith(prefix, StringComparison.Ordinal));

        public static RigModel Read(Transform actor, string key, string group, float height, float facing, IEnumerable<string> attack)
        {
            var rig = new RigModel { Key = key, Group = group, Height = height, Facing = facing, IsTotem = group == "Totems" };
            if (attack != null) rig.Attack.UnionWith(attack);
            var root = actor.GetComponentsInChildren<Transform>(true).First(t => t.name == "Root");
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var j = new Joint
                {
                    Name = t.name, Path = PathOf(actor, t),
                    RestLocalPos = t.localPosition, RestLocalRot = t.localRotation, RestLocalScale = t.localScale,
                    RestWorldPos = t.position, Direction = t.up,
                    ParentWorldRot = t.parent.rotation, ParentWorldToLocal = t.parent.worldToLocalMatrix,
                };
                rig.Joints[t.name] = j;
                rig.Order.Add(j);
            }

            rig.HasArms = rig.Find("Arm_R_Upper") != null || rig.Find("Arm_L_Upper") != null;
            rig.MainR = rig.Attack.Contains("Arm_R_Upper");
            rig.MainL = rig.Attack.Contains("Arm_L_Upper");
            if (rig.HasArms && !rig.MainR && !rig.MainL) rig.MainR = true;
            rig.Upright = rig.HasArms && (rig.Find("Leg_R_Upper") != null || rig.Starting("Skirt").Any() || rig.Starting("Robe").Any());
            rig.Flyer = key == "m_bats" || key == "bm_whelp";

            rig.MeasureWeapons(actor);
            var footR = rig.Find("Foot_R");
            var footL = rig.Find("Foot_L");
            if (footR != null && footL != null) rig.FrontSide = footR.RestWorldPos.x * facing >= footL.RestWorldPos.x * facing ? "R" : "L";

            rig.TwoHanded = rig.GripsWithBothHands();
            return rig;
        }

        /// <summary>
        /// Which way each held thing points: from the hand to its working end. That is the farthest painted point, except
        /// on a pole held upright, where the head is above the hand even when the butt below reaches farther.
        /// Also how far the thing extends along that line, ahead of the hand and behind it.
        /// </summary>
        private void MeasureWeapons(Transform actor)
        {
            var skin = actor.GetComponentInChildren<SkinnedMeshRenderer>();
            if (skin == null) return;
            var bones = skin.bones;
            var binds = skin.sharedMesh.bindposes;
            var vertices = skin.sharedMesh.vertices;
            var weights = skin.sharedMesh.boneWeights;
            var points = new List<Vector2>();
            foreach (var side in new[] { "R", "L" })
            {
                var hand = Find("Hand_" + side);
                var weapon = Held(side);
                if (hand == null || weapon == null) continue;
                Vector2 far = Vector2.zero, above = Vector2.zero;
                points.Clear();
                for (int i = 0; i < vertices.Length; i++)
                {
                    int b = weights[i].boneIndex0;
                    if (bones[b].name != weapon.Name) continue;
                    Vector2 reach = (Vector2)(bones[b].localToWorldMatrix * binds[b]).MultiplyPoint3x4(vertices[i]) - (Vector2)hand.RestWorldPos;
                    points.Add(reach);
                    if (reach.sqrMagnitude > far.sqrMagnitude) far = reach;
                    if (reach.y > 0f && reach.sqrMagnitude > above.sqrMagnitude) above = reach;
                }
                if (above.y > 0.4f * far.magnitude) far = above;
                if (far.sqrMagnitude <= 0f) continue;
                WeaponAngle[side] = Mathf.Atan2(far.y, far.x * Facing) * Mathf.Rad2Deg;
                var along = points.Select(p => Vector2.Dot(p, far.normalized)).ToList();
                _extent[side] = new Vector2(along.Min(), along.Max());
            }
        }

        /// <summary>Two hands on one weapon: the empty hand lies along whatever the other one holds.</summary>
        private bool GripsWithBothHands()
        {
            foreach (var side in new[] { "R", "L" })
            {
                string other = side == "R" ? "L" : "R";
                if (!_extent.TryGetValue(side, out var extent) || Held(other) != null || Find("Shield_" + other) != null) continue;
                var hand = Find("Hand_" + side);
                var second = Find("Hand_" + other);
                if (second == null) continue;
                // The test below is made side-on, which is all a painted rig has. A modelled one (it has a "Facing" bone)
                // has depth, so it is made in three dimensions: fist to fist, against the line of the weapon's own bone.
                if (Find("Facing") != null)
                {
                    var fist = Find(side + "_equip_joint");
                    var free = Find(other + "_equip_joint");
                    if (fist == null || free == null) continue;
                    Vector3 apart = free.RestWorldPos - fist.RestWorldPos;
                    float off = Vector3.Cross(apart, Held(side).Direction.normalized).magnitude;
                    if (off < 0.07f * Height && apart.magnitude < 0.45f * Height) return true;
                    continue;
                }
                float a = WeaponAngle[side] * Mathf.Deg2Rad;
                var line = new Vector2(Mathf.Cos(a) * Facing, Mathf.Sin(a));
                Vector2 p = second.RestWorldPos - hand.RestWorldPos;
                float away = Mathf.Abs(p.x * line.y - p.y * line.x), along = Vector2.Dot(p, line);
                if (away < 0.07f * Height && p.magnitude < 0.45f * Height && along > extent.x - 0.02f * Height && along < extent.y)
                    return true;
            }
            return false;
        }

        private static string PathOf(Transform root, Transform t)
        {
            var parts = new List<string>();
            for (; t != root; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
