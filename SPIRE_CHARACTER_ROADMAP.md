# Character remake roadmap

**Goal:** every character rebuilt as a real 3D model in Blender, recognisably your original painting from
the game camera, and still solid from the side and back.

**Why the current ones fall short:** they are relief cut-outs. The painting was sliced into layers and
slightly rounded, so it looks right from the front, thin from the side, has no back, and limbs can only
turn a little.

## How a character counts as done

- Next to the painting, from the game camera, it reads as the same character: face, silhouette, colours, gear.
- A turntable (front, side, back) has no holes, flat spots or smeared texture.
- Weapons, shields and capes are separate objects.
- It is rigged, and its animations play without tearing.
- It is inside the size budget set in Phase 2.
- You have approved its review sheet.

## How to build them (Phase 1 decides)

| Method | Likeness | Cost | Catch |
| --- | --- | --- | --- |
| **A. Modelled in Blender by script** | Moderate | Free | Faces and fine armour come out simpler than your paintings |
| **B. Free local AI makes the shape from the painting, finished in Blender** (TripoSG) | Good | Free | Downloads of several GB; shape only, so textures are painted afterwards; the licence of its model files still needs checking |
| **C. Paid service makes shape and textures, finished in Blender** (Meshy) | Likely the closest | About $20 a month (Pro: you own the models) | You create the account and pay; your paintings are uploaded to them |

Meshy's free plan can't download coloured models, so it is only good for judging a result on screen.

**Ruled out:** Tencent's Hunyuan3D (its licence excludes the EU, UK and South Korea, and your game is
public). TRELLIS.2 and Step1X-3D need 24 GB or more of video memory; your RTX 4070 Ti has 12 GB.

The likeness column is my expectation, not a test result. Phase 1 replaces it with pictures.

**Phase 1 result (2026-12-23):** method A was built on the Warrior and rejected: not good enough. Method B
gave a far better shape on your PC, with no colour yet. Method C (Meshy 7.5 on your Pro plan) gave a coloured
model that matches the painting. **You picked method C, with the look as Meshy made it.**

## The back of each character

A painting shows one side, so the back has to be invented. The best source is you: a front, side and back
sheet per character, made with whatever made the originals, if it can keep a character consistent. Without
that, backs are inferred from the front and the class design, and you correct them at review.

## Phases

One phase at a time, stopping for your approval. The current models stay in the game until their
replacements are approved, so it is always playable and publishable.

| # | Phase | Characters | What you approve |
| --- | --- | --- | --- |
| 1 | Look test | Warrior | The method and the look |
| 2 | Pipeline and animation | Warrior, finished | The Warrior fighting in the game |
| 3 | Heroes | 11 | The heroes, in batches |
| 4 | Common enemies | 19 | Mobs and boss minions |
| 5 | Elites | 11 | The elites |
| 6 | Bosses | 9 | The bosses |
| 7 | Townsfolk, pets and totems | 8 NPCs | The last models |
| 8 | Clean-up and release | | The finished game |

### Phase 1: Look test on the Warrior
- Build the Warrior with two methods (A and B, plus C if you want to pay for a month).
- Try the look: keep your brushwork with soft lighting, rather than shiny realism.
- **Deliverable:** one sheet per method, painting beside front, side and back renders, and each in a game arena.
- **Gate:** you pick a method and a look, or say what is wrong with both. Nothing else is built until then.

### Phase 2: Pipeline and animation
- One shared skeleton for the two-legged characters, so animations are made once and reused.
- New combat animations for 3D: the 21 hero actions and 13 enemy moves. Today's clips are made for flat rigs.
- Triangle and texture budgets (this should also shrink the 979 MB download).
- New models drop in under the same names, weapons and effect points included; old and new work side by side.
- A review-sheet tool, so every later character is judged the same way.
- **Gate:** the finished Warrior idles, attacks, blocks, gets hit and dies in a real fight.

**Phase 2 result (2026-12-23): gate test passed and you approved the Warrior.**
- The Warrior has a skeleton, a separate sword and shield (cut from your painting, then modelled by Meshy) and
  all 32 of his clips. A play test fights a real fight with him: `ARemadeWarriorFightsAndFalls`.
- **Different from the plan above:** no new animations were made. The existing ones drive the new skeleton,
  with two fixes for 3D (a raised shield stays upright; arms and gear fall with the body). The motion is
  therefore still flat, side to side, with no twisting of the body.
- Skeletons share their bone names, so animations carry over. The joint positions are set per character.
- Budget per character: body 60,000 triangles and 1024 textures; shield 8,000 and sword 5,000 triangles with
  512 textures. The Warrior's textures take under half the room of the old ones in the build. The effect on the
  download has not been measured.
- He is switched on in `Assets/_Spire/Art/Characters3D/remake-catalog.json` (`"live"`). Set it to `false` and run
  *Spire > Build Remade Characters* to get the old model back.

**Steps for each new character** (in `Tools/CharacterRemake/`):
1. Generate the body in Meshy (A-pose, Image Enhancement off, Private licence; 35 credits).
2. Cut each piece of gear from the painting (`cut_gear.py`) and generate it (35 credits each).
3. Slim every model (`slim.py`), then enter the joints and stance and rig it (`rig.py`).
4. List it in `remake-catalog.json`, build it, and make its review sheet (`review.py`).

