# SPIRE CO-OP — MASTER UNITY 6.7 LTS, BLENDER 5.X 3D/2.5D CHARACTER & PBR CARD REMASTER ORCHESTRATOR

## ORCHESTRATOR EXECUTION PROTOCOL (READ & OBEY STRICTLY)
You are executing a **6-Step Migration & Visual Remaster** of *Spire Co-op* from `G:\My Drive\Dunch Website\Games\spire\spire.js` into a native **Unity 6.7 LTS (`6000.7.1f1`) Universal Render Pipeline (URP)** project, featuring remastered PBR 3D cards, 3D/2.5D rigged models for all 59 characters + summons, and custom attack animations for every card archetype and enemy move.

1. **Step 0 (Bootstrap on First Turn Only):**
   - Verify the current working directory is our Unity 6.7 LTS project root (check `ProjectSettings/ProjectVersion.txt`; if not initialized or at a different path, ask me before writing files).
   - If this specification is not already saved at `<UnityProject>/SPIRE_UNITY_PLAN.md`, write it verbatim to `SPIRE_UNITY_PLAN.md` so context compaction or resumed sessions never lose detail.
   - Write `<UnityProject>/CLAUDE.md` containing the **Global Invariants** below, and create `<UnityProject>/SPIRE_UNITY_STATUS.md` tracking Steps `1` through `6` (`[ ]` / `[x]`).
   - Verify you can locate: (a) `blender` (Blender 5.x CLI), (b) Unity 6.7 LTS Editor CLI, (c) `G:\My Drive\Dunch Website\Games\spire\` (`spire.js`, `Art\`, `Audio\`), and (d) `G:\My Drive\Dunch Website\Assets for Claude\`. Immediately proceed into **Step 1** once verified (ask first only if a path is missing).

2. **Strictly One Step at a Time + Mandatory Human Approval Gate:**
   - **NEVER execute more than ONE numbered step (`Step 1` .. `Step 6`) per turn!**
   - Before starting Step `N`, re-read Step `N` directly from `SPIRE_UNITY_PLAN.md` on disk.
   - Use subagents (`Task` tool) for heavy `spire.js` parsing, Blender batch jobs, card texture generation, and Unity CLI compile/test runs so verbose logs stay out of the main chat context.
   - Run every automated verification check required by Step `N` until `0` errors remain, update `SPIRE_UNITY_STATUS.md`, and **STOP COMPLETELY**.
   - End your turn by reporting: (a) assets/scripts built, (b) exact test/build results, (c) rendered preview/screenshot paths to inspect, and ask: **"Step N complete and verified. Reply `next` to begin Step N+1 (or tell me any adjustments first)."** Do NOT start Step `N+1` until I reply!

---

## GLOBAL INVARIANTS (WRITE INTO `CLAUDE.md`)
1. **Read-Only Source & Asset Vaults:**
   - `G:\My Drive\Dunch Website\Games\spire\` (`spire.js`, `Art\`, `Audio\`) and `G:\My Drive\Dunch Website\Assets for Claude\` are **100% READ-ONLY**. Never modify, move, or overwrite files in Google Drive's web game or raw purchased Unity Asset Store folders.
2. **Compile-Time Rules Engine Purity:**
   - `Spire.Engine.asmdef` MUST set `"noEngineReferences": true`. Zero `UnityEngine`, zero `MonoBehaviour`, zero `UnityEngine.Random`, and zero unsorted dictionary iteration. All shuffling, crits, Scry, Priest Insanity card-flip rolls, enemy intents, and map generation MUST use a deterministic seeded PRNG (`SpireRng`) so multiplayer replays and tests are 100% reproducible.
3. ** Exact 11-Class / ~1,050-Card / Co-op Gameplay Parity:**
   - Preserve every rule from `spire.js`: all 11 classes (`warrior`, `mage` [Wizard], `rogue`, `shaman`, `cleric` [Priest/Shadow Priest], `barbarian`, `warlock`, `monk`, `dk` [Death Knight], `spellblade`, `paladin`), every card's base & upgraded (`v` / `v2` / `cu` / `du`) stats, class passives (`SP_PW`), secondary resources (`SP_RES`, including DK's 3 rune types `rf`/`rd`/`rb` up to 2–3 each and Priest's `faith`/`insanity` + `Voidform`), Stances (`SP_STANCE` + `mk_celestial` dual-stance), Shaman Totems (`SP_TOTEM`), Warlock Demons (`SP_PET`), Spellblade Cantrips (`sb_c1..5`) & Spellweave, Monk 3rd-card Combo Strike & `Flow`, Echo rules, 55 shared/class Relics (`SP_REL`), 7 Potions (`SP_POT`), 8 NPC Events (`SP_EVENTS` + room-ticking Loan Shark debts & Moneylender investments), 15-card Fence Shop Desk, and `1..9+` co-op party scaling (`SP_SCALE`).

---

## STEP 1 OF 6 — PURE C# DETERMINISTIC DECKBUILDER ENGINE, DATA EXTRACTOR & BALANCE SUITE
Extract and port the complete game logic and card/enemy/relic database from `Games\spire\spire.js` into `Spire.Engine` (`"noEngineReferences": true`) and `Spire.Data`:

1. **Automated `spire.js` Data Extractor (`Tools/ExtractSpireData/extract_spire.mjs`):**
   - Parse `spire.js` cleanly in Node to emit strongly-typed JSON/C# catalogs under `Assets/_Spire/Data/Generated/` for **100% of `SP_CARDS`** (including every Priest `$s` Shadow face, `rc` resource costs, `echo`, `ret`, `inn`, `x`/`xu` exhaust, `tok`/`eth`, `flow`), `SP_CLS`, `SP_RES`, `SP_STANCE`, `SP_TOTEM`, `SP_PET`, `SP_REL`, `SP_POT`, `SP_EN` (`basic`, `big`, `elite`, `boss`, `bm_*` boss minions, patterns, and special mechanics `enrage`, `dil`, `leech`, `tax`, `pierce`, `wu`, `regen`, `charge`, `junk`, `cap`, `plates`, `thorns`, `pack`, `avenge`, `heat`, `half`, `revive`), `SP_DIL`, `SP_EVENTS`, and `SP_SCALE`.
   - Also tag every card in the exported catalog with an **`AnimVerb`** (`Slash`, `HeavySlam`, `Whirlwind`, `Thrust`, `ShieldBash`, `GuardBrace`, `KnifeThrow`, `MartialJab`, `FlyingKick`, `SpinKata`, `CastProjectile`, `CastBeam`, `CastAoESky`, `CastCurse`, `CastHeal`, `RoarBuff`, `StanceShift`, `SummonTotem`, `SummonDemon`, `SacrificeDemon`, `VoidFlip`) and **`VfxElement`** (`Physical`, `Bleed`, `Blood`, `Fire`, `Frost`, `Frostfire`, `Arcane`, `Lightning`, `Earth`, `Poison`, `Shadow`, `Holy`, `Fel`, `Chi`, `Death`) derived from the card's ID, type, subtype, and effect hooks so Steps 2–4 drive custom animations and spell FX automatically!
2. **Pure C# Rules Engine (`Spire.Engine`):**
   - Port `SpireState`, `CombatState`, `HeroCombatState`, `EnemyInstance`, `SpireToolkit` (`spG`), `PlayCard` (`spPlay`), `WhyNot` (`spWhyNot`), `LiveDamagePreview` (`spDmgLive`), `ScryDone`, `UsePotion`, `EnemyPhase` (`spEnemyPhase`), `StartCombat` (`spStartCombat`), `MapGenerator` (`spNewMap` with mid-link splits around Elites and `Pathfinder's Compass` roll reveal), `RoomAction` (`spRoomAct`), `TickDeals` (`spTickDeals`), and `Advance` (`spAdvance` with simultaneous co-op turns, `unend-turn` take-back, and `away`/`wait` handling).
