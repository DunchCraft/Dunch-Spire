# Spire Co-op: Migration Status

Plan: `SPIRE_UNITY_PLAN.md`. A step is ticked only after its gate has passed.

- [x] **Step 1**: PURE C# DETERMINISTIC DECKBUILDER ENGINE, DATA EXTRACTOR & BALANCE SUITE
- [x] **Step 2**: BLENDER 5.X 3D & 2.5D CHARACTER FORGE (59 CHARACTERS + TOTEMS/DEMONS)
- [x] **Step 3**: CUSTOM SKELETAL ATTACK ANIMATIONS & ELEMENTAL COMBAT VFX LIBRARY
- [x] **Step 4**: REMASTERED PBR 3D CARD TEXTURES, SHADERS & FULL CARD ILLUSTRATION FORGE
- [x] **Step 5**: 2.5D URP BATTLEGROUNDS, TACTICAL HAND HUD, VERTICAL MAP & 3D FENCE SHOP DESK
- [x] **Step 6**: SIMULTANEOUS CO-OP MULTIPLAYER (`LOBBY` + `RELAY`), DROP-IN/AWAY HANDLING, SAVE RESUME & BUILD

## Step 1 (gate passed 2026-12-22, approved)

**Gate:** 173 of 173 EditMode tests pass in Unity 6000.7.1f1 (69 s), 0 compiler errors or warnings in `Assets/`.

| Built | Where |
| --- | --- |
| Extractor: catalogs and card effects from `spire.js` | `Tools/ExtractSpireData/extract_spire.mjs` |
| Recorder: plays the original rules and writes the parity fixtures | `Tools/ExtractSpireData/golden.mjs` |
| Catalogs: 950 cards (1,025 faces), 11 classes, 55 relics, 7 potions, 62 enemies, 8 events | `Assets/_Spire/Data/` |
| Rules engine, no Unity references | `Assets/_Spire/Engine/` |
| Tests | `Assets/_Spire/Tests/EditMode/` |

**Parity:** 103 recorded scenarios (102,890 commands) give the same full state after every command as `spire.js` (sha256 d23dc49c...). They play every card face plain and upgraded, every relic, potion and enemy.

**Oddities of the web game, kept as they are until decided otherwise:**
1. Stormkeeper and Primordial Wave (Shaman) promise Echo on the next Lightning or Fire/Frost Spell. All 22 Shaman Spells of those kinds cost Maelstrom, and Echo skips cards with a resource cost, so it never happens.
2. Spellthread (Spellblade) pays out on the card after the Spell-Attack-Spell triple, not on the third card. A turn that ends on the third card gets nothing.
3. The Tiger Stance card says +3 Attack damage; the stance gives +2.
4. Interrupting a breath gives the enemy 1 Vulnerable that runs out in the same enemy phase, before anyone can use it.
5. The Death Knight card frame has six rune holes in three pairs, but the web game draws five pips at the other frames' positions, so they miss the holes. The Unity cards use the six holes.

**Commands**
- Extract again: `node Tools/ExtractSpireData/extract_spire.mjs`
- Record again (17 s): `node Tools/ExtractSpireData/golden.mjs`
- Tests: `Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode -testResults <xml>`. Unity exits with 0 even when tests fail: read the xml.

## Step 2 (gate passed 2026-12-22, approved)

**Gate:** `character-catalog.json` holds 59 paintings, 10 totems and 7 pets with 0 missing keys, files or sockets. 176 of 176 EditMode tests pass, 0 compiler errors or warnings in `Assets/`. Contact sheet inspected row by row: `Tools/BlenderSpireForge/renders/roster_contact_sheet.png`.

| Built | Where |
| --- | --- |
| Forge (see its README for commands) | `Tools/BlenderSpireForge/` |
| Models, textures, catalog (FBX plus Albedo, Normal, MaskMap, Emission) | `Assets/_Spire/Art/Characters/` |
| Import settings | `Assets/_Spire/Editor/CharacterImportRules.cs` |
| Catalog and import tests | `Assets/_Spire/Tests/EditMode/CharacterCatalogTests.cs` |

**Decisions**
- Art source: the original Spire paintings only (see `CLAUDE.md`). Painted characters are relief rigs, seen from the front or three-quarter, not from behind.
- Script names differ from the plan: `forge.py`, `forge_totems_all.py`, `forge_catalog.py`.
- Totems have no paintings and are modelled from scratch.
- Pets use the paintings `spire.js` gives them, so the Void Hound is the Reaver painting. Blight and Venomfang Imp are recoloured (the web game draws all three imps alike).