### Phase 3: Heroes
- Batch 3a: Wizard, Rogue, Priest, Shadow Priest.
- Batch 3b: Paladin, Death Knight, Barbarian, Spellblade.
- Batch 3c: Shaman, Warlock, Monk.
- **Gate:** review sheet and in-game check per batch. A release to the launcher when all twelve are in.
  **Done: released as 1.0.1 (2026-12-23).**

**Batch 3a: built and approved by you (2026-12-23).**
- Nine Meshy models (four bodies; two staves, a book, a dagger), 315 credits.
- The Rogue holds the same dagger model in both hands. Budgets: daggers 3,500 triangles each, Priest staves 6,000,
  the Wizard's staff 5,000 and book 4,000.
- The censers and the knife sheath are part of the body mesh and do not swing on their own. The Shadow Priest's
  smoke is not modelled.
- Two changes to the shared animation code, only for 3D rigs: arms far apart across the body no longer count as
  gripping one weapon, and a free right hand (the Priests') is raised less so it does not cover the face.
- `ARemadeHeroFightsAndFalls` fights a real fight with each of the four.

**Batch 3b: built and approved by you (2026-12-23).**
- Nine Meshy models (four bodies; war hammer, greatsword, axe, cleaver, longsword), 315 credits.
- Budgets: hammer 6,000 triangles, greatsword, axe and longsword 5,000 each, cleaver 4,000.
- The Paladin's censer and book and the Spellblade's empty scabbard are part of the body mesh and do not swing on
  their own. The hammer's glow, the Death Knight's frost mist and the Spellblade's spell circle are not modelled.
- Two more changes to the shared animation code, only for 3D rigs: a two-handed grip is now tested in three
  dimensions, and both arms swing a two-handed weapon (the Paladin's hammer goes overhead and down).
- `ARemadeHeroFightsAndFalls` now covers these four too.

**Batch 3c: built and approved by you (2026-12-23).** With it, all twelve heroes are 3D.
- Five Meshy models (three bodies; the Shaman's and Warlock's staves), 175 credits.
- Budgets: staves 6,000 triangles each.
- The Shaman's lightning and fire, the Warlock's green flame and the Monk's wisps are not modelled. The Shaman's
  back totem and tooth necklaces, the Warlock's crystals and scrolls and the Monk's beads and sash are part of the
  body mesh and do not swing on their own.
- At the end of the Shaman's swing his staff turns head-down toward the camera for a moment, where its flat head is
  seen edge-on. The shared swing does the same to any upright staff.
- No shared animation code changed. `rig.py` gained a few options, none of which changes the earlier heroes.
- `ARemadeHeroFightsAndFalls` now covers all eleven besides the Warrior, who has his own test.

**Rogue fix, asked for with the 3c approval (2026-12-23).** Her right elbow sat so far back that the shared swing
turned that arm the wrong way, so the knife hand stayed behind on a stab. The elbow is a little further forward now;
the stab reaches as far as the Warrior's.

**Monk fix, asked for after that (2026-12-23).** His right fist had the same fault. Its elbow now sits a little
lower and further forward, and because the fist is folded so tight, `Poser.cs` opens that elbow further on his jab.
Both punches now leave his chest; they stay shorter than the open palm's reach. The rule applies to the Monk alone.

### Phase 4: Common enemies
- 10 normal mobs and 9 boss minions.
- Holds most of the odd bodies, which need their own skeletons: spider, rats, bats, hound, ooze, whelp, shardling.
- **Gate:** sheets, then a normal fight with them.

### Phase 5: Elites
- Abomination, Ashen Knight, Briar Beast, Cave Troll, Dragonkin, Gargoyle, Hollow Knight, Lich, Ravager, Reaver, Void Horror.

### Phase 6: Bosses
- Behemoth, Blood Sovereign, Cinder Knight, Dragonlord, Harbinger, Lich King, Plague Lord, Valkyrie, Void Empress.
- A larger detail budget, plus wings, floating cloth and their signature moves.

### Phase 7: Townsfolk, pets and totems
- The 8 NPCs; pets re-made from the new enemy models; the 10 totems restyled to match if you want.

### Phase 8: Clean-up and release
- Portraits re-rendered from the new models, frame rate and download size checked, the old relief pipeline
  removed, then published to the launcher.

## Not included

Your art folder has 12 "Lords" paintings that the web game does not use, so they have no models. Say if you
want them added.

## Sources for the tool limits (checked 2026-12-23)

- [TRELLIS.2](https://github.com/microsoft/TRELLIS.2)
- [Hunyuan3D-2 licence](https://github.com/Tencent-Hunyuan/Hunyuan3D-2/blob/main/LICENSE)
- [Step1X-3D](https://github.com/stepfun-ai/Step1X-3D)
- [TripoSG](https://github.com/VAST-AI-Research/TripoSG)
- [Meshy pricing](https://www.meshy.ai/pricing)
