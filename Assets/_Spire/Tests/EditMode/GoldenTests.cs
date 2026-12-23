using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Spire.Tests
{
    /// <summary>
    /// Parity with the web game. golden.mjs played these runs on the original spire.js with the same dice and wrote down a fingerprint of the
    /// whole state after every command. The C# rules must reach the same state after every one of them.
    /// </summary>
    public sealed class GoldenTests
    {
        private static readonly string[] Files = { "golden_runs.txt", "golden_fights_1.txt", "golden_fights_2.txt", "golden_fights_3.txt", "golden_fights_4.txt" };

        private static IEnumerable<TestCaseData> Scenarios() =>
            Files.SelectMany(f => GoldenScenario.Load(f).Select(s => new TestCaseData(s).SetName($"Replay({f.Replace(".txt", "")}: {s.Name}, {s.Steps.Length} steps)")));

        [TestCaseSource(nameof(Scenarios))]
        public void Replay(object scenario) { var difference = ((GoldenScenario)scenario).Replay(); Assert.That(difference, Is.Null, difference); }

        [Test]
        public void Recordings_AreAllThere()
        {
            var all = Files.SelectMany(GoldenScenario.Load).ToArray();
            Assert.That(all.Length, Is.GreaterThanOrEqualTo(90)); Assert.That(all.Sum(s => s.Steps.Length), Is.GreaterThanOrEqualTo(100000));
        }
    }
}
