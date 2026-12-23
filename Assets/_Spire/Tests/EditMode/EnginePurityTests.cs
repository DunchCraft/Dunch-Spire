// Unity's analyzer asks for a clean-up of static fields between play sessions; the ones here are never written to.
#pragma warning disable UAL0010, UAL0013
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;

namespace Spire.Tests
{
    /// <summary>The rules must give the same run for the same seed on every machine, so nothing of Unity, the clock or hash order may reach them.</summary>
    public sealed class EnginePurityTests
    {
        private static readonly Assembly[] Pure = { typeof(SpireGame).Assembly, typeof(SpireCatalog).Assembly };

        [Test]
        public void EngineAndData_ReferenceNothingOfUnity([ValueSource(nameof(Pure))] Assembly assembly)
        {
            var names = assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            Assert.That(names.Where(n => n.StartsWith("Unity", StringComparison.OrdinalIgnoreCase)), Is.Empty, "references: " + string.Join(", ", names));
            Assert.That(names.All(n => n == "Spire.Data" || n == "netstandard" || n == "mscorlib" || n.StartsWith("System", StringComparison.Ordinal)), Is.True, "references: " + string.Join(", ", names));
        }

        [Test]
        public void NoTypeOrMember_UsesAUnityType([ValueSource(nameof(Pure))] Assembly assembly)
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            bool Unity(Type t) => t != null && ((t.Namespace ?? "").StartsWith("Unity", StringComparison.Ordinal) || (t.IsGenericType && t.GetGenericArguments().Any(Unity)) || (t.HasElementType && Unity(t.GetElementType())));
            var bad = assembly.GetTypes().Where(t => Unity(t.BaseType) || t.GetInterfaces().Any(Unity) || t.GetFields(all).Any(f => Unity(f.FieldType))
                || t.GetMethods(all).Any(m => Unity(m.ReturnType) || m.GetParameters().Any(p => Unity(p.ParameterType)) || (m.GetMethodBody()?.LocalVariables.Any(v => Unity(v.LocalType)) ?? false)));
            Assert.That(bad.Select(t => t.FullName), Is.Empty);
        }

        [TestCase("Engine", "Spire.Engine.asmdef")]
        [TestCase("Data", "Spire.Data.asmdef")]
        public void AssemblyDefinition_ForbidsEngineReferences(string folder, string file) =>
            Assert.That(Regex.IsMatch(File.ReadAllText(Path.Combine(SpireFolder, folder, file)), "\"noEngineReferences\"\\s*:\\s*true"), Is.True);

        [Test]
        public void Source_HasOneSourceOfChance_AndNeverWalksAHashTable()
        {
            var files = new[] { "Engine", "Data" }.SelectMany(d => Directory.GetFiles(Path.Combine(SpireFolder, d), "*.cs", SearchOption.AllDirectories)).ToArray();
            Assert.That(files.Length, Is.GreaterThan(30));
            foreach (var file in files)
            {
                var code = Regex.Replace(File.ReadAllText(file), "\"(\\\\.|[^\"\\\\])*\"|//[^\n]*", "\"\"");
                var bad = Regex.Match(code, @"UnityEngine|UnityEditor|MonoBehaviour|System\.Random|new Random\(|Guid\.|DateTime|Stopwatch|Environment\.|GetHashCode|Parallel\.|Task\.");
                Assert.That(bad.Success, Is.False, Path.GetFileName(file) + " uses " + bad.Value);
                foreach (Match m in Regex.Matches(code, @"\b(?:Dictionary|HashSet)<[^;=()]*>\s+(\w+)\s*(?:=|;)"))
                {
                    string name = Regex.Escape(m.Groups[1].Value);
                    Assert.That(Regex.IsMatch(code, $@"\bin\s+(?:\w+\.)*{name}\b|\b{name}\.(?:Keys|Values|Select|Where|First|ToList|ToArray|OrderBy|Any|All|Sum|Aggregate)\b"), Is.False, Path.GetFileName(file) + " walks " + name);
                }
            }
        }

        [Test]
        public void Dice_MatchTheRecordedOnes()
        {
            var lines = File.ReadAllLines(GoldenScenario.Fixture("dice.txt")).Where(l => l.Length > 0).ToArray();
            Assert.That(lines.Length, Is.EqualTo(4));
            foreach (var line in lines)
            {
                var a = line.Split(' '); var rng = new SpireRng(uint.Parse(a[0]));
                for (int i = 1; i <= 8; i++) Assert.That(StateText.Bits(rng.NextDouble()), Is.EqualTo(a[i]), $"seed {a[0]}, roll {i}");
                Assert.That($"{rng.A},{rng.B},{rng.C},{rng.D}", Is.EqualTo(a[9]), "seed " + a[0]);
            }
        }

        private static string SpireFolder => Path.GetFullPath(Path.Combine(GoldenScenario.Fixture("x"), "..", "..", "..", ".."));
    }
}
