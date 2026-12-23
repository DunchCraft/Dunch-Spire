using System;
using System.Collections;
using System.Collections.Generic;
using Spire.Data;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Spire.View
{
    /// <summary>
    /// A stage with every hero facing a handful of enemies, for watching the motion and effects. It plays by itself;
    /// the arrow keys pick a hero or enemy and the other keys drive them by hand.
    /// </summary>
    public sealed class AnimationShowcase : MonoBehaviour
    {
        public static readonly string[] HeroKeys =
        {
            "hs_warrior", "hs_paladin", "hs_barbarian", "hs_monk", "hs_dk", "hs_spellblade",
            "hs_rogue", "hs_shaman", "hs_mage", "hs_warlock", "hs_cleric", "hs_shadow",
        };

        private static readonly string[] EnemyKeys = { "m_skel", "m_hound", "e_troll", "e_lich", "b_dragonlord" };

        private static readonly Vector3[] EnemyPlaces =
        {
            new Vector3(1.4f, 0f, -1.3f), new Vector3(4.3f, 0f, -1.9f), new Vector3(2.6f, 0f, 2.6f),
            new Vector3(4.8f, 0f, 3.0f), new Vector3(6.0f, 0f, 0.3f),
        };

        public CharacterLibrary characters;
        public CombatChoreographer choreographer;
        public bool autoPlay = true;

        public readonly List<SpireActor> Heroes = new List<SpireActor>();
        public readonly List<SpireActor> Enemies = new List<SpireActor>();

        private readonly int[] _nextVerb = new int[12];
        private readonly int[] _nextMove = new int[5];
        private int _hero, _enemy, _turn, _stance;
        private float _heroWait = 0.6f, _enemyWait = 1.8f;
        private string _last = "";

        private void Start()
        {
            for (int i = 0; i < HeroKeys.Length; i++)
            {
                int column = i % 6, row = i / 6;
                var at = new Vector3(-6.9f + column * 1.28f + row * 0.6f, 0f, row == 0 ? -1.7f : 2.5f);
                Heroes.Add(characters.Spawn(HeroKeys[i], at, transform));
            }
            for (int i = 0; i < EnemyKeys.Length; i++) Enemies.Add(characters.Spawn(EnemyKeys[i], EnemyPlaces[i], transform));
        }

        // ------------------------------------------------------------ which effects go with what

        private static string ClassOf(string heroKey) => heroKey == "hs_shadow" ? "cleric" : heroKey.Substring(3);

        private static VfxElement Signature(string heroKey)
        {
            switch (heroKey)
            {
                case "hs_paladin": case "hs_cleric": return VfxElement.Holy;
                case "hs_barbarian": return VfxElement.Bleed;
                case "hs_monk": return VfxElement.Chi;
                case "hs_dk": return VfxElement.Frost;
                case "hs_spellblade": case "hs_mage": return VfxElement.Arcane;
                case "hs_rogue": return VfxElement.Poison;
                case "hs_shaman": return VfxElement.Lightning;
                case "hs_warlock": return VfxElement.Fel;
                case "hs_shadow": return VfxElement.Shadow;
                default: return VfxElement.Physical;
            }
        }

        /// <summary>The element this class's own cards most often give a verb, or the class's colour if none does.</summary>
        public static VfxElement ElementFor(string heroKey, AnimVerb verb)
        {
            string cls = ClassOf(heroKey);
            var counts = new int[Enum.GetValues(typeof(VfxElement)).Length];
            foreach (var card in SpireCatalog.Cards.All)
            {
                var face = heroKey == "hs_shadow" ? card.Shadow : card.Face;
                if (face != null && face.Cls == cls && face.Anim == verb) counts[(int)face.Vfx]++;
            }
            int best = -1;
            for (int i = 0; i < counts.Length; i++)
                if (counts[i] > 0 && (best < 0 || counts[i] > counts[best])) best = i;
            return best < 0 ? Signature(heroKey) : (VfxElement)best;
        }

        public static VfxElement EnemyElement(string key)
        {
            switch (key)
            {
                case "b_dragonlord": case "b_cinder": case "bm_ember": case "bm_whelp": case "e_dragonkin": case "m_imp": return VfxElement.Fire;
                case "b_lichking": case "bm_frost": return VfxElement.Frost;
                case "b_empress": case "b_harbinger": case "e_horror": case "e_lich": case "bm_wraith": return VfxElement.Shadow;
                case "b_plague": case "bm_pox": case "m_spider": case "m_ooze": case "m_spore": return VfxElement.Poison;
                case "b_sovereign": case "bm_blood": case "e_reaver": return VfxElement.Blood;
                case "b_behemoth": case "bm_crag": case "bm_shard": case "e_troll": return VfxElement.Earth;
                case "b_valkyrie": case "bm_einherjar": return VfxElement.Holy;
                case "e_abom": case "m_ghoul": case "m_rats": return VfxElement.Death;
                default: return VfxElement.Physical;
            }
        }

        private static string SummonFor(AnimVerb verb) =>
            verb == AnimVerb.SummonTotem ? "totem_" + SpireCatalog.Totems.All[0].Id : verb == AnimVerb.SummonDemon ? "pet_imp" : null;

        // ------------------------------------------------------------ playing

        private static bool Friendly(AnimVerb v) => v == AnimVerb.CastHeal;
        private static bool Wide(AnimVerb v) => v == AnimVerb.CastAoESky || v == AnimVerb.Whirlwind || v == AnimVerb.SpinKata;

        public Coroutine PlayVerb(int hero, AnimVerb verb, int enemy)
        {
            var source = Heroes[hero];
            var targets = new List<SpireActor>();
            if (Friendly(verb)) { targets.Add(Heroes[(hero + 1) % Heroes.Count]); targets.Add(source); }
            else if (Wide(verb)) targets.AddRange(Enemies);
            else targets.Add(Enemies[enemy]);

            SpireActor minion = null;
            if (verb == AnimVerb.SacrificeDemon && choreographer.Summoned.Count > 0)
                minion = choreographer.Summoned[choreographer.Summoned.Count - 1];
            if (choreographer.Summoned.Count > 6) choreographer.ClearSummons();

            _last = $"{source.definition.displayName}: {ActionClips.For(verb)}";
            return choreographer.Perform(source, targets, verb, ElementFor(HeroKeys[hero], verb), false, SummonFor(verb), minion);
        }

        public void PlayNextIntent(int enemy)
        {
            var source = Enemies[enemy];
            if (source.Busy || source.Down) return;
            string kind = ActionClips.IntentKinds[_nextMove[enemy]++ % ActionClips.IntentKinds.Length];
            var targets = new List<SpireActor>(Heroes);
            int pick = (_turn * 5 + 3) % targets.Count;
            (targets[0], targets[pick]) = (targets[pick], targets[0]);
            var element = EnemyElement(EnemyKeys[enemy]);
            _last = $"{source.definition.displayName}: {ActionClips.ForIntent(kind)}";
            // Drop a charge that was still held before starting something else.
            if (source.CurrentClip == ActionClips.ChargeLoop && kind == "C") choreographer.Unleash(source, targets, element);
            else choreographer.PerformIntent(source, targets, kind, element, "m_skel");
        }

        /// <summary>One frozen-in-time moment with every class doing something of its own, hits landing together.</summary>
        public IEnumerator Portrait()
        {
            autoPlay = false;
            var plan = new (int hero, AnimVerb verb, VfxElement element, int enemy)[]
            {
                (0, AnimVerb.Slash, VfxElement.Physical, 0),
                (1, AnimVerb.CastAoESky, VfxElement.Holy, 0),
                (2, AnimVerb.RoarBuff, VfxElement.Bleed, 0),
                (3, AnimVerb.FlyingKick, VfxElement.Chi, 1),
                (4, AnimVerb.GuardBrace, VfxElement.Frost, 0),
                (5, AnimVerb.CastProjectile, VfxElement.Arcane, 2),
                (6, AnimVerb.KnifeThrow, VfxElement.Poison, 1),
                (7, AnimVerb.SummonTotem, VfxElement.Lightning, 0),
                (8, AnimVerb.CastProjectile, VfxElement.Frost, 4),
                (9, AnimVerb.SummonDemon, VfxElement.Fel, 0),
                (10, AnimVerb.CastHeal, VfxElement.Holy, 0),
                (11, AnimVerb.CastBeam, VfxElement.Shadow, 3),
            };
            const float moment = 1.0f;              // seconds from now at which the hits land
            float clock = 0f;
            choreographer.PerformIntent(Enemies[4], Heroes, "C", VfxElement.Fire);
            var started = new bool[plan.Length];
            while (clock < moment + 0.13f)          // flashes still bright, projectiles in the air
            {
                for (int i = 0; i < plan.Length; i++)
                {
                    var p = plan[i];
                    var clip = Heroes[p.hero].definition.Find(ActionClips.For(p.verb));
                    float lead = clip.events.Length > 0 ? clip.events[0].time : clip.length * 0.5f;
                    if (started[i] || clock < moment - lead) continue;
                    started[i] = true;
                    var targets = new List<SpireActor>();
                    if (Friendly(p.verb)) targets.Add(Heroes[p.hero]);
                    else if (Wide(p.verb)) { targets.Add(Enemies[2]); targets.Add(Enemies[3]); }
                    else targets.Add(Enemies[p.enemy]);
                    choreographer.Perform(Heroes[p.hero], targets, p.verb, p.element, false, SummonFor(p.verb));
                }
                clock += Time.deltaTime;
                yield return null;
            }
        }

        private void Update()
        {
            if (Heroes.Count == 0) return;
            var keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.rightArrowKey.wasPressedThisFrame) _hero = (_hero + 1) % Heroes.Count;
                if (keys.leftArrowKey.wasPressedThisFrame) _hero = (_hero + Heroes.Count - 1) % Heroes.Count;
                if (keys.upArrowKey.wasPressedThisFrame) _enemy = (_enemy + 1) % Enemies.Count;
                if (keys.downArrowKey.wasPressedThisFrame) _enemy = (_enemy + Enemies.Count - 1) % Enemies.Count;
                if (keys.spaceKey.wasPressedThisFrame)
                    PlayVerb(_hero, (AnimVerb)(_nextVerb[_hero]++ % Enum.GetValues(typeof(AnimVerb)).Length), _enemy);
                if (keys.eKey.wasPressedThisFrame) PlayNextIntent(_enemy);
                if (keys.sKey.wasPressedThisFrame) NextStance(Heroes[_hero]);
                if (keys.tKey.wasPressedThisFrame) choreographer.Stun(Enemies[_enemy], Enemies[_enemy].CurrentClip != ActionClips.Stun);
                if (keys.iKey.wasPressedThisFrame) choreographer.Interrupt(Enemies[_enemy]);
                if (keys.nKey.wasPressedThisFrame) choreographer.Enrage(Enemies[_enemy]);
                if (keys.kKey.wasPressedThisFrame)
                {
                    if (Heroes[_hero].Down) choreographer.Raise(Heroes[_hero]);
                    else choreographer.Die(Heroes[_hero]);
                }
                if (keys.pKey.wasPressedThisFrame) StartCoroutine(Portrait());
                if (keys.aKey.wasPressedThisFrame) autoPlay = !autoPlay;
            }

            if (!autoPlay) return;
            _heroWait -= Time.deltaTime;
            _enemyWait -= Time.deltaTime;
            if (_heroWait <= 0f)
            {
                _heroWait = 0.85f;
                int hero = (_turn++ * 5) % Heroes.Count;       // hop around the line
                if (!Heroes[hero].Busy && !Heroes[hero].Down)
                    PlayVerb(hero, (AnimVerb)((_nextVerb[hero]++ + hero * 2) % Enum.GetValues(typeof(AnimVerb)).Length), _turn % Enemies.Count);
            }
            if (_enemyWait <= 0f)
            {
                _enemyWait = 2.3f;
                PlayNextIntent(_turn % Enemies.Count);
            }
        }

        private void NextStance(SpireActor hero)
        {
            var stances = ActionClips.StancesFor(hero.definition.key);
            if (stances.Length > 0) hero.SetStance(stances[_stance++ % stances.Length]);
        }

        private void OnGUI()
        {
            if (Heroes.Count == 0) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 60) };
            style.normal.textColor = new Color(0.95f, 0.9f, 0.78f);
            float line = style.fontSize * 1.5f;
            GUI.Label(new Rect(16, 10, Screen.width, line), $"Hero ◄ ► {Heroes[_hero].definition.displayName}    Enemy ▲ ▼ {Enemies[_enemy].definition.displayName}", style);
            GUI.Label(new Rect(16, 10 + line, Screen.width, line),
                "Space verb · E enemy move · S stance · K fall/rise · T stun · I interrupt · N enrage · P portrait · A auto " + (autoPlay ? "on" : "off"), style);
            GUI.Label(new Rect(16, 10 + line * 2, Screen.width, line), _last, style);
        }
    }
}
