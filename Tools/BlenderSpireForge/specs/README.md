# Rig specs: how a painting becomes a rigged model

Every character model is made from its own painting in `Games\spire\Art\Characters\`. A spec tells the forge which pixels
belong to which body part, how the parts are stacked in depth, and where the bones go. The forge then cuts the painting
into layers, paints in what is hidden behind the front layers, gives every layer real depth and a normal map, and skins
it to the skeleton. In its rest pose the model looks exactly like the painting.

One file per group (`heroes.py`, `bosses.py`, `minions.py`, `elites.py`, `mobs.py`, `npcs.py`), one `rig(...)` call per
painting. The key is the painting's key in the web game's `SP_ART` table (`hs_warrior`, `b_cinder`, ...).

## Tools

    python forge_preview.py grid KEY [KEY...]     # painting + coordinate grid   -> _work/preview/KEY_grid.jpg
    python forge_preview.py seg  KEY [KEY...]     # parts tinted + bones drawn   -> _work/preview/KEY_seg.jpg
    python forge_preview.py seg  Heroes --sheet 4 # a whole group, tiled 4 per row

`seg` prints a WARNING for every part that got no pixels and when part of the figure belongs to no part.

## Coordinates

1 unit = 1% of the canvas height. x runs 0..75 (left to right), y runs 0..100 (top to bottom), as drawn by `grid`.
Radii are in the same units. Left and right in names are the CHARACTER's own left and right, not the viewer's.

## rig(key, name, height, parts, ...)

| argument | meaning |
| --- | --- |
| `height` | metres from the ground line up to `top`. A human hero is about 1.8 |
| `top` | the y that `height` is measured to. Default: the highest painted pixel. Give the top of the head when horns, wings or a raised weapon reach higher |
| `ground` | y of the ground line. Default: the lowest painted pixel. Give it for flying or floating figures so they hover (may be more than 100) |
| `cx` | x of the spot on the ground the figure stands on (between the feet). Default: the middle of the figure |
| `main` | `'R'` or `'L'`: the weapon hand |
| `metal` | 0..1: how much of the figure is bare metal (plate armour 0.8, a few buckles 0.2, none 0) |
| `gloss` | 0..1: wet or polished look (slime 0.8, skin and cloth 0.1) |
| `glow` | colours that give off light in the painting (eyes, flames, runes, magic): any of `red orange gold green cyan blue violet magenta white` |
| `attack` | names of the parts that swing in an attack. Default: the main arm, its hand and what the hand holds; without arms, the head |
| `sockets` | where the attachment points sit, when the defaults are wrong: `{'R_equip_joint': ('Part', (x, y)), ...}` for `R_equip_joint`, `L_equip_joint`, `head_joint`, `chest_fx_joint`, `overhead_joint` |

## Parts: P(name, parent, points, z=0, r=None, seed=None, rigid=False, bones=None)

* `points`: a chain of `(x, y)` or `(x, y, r)`. Every pair of neighbouring points is one bone, from the first point (the
  joint nearest the parent) to the last (the tip). Two points make one bone, three points two bones, and so on.
* `r`: radius for points that do not give their own. The radius should be about half the width of the limb there.
* `seed`: the shapes that mark the pixels that certainly belong to the part. Default: the bone chain with its radii.
  Give a separate seed when the part is much wider than its bone (a shield, a wing, a cape, a skull): one circle
  `(x, y, r)`, one chain `[(x, y, r), ...]`, or several chains `[[...], [...]]`.
* `z`: the depth layer. 0 is the trunk; positive is nearer the viewer, negative is behind.
* `rigid=True`: the part does not bend (swords, shields, staffs).
* `parent`: the name of a part defined earlier, or `None` for a part that hangs off the root.

### How pixels are assigned

1. Pixels within 60% of a seed's radius are certain. Where seeds of different layers overlap, the higher `z` wins, and a
   part in front keeps parts behind it from claiming anything within 115% of its seed.
2. Everything else is claimed by growing the certain areas outwards. Growth is slow across the painting's dark ink
   outlines, so borders settle on the outlines. Glows, smoke and sparks join the nearest part.

So: make the seeds of parts in FRONT cover their part well, and keep seeds away from pixels of other parts on the
same layer.

### Layers (z)

Every different `z` becomes its own sheet of the model. Where a front sheet covers a sheet behind it, the hidden area
is painted in, so the front part can move without leaving a hole. Parts with the same `z` are one continuous sheet and
bend smoothly into each other.

* Give a different `z` to anything that crosses over another part in the painting and must move on its own: the weapon
  arm in front of the chest, a sword across the legs, a shield, a cape behind the body, wings, a tail behind the legs.
* Two parts that overlap each other in the painting must not share a `z`.
* Use few layers: usually 3 to 5, at most 8.

### Names

The first word of a part's name tells the game what it is: `Hips Torso Chest Neck Head Jaw Arm Hand Leg Foot Weapon
Shield Cape Robe Skirt Wing Tail Hair Fx`. Add what you need after it: `Arm_R`, `Leg_FL` (front left), `Leg_3`,
`Wing_L`, `Head_B` (the second animal of a swarm), `Fx_Flame`. Other names are allowed (`Hat`, `Lantern`, `Sack`,
`Tentacle_2`) and are treated as extras that follow their parent.

Bones are named after the part: `Tail` with five points gives `Tail_1` .. `Tail_4`. `bones=[...]` overrides the names.

### humanoid(pelvis, chest, neck, head, armR, armL, legR, legL, zR=1, zL=-1, zLegR=0, zLegL=0, bulk=1, limb=1, robe=None)

Builds `Hips, Torso, Chest, Head, Arm_R, Hand_R, Arm_L, Hand_L, Leg_R, Foot_R, Leg_L, Foot_L` for a two-legged figure;
add weapons, capes, wings and so on with `+ [P(...), ...]`.

* `pelvis`, `chest`, `neck`: `(x, y)` along the spine: hip centre, middle of the ribcage, base of the neck.
* `head`: `(x, y, r)`: centre and radius of the skull (hats, horns and long hair can be their own parts).
* `armR`, `armL`: `[shoulder, elbow, wrist]` or `[shoulder, elbow, wrist, fingertips]`. Leave an arm out if it is hidden.
* `legR`, `legL`: `[hip, knee, ankle, toe]`. For a long robe leave the legs out and give `robe=[(x, y, r), ...]`
  from the hips to the hem.
* `zR`, `zL`: the layer of each arm. `bulk` widens the trunk, `limb` widens the limbs (1 = average build).

Creatures that are not two-legged (hounds, spiders, oozes, bats, swarms) are written part by part: see `m_rats` in
`mobs.py`. A swarm has one root part per animal, each with its own `z`, front animal highest.

## What a good spec looks like in `seg`

* Each tinted area matches the body part it is named after; borders run along the painting's outlines.
* Weapons, shields and capes are whole (one colour), not shared with the arm or the body.
* Bones run through the middle of their parts, joints sit on the real joints (shoulder, elbow, wrist, hip, knee, ankle).
* No warnings.