**Not covered yet:** no Unity materials or prefabs, so the look under URP is unchecked (the contact sheet is a Blender render). No animation clips (Step 3).

**For Steps 3 and 5:** the Mixamo clips and purchased packs the plan names are off limits under the art decision. Step 3 clips will be keyed by hand.

## Step 3 (gate passed 2026-12-22, approved)

**Gate:** 184 of 184 EditMode and 4 of 4 PlayMode tests pass, 0 compiler errors or warnings in `Assets/`. 0 curves point at a missing bone, 0 actions sit in the rest pose, every hit frame falls inside its clip. The PlayMode run performs all 21 verbs on all 12 heroes, and all 13 move kinds plus charge release, interrupt, enrage, stun, hit, death and revive on all 39 enemy rigs. Picture: `Builds/Screenshots/spire_anim_showcase.png`.

| Built | Where |
| --- | --- |
| Motion recipes and the baker (1,215 clips for 76 characters) | `Assets/_Spire/Editor/Animation/` |
| Character prefabs, materials, definitions, library | `Assets/_Spire/Editor/SpireAnimatorBuilder.cs`, `Assets/_Spire/Art/` |
| Effects for the 15 elements plus shared ones (87 prefabs) | `Assets/_Spire/Editor/Vfx/`, `Assets/_Spire/Shaders/`, `Assets/_Spire/Art/VFX/` |
| Playback, choreography, hit-stop, camera shake | `Assets/_Spire/View/` (`SpireActor`, `CombatChoreographer`, `CameraShake`) |
| Showcase scene | `Assets/_Spire/Scenes/AnimationShowcase.unity` |
| Tests | `Tests/EditMode/AnimationLibraryTests.cs`, `Tests/PlayMode/` |

**Different from the plan**
- Clips are generated in Unity from each rig's painted rest pose. There is no `forge_animations.py`, and no Mixamo (art decision).
- One hand-written URP shader instead of ShaderGraph.
- Clips play through Playables; there are no AnimatorControllers or Humanoid avatars.
- Pets are mirrored so that they face the enemies.

**Limits**
- The rigs are flat paintings, so limbs turn only so far. Much of the force comes from lunges, leaps, spins and effects. A spin shows the figure edge-on for a frame or two.
- Motion was judged from still frames. Nobody has watched it in real time yet, and the showcase keys have not been tried by hand.
- No test checks hit-stop or camera shake.
- The data gives enemies no element; the choice per enemy is in `AnimationShowcase.EnemyElement` and Step 5 will need it.
- The choreographer is not yet driven by the rules engine (Step 5).

**Commands**
- Rebuild, in this order: `-executeMethod Spire.EditorTools.SpireAnimatorBuilder.BuildAll`, `...SpireVfxBuilder.BuildAll`, `...SpireShowcaseBuilder.Build` (also under the `Spire` menu).
- PlayMode tests: `-runTests -testPlatform PlayMode` without `-nographics`, so the picture can render.
- Showcase: open the scene and press Play. It runs by itself; arrows pick hero and enemy, Space verb, E enemy move, S stance, K fall or rise, T stun, I interrupt, N enrage, P group picture, A auto.
- Single frames: `python Tools/PoseSheet/pose_sheet.py OUT.jpg 4 "hs_monk Idle_crane 0"` with the editor closed.

## Step 4 (gate passed 2026-12-22, approved)

**Gate:** 191 of 191 EditMode and 8 of 8 PlayMode tests pass, 0 compiler errors or warnings in `Assets/`. All 950 cards plus 75 Shadow faces (1,025) have a 768x576 picture in their class atlas; all 13 frames have their parts with four maps. Every face was laid out plain and upgraded, with and without raised damage numbers (4,100 states): no name, rules text or subtype overflows. The smallest rules text is 7.6 px on a 213 px tall card (`sb_weave`). Picture: `Builds/Screenshots/spire_cards_gallery.png`.

| Built | Where |
| --- | --- |
| Picture baker: 1,022 web paintings upscaled, 3 status cards composed | `Tools/CardTextureForge/forge_card_illustrations.py` |
| Frame remaster: 88 pieces, each with Albedo, Normal, MaskMap, Emission | `Tools/CardTextureForge/remaster_card_frames.py`, `Assets/_Spire/Art/Cards/Textures/` |
| Import rules, materials, fonts, atlases, library, gallery scene builder | `Assets/_Spire/Editor/Cards/` |
| Card view, rules text, library | `Assets/_Spire/View/Cards/`, `Assets/_Spire/Shaders/SpireCard.shader` |
| Gallery scene | `Assets/_Spire/Scenes/CardGallery.unity` |
| Tests | `Tests/EditMode/CardArtTests.cs`, `Tests/PlayMode/CardGalleryTests.cs` |

