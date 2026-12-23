using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;
using Spire.View.Cards;
using UnityEditor;
using UnityEngine;

namespace Spire.Tests
{
    /// <summary>Every card face has its picture and every part of its frame, and the words are filled in.</summary>
    public sealed class CardArtTests
    {
        private const string Illustrations = "Assets/_Spire/Art/Cards/Illustrations";

        private static CardLibrary Library => AssetDatabase.LoadAssetAtPath<CardLibrary>("Assets/_Spire/Art/Cards/CardLibrary.asset");

        private static IEnumerable<CardFace> Faces()
        {
            foreach (var c in SpireCatalog.Cards.All)
            {
                yield return c.Face;
                if (c.Shadow != null) yield return c.Shadow;
            }
        }

        private static string Stem(CardFace f) => new CardFaceState { Face = f }.ArtName;

        [Test]
        public void EveryFaceHasAPictureOf768By576()
        {
            var problems = new List<string>();
            var texture = new Texture2D(2, 2);
            int count = 0;
            foreach (var face in Faces())
            {
                count++;
                string path = $"{Illustrations}/{face.Cls}/{Stem(face)}.jpg";
                if (!File.Exists(path)) { problems.Add(face.Key + ": no file"); continue; }
                texture.LoadImage(File.ReadAllBytes(path));
                if (texture.width != 768 || texture.height != 576) { problems.Add($"{face.Key}: {texture.width}x{texture.height}"); continue; }
                var pixels = texture.GetPixels32();
                double sum = 0, squares = 0;
                int n = 0;
                for (int i = 0; i < pixels.Length; i += 211)
                {
                    double v = pixels[i].r * 0.299 + pixels[i].g * 0.587 + pixels[i].b * 0.114;
                    sum += v; squares += v * v; n++;
                }
                double spread = System.Math.Sqrt(System.Math.Max(0, squares / n - (sum / n) * (sum / n)));
                if (spread < 8) problems.Add($"{face.Key}: the picture is nearly one flat colour ({spread:0.0})");
            }
            Object.DestroyImmediate(texture);
            Assert.Greater(count, 1000);
            Assert.IsEmpty(problems, string.Join("\n", problems.Take(30)));
        }

        [Test]
        public void EveryPictureIsInItsAtlas()
        {
            var library = Library;
            var problems = new List<string>();
            foreach (var face in Faces())
            {
                var sprite = library.Illustration(Stem(face), face.Cls);
                if (sprite == null) problems.Add(face.Key + ": not in the " + face.Cls + " atlas");
                else if (sprite.rect.width != 768 || sprite.rect.height != 576) problems.Add($"{face.Key}: {sprite.rect.size}");
            }
            Assert.IsEmpty(problems, string.Join("\n", problems.Take(30)));
        }

        [Test]
        public void EveryFrameAndPartIsThereWithItsFourMaps()
        {
            var library = Library;
            var wanted = new List<string>();
            foreach (var key in SpireCatalog.Classes.All.Select(c => c.Id).Concat(new[] { "shadow", "neutral" }))
                wanted.AddRange(new[] { "frame_" + key, "banner_" + key, "socket_" + key });
            wanted.AddRange(SpireCatalog.Resources.All.Select(r => "pearl_" + r.Id));
            wanted.AddRange(SpireCatalog.Subtypes.All.Select(s => "sub_" + s.Id));
            wanted.AddRange(new[] { "Attack", "Spell", "Skill", "Buff" }.Select(t => "type_" + t));
            wanted.AddRange(Enumerable.Range(0, 6).Select(n => "mana_" + n));
            wanted.AddRange(new[] { "mana_blank", "sub_blank" });

            Assert.AreEqual(13, wanted.Count(n => n.StartsWith("frame_")), "eleven classes, the Shadow Priest and the plain frame");
            Assert.AreEqual(23, SpireCatalog.Subtypes.All.Count);
            var problems = new List<string>();
            foreach (var name in wanted)
            {
                if (!library.TryGet(name, out var piece)) { problems.Add(name + ": missing"); continue; }
                foreach (var map in new[] { "_MainTex", "_NormalMap", "_MaskMap", "_EmissionMap" })
                    if (piece.Material.GetTexture(map) == null) problems.Add($"{name}: no {map}");
                if (piece.Place.width <= 0 || piece.Place.height <= 0) problems.Add(name + ": no size");
            }
            foreach (var name in SpireCatalog.Classes.All.Select(c => "frame_" + c.Id))
                if (library.TryGet(name, out var f))
                {
                    var t = f.Material.GetTexture("_MainTex");
                    if (t.width != 1024 || t.height != 1365) problems.Add($"{name}: {t.width}x{t.height}");
                }
            Assert.IsEmpty(problems, string.Join("\n", problems));
            Assert.AreEqual(5, library.PipCentres.Length);
            Assert.AreEqual(6, library.RuneCentres.Length);
        }

        [Test]
        public void TheFontsHoldEveryLetterOnEveryCard()
        {
            var library = Library;
            var letters = new string(Faces().SelectMany(f => f.Name + f.Text + f.TextUpgraded).Distinct().ToArray());
            foreach (var font in new[] { library.TitleFont, library.BodyFont })
                Assert.IsTrue(font.HasCharacters(letters), font.name + " is missing glyphs");
        }

        [Test]
        public void EveryNumberInTheRulesIsFilledIn()
        {
            var problems = new List<string>();
            foreach (var face in Faces())
                foreach (bool up in new[] { false, true })
                {
                    string text = CardText.Rules(face, up);
                    if (string.IsNullOrWhiteSpace(text) || text.Contains("{") || text.Contains("}")) problems.Add($"{face.Key}: {text}");
                }
            Assert.IsEmpty(problems, string.Join("\n", problems.Take(30)));
        }

        [Test]
        public void DamageNumbersTurnGreenWhenRaisedAndRedWhenLowered()
        {
            var strike = SpireCatalog.Cards["w_strike"].Face;
            int damage = strike.V[0];
            StringAssert.Contains(damage.ToString(), CardText.Rules(strike, false));
            StringAssert.DoesNotContain("<color", CardText.Rules(strike, false));
            StringAssert.Contains($"<color=#1f9a3a><b>{damage + 3}</b></color>", CardText.Rules(strike, false, new CombatRules.LiveDamage(3, 1)));
            StringAssert.Contains("<color=#c0392b><b>", CardText.Rules(strike, false, new CombatRules.LiveDamage(0, 0.75)));
            StringAssert.Contains($"<color=#1e7a1e><b>{strike.V2[0]}</b></color>", CardText.Rules(strike, true));
            Assert.AreEqual(strike.Name + "+", CardText.Name(strike, true));
        }

        [Test]
        public void APriestCardNamesItsShadowFaceAndWearsTheRightFrame()
        {
            var mend = SpireCatalog.Cards["c_mend"];
            StringAssert.Contains("Shadow: " + mend.Shadow.Name, CardText.Rules(mend.Face, false, null, mend.Shadow));
            Assert.AreEqual("cleric", CardFaceState.Of(mend).Frame);
            Assert.AreEqual("shadow", CardFaceState.Of(mend, shadowForm: true).Frame);
            Assert.AreEqual("card_c_mend_sh", CardFaceState.Of(mend, shadowForm: true).ArtName);
            // the card that flips the Priest wears the frame of the form it leads to
            var flip = SpireCatalog.Cards["c_flip"];
            Assert.AreEqual("shadow", CardFaceState.Of(flip).Frame);
            Assert.AreEqual("cleric", CardFaceState.Of(flip, shadowForm: true).Frame);
        }
    }
}
