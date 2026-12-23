# Spire Co-op (Unity 6.7 LTS, URP)

Native Unity port and visual remaster of the web game *Spire Co-op*. The full specification is `SPIRE_UNITY_PLAN.md`; progress is tracked in `SPIRE_UNITY_STATUS.md`.

**Working rule:** one numbered plan step per turn. Re-read that step from `SPIRE_UNITY_PLAN.md` before starting it, run its gate checks until clean, update `SPIRE_UNITY_STATUS.md`, then stop and wait for the user's approval.

## Global Invariants

1. **Read-Only Source & Asset Vaults:**
   - `G:\My Drive\Dunch Website\Games\spire\` (`spire.js`, `Art\`, `Audio\`) and `G:\My Drive\Dunch Website\Assets for Claude\` are **100% READ-ONLY**. Never modify, move, or overwrite files in Google Drive's web game or raw purchased Unity Asset Store folders.
2. **Compile-Time Rules Engine Purity:**
   - `Spire.Engine.asmdef` MUST set `"noEngineReferences": true`. Zero `UnityEngine`, zero `MonoBehaviour`, zero `UnityEngine.Random`, and zero unsorted dictionary iteration. All shuffling, crits, Scry, Priest Insanity card-flip rolls, enemy intents, and map generation MUST use a deterministic seeded PRNG (`SpireRng`) so multiplayer replays and tests are 100% reproducible.
3. ** Exact 11-Class / ~1,050-Card / Co-op Gameplay Parity:**
   - Preserve every rule from `spire.js`: all 11 classes (`warrior`, `mage` [Wizard], `rogue`, `shaman`, `cleric` [Priest/Shadow Priest], `barbarian`, `warlock`, `monk`, `dk` [Death Knight], `spellblade`, `paladin`), every card's base & upgraded (`v` / `v2` / `cu` / `du`) stats, class passives (`SP_PW`), secondary resources (`SP_RES`, including DK's 3 rune types `rf`/`rd`/`rb` up to 2–3 each and Priest's `faith`/`insanity` + `Voidform`), Stances (`SP_STANCE` + `mk_celestial` dual-stance), Shaman Totems (`SP_TOTEM`), Warlock Demons (`SP_PET`), Spellblade Cantrips (`sb_c1..5`) & Spellweave, Monk 3rd-card Combo Strike & `Flow`, Echo rules, 55 shared/class Relics (`SP_REL`), 7 Potions (`SP_POT`), 8 NPC Events (`SP_EVENTS` + room-ticking Loan Shark debts & Moneylender investments), 15-card Fence Shop Desk, and `1..9+` co-op party scaling (`SP_SCALE`).

## User Decisions That Override The Plan

1. **Art source (2026-12-22, Step 2):** every character model is made from the original Spire paintings in `Games\spire\Art\Characters\`. Do **not** use the Aetherfall assets (the purchased packs under `Assets for Claude\`: Polysplit, Synty, Fantastic Dungeon/Interior, Story Wildlands, the Mixamo clips) in this game. Where `SPIRE_UNITY_PLAN.md` names those packs, derive the content from the Spire art or build it from scratch, and ask before using anything from that folder.