**Different from the plan**
- Card pictures are the web game's own paintings, which did not exist when its "placeholder" note was written. There is no Blender vignette renderer. Only Dazed, Frozen Solid and Madness had none.
- The art window is 1.13:1, so each 768x576 file has soft side margins that the card crops.
- One hand-written URP shader instead of `CardPbrFoil.shadergraph`.
- Fonts are Cinzel and Alegreya from Google Fonts (download approved). Their OFL licence files are in `Assets/_Spire/Art/Cards/Fonts/` and have to ship with the build (Step 6).
- Twelve subtype plates had no painting: blank plate, coloured veins, name drawn by the card.
- The plain (neutral) frame is the web game's blank template turned slate, cracked, chained, with a hole cut for the cost pearl.

**Limits**
- The paintings are 256x226, so they are soft when a card is shown large. Bigger originals, if they exist, go in with `--ai-override`.
- Tilting, hovering and clicking have not been tried with a mouse. The turn-over is tested from code.
- Live damage numbers and price rings show what the card is told; Step 5 feeds them from the fight.

**Fixed during Step 5:** the Holy and Shadow Priest frames were swapped. The two template files are filed under each other's names and the web game swaps them back; the frame remaster now does the same.

**Commands**
- Pictures: `python Tools/CardTextureForge/forge_card_illustrations.py [--ai-override DIR] [--only id,id] [--force]`
- Frames: `python Tools/CardTextureForge/remaster_card_frames.py`
- Then `-executeMethod Spire.EditorTools.Cards.SpireCardBuilder.BuildAll` (menu `Spire/Build Card Assets`), and `...SpireCardGalleryBuilder.Build` for the scene. A fresh checkout needs TMP Essential Resources imported first.
- Gallery: open the scene and press Play. Move over a card to tilt it, click a Priest card to turn it over, arrows browse all cards, U upgraded, Home the sample page.

## Step 5 (gate passed 2026-12-22, approved)

**Gate:** 191 of 191 EditMode and 12 of 12 PlayMode tests pass, 0 compiler errors or warnings in `Assets/`. A party of three plays from hero select to the end of an NPC event at 1920x1080 and at 1280x720: map vote, fight (Attack, Spell, Buff, Scry, Stance, Priest flip, Potion, take back a turn), spoils, shop (buy a card, relic and potion, remove a card), campfire, event. Every press is aimed at a point on screen and fails if something else is in front of it. One test clicks into a run with a simulated mouse, through the input module. Another covers an elite, a treasure, Campfire Ember, the debt tags, the card-size slider, the music switch, the boss icon on the map, a boss with its curses (also with ten heroes) and New run. Hands, rooms and enemy health are set by the test so the walk is the same every time. Pictures, inspected: `Builds/Screenshots/spire_combat_1920.png`, `spire_shop_1920.png`, `spire_map_1920.png` (and `_1280`); the other screens go to `Logs/flow/`.

| Built | Where |
| --- | --- |
| Art and sound import: arenas, map, icons, shop desk, music; synthesized effects | `Tools/SpireArtImport/`, `Tools/SfxForge/` |
| Stage: 30 arenas, pedestals, units, demons and totems, camp fire, guests | `Assets/_Spire/View/Stage/`, `Assets/_Spire/Shaders/SpireArena.shader` |
| Screens: lobby, fight, map, shop desk, spoils/treasure/camp/event/end, top bar, card grid | `Assets/_Spire/UI/` |
| Audio | `Assets/_Spire/View/SpireAudioController.cs` |
| Scene builder and game scene | `Assets/_Spire/Editor/SpireGameBuilder.cs`, `Assets/_Spire/Scenes/Game.unity` |
| Gate tests | `Assets/_Spire/Tests/PlayMode/GameFlowTests.cs` |

**To play:** open `Assets/_Spire/Scenes/Game.unity` and press Play. All heroes are played from the one screen.

**Project setting changed:** the builder set MSAA from 1 to 4 (and HDR on) in `Assets/Settings/PC_RPAsset.asset`.

**Different from the plan**
- The arenas are the web paintings laid over a floor and a back wall with 3D pedestals, not modelled dioramas.
- The Fence and the other NPCs are the painted relief rigs of Step 2 (art decision).
- The interface is uGUI built from code.
- Sound effects are synthesized; the web game only has beeps.
- Post-processing is off in the shop, so the table drawn over the picture matches it exactly.