3. **Step 1 Gate (NUnit EditMode Tests):**
   - Reflection test proving `Spire.Engine.dll` has zero `UnityEngine` references.
   - Card catalog completeness test verifying all 11 classes, every Priest Holy+Shadow pair, all 55 relics, 7 potions, 8 NPC events, and all 40+ enemy definitions match `spire.js` counts and numbers.
   - Deterministic combat unit tests covering: Priest Insanity draw-conversion + 10-Insanity `Voidform` entry/drain/exit, Death Knight Frost/Death/Blood rune spending passives + `Runic Mastery`, Spellblade `SAS`/`ASA` `Spellthread` + `Bladesong` cap, Monk 3rd-card Combo Strike + `Flow` + `Celestial Unity`, Barbarian self-damage floor (`>= 1 HP`) + `Blood Fury`, Warlock Demon summon/tick/sacrifice, Shaman Totem pulse/recall/overcharge, Paladin `Mark of Judgment` + `Intercept`/`Ward`, Gargoyle/Behemoth `Plating`, Dragonlord `charge` interrupt, Cave Troll `wu` rage, Valkyrie `revive`, and a **500-fight automated bot simulation** across all 11 classes (`1` to `4` players) with `0` exceptions or infinite loops. **STOP for my approval.**

---

## STEP 2 OF 6 — BLENDER 5.X 3D & 2.5D CHARACTER FORGE (59 CHARACTERS + TOTEMS/DEMONS)
Build a repeatable headless Blender 5.x pipeline (`Tools/BlenderSpireForge/`) reading from `G:\My Drive\Dunch Website\Assets for Claude\` (Polysplit Heroes, NPCs, Biped Creatures, 4-tier Weapons, Headwear, Dungeon/Wildlands props) and `G:\My Drive\Dunch Website\Games\spire\Art\Characters\` (read-only) to generate rigged `.fbx` models + Unity URP PBR textures (`_Albedo`, `_Normal`, `_MaskMap` [R=Metallic, G=AO, B=Cavity, A=Smoothness], `_Emission`) for every character in `SP_ART`:

1. **Track A — Full 3D Rigged Humanoids & Bipeds (`forge_3d_characters.py`):**
   - Assemble, de-clip (BVH under-armor skin cull), apply Weighted Normals, custom class armor/cloak palettes, glowing rune/gem emissions, and weapon/offhand sockets (`R_equip_joint`, `L_equip_joint`, `head_joint`, `chest_fx_joint`) for:
     - **All 12 Hero Forms:** `Warrior` (plate + sword & tower shield), `Paladin` (gold/ivory plate + warhammer & libram/aegis), `Shaman` (wolf-pelt mail + elemental axes), `Monk` (jade/linen wraps + prayer beads/staff), `Priest` (radiant white/gold vestments + sun staff), `Shadow Priest` (floating void-wreathed amethyst vestments + shadow tendrils), `Spellblade` (arcane duelist coat + runed rapier/longsword & spellhand), `Death Knight` (ebon-rime runeplate + glowing Frostmourne-style runeblade), `Barbarian` (scarred hide/ironjaw harness + twin/great gore-axes), `Wizard` (arcane crystal robes + astral staff), `Warlock` (horned dread-robes + soul-lantern/athame), `Rogue` (hooded duskweave leather + twin venomous daggers & throwing-knife bandolier).
     - **All 8 NPCs:** `The Fence`, `Deal Broker`, `Pawnbroker` (Goblin), `Moneylender`, `Smuggler`, `Alchemist`, `Loan Shark`, `Shady Card Dealer`.
     - **All Humanoid/Biped Bosses, Elites, Minions & Mobs:** `Cinder Knight`, `Void Empress`, `Plague Lord`, `Blood Sovereign`, `Lich King`, `Valkyrie` (with articulated 3D wings!), `Harbinger`, `Ashen Knight`, `Stitched Abomination` (Ogre/Golem kitbash), `Fel Ravager`, `Blood Reaver`, `Cave Troll`, `Hollow Knight`, `Dragonkin Champion`, `Deathless Lich`, `Ember/Blood/Frost Thralls`, `Fallen Einherjar`, `Skeleton Warrior`, `Crypt Ghoul`, `Goblin Raider`, `Dreadfiend`.
2. **Track B — Bespoke 3D Constructs/Elementals + 2.5D Multi-Plane Skeletal Boss/Beast Rigs (`forge_creatures_and_25d.py`):**
   - **Full 3D Blender Rigs (`bmesh` + Subdivision/Bevel/Displace + Armatures):** Build clean rigged 3D models for all **10 Shaman Totems** (`Searing`, `Frostbind`, `Healing Stream`, `Stoneclaw`, `Storm`, `Capacitor`, `Magma`, `Grounding`, `Cloudburst`, `Fire Elemental`), `Toxic Ooze`, `Plague Poxling`, `Void Shardling`, `Magma Cragling`, `Lantern Wraith`, `Sporeling`, `Crypt Spider`, `Darkglare` (floating multi-eye void horror), and `Infernal` (blazing fel-stone golem).
   - **High-Craft 2.5D Multi-Plane Deforming Skeletal Rigs (for Complex Illustrated Beasts & Swarms):** For `Dragonlord`, `Behemoth`, `Obsidian Whelp`, `Gargoyle`, `Briar Beast`, `Void Horror`, `Shadow Hound`, `Fel/Blight/Venomfang Imp`, `Plague Rat Swarm`, and `Cave Bat Swarm`, slice/segment their `1752×2336` character paintings into multi-depth 3D mesh layers (foreground jaws/claws/wings, mid-body, rear wings/tail/swarm), bake normal + rim-occlusion + emissive maps so they react to real 3D URP arena lights and shadows, and bind them to a multi-bone Blender armature (`Root`, `Torso`, `Head_Jaw`, `Wing_L/R`, `Limb_Attack_L/R`, `Tail`) so they breathe, lunge, flap, roar, and recoil smoothly in 3D space!
3. **Step 2 Gate:** Export `Assets/_Spire/Art/Characters/character-catalog.json` (verifying all `59` `SP_ART` character keys + `10` Totems + `7` Warlock Pets resolve with `0` missing meshes/textures), render a high-res Blender contact sheet (`Tools/BlenderSpireForge/renders/roster_contact_sheet.png`), visually inspect every row, and **STOP for my approval**.

---

## STEP 3 OF 6 — CUSTOM SKELETAL ATTACK ANIMATIONS & ELEMENTAL COMBAT VFX LIBRARY
Give every Hero, Boss, Elite, Minion, Mob, Pet, and Totem custom animations for their attacks, casts, stances, and mechanics:

1. **Blender + Unity Humanoid/Generic Custom Animation Suite (`forge_animations.py`, `SpireAnimatorBuilder.cs`):**
   - Combine retargeted Mixamo humanoid clips with procedural Blender `bpy` keyframe-curve authoring (anticipation wind-up -> fast strike/release -> hit-stop frame -> follow-through) to bake a complete clip library covering **every `AnimVerb` from Step 1**:
     - **Weapon & Martial Attacks:** `Atk_Slash`, `Atk_HeavySlam` (overhead leap/cleave), `Atk_Whirlwind` (360° spin), `Atk_Thrust` (piercing lunge), `Atk_ShieldBash`, `Atk_KnifeThrow` (rapid fan/throw), `Atk_MartialJab` (multi-hit flurry), `Atk_FlyingKick` (*Rising Sun / Dragon Punch*), `Atk_SpinKata` (*Tornado / Hurricane Kata*).
     - **Spellcasting & Class Mechanics:** `Cast_Projectile` (1H/2H bolt release), `Cast_Beam` (sustained channel loop for *Mind Flay / Ray of Frost / Disintegrate*), `Cast_AoESky` (staff/arms raised for *Meteor / Blizzard / Divine Hymn / Cataclysm*), `Cast_Curse` (clawed hex gesture), `Cast_Heal` (warm upward blessing), `Act_GuardBrace`, `Act_RoarBuff`, `Act_Summon`, `Act_Sacrifice`.
     - **Class Stance & Form Postures:** Distinct idle loops + transition clips for Warrior (`Defensive` shield-wall, `Battle` ready, `Berserker` hunched dual-aggro), Monk (`Tiger` claw poise, `Crane` one-leg wing guard, `Serpent` low fluid weave), and Priest (`Light` grounded prayer -> `Voidform` hovering shadow-form levitation!).
     - **Enemy & Boss Signature Clips:** Per-move clips for single strike (`a`), AoE slam/sweep (`A`), strike-and-guard (`ab`), shield/armor brace (`b`/`bs`), **3-turn Fire-Breath Charge loop + fiery unleash + interrupt knockdown** (`C` for *Dragonlord* & *Dragonkin*), **Armor Wind-up Crouch -> Berserk Enrage Roar** (`W` for *Cave Troll* & *Behemoth*), **Boss Minion Summon Ritual** (`S`), **Curse/Debuff Wave** (`D`/`x`), `Hit_Stagger`, `Stun_Daze_Loop`, `Death_Collapse`, and **Valkyrie Golden/Spectral Resurrection** (`Revive`).
2. **Action Choreographer & Elemental VFX (`CombatChoreographer.cs`, `SpireVfxLibrary.cs`):**
   - Build Unity URP Particle + TrailRenderer + ShaderGraph impact prefabs for all 15 `VfxElement` types (weapon slash arcs, blood/bleed ruptures, shattering ice crystals, fireballs/meteors, crackling chain lightning, golden Judgment seals & falling hammers, swirling void/shadow orbs, poison gas clouds, flying 3D throwing knives, shattering stone plates, and Armor shield-block sparks) synced to animation **hit-frame events** + subtle camera trauma/hit-stop on Crits and heavy Boss blows!
3. **Step 3 Gate:** Build `AnimationShowcase.unity` and run an automated PlayMode test playing every `AnimVerb` across all 12 Hero rigs and every enemy intent across Boss/Elite/2.5D rigs (`0` missing clip bindings, `0` T-poses, hit-event fires within clip duration), capture `Builds/Screenshots/spire_anim_showcase.png`, and **STOP for my approval**.

---

## STEP 4 OF 6 — REMASTERED PBR 3D CARD TEXTURES, SHADERS & FULL CARD ILLUSTRATION FORGE
Redo all card frame textures, pearls, runes, tags, and card illustrations so cards look like tactile, high-craft dark-fantasy collectibles in 3D/UI space:

1. **PBR Embossed Card Frame & Pearl Texture Remaster (`Tools/CardTextureForge/remaster_card_frames.py`):**
   - Using `G:\My Drive\Dunch Website\Games\spire\Art\Class Card Art\` as the read-only layout blueprint (`3:4` aspect ratio, preserving exact slot coordinates for the top-left Mana Pearl, 5 right-side Resource Pips, Nameplate Banner, Art Window, Parchment Rules Box, and Bottom-Left Type / Bottom-Right Subtype Tags):
   - Generate clean `1024×1365` (2x retina) layered PBR textures (`_Albedo`, `_Normal` relief map, `_MaskMap` metallic/roughness/emboss, `_Emission`) for:
     - **All 13 Class Frames & Name Banners:** `Warrior` (crimson/iron), `Wizard` (cobalt/astral gold), `Rogue` (emerald-shadow/brass), `Shaman` (storm-teal/totem bronze), `Priest` (ivory/sun-gold), `Shadow Priest` (obsidian/void-amethyst), `Barbarian` (charred bone/gore-orange), `Warlock` (fel-jade/soul-violet), `Monk` (celestial jade/antique gold), `Death Knight` (rime-ebon/frost-cyan steel), `Spellblade` (magenta-arcane/silver), `Paladin` (royal gold/sanctified silver), and `Neutral/Curse` (cracked slate/chains).
     - **Jewel Pearls, Runes & Tags:** High-gloss refractive 3D-shaded `0–5` & `X` Mana Pearls, Empty Sockets, Glowing Class Resource Pearls (`Resolve`, `Mana Crystal`, `Combo Point`, `Maelstrom`, `Faith`, `Insanity`, `Fury`, `Soul`, `Chi`, `Arcane Charge`, `Seal`), Death Knight `Frost`, `Unholy/Death`, and `Blood` Runes (with 6+ numeric overflow badge), and chiseled metallic `Attack / Spell / Skill / Buff` + all `23` Element Subtype plaques.
2. **Action-Focused Card Illustration Pipeline for All ~1,050+ Card Faces (`Tools/CardTextureForge/forge_card_illustrations.py`):**
   - Eliminate the old tiny `120×60` flat SVG placeholders!
   - Build a headless **Blender 5.x Stylized Action-Vignette Batch Renderer** (+ post-process painterly Kuwahara/rim-ink grading in Python `Pillow`/`cv2`/`numpy`) that stages our 3D class heroes, weapons, elemental meshes, dramatic rim lighting, and motion arcs tightly framed on **the exact action being performed** (matching the dynamic close-up composition of *Iron Slash*: weapon/spell in motion at the focal point, elemental sparks & atmospheric dungeon backdrop setting the scene) to bake crisp `768×576` `.webp`/`.png` illustrations (`card_<id>` and `card_<id>_sh` for every Priest Shadow face!) packed into clean Unity SpriteAtlases.
   - Include an optional CLI provider flag (`--ai-override`) in `forge_card_illustrations.py` so individual cards or batches can also pull/hot-swap external painted `.png`/`.webp` files seamlessly without touching Unity scenes.
3. **Unity URP `Card3D` Mesh & ShaderGraph (`Card3DView.cs`, `CardPbrFoil.shadergraph`):**
   - Render cards as true tilt-reactive 3D/2.5D layered cards (subtle mouse-hover 3D parallax tilt so light glints across the normal-mapped bronze/gold borders and jewel pearls!):
     - Rarity treatments: **Common** (aged iron/bronze), **Uncommon** (sapphire-silver foil trim), **Rare** (animated burnished gold foil shimmer), **Upgraded (`+`)** (glowing emerald-gold filigree & green-gold `+` title), **Echo Copy** (ethereal cyan hologram), **Voidform Flip** (physical 180° Y-axis 3D card flip between Priest's Holy and Shadow faces, with hover side-by-side alt-face preview!), and live green/red dynamic damage numbers (`spDmgLive`) + green/orange cost-discount pearl rings!
4. **Step 4 Gate:** Run automated verification confirming **100% of `SP_CARDS` IDs (and `$s` Shadow faces)** have a valid non-empty `768×576` illustration + remastered class frame (`0` missing textures, `0` overflowing card names or rule texts via TMP auto-sizing), render `Builds/Screenshots/spire_cards_gallery.png` showing sample cards across all 12 frames/rarities/states, inspect it by eye, and **STOP for my approval**.

---

## STEP 5 OF 6 — 2.5D URP BATTLEGROUNDS, TACTICAL HAND HUD, VERTICAL MAP & 3D FENCE SHOP DESK
Build the complete playable solo & multi-hero visual experience in Unity 6.7 LTS (`Spire.View` + `Spire.UI`):

1. **30 Multi-Plane 2.5D/3D URP Battleground Dioramas (`ArenaStageController.cs`):**
   - Pair all 9 Boss Arenas, 11 Elite Arenas, and 10 General Arenas from `Games\spire\Art\Battlegrounds\` with a 3D URP perspective stage (`4x` MSAA, ACES Tonemapping, Selective HDR Bloom on pearls/spells/runes/flames, SSAO contact shadows under pedestals):
   - Place physical 3D carved stone pedestals matching `SP_LEFT_PADS` (up to 10 co-op heroes—local player always stands on the front lead pedestal!), `SP_RIGHT_PADS` (4 enemy slots), and `SP_BOSS_PAD` (large right boss/elite pedestal; enemies keep their assigned pedestal `e.pd` when others fall!), with Warlock Demons & Shaman Totems physically stationed beside their summoner!
   - Render curved 3D/SVG-style animated enemy intent arcs (`spDrawLines`, bright red when aiming at you), crisp non-overlapping overhead/foot nameplates, Armor shields, status badges with rich hover tooltips, incoming net-damage warnings (`spIncoming`), Boss HP banner + cinematic Boss Intro splash, floating crit/damage/block numbers, and drag-arrow / click-to-target card playing!
2. **Smooth Fanning 3D Card Hand & Combat HUD (`CombatHudController.cs`):**
   - Arc-fanned interactive hand at the bottom of the 16:9 stage (in-place keyed reconciliation so teammate plays never reset your hovered/dragged card!, plus user hand-size slider), glowing Energy orb + Class Resource pearl bar on the left, Draw/Discard/Exhaust piles, Priest Holy/Shadow alt-face hover peek, `Scry` top-deck order/discard modal, Elite/Boss `Choose Your Curse` (`SP_DIL`) modal, expandable Battle Log, Top Relic & Potion belt bar, and `End Turn` / **`Take Back My Turn` (`unend-turn`)** button!
3. **Vertical Parchment Path Map, Campfire, Shady NPCs & Interactive 3D Fence Shop Desk:**
   - **Vertical Scrolling 3-Act Map (`MapScreenController.cs`):** High-res framed parchment map (`Room Select Map Framed.jpg`) with all custom Map Icons (including all 9 dedicated Boss icons), dashed/crimson-ink walked paths, `Pathfinder's Compass` ambush reveal tooltips, pulsing votable nodes, live co-op teammate vote pills, and Leader `Go with votes so far` button.
   - **Interactive 3D Fence's Black-Market Desk (`ShopDeskController.cs`):** 15 physical 3D cards laid in perspective across the table (`14` slots + `1` gilded half-price slot), `3` velvet relic cushions (including the 300g class relic slot), `4` potion coasters, card-removal shears, hover close-up inspection panel, and the animated 3D *Fence* standing behind the counter!
   - **Spoils/Treasure Full-Window Overlay (with `Hide ✕` peek button), Campfire (`Rest` / `Train` + `Campfire Ember` dual-use), and 3D Animated NPC Event Encounters** (with Loan Shark & Moneylender countdown pills in the top bar).
