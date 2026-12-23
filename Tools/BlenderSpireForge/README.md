# Blender Spire Forge

Turns the 59 original paintings into rigged, lit 3D characters, and models the 10 totems from scratch.

## Rebuild

Needs Blender 5.3 (`BLENDER` overrides the path) and Python with numpy and Pillow.

```
python forge.py all              # 59 paintings: textures, geometry, FBX (about 3 minutes)
python forge_totems_all.py       # 10 totems
python forge_catalog.py          # pet recolours and character-catalog.json, with a missing-file check
python forge_contact_sheet.py all   # renders/roster_contact_sheet.png, from the exported files
```

Run them from this folder. Output goes to `Assets/_Spire/Art/Characters/`.

## What a painted character is

The painting is cut into parts (head, arms, weapon, cape and so on) by the hand-written rigs in `specs/`.
Each part is a separate, slightly rounded layer of mesh, filled in where another part covers it, and weighted
to its bones. They are relief figures made to be seen from the front or a three-quarter angle, not from behind.

- Sub-mesh `Body`: cut-out, lit. Sub-mesh `Fx`: soft glows and wisps, unlit, from the emission map.
- Mask map: R metallic, G occlusion, B cavity, A smoothness.
- Sockets: `R_equip_joint`, `L_equip_joint`, `head_joint`, `chest_fx_joint` (totems: `fx_joint`, `overhead_joint`).
- In Unity the painted side faces -Z (toward the default camera), unmirrored, with the feet at the origin.
- `height` is ground to top of head; horns, weapons and wings reach higher, and flyers hover above the origin.
- Pets share a painting's mesh; the catalog's `scale` sizes them.

## Changing a rig

Edit `specs/<group>.py` (see `specs/README.md`), then check the cutting before building:

```
python forge_preview.py seg hs_warrior
python forge.py hs_warrior
python forge_contact_sheet.py hs_warrior --pose
```