**Limits**
- Nobody has played it by hand yet. Dragging is tested by handing events to the interface, not with a moving mouse.
- Music and effects have not been listened to. The tests only check which track and effect are asked for.
- Animation and timing were judged from still frames.
- With ten heroes the left side is crowded: figures overlap, and damage warnings cover parts of the back row.
- The hero-to-hero passing at one screen stands in for multiplayer until Step 6.

**Commands**
- Art: `python Tools/SpireArtImport/import_art.py`. Effects: `python Tools/SfxForge/forge_sfx.py`.
- Scene: `-executeMethod Spire.EditorTools.SpireGameBuilder.BuildAll` (menu `Spire/Build Game Scene`).
- Gate: `-runTests -testPlatform PlayMode -testFilter Spire.Tests.GameFlowTests`, without `-nographics`.

## Step 6 (gate passed 2026-12-22, waiting for approval)

**Gate:** 202 of 202 EditMode and 17 of 17 PlayMode tests pass, 0 compiler errors or warnings in `Assets/`. `Builds/Windows/SpireCoop.exe` builds with 0 errors and 1 warning: Unity Services says the project is not linked, because the headless editor is not signed in. The project ID is in the player and online rooms work.

**The plan's chaos test** (`NetworkTests.cs`, two seeds, in-memory line with delays): four players act at once; one stops and is removed, then comes back; a fifth joins during a fight and enters at the next room; the host is cut off in a boss fight and another player takes over; three Acts to Victory, then New Run. The sandbox heals the party and weakens enemies so a bot can finish: it tests the networking, not the balance. The take-back-turn race is a separate test, in both orders.