4. **Audio Integration (`SpireAudioController.cs`):**
   - Loop `spire_fight.mp3` and `spire_boss.mp3` seamlessly using exact `SP_MUSIC_PAD = 0.5s` sample-accurate `AudioSource.PlayScheduled` / loop-point crossfades (`Off / Quiet / On`) plus crisp attack, spell, card-draw, shield-block, coin, and boss-horn SFX.
5. **Step 5 Gate:** Run PlayMode tests walking through Hero Select -> Map Vote -> Combat (playing Attack, Spell, Buff, Scry, Stance, Priest Flip, Potion) -> Spoils -> Fence Shop Desk -> Campfire -> NPC Event at `1280×720` and `1920×1080`, capture screenshots of Combat, Map, and Shop (`Builds/Screenshots/spire_combat_1920.png`, `spire_shop_1920.png`, `spire_map_1920.png`), inspect them, and **STOP for my approval**.

---

## STEP 6 OF 6 — SIMULTANEOUS CO-OP MULTIPLAYER (`LOBBY` + `RELAY`), DROP-IN/AWAY HANDLING, SAVE RESUME & BUILD
Wire `Spire.Net` in Unity 6.7 LTS so solo players and `2–9+` co-op friends can play full 3-Act runs together seamlessly:

1. **Unity 6 Multiplayer Services (`Spire.Net` — `InMemory`, `LocalLoopback` & `UgsRelaySessionTransport`):**
   - Host-authoritative deterministic transaction loop (`SpireCommand` -> `SpireState` delta/snapshot + `SpireRng` sync) over anonymous Unity Gaming Services **Sessions/Lobby + Unity Relay** (shareable room codes, zero port-forwarding, works on Windows `.exe` and Web builds).
   - **Exact `spire.js` Co-op Table Ergonomics:**
     - Simultaneous card play during the Heroes' turn! Whenever any player plays a card, drinks a potion, or toggles `End Turn` / `Take Back My Turn`, all teammates see the character's custom 3D attack animation, floating damage numbers, updated enemy intents, and party frames live without interrupting their own hand drag!
     - Mid-run joiners pick a class and automatically wait (`joins next room`) without inflating the current fight, joining on the next map step.
     - Presence tracking + `Players` roster modal (`Remove` stuck/AFK player: marks disconnected players `away` so `spAdvance` never blocks map votes, turns, or rewards waiting on someone who closed the game, while letting active players re-pick immediately; plus seamless **Host Failover** if the room leader disconnects!).
