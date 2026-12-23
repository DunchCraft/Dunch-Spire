#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Spire.Data;
using Spire.Engine;
using Spire.View;
using Spire.View.Cards;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Spire.Tests
{
    /// <summary>Puts every card face on a card and checks that its words fit, then takes the gallery picture.</summary>
    public sealed class CardGalleryTests
    {
        private const string Scene = "Assets/_Spire/Scenes/CardGallery.unity";

        private CardGallery _gallery;

        [UnitySetUp]
        public IEnumerator Load()
        {
            Time.captureDeltaTime = 1f / 30f;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _gallery = Object.FindAnyObjectByType<CardGallery>();
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Time.captureDeltaTime = 0f;
            yield return null;
        }

        /// <summary>Null when the words are inside their box, else what is wrong.</summary>
        private static string Overflow(TMP_Text t)
        {
            t.ForceMeshUpdate(true, true);
            var box = t.rectTransform.rect;
            var used = t.textBounds.size;
            if (t.isTextOverflowing) return "overflows";
            if (used.x > box.width + 0.01f) return $"is {used.x / box.width:P0} of its box wide";
            if (used.y > box.height + 0.01f) return $"is {used.y / box.height:P0} of its box tall";
            return null;
        }

        [UnityTest]
        public IEnumerator TheFitCheckNoticesTextThatDoesNotFit()
        {
            var card = Card3DView.Create(_gallery.library);
            card.Show(CardFaceState.Of(SpireCatalog.Cards["w_strike"]));
            yield return null;
            Assert.IsNull(Overflow(card.NameText));
            Assert.IsNull(Overflow(card.RulesText));
            card.NameText.text = "A name far too long to be written on any nameplate at all, however small";
            card.RulesText.text = string.Join(" ", Enumerable.Repeat("Deal more damage than there is room to say.", 14));
            Assert.IsNotNull(Overflow(card.NameText), "an overlong name went unnoticed");
            Assert.IsNotNull(Overflow(card.RulesText), "an overlong rules text went unnoticed");
            Object.Destroy(card.gameObject);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator EveryCardFaceFitsAndHasItsArt()
        {
            var library = _gallery.library;
            var card = Card3DView.Create(library);
            card.transform.position = new Vector3(0, 40, 0);
            yield return null;

            var problems = new List<string>();
            int faces = 0, shown = 0;
            float smallest = float.MaxValue;
            string tightest = "";
            var buffed = new CombatRules.LiveDamage(99, 1.5);       // the widest numbers a card is likely to show
            float webPixel = Card3DView.FontSize(1f);

            foreach (var def in SpireCatalog.Cards.All)
                foreach (bool shadow in def.Shadow == null ? new[] { false } : new[] { false, true })
                {
                    faces++;
                    foreach (bool up in new[] { false, true })
                        foreach (bool live in new[] { false, true })
                        {
                            var state = CardFaceState.Of(def, shadow, up);
                            if (live) state.Live = buffed;
                            card.Show(state);
                            shown++;
                            string who = state.Face.Key + (up ? "+" : "") + (live ? " buffed" : "");
                            if (card.Art == null) problems.Add(who + ": no picture");
                            else if (card.Art.rect.width != 768 || card.Art.rect.height != 576) problems.Add($"{who}: picture is {card.Art.rect.size}");
                            foreach (var (what, t) in new[] { ("name", card.NameText), ("rules", card.RulesText), ("subtype", card.TagText) })
                            {
                                if (!t.gameObject.activeSelf) continue;
                                var wrong = Overflow(t);
                                if (wrong != null) problems.Add($"{who}: {what} {wrong} ({t.GetParsedText()})");
                            }
                            float px = card.RulesText.fontSize / webPixel;
                            if (px < smallest) { smallest = px; tightest = who; }
                        }
                    if (faces % 100 == 0) yield return null;
                }

            Object.Destroy(card.gameObject);
            Debug.Log($"SPIRE fitted {faces} card faces in {shown} states; smallest rules text {smallest:0.0} web px on {tightest}");
            Assert.AreEqual(SpireCatalog.Cards.All.Count + SpireCatalog.Cards.All.Count(c => c.Shadow != null), faces);
            Assert.IsEmpty(problems, $"{problems.Count} problems\n" + string.Join("\n", problems.Take(30)));
        }

        [UnityTest]
        public IEnumerator APriestCardTurnsOverAndShowsItsOtherFaceBesideIt()
        {
            var card = Card3DView.Create(_gallery.library);
            card.transform.position = new Vector3(0, 40, 0);
            var mend = SpireCatalog.Cards["c_mend"];
            card.Show(CardFaceState.Of(mend));
            card.PreviewOther(true);
            var other = card.transform.Find("OtherFace").GetComponent<Card3DView>();
            Assert.AreEqual(mend.Shadow.Name, other.NameText.text);
            card.PreviewOther(false);
            Assert.IsFalse(other.gameObject.activeSelf);

            card.TurnOver(CardFaceState.Of(mend, shadowForm: true));
            float furthest = 0f;
            for (int i = 0; i < 40; i++)
            {
                yield return null;
                furthest = Mathf.Max(furthest, Quaternion.Angle(card.transform.GetChild(0).localRotation, Quaternion.identity));
            }
            Assert.Greater(furthest, 60f, "the card never turned");
            Assert.IsFalse(card.IsTurning);
            Assert.AreSame(mend.Shadow, card.State.Face);
            Assert.AreEqual(mend.Shadow.Name, card.NameText.text);
            Assert.Less(Quaternion.Angle(card.transform.GetChild(0).localRotation, Quaternion.identity), 1f);
            Object.Destroy(card.gameObject);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator GalleryPicture()
        {
            for (int i = 0; i < 30; i++) yield return null;      // let the cards settle into their lean
            Assert.AreEqual(20, _gallery.Cards.Count());

            var cam = Camera.main;
            const int width = 2560, height = 1440;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            RenderPipeline.SubmitRenderRequest(cam, request);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var shot = new Texture2D(width, height, TextureFormat.RGB24, false);
            shot.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;

            Directory.CreateDirectory("Builds/Screenshots");
            File.WriteAllBytes("Builds/Screenshots/spire_cards_gallery.png", shot.EncodeToPNG());

            var pixels = shot.GetPixels32();
            var seen = new HashSet<int>();
            for (int i = 0; i < pixels.Length; i += 97) seen.Add(pixels[i].r / 8 * 1024 + pixels[i].g / 8 * 32 + pixels[i].b / 8);
            Object.Destroy(shot);
            target.Release();
            Assert.Greater(seen.Count, 500, "the picture is close to blank");
        }
    }
}
#endif