**The built game, driven from the command line**
- Solo run: plays and quits without exceptions.
- Two copies on one PC, over a local socket and through Unity Lobby + Relay: same state fingerprint at every compared change, no resyncs.
- Online, host closes the game: the guest is host about 2 s later and plays on.
- Online, host process killed: the guest takes over about 130 s later (Unity's default wait). Measured before the waiting message was last reworded.

| Built | Where |
| --- | --- |
| Session, transports (in-memory, local socket, Unity Relay), save file, test bot | `Assets/_Spire/Net/` |
| Exact state text and fingerprint; sandbox commands | `Assets/_Spire/Engine/SpireJson.cs`, `SpireDev.cs` |
| Room lobby with 3D hero showcase, settings, players list, F3 sandbox, notices | `Assets/_Spire/UI/` |
| Game scene (the former `Game.unity`, renamed) | `Assets/_Spire/Scenes/SpireLaunch.unity` |
| Windows build (menu `Spire/Build Windows Player`) | `Assets/_Spire/Editor/SpireBuild.cs`, `Assets/_Spire/link.xml` |
| Tests | `Tests/EditMode/NetworkTests.cs`, `Tests/PlayMode/CoopPlayTests.cs` |

**Pictures:** `Builds/Screenshots/spire_lobby_1920.png`, `spire_lobby_room_1920.png`, `spire_lobby_coop_1920.png`, `spire_combat_coop_1920.png`, `spire_players_1920.png`; `Logs/flow/spire_settings_1920.png`, `spire_sandbox_1920.png`, `spire_late_join_1920.png`, `spire_host_lost_1920.png`.

**To play:** see the release section below. (The game was renamed Dunch Spire and its program `DunchSpire.exe` after this gate.)

**Changed in the project**
- Package added (download approved): `com.unity.services.multiplayer` 2.6.0 and its dependencies.
- The build script turns on Run In Background and a resizable window, and leaves the unused AI Inference package's shaders out of the player.

**Different from the plan**
- The online transport is `UgsRelayTransport`.
- The host sends commands, not state deltas; a guest whose fingerprint differs gets the whole state.
- As in the web game, any player may remove another. The sandbox is for the host.

**Limits**
- Online was tested with two copies on one PC, not two computers or networks. More than two players have only played in tests.
- After a host crash the room waits about two minutes. Lowering "Disconnect Host Migration Time" (default 120 s) in the Unity Dashboard's Lobby configuration should shorten it; not tried.
- If a guest's own connection drops while the host is fine, nothing reconnects them: they leave and join with the code again. Not tested.
- The Web build the plan mentions has not been built or tested.
- Nobody has played it by hand yet, and the sound has not been listened to.

**Commands**
- Build: `Unity.exe -batchmode -projectPath . -buildTarget Win64 -executeMethod Spire.EditorTools.SpireBuild.Windows`
- Unattended run: `DunchSpire.exe -spireAuto solo|host|join -spireOut <folder> [-spireLocal] [-spireSeconds n] [-spireProfile name]`. It saves into that folder, not over your own run.

## Release on GitHub and Nwah Launcher (2026-12-23)

- Source: https://github.com/DunchCraft/Dunch-Spire (public). Release 1.0.0 carries `DunchSpire-Windows.zip` (979 MB).
  Release 1.0.1 (992 MB) makes all twelve heroes the new 3D models (`SPIRE_CHARACTER_ROADMAP.md`); enemies,
  totems and demons are unchanged.
- Listed in Nwah Launcher as `dunch-spire` (`games-manifest.json` in DunchCraft/Nwah-Launcher). It follows the newest release.
- **To publish an update:** close the Unity editor and run `.\Tools\publish.ps1 -Notes "What changed."` (details in `README.md`).
- Co-op rooms admit only the same version; the lobby shows it top left. The save folder is now `%USERPROFILE%\AppData\LocalLow\DunchCraft\Dunch Spire`.
- The Unity organisation id is left out of the repository (git filter) and of the released game (`publish.ps1`).

**Checked:** 203 EditMode and 17 PlayMode tests pass. The release zip, unzipped into an empty folder, ran solo, as two local copies and in an online room with identical state. The launcher's own update check finds 1.0.0 and reports an update to an older install. It was then installed through the Nwah Launcher app and launched from it (window up, no errors in the log). A real update from one release to the next has not happened yet.

**Checked before 1.0.1:** 203 EditMode and 29 PlayMode tests pass. The built game ran as a host and a guest in a
local room with identical state, no resyncs and no errors, and the new Warrior and Priest models on screen. It was not
run in an online room, and the other ten heroes were seen in the editor only.

**First update through the launcher (2026-12-23):** Nwah Launcher offered 1.0.1 over the installed 1.0.0, downloaded
and installed it. All 242 files match the release zip, and the installed copy played solo with no errors.

**Character remake, batch 4a (2026-12-23):** the Skeleton Warrior, Goblin Raider, Crypt Ghoul and Sporeling are 3D
models in the project, approved. Not committed or released. 203 EditMode and 30 PlayMode tests pass in the
editor; no build was made or run.

**Character remake, batch 4b (2026-12-23):** the Blood Thrall, Plague Poxling, Magma Cragling, Frost Thrall, Ember
Thrall and Fallen Einherjar are 3D models in the project, approved. Not committed or released. 203
EditMode and 32 PlayMode tests pass in the editor; no build was made or run.

**Character remake, batch 4c, part 1 (2026-12-23):** the Fel Imp and the three imp pets are 3D models in the
project, approved. Not committed or released. 203 EditMode and 34 PlayMode tests pass in the editor; no build was made or run.

**Character remake, batch 4c, part 2 (2026-12-23):** the Lantern Wraith is a 3D model in the project,
approved. This also fixed a Unity import fault that gave some skirt bones a wrong rest position (the Wraith's
robe, and slightly the Frost and Ember Thralls'). Not
committed or released. 203 EditMode and 35 PlayMode tests pass in the editor; no build was made or run.

**Character remake, batch 4c, part 3 (2026-12-23):** the Obsidian Whelp and Void Shardling are 3D models in the
project, approved (`Logs/review/bm_whelp.png`, `bm_shard.png`), which completes batch 4c. `rig.py` gained skeletons for a level
winged body and a floating legless one; `Poser.cs` / `Baker.cs` can now beat a modelled flyer's wings up and down.
Not committed or released. 203 EditMode and 36 PlayMode tests pass in the editor; no build was made or run.

**Character remake, batch 4d (2026-12-23):** the Crypt Spider, Shadow Hound, Plague Rat Swarm, Cave Bat Swarm and Toxic
Ooze are 3D models in the project, approved (`Logs/review/m_*.png`, `batch4d_fights.png`). This completes
Phase 4. `rig.py` gained skeletons for creatures that are no biped, and swarms built from one model. Not
committed or released. 203 EditMode and 38 PlayMode tests pass in the editor; no build was made or run.

**Release 1.0.2 (2026-12-23):** publishes Phase 4: the common enemies and the three imp pets as 3D models
(`DunchSpire-Windows.zip`, 1,003 MB). Checked before publishing: 203 EditMode and 38 PlayMode tests pass, and the
release zip, unzipped into an empty folder, ran as a host and a guest in a local room with 99 identical states, no
resyncs and no errors. It was not run in an online room, and only some of the new enemies came up in that run.