2. **Mid-Run Autosave & Resume (`SpireSaveManager.cs`) + Production Scene (`SpireLaunch.unity`):**
   - Persist solo and host co-op runs (`af_spire_run_v6.json` in `Application.persistentDataPath`) after every room and turn so runs survive restarts and can be resumed from the lobby.
   - Build `Assets/_Spire/Scenes/SpireLaunch.unity` with Solo / Host Co-op / Join Code lobby, 11-Class 3D Hero Showcase selector (previewing each hero's 3D model, passive, starting deck, and resource!), Settings (Card Hand Zoom slider `0.6x–1.5x`, Music `Off/Quiet/On`, SFX volume, 3D vs. 2.5D camera motion toggle), and `F3` Dev Sandbox (spawn any Boss/Elite, grant any Card/Relic/Potion, jump to Shop/Event/Act).
3. **Step 6 Final Gate:**
   - Pass all EditMode + PlayMode suites, including a **4-player simultaneous co-op chaos test** (concurrent card plays, `unend-turn` race check, mid-fight AFK player kick/advance, mid-run 5th-player join at next room, and Host Failover mid-boss-fight) and full 3-Act Victory -> New Run loop.
   - Compile a clean Windows x64 standalone build (`Builds/Windows/SpireCoop.exe`) with `0` compile errors or warnings, update `SPIRE_UNITY_STATUS.md`, and report completion!