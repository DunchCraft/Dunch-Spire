"""Put a generated model on the game's skeleton, in its painting's combat stance, holding its gear.

  blender -b --factory-startup -P rig.py -- KEY WORKDIR OUTDIR

WORKDIR/slim holds the trimmed body and gear from slim.py. Writes OUTDIR/KEY.fbx and its textures, plus check renders
in WORKDIR/rig. Bone names are the painted rigs' names, so the game's baked animations drive this skeleton unchanged.

The model arrives in an A-pose facing -Y (its own left is +X). It is weighted there, posed into the stance, the stance
becomes the rest pose (every clip is a change from rest), and the whole thing is turned to face +X, which is how the
animation recipes expect a hero to stand. SpireAnimatorBuilder turns the "Facing" bone to the 3/4 view afterwards."""
import math
import random
import shutil
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / 'BlenderSpireForge'))
from spire_forge import export   # noqa: E402

# Joint positions in the A-pose, metres. Left side (+X) given; the right mirrors it.
SPECS = {
    'hs_warrior': {
        'body': 'Warrior3D',
        'joints': {'pelvis': (0.0, 0.0, 1.02), 'waist': (0.0, 0.0, 1.16), 'chest': (0.0, 0.0, 1.32),
                   'neck': (0.0, 0.01, 1.63), 'head_top': (0.0, -0.02, 1.89),
                   'shoulder': (0.30, 0.02, 1.47), 'elbow': (0.43, -0.04, 1.24), 'wrist': (0.55, -0.09, 1.01),
                   'fingers': (0.60, -0.12, 0.84),
                   'hip': (0.13, 0.0, 0.99), 'knee': (0.23, -0.05, 0.56), 'ankle': (0.28, 0.0, 0.16),
                   'toe': (0.31, -0.20, 0.04)},
        # The scabbarded sword the generator put on the left hip: a line from pommel to tip, then the crossguard's box.
        'cut_line': [(0.238, -0.185, 1.33), (0.262, -0.125, 1.16), (0.292, -0.070, 1.02), (0.320, -0.030, 0.90),
                     (0.348, 0.025, 0.75), (0.385, 0.080, 0.60), (0.420, 0.125, 0.45), (0.450, 0.180, 0.30),
                     (0.480, 0.215, 0.20)],
        'cut_radius': 0.066,
        'cut_box': ((0.248, -0.235, 0.955), (0.40, -0.005, 1.10)),
        # Combat stance from the painting, in the same frame (-Y is forward).
        'stance': {'sink': 0.06, 'lean': 7.0,
                   'foot_L': (0.05, -0.24, 0.0), 'foot_R': (-0.04, 0.20, 0.0), 'turn_L': -6.0, 'turn_R': -28.0,
                   'arm_R': {'upper': (-0.42, 0.06, -0.90), 'fore': (-0.12, -0.80, -0.58)},
                   'arm_L': {'upper': (0.46, -0.10, -0.88), 'fore': (-0.05, -0.98, -0.18)}},
        'sword': {'file': 'Sword', 'grip': 0.845, 'blade': (0.66, -0.56, -0.50)},
        'shield': {'file': 'Shield', 'normal': (0.52, -0.85, 0.0), 'out': 0.11, 'raise': 0.03},
    },
    'hs_mage': {
        'body': 'Wizard3D',
        'joints': {'pelvis': (0.0, 0.0, 1.00), 'waist': (0.0, 0.0, 1.14), 'chest': (0.0, 0.0, 1.29),
                   'neck': (0.0, 0.01, 1.57), 'head_top': (0.0, -0.02, 1.83),
                   'shoulder': (0.20, 0.02, 1.42), 'elbow': (0.33, -0.04, 1.22), 'wrist': (0.450, -0.135, 1.012),
                   'fingers': (0.497, -0.178, 0.935),
                   'hip': (0.10, 0.0, 0.98), 'knee': (0.18, -0.01, 0.55), 'ankle': (0.25, 0.01, 0.13),
                   'toe': (0.29, -0.18, 0.04)},
        # A long coat and cape: weighted by colour and by closeness to the legs (see weigh_robed).
        'weigh': 'robed',
        'cloth': [('Robe_1', 'Hips', (0, -0.12, 1.02), (0, -0.15, 0.68)),
                  ('Robe_2', 'Robe_1', (0, -0.15, 0.68), (0, -0.17, 0.34)),
                  ('Cape_1', 'Chest', (0, 0.12, 1.47), (0, 0.17, 0.92)),
                  ('Cape_2', 'Cape_1', (0, 0.17, 0.92), (0, 0.20, 0.40))],
        # The left hand as generated (the right mirrors it): where the fingers bend, which way they point, which way the
        # palm faces, and which side the thumb is on.
        'hand': {'knuckle': (0.492, -0.172, 0.950), 'fingers': (0.18, -0.23, -0.955), 'palm': (-0.984, -0.04, -0.175),
                 'thumb': (0.0, -0.971, 0.234)},
        'curl': {'R': {'length': 0.095, 'angle': 195.0}, 'L': {'length': 0.095, 'angle': 22.0}},
        'stance': {'sink': 0.045, 'lean': 4.0,
                   'foot_L': (0.03, -0.19, 0.0), 'foot_R': (-0.02, 0.13, 0.0), 'turn_L': -8.0, 'turn_R': -26.0,
                   # staff held out to the right, forearm forward, its head leaning away from the face
                   'arm_R': {'upper': (-0.60, 0.06, -0.80), 'fore': (-0.50, -0.84, 0.22)},
                   # casting: the left arm reaches forward with the open hand up
                   'arm_L': {'upper': (0.60, -0.40, -0.68), 'fore': (0.20, -0.78, 0.58)},
                   'hand_R': {'fingers': (0.20, -0.97, -0.05), 'thumb': (-0.28, 0.09, 0.956)},
                   'hand_L': {'fingers': (0.22, -0.45, 0.86), 'thumb': (-0.93, -0.05, 0.22)}},
        'staff': {'file': 'Staff', 'grip': 0.635, 'face': (-0.35, -0.94, 0.0)},
        'book': {'file': 'Book', 'from_hand': (-0.03, -0.03, -0.25), 'tilt': 40.0, 'turn': -18.0},
    },
    'hs_rogue': {
        'body': 'Rogue3D',
        'joints': {'pelvis': (0.0, 0.0, 1.00), 'waist': (0.0, 0.0, 1.14), 'chest': (0.0, 0.0, 1.30),
                   'neck': (0.0, 0.01, 1.59), 'head_top': (0.0, -0.02, 1.86),
                   'shoulder': (0.23, 0.02, 1.45), 'elbow': (0.38, -0.03, 1.27), 'wrist': (0.54, -0.15, 1.055),
                   'fingers': (0.59, -0.19, 0.88),
                   'hip': (0.10, 0.0, 0.98), 'knee': (0.17, -0.01, 0.56), 'ankle': (0.23, 0.02, 0.13),
                   'toe': (0.27, -0.19, 0.04)},
        'weigh': 'leather',
        'stiff': [((0.20, 0.0, 0.89), (0.125, 0.085, 0.765), 0.05), ((0.125, 0.085, 0.765), (0.02, 0.28, 0.59), 0.055)],          # the sheath rides the hips
        'cloth': [('Cape_1', 'Chest', (0, 0.08, 1.50), (0, 0.11, 1.28)),
                  ('Cape_2', 'Cape_1', (0, 0.11, 1.28), (0, 0.12, 1.06))],
        'hand': {'knuckle': (0.592, -0.185, 0.955), 'fingers': (0.05, -0.10, -0.99), 'palm': (-1.0, 0.0, -0.05),
                 'thumb': (-0.20, -0.98, 0.0)},
        'curl': {'R': {'length': 0.09, 'angle': 200.0}, 'L': {'length': 0.09, 'angle': 200.0}},
        # The deep crouch of the painting.
        'stance': {'sink': 0.12, 'lean': 12.0,
                   'foot_L': (0.04, -0.27, 0.0), 'foot_R': (-0.10, 0.27, 0.0), 'turn_L': -6.0, 'turn_R': -36.0,
                   # low dagger by the right hip, point forward (the elbow not so far back that the shared
                   # swing turns it the wrong way)
                   'arm_R': {'upper': (-0.54, 0.22, -0.81), 'fore': (0.12, -0.82, -0.56)},
                   # the other raised before the chest in a reverse grip
                   'arm_L': {'upper': (0.40, -0.48, -0.78), 'fore': (-0.48, -0.85, 0.20)},
                   'hand_R': {'fingers': (-0.50, -0.12, -0.86), 'thumb': (0.45, -0.85, -0.25)},
                   'hand_L': {'fingers': (-0.52, -0.83, 0.20), 'thumb': (-0.35, 0.62, 0.70)}},
        'blades': [{'side': 'R', 'file': 'Dagger', 'grip': 0.775, 'blade': (0.45, -0.86, -0.25), 'face': (-0.86, -0.50, 0.0)},
                   {'side': 'L', 'file': 'Dagger', 'grip': 0.775, 'blade': (0.35, -0.65, -0.68), 'face': (-0.55, -0.83, 0.0)}],
    },
    'hs_cleric': {
        'body': 'Priest3D',
        'joints': {'pelvis': (0.0, 0.0, 0.98), 'waist': (0.0, 0.0, 1.12), 'chest': (0.0, 0.0, 1.28),
                   'neck': (0.0, 0.01, 1.56), 'head_top': (0.0, -0.02, 1.82),
                   'shoulder': (0.19, 0.02, 1.44), 'elbow': (0.30, -0.02, 1.25), 'wrist': (0.425, -0.12, 1.035),
                   'fingers': (0.47, -0.19, 0.91),
                   'hip': (0.10, 0.0, 0.97), 'knee': (0.16, -0.01, 0.54), 'ankle': (0.22, 0.02, 0.13),
                   'toe': (0.25, -0.17, 0.04)},
        'weigh': 'robed',
        # A cream coat to the shins: everything but skin is cloth.
        'robe': {'blue': False, 'hem': 0.24, 'arm_floor': 0.93, 'head_back': 0.20, 'hand_x': 0.385},
        'cloth': [('Robe_1', 'Hips', (0, -0.12, 1.00), (0, -0.15, 0.66)),
                  ('Robe_2', 'Robe_1', (0, -0.15, 0.66), (0, -0.17, 0.32))],
        'hand': {'knuckle': (0.450, -0.170, 0.948), 'fingers': (0.14, -0.45, -0.88), 'palm': (-0.64, -0.74, 0.21),
                 'thumb': (0.69, -0.43, 0.58)},
        'curl': {'L': {'length': 0.085, 'angle': 195.0}, 'R': {'length': 0.085, 'angle': 35.0}},
        'stance': {'sink': 0.02, 'lean': 2.0,
                   'foot_L': (0.01, -0.12, 0.0), 'foot_R': (-0.02, 0.08, 0.0), 'turn_L': -8.0, 'turn_R': -22.0,
                   # casting: the right hand raised before the chest
                   'arm_R': {'upper': (-0.42, -0.30, -0.86), 'fore': (0.24, -0.97, 0.0)},
                   # staff held out to her left
                   'arm_L': {'upper': (0.46, -0.08, -0.88), 'fore': (0.42, -0.87, -0.25)},
                   'hand_R': {'fingers': (0.12, -0.45, 0.88), 'thumb': (0.95, -0.05, -0.18)},
                   'hand_L': {'fingers': (-0.30, -0.95, 0.0), 'thumb': (0.12, -0.06, 0.99)}},
        'staff': {'file': 'Staff', 'side': 'L', 'grip': 0.60, 'face': (-0.55, -0.83, 0.0)},
    },
    'hs_shadow': {
        'body': 'Shadow3D',
        'joints': {'pelvis': (0.0, 0.0, 0.98), 'waist': (0.0, 0.0, 1.12), 'chest': (0.0, 0.0, 1.28),
                   'neck': (0.0, 0.01, 1.56), 'head_top': (0.0, -0.02, 1.82),
                   'shoulder': (0.19, 0.02, 1.44), 'elbow': (0.30, -0.02, 1.25), 'wrist': (0.435, -0.13, 1.035),
                   'fingers': (0.485, -0.18, 0.90),
                   'hip': (0.10, 0.0, 0.97), 'knee': (0.16, -0.01, 0.54), 'ankle': (0.22, 0.02, 0.13),
                   'toe': (0.25, -0.17, 0.04)},
        'weigh': 'robed',
        'robe': {'blue': False, 'hem': 0.24, 'arm_floor': 0.93, 'head_back': 0.20, 'hand_x': 0.40},
        'cloth': [('Robe_1', 'Hips', (0, -0.12, 1.00), (0, -0.15, 0.66)),
                  ('Robe_2', 'Robe_1', (0, -0.15, 0.66), (0, -0.17, 0.32))],
        'hand': {'knuckle': (0.462, -0.160, 0.955), 'fingers': (0.25, -0.20, -0.95), 'palm': (-0.91, 0.03, -0.41),
                 'thumb': (-0.13, -0.97, 0.21)},
        'curl': {'L': {'length': 0.085, 'angle': 195.0}, 'R': {'length': 0.085, 'angle': 35.0}},
        'stance': {'sink': 0.02, 'lean': 2.0,
                   'foot_L': (0.01, -0.12, 0.0), 'foot_R': (-0.02, 0.08, 0.0), 'turn_L': -8.0, 'turn_R': -22.0,
                   # casting: the right hand raised before the chest
                   'arm_R': {'upper': (-0.42, -0.30, -0.86), 'fore': (0.24, -0.97, 0.0)},
                   # staff held out to her left
                   'arm_L': {'upper': (0.46, -0.08, -0.88), 'fore': (0.42, -0.87, -0.25)},
                   'hand_R': {'fingers': (0.12, -0.45, 0.88), 'thumb': (0.95, -0.05, -0.18)},
                   'hand_L': {'fingers': (-0.30, -0.95, 0.0), 'thumb': (0.12, -0.06, 0.99)}},
        'staff': {'file': 'Staff', 'side': 'L', 'grip': 0.60, 'face': (-0.55, -0.83, 0.0)},
    },
    # Batch 3b. These models' capes pull their bounding boxes back, so each is slid to stand on its spine ('recentre').
    'hs_paladin': {
        'body': 'Paladin3D', 'recentre': 0.09,
        'joints': {'pelvis': (0.0, 0.0, 1.00), 'waist': (0.0, 0.0, 1.14), 'chest': (0.0, 0.0, 1.31),
                   'neck': (0.0, 0.0, 1.64), 'head_top': (0.0, -0.02, 1.89),
                   'shoulder': (0.27, 0.03, 1.48), 'elbow': (0.38, 0.02, 1.25), 'wrist': (0.47, -0.03, 1.04),
                   'fingers': (0.515, -0.085, 0.86),
                   'hip': (0.12, 0.0, 0.99), 'knee': (0.20, 0.0, 0.57), 'ankle': (0.25, 0.05, 0.14),
                   'toe': (0.29, -0.14, 0.04)},
        'weigh': 'plate',
        'plate': {'cape': {'low': 0.20, 'merge': 1.30, 'clear': 0.12, 'y': 0.14, 'top': 1.56},
                  'tabard': (0.14, -0.10, 1.02), 'arm_x': 0.245, 'floor': 0.74, 'head': 1.645, 'thigh': 0.125,
                  'kilt': 0.55},
        # The censer on its chain and the book on the belt ride the hips.
        'stiff': [((0.24, -0.08, 0.98), (0.32, -0.09, 0.82), 0.035), ((0.33, -0.09, 0.80), (0.34, -0.09, 0.68), 0.075),
                  ((0.22, -0.13, 1.10), (0.27, -0.13, 0.94), 0.065)],
        'cloth': [('Skirt_1', 'Hips', (0, -0.15, 1.00), (0, -0.16, 0.66)),
                  ('Skirt_2', 'Skirt_1', (0, -0.16, 0.66), (0, -0.17, 0.30)),
                  ('Cape_1', 'Chest', (0, 0.17, 1.50), (0, 0.23, 0.94)),
                  ('Cape_2', 'Cape_1', (0, 0.23, 0.94), (0, 0.27, 0.35))],
        'hand': {'knuckle': (0.520, -0.085, 0.955), 'fingers': (-0.10, -0.12, -0.99), 'palm': (-0.98, -0.10, 0.10),
                 'thumb': (0.0, -0.99, 0.15)},
        'curl': {'R': {'length': 0.10, 'angle': 200.0, 'straighten': True},
                 'L': {'length': 0.10, 'angle': 200.0, 'straighten': True}},
        # Both hands on the war hammer, held across the body with its head up by his left shoulder.
        'stance': {'sink': 0.04, 'lean': 3.0,
                   'foot_L': (0.02, -0.15, 0.0), 'foot_R': (-0.03, 0.13, 0.0), 'turn_L': -8.0, 'turn_R': -26.0,
                   'grip_R': {'at': (-0.30, -0.08, 1.03), 'axis': (0.68, -0.57, 0.46), 'elbow': (-0.7, 0.6, -0.3)},
                   'grip_L': {'at': (0.04, -0.365, 1.26), 'axis': (0.68, -0.57, 0.46), 'elbow': (0.8, 0.2, -0.5)}},
        'staff': {'file': 'Hammer', 'grip': 0.18, 'face': (-0.707, -0.707, 0.0)},
    },
    'hs_dk': {
        'body': 'DeathKnight3D', 'recentre': 0.08,
        'joints': {'pelvis': (0.0, 0.0, 1.00), 'waist': (0.0, 0.0, 1.14), 'chest': (0.0, 0.0, 1.30),
                   'neck': (0.0, 0.01, 1.58), 'head_top': (0.0, -0.03, 1.86),
                   'shoulder': (0.28, 0.02, 1.47), 'elbow': (0.39, 0.0, 1.23), 'wrist': (0.495, -0.06, 1.02),
                   'fingers': (0.58, -0.11, 0.86),
                   'hip': (0.12, 0.0, 0.99), 'knee': (0.23, 0.0, 0.57), 'ankle': (0.31, 0.04, 0.15),
                   'toe': (0.36, -0.15, 0.04)},
        'weigh': 'plate',
        'plate': {'cape': {'low': 0.20, 'merge': 1.30, 'clear': 0.12, 'y': 0.14, 'top': 1.52},
                  'tabard': (0.12, -0.08, 1.02), 'arm_x': 0.245, 'floor': 0.74, 'head': 1.575, 'thigh': 0.125,
                  'kilt': 0.55},
        'cloth': [('Skirt_1', 'Hips', (0, -0.13, 1.00), (0, -0.13, 0.70)),
                  ('Skirt_2', 'Skirt_1', (0, -0.13, 0.70), (0, -0.14, 0.42)),
                  ('Cape_1', 'Chest', (0, 0.17, 1.46), (0, 0.24, 0.94)),
                  ('Cape_2', 'Cape_1', (0, 0.24, 0.94), (0, 0.29, 0.35))],
        'hand': {'knuckle': (0.575, -0.10, 0.955), 'fingers': (0.10, -0.15, -0.98), 'palm': (-0.98, -0.10, -0.10),
                 'thumb': (0.0, -0.99, 0.15)},
        'curl': {'R': {'length': 0.10, 'angle': 200.0, 'straighten': True},
                 'L': {'length': 0.10, 'angle': 45.0, 'straighten': True}},
        # The runeblade low and forward in the right hand, the left hanging ready.
        'stance': {'sink': 0.05, 'lean': 6.0,
                   'foot_L': (0.02, -0.18, 0.0), 'foot_R': (-0.03, 0.15, 0.0), 'turn_L': -8.0, 'turn_R': -28.0,
                   'grip_R': {'at': (-0.36, -0.22, 0.98), 'axis': (0.64, -0.64, -0.42), 'elbow': (-0.6, 0.7, 0.1)},
                   'arm_L': {'upper': (0.47, -0.05, -0.88), 'fore': (0.28, -0.42, -0.86)}},
        'blades': [{'side': 'R', 'file': 'Sword', 'grip': 0.84, 'blade': (0.64, -0.64, -0.42),
                    'face': (-0.707, -0.707, 0.0)}],
    },
    'hs_barbarian': {
        'body': 'Barbarian3D',
        'joints': {'pelvis': (0.0, 0.0, 1.00), 'waist': (0.0, 0.0, 1.14), 'chest': (0.0, 0.0, 1.31),
                   'neck': (0.0, 0.01, 1.66), 'head_top': (0.0, -0.04, 1.92),
                   'shoulder': (0.30, 0.03, 1.48), 'elbow': (0.43, 0.02, 1.24), 'wrist': (0.53, -0.06, 1.01),
                   'fingers': (0.59, -0.12, 0.81),
                   'hip': (0.13, 0.0, 0.98), 'knee': (0.23, 0.0, 0.58), 'ankle': (0.30, 0.05, 0.16),
                   'toe': (0.35, -0.16, 0.04)},
        'weigh': 'plate',
        'plate': {'cape': None, 'tabard': (0.11, -0.02, 0.98), 'arm_x': 0.26, 'floor': 0.70, 'head': 1.665,
                  'head_back': 0.22, 'thigh': 0.14, 'kilt': 0.50},
        'cloth': [('Skirt_1', 'Hips', (0, -0.10, 1.00), (0, -0.11, 0.74)),
                  ('Skirt_2', 'Skirt_1', (0, -0.11, 0.74), (0, -0.12, 0.50))],
        'hand': {'knuckle': (0.595, -0.11, 0.905), 'fingers': (0.0, -0.13, -0.99), 'palm': (-1.0, 0.0, 0.0),
                 'thumb': (0.0, -0.99, 0.13)},
        'curl': {'R': {'length': 0.115, 'angle': 200.0, 'straighten': True, 'across': 0.12, 'reach': 0.16},
                 'L': {'length': 0.115, 'angle': 200.0, 'straighten': True, 'across': 0.12, 'reach': 0.16}},
        # Crouched and leaning in: the axe low in the right hand, the cleaver up in the left.
        'stance': {'sink': 0.10, 'lean': 14.0,
                   'foot_L': (0.05, -0.22, 0.0), 'foot_R': (-0.05, 0.18, 0.0), 'turn_L': -10.0, 'turn_R': -32.0,
                   'grip_R': {'at': (-0.45, -0.20, 1.02), 'axis': (0.68, -0.62, -0.38), 'elbow': (-0.85, 0.35, -0.40),
                              'fingers': (-0.68, -0.36, -0.64)},
                   'grip_L': {'at': (0.47, -0.22, 1.10), 'axis': (0.30, -0.30, 0.90), 'elbow': (0.95, 0.0, -0.35)}},
        'blades': [{'side': 'R', 'file': 'Axe', 'grip': 0.76, 'blade': (0.68, -0.62, -0.38),
                    'face': (-0.707, -0.707, 0.0)},
                   {'side': 'L', 'file': 'Cleaver', 'grip': 0.83, 'blade': (0.30, -0.30, 0.90),
                    'face': (-0.707, -0.707, 0.0)}],
    },
    'hs_spellblade': {
        'body': 'Spellblade3D', 'recentre': 0.13,
        'joints': {'pelvis': (0.0, 0.0, 0.99), 'waist': (0.0, 0.0, 1.13), 'chest': (0.0, 0.0, 1.28),
                   'neck': (0.0, 0.0, 1.58), 'head_top': (0.0, -0.02, 1.85),
                   'shoulder': (0.22, 0.02, 1.46), 'elbow': (0.355, 0.02, 1.24), 'wrist': (0.49, -0.04, 1.04),
                   'fingers': (0.58, -0.075, 0.90),
                   'hip': (0.10, 0.0, 0.98), 'knee': (0.15, 0.01, 0.57), 'ankle': (0.19, 0.06, 0.14),
                   'toe': (0.23, -0.13, 0.04)},
        'weigh': 'plate',
        'plate': {'cape': {'low': 0.28, 'merge': 1.30, 'clear': 0.12, 'y': 0.13, 'top': 1.56},
                  'arm_x': 0.215, 'floor': 0.80, 'head': 1.585, 'thigh': 0.11, 'kilt': 0.62},
        # The empty scabbard on the right hip.
        'stiff': [((-0.15, -0.05, 1.22), (-0.26, 0.0, 0.80), 0.055), ((-0.26, 0.0, 0.80), (-0.30, 0.03, 0.62), 0.05),
                  ((-0.30, 0.03, 0.62), (-0.38, 0.09, 0.37), 0.055)],
        'cloth': [('Cape_1', 'Chest', (0, 0.14, 1.48), (0, 0.20, 0.94)),
                  ('Cape_2', 'Cape_1', (0, 0.20, 0.94), (0, 0.26, 0.36))],
        'hand': {'knuckle': (0.565, -0.07, 0.955), 'fingers': (0.30, -0.35, -0.89), 'palm': (-0.90, -0.35, -0.16),
                 'thumb': (-0.20, -0.96, 0.20)},
        'curl': {'R': {'length': 0.085, 'angle': 205.0, 'straighten': True, 'across': 0.11, 'tip': 0.025},
                 'L': {'length': 0.085, 'angle': 25.0, 'straighten': True, 'across': 0.11}},
        # Sword levelled across the chest, the left hand raised high to cast.
        'stance': {'sink': 0.08, 'lean': 8.0,
                   'foot_L': (0.05, -0.24, 0.0), 'foot_R': (-0.06, 0.20, 0.0), 'turn_L': -8.0, 'turn_R': -34.0,
                   'grip_R': {'at': (-0.16, -0.36, 1.22), 'axis': (0.66, -0.66, 0.35), 'elbow': (-0.8, 0.3, -0.5),
                              'fingers': (0.5, 0.1, -0.85)},
                   'grip_L': {'at': (0.46, -0.22, 1.64), 'fingers': (0.20, -0.25, 0.95), 'thumb': (-0.95, -0.25, 0.15),
                              'elbow': (0.7, 0.1, -0.7)}},
        'blades': [{'side': 'R', 'file': 'Sword', 'grip': 0.90, 'blade': (0.66, -0.66, 0.35),
                    'face': (-0.707, -0.707, 0.0)}],
    },
    # Batch 3c.
    'hs_shaman': {
        'body': 'Shaman3D', 'recentre': 0.07,
        'joints': {'pelvis': (0.0, 0.0, 1.00), 'waist': (0.0, 0.0, 1.14), 'chest': (0.0, 0.0, 1.30),
                   'neck': (0.0, 0.02, 1.60), 'head_top': (0.0, -0.04, 1.92),
                   'shoulder': (0.30, 0.04, 1.46), 'elbow': (0.45, 0.0, 1.25), 'wrist': (0.585, -0.11, 1.035),
                   'fingers': (0.66, -0.17, 0.84),
                   'hip': (0.13, 0.0, 0.99), 'knee': (0.22, 0.03, 0.57), 'ankle': (0.31, 0.04, 0.15),
                   'toe': (0.36, -0.16, 0.04)},
        'weigh': 'plate',
        'plate': {'cape': {'low': 0.24, 'merge': 1.30, 'clear': 0.12, 'y': 0.14, 'top': 1.52, 'wide': (0.36, 0.86)},
                  'tabard': (0.14, -0.04, 1.02), 'arm_x': 0.265, 'floor': 0.74, 'head': 1.625, 'thigh': 0.14,
                  'kilt': 0.50},
        # The carved totem slung on his back rides the chest.
        'stiff': [((-0.19, 0.19, 1.50), (-0.31, 0.19, 1.85), 0.085, 'Chest')],
        'cloth': [('Skirt_1', 'Hips', (0, -0.13, 1.00), (0, -0.13, 0.72)),
                  ('Skirt_2', 'Skirt_1', (0, -0.13, 0.72), (0, -0.14, 0.45)),
                  ('Cape_1', 'Chest', (0, 0.17, 1.46), (0, 0.24, 0.94)),
                  ('Cape_2', 'Cape_1', (0, 0.24, 0.94), (0, 0.30, 0.36))],
        'hand': {'knuckle': (0.649, -0.169, 0.927), 'fingers': (0.15, -0.20, -0.97), 'palm': (-0.71, 0.65, -0.25),
                 'thumb': (-0.69, -0.71, 0.12)},
        # Only the staff hand closes; the casting hand stays as generated, open and a little cupped.
        'curl': {'R': {'length': 0.11, 'angle': 215.0, 'straighten': True, 'across': 0.11, 'reach': 0.16,
                       'thumb': 0.068}},
        # The totem staff upright out to his right, the left hand held out, palm up, for the lightning.
        'stance': {'sink': 0.10, 'lean': 10.0,
                   'foot_L': (0.06, -0.24, 0.0), 'foot_R': (-0.07, 0.18, 0.0), 'turn_L': -8.0, 'turn_R': -30.0,
                   'grip_R': {'at': (-0.60, -0.08, 1.20), 'axis': (-0.12, 0.10, 0.99), 'elbow': (-0.8, 0.1, -0.6),
                              'fingers': (-0.20, -0.98, 0.0)},
                   'grip_L': {'at': (0.48, -0.34, 1.10), 'fingers': (0.36, -0.90, 0.25), 'thumb': (0.93, 0.36, 0.0),
                              'elbow': (0.8, 0.3, -0.5)}},
        'staff': {'file': 'Staff', 'grip': 0.58, 'face': (-0.707, -0.707, 0.0)},
    },
    'hs_warlock': {
        'body': 'Warlock3D', 'recentre': 0.03,
        'joints': {'pelvis': (0.0, 0.0, 0.99), 'waist': (0.0, 0.0, 1.13), 'chest': (0.0, 0.0, 1.29),
                   'neck': (0.0, 0.01, 1.58), 'head_top': (0.0, -0.02, 1.85),
                   'shoulder': (0.21, 0.03, 1.45), 'elbow': (0.35, 0.01, 1.23), 'wrist': (0.475, -0.08, 1.02),
                   'fingers': (0.53, -0.12, 0.86),
                   'hip': (0.10, 0.0, 0.98), 'knee': (0.16, 0.01, 0.56), 'ankle': (0.22, 0.03, 0.14),
                   'toe': (0.26, -0.17, 0.04)},
        # An open coat over trousers with a wide torn cape, so it is weighed like the armour: legs stay legs.
        'weigh': 'plate',
        'plate': {'cape': {'low': 0.20, 'merge': 1.30, 'clear': 0.09, 'y': 0.11, 'top': 1.52, 'wide': (0.31, 0.84)},
                  'tabard': (0.12, -0.08, 1.02), 'arm_x': 0.235, 'floor': 0.78, 'head': 1.62, 'head_back': 0.10,
                  'thigh': 0.12, 'kilt': 0.42},
        'cloth': [('Skirt_1', 'Hips', (0, -0.12, 1.00), (0, -0.13, 0.70)),
                  ('Skirt_2', 'Skirt_1', (0, -0.13, 0.70), (0, -0.14, 0.40)),
                  ('Cape_1', 'Chest', (0, 0.12, 1.46), (0, 0.17, 0.94)),
                  ('Cape_2', 'Cape_1', (0, 0.17, 0.94), (0, 0.22, 0.36))],
        'hand': {'knuckle': (0.510, -0.105, 0.940), 'fingers': (0.25, -0.20, -0.95), 'palm': (-0.91, 0.28, -0.30),
                 'thumb': (-0.30, -0.95, 0.0)},
        'curl': {'R': {'length': 0.095, 'angle': 200.0, 'straighten': True, 'across': 0.10},
                 'L': {'length': 0.095, 'angle': 55.0, 'straighten': True, 'across': 0.10}},
        # The horned staff out to his right, the left hand cupped before him for the fel flame.
        'stance': {'sink': 0.07, 'lean': 8.0,
                   'foot_L': (0.07, -0.23, 0.0), 'foot_R': (-0.07, 0.18, 0.0), 'turn_L': -8.0, 'turn_R': -30.0,
                   'grip_R': {'at': (-0.54, -0.09, 1.19), 'axis': (-0.13, 0.11, 0.99), 'elbow': (-0.8, -0.15, -0.6),
                              'fingers': (-0.20, -0.98, 0.0)},
                   'grip_L': {'at': (0.45, -0.32, 1.19), 'fingers': (0.36, -0.82, 0.45), 'thumb': (0.92, 0.39, 0.0),
                              'elbow': (0.8, 0.3, -0.5)}},
        'staff': {'file': 'Staff', 'grip': 0.58, 'face': (-0.707, -0.707, 0.0)},
    },
    'hs_monk': {
        'body': 'Monk3D',
        'joints': {'pelvis': (0.0, 0.0, 0.98), 'waist': (0.0, 0.0, 1.12), 'chest': (0.0, 0.0, 1.28),
                   'neck': (0.0, 0.0, 1.55), 'head_top': (0.0, -0.01, 1.80),
                   'shoulder': (0.20, 0.02, 1.43), 'elbow': (0.32, 0.02, 1.18), 'wrist': (0.435, -0.075, 0.93),
                   'fingers': (0.54, -0.16, 0.77),
                   'hip': (0.11, 0.0, 0.97), 'knee': (0.18, 0.01, 0.55), 'ankle': (0.25, 0.05, 0.13),
                   'toe': (0.31, -0.13, 0.04)},
        'weigh': 'plate',
        'plate': {'cape': None, 'tabard': (0.09, -0.07, 1.00), 'arm_x': 0.215, 'floor': 0.70, 'head': 1.555,
                  'head_back': 0.17, 'thigh': 0.13, 'kilt': 0.45, 'green_sash': True, 'arm_r': (0.15, 0.115, 0.09),
                  'share': 0.8},
        # The loose hair ribbons follow the head, not the arm beside them.
        'stiff': [((-0.14, 0.10, 1.69), (-0.23, 0.12, 1.56), 0.06, 'Head')],
        'cloth': [('Skirt_1', 'Hips', (0, -0.12, 1.00), (0, -0.13, 0.74)),
                  ('Skirt_2', 'Skirt_1', (0, -0.13, 0.74), (0, -0.14, 0.50))],
        'hand': {'knuckle': (0.490, -0.120, 0.847), 'fingers': (0.52, -0.43, -0.74), 'palm': (-0.77, 0.13, -0.62),
                 'thumb': (-0.35, -0.90, 0.25)},
        'curl': {'R': {'length': 0.09, 'angle': 235.0, 'across': 0.075}},
        # A deep horse stance: the right fist chambered at his chest, the left palm thrust forward.
        'stance': {'sink': 0.145, 'lean': 6.0,
                   'foot_L': (0.12, -0.27, 0.0), 'foot_R': (-0.12, 0.20, 0.0), 'turn_L': -10.0, 'turn_R': -36.0,
                   'grip_R': {'at': (-0.27, -0.23, 1.23), 'fingers': (0.76, -0.65, 0.0), 'thumb': (0.65, 0.76, 0.0),
                              # out and down more than back: an elbow far back turns the shared punch the wrong way
                              'elbow': (-0.8, 0.0, -0.8)},
                   'arm_L': {'upper': (0.62, -0.50, -0.60), 'fore': (0.45, -0.80, 0.40)},
                   'hand_L': {'fingers': (0.12, -0.14, 0.98), 'thumb': (-0.93, -0.36, 0.06)}},
    },
    # Batch 4a: enemies. They face left ('facing' -1), are weighed by 'weigh_mob', and are scaled to their own height at
    # the end, so their joints are measured in the same 1.9 m frame as everyone's.
    'm_skel': {
        'body': 'Skeleton3D', 'height': 1.75, 'facing': -1,
        'joints': {'pelvis': (0.0, 0.02, 1.02), 'waist': (0.0, 0.04, 1.15), 'chest': (0.0, 0.04, 1.30),
                   'neck': (0.0, 0.03, 1.54), 'head_top': (0.0, 0.0, 1.89),
                   'shoulder': (0.22, 0.03, 1.44), 'elbow': (0.335, 0.045, 1.18), 'wrist': (0.465, -0.01, 0.965),
                   'fingers': (0.55, -0.05, 0.80),
                   'hip': (0.11, 0.02, 0.98), 'knee': (0.155, 0.0, 0.54), 'ankle': (0.18, 0.04, 0.12),
                   'toe': (0.235, -0.13, 0.03)},
        'weigh': 'mob',
        'mob': {'arm_x': 0.20, 'arm_r': (0.095, 0.10, 0.11), 'head': 1.53, 'head_x': 0.17, 'head_back': 0.20,
                'shoulder_x': 0.15, 'kilt': 0.45, 'thigh': 0.085, 'skirt': (0.17, -0.02, 1.02)},
        'cloth': [('Skirt_1', 'Hips', (0, -0.09, 1.00), (0, -0.10, 0.74)),
                  ('Skirt_2', 'Skirt_1', (0, -0.10, 0.74), (0, -0.11, 0.50))],
        # Bare bones, palms to the front, thumbs out.
        'hand': {'knuckle': (0.50, -0.02, 0.865), 'fingers': (0.36, -0.19, -0.91), 'palm': (0.0, -1.0, 0.0),
                 'thumb': (0.93, 0.0, 0.36)},
        'curl': {'R': {'length': 0.09, 'angle': 210.0, 'straighten': True, 'reach': 0.17},
                 'L': {'length': 0.09, 'angle': 210.0, 'straighten': True, 'reach': 0.17}},
        # Left-handed: the sword low across the thighs, the shield held out in front on the right.
        'stance': {'sink': 0.07, 'lean': 6.0,
                   'foot_L': (0.06, 0.18, 0.0), 'foot_R': (-0.05, -0.20, 0.0), 'turn_L': -35.0, 'turn_R': -30.0,
                   'grip_R': {'at': (-0.42, -0.28, 1.10), 'fingers': (0.15, -0.98, 0.0), 'thumb': (0.0, 0.0, 1.0),
                              'elbow': (-0.85, 0.35, -0.40)},
                   'grip_L': {'at': (0.36, -0.24, 0.96), 'axis': (-0.45, -0.76, -0.47), 'elbow': (0.8, 0.45, -0.3),
                              'fingers': (0.1, -0.1, -0.99)}},
        'blades': [{'side': 'L', 'file': 'Sword', 'grip': 0.84, 'blade': (-0.45, -0.76, -0.47),
                    'face': (0.707, -0.707, 0.0)}],
        'shield': {'file': 'Shield', 'side': 'R', 'normal': (-0.18, -0.98, 0.0), 'out': 0.05, 'raise': 0.0},
    },
    'm_goblin': {
        'body': 'Goblin3D', 'height': 1.2, 'facing': -1, 'recentre': -0.08,
        'joints': {'pelvis': (0.0, 0.02, 0.92), 'waist': (0.0, 0.03, 1.06), 'chest': (0.0, 0.02, 1.21),
                   'neck': (0.0, 0.0, 1.47), 'head_top': (0.0, -0.06, 1.89),
                   'shoulder': (0.24, 0.02, 1.35), 'elbow': (0.385, 0.035, 1.12), 'wrist': (0.535, -0.03, 0.88),
                   'fingers': (0.605, -0.06, 0.69),
                   'hip': (0.13, 0.01, 0.90), 'knee': (0.22, -0.02, 0.56), 'ankle': (0.255, 0.05, 0.14),
                   'toe': (0.31, -0.15, 0.04)},
        'weigh': 'mob',
        'mob': {'arm_x': 0.23, 'arm_r': (0.115, 0.11, 0.12), 'head': 1.45, 'head_x': 0.20, 'head_back': 0.20,
                'shoulder_x': 0.17, 'kilt': 0.45, 'thigh': 0.12, 'skirt': (0.15, -0.04, 0.96)},
        # The long ears go with the head; the iron shoulder plate with the chest.
        'stiff': [((-0.13, -0.02, 1.68), (-0.43, 0.02, 1.90), 0.10, 'Head'),
                  ((0.13, -0.02, 1.68), (0.43, 0.02, 1.90), 0.10, 'Head'),
                  ((0.18, 0.0, 1.50), (0.31, 0.0, 1.43), 0.085, 'Chest')],
        'cloth': [('Skirt_1', 'Hips', (0, -0.11, 0.95), (0, -0.12, 0.70)),
                  ('Skirt_2', 'Skirt_1', (0, -0.12, 0.70), (0, -0.13, 0.45))],
        'hand': {'knuckle': (0.60, -0.02, 0.81), 'fingers': (0.20, -0.10, -0.975), 'palm': (-1.0, 0.0, 0.0),
                 'thumb': (-0.20, -0.98, 0.0)},
        'curl': {'R': {'length': 0.10, 'angle': 200.0, 'straighten': True, 'across': 0.10, 'reach': 0.17},
                 'L': {'length': 0.10, 'angle': 200.0, 'straighten': True, 'across': 0.10, 'reach': 0.17}},
        # A low crouch: the jagged knife up and out on the right, the round shield by the left hip.
        'stance': {'sink': 0.12, 'lean': 14.0,
                   'foot_L': (0.07, 0.14, 0.0), 'foot_R': (-0.05, -0.18, 0.0), 'turn_L': -35.0, 'turn_R': -30.0,
                   'grip_R': {'at': (-0.50, -0.28, 0.98), 'axis': (-0.55, -0.42, 0.72), 'elbow': (-0.7, 0.5, -0.5),
                              'fingers': (0.2, -0.98, -0.1)},
                   'grip_L': {'at': (0.54, -0.14, 0.90), 'fingers': (-0.1, -0.98, -0.1), 'thumb': (0.0, 0.0, 1.0),
                              'elbow': (0.9, 0.35, -0.25)}},
        'blades': [{'side': 'R', 'file': 'Sword', 'grip': 0.82, 'blade': (-0.55, -0.42, 0.72),
                    'face': (0.707, -0.707, 0.0)}],
        'shield': {'file': 'Shield', 'side': 'L', 'normal': (0.75, -0.66, 0.0), 'out': 0.11, 'raise': 0.0},
    },
    'm_ghoul': {
        'body': 'Ghoul3D', 'height': 1.6, 'facing': -1, 'recentre': -0.08,
        'joints': {'pelvis': (0.0, 0.03, 1.00), 'waist': (0.0, 0.03, 1.14), 'chest': (0.0, 0.04, 1.30),
                   'neck': (0.0, 0.0, 1.58), 'head_top': (0.0, -0.07, 1.89),
                   'shoulder': (0.24, 0.03, 1.47), 'elbow': (0.385, 0.0, 1.20), 'wrist': (0.50, -0.065, 0.98),
                   'fingers': (0.545, -0.095, 0.76),
                   'hip': (0.12, 0.02, 0.97), 'knee': (0.21, -0.03, 0.57), 'ankle': (0.26, 0.02, 0.14),
                   'toe': (0.32, -0.16, 0.04)},
        'weigh': 'mob',
        'mob': {'arm_x': 0.22, 'arm_r': (0.10, 0.10, 0.11), 'head': 1.62, 'head_x': 0.15, 'head_back': 0.07,
                'shoulder_x': 0.16, 'kilt': 0.45, 'thigh': 0.10, 'skirt': (0.15, -0.04, 1.04)},
        'stiff': [((0.0, -0.24, 1.54), (0.0, -0.14, 1.64), 0.10, 'Head')],          # the hanging jaw
        'cloth': [('Skirt_1', 'Hips', (0, -0.10, 1.04), (0, -0.11, 0.76)),
                  ('Skirt_2', 'Skirt_1', (0, -0.11, 0.76), (0, -0.12, 0.48))],
        # Hunched, both claws out: the right reaching ahead, the left drawn back by the hip.
        'stance': {'sink': 0.10, 'lean': 18.0,
                   'foot_L': (0.08, 0.18, 0.0), 'foot_R': (-0.06, -0.22, 0.0), 'turn_L': -30.0, 'turn_R': -30.0,
                   'arm_R': {'upper': (-0.50, -0.30, -0.81), 'fore': (-0.25, -0.93, -0.27)},
                   'arm_L': {'upper': (0.55, 0.22, -0.81), 'fore': (0.05, -0.50, -0.86)}},
    },
    'm_spore': {
        'body': 'Sporeling3D', 'height': 1.3, 'facing': -1, 'recentre': -0.09,
        'joints': {'pelvis': (0.0, 0.03, 0.85), 'waist': (0.0, 0.03, 0.98), 'chest': (0.0, 0.04, 1.13),
                   'neck': (0.0, 0.02, 1.32), 'head_top': (0.0, -0.04, 1.60),
                   'shoulder': (0.26, 0.05, 1.24), 'elbow': (0.44, 0.05, 0.97), 'wrist': (0.61, -0.02, 0.68),
                   'fingers': (0.67, -0.07, 0.47),
                   'hip': (0.12, 0.02, 0.80), 'knee': (0.25, -0.03, 0.52), 'ankle': (0.28, 0.03, 0.13),
                   'toe': (0.34, -0.14, 0.04)},
        'weigh': 'mob',
        # 'cap': all above the first height, and what spreads wider than the second above the third, is mushroom cap.
        'mob': {'arm_x': 0.22, 'arm_r': (0.11, 0.12, 0.14), 'head': 9.0, 'head_x': 0.14, 'head_back': 0.20,
                'shoulder_x': 0.18, 'kilt': 0.30, 'thigh': 0.13, 'hand_reach': 0.38, 'cap': (1.40, 0.36, 1.34)},
        'stiff': [((0.0, -0.20, 1.36), (0.0, -0.14, 1.52), 0.13, 'Head')],          # the face under the cap
        'cloth': [('Head_Cap', 'Head', (0, 0.0, 1.42), (0, 0.0, 1.89)),
                  ('Fx_Spores', 'Head_Cap', (0, 0.0, 1.70), (0, 0.0, 1.76))],
        'stance': {'sink': 0.08, 'lean': 8.0,
                   'foot_L': (0.06, 0.10, 0.0), 'foot_R': (-0.05, -0.10, 0.0), 'turn_L': -30.0, 'turn_R': -25.0,
                   'arm_R': {'upper': (-0.52, -0.25, -0.82), 'fore': (-0.22, -0.86, -0.46)},
                   'arm_L': {'upper': (0.62, -0.02, -0.78), 'fore': (-0.05, -0.75, -0.66)}},
    },
    # Batch 4b: boss minions. Meshy posed each as its painting does, so the limbs do not mirror ('right' gives the right
    # side's joints, x positive) and the stance leaves them where they are.
    'bm_blood': {
        'body': 'BloodThrall3D', 'height': 1.6, 'facing': -1, 'recentre': (-0.06, -0.2),
        'joints': {'pelvis': (0.01, 0.0, 0.92), 'waist': (-0.01, -0.03, 1.08), 'chest': (-0.08, -0.08, 1.28),
                   'neck': (-0.17, -0.32, 1.48), 'head_top': (-0.28, -0.50, 1.87),
                   'shoulder': (0.16, -0.10, 1.52), 'elbow': (0.41, -0.13, 1.36), 'wrist': (0.58, -0.18, 1.19),
                   'fingers': (0.71, -0.32, 0.90),
                   'hip': (0.11, 0.0, 0.93), 'knee': (0.33, -0.15, 0.60), 'ankle': (0.60, 0.11, 0.15),
                   'toe': (0.68, -0.13, 0.03)},
        'right': {'shoulder': (0.33, -0.10, 1.48), 'elbow': (0.48, -0.02, 1.25), 'wrist': (0.67, -0.15, 1.04),
                  'fingers': (0.82, -0.30, 0.80),
                  'hip': (0.14, 0.0, 0.93), 'knee': (0.43, -0.30, 0.62), 'ankle': (0.35, -0.03, 0.14),
                  'toe': (0.46, -0.28, 0.03)},
        'weigh': 'mob', 'unweld': True,
        'mob': {'arm_x': 0.22, 'arm_r': (0.09, 0.09, 0.12), 'head': 9.0, 'head_x': 0.0, 'head_back': 0.0,
                'shoulder_x': 0.18, 'kilt': 0.35, 'thigh': 0.11, 'skirt': (0.20, -0.20, 1.0)},
        # The head; then each forearm and clawed hand, which hang beside the legs, and the short chain on the left cuff.
        'stiff': [((-0.30, -0.50, 1.55), (-0.33, -0.52, 1.76), 0.22, 'Head'),
                  ((0.45, -0.14, 1.32), (0.58, -0.18, 1.19), 0.12, 'Arm_L_Lower'),
                  ((0.60, -0.20, 1.15), (0.74, -0.36, 0.89), 0.17, 'Hand_L'),
                  ((0.50, -0.22, 1.15), (0.47, -0.22, 1.02), 0.07, 'Arm_L_Lower'),
                  ((-0.52, -0.04, 1.22), (-0.66, -0.14, 1.06), 0.15, 'Arm_R_Lower'),
                  ((-0.69, -0.17, 1.02), (-0.85, -0.35, 0.85), 0.21, 'Hand_R'),
                  # The right cuff's chain, which swings with the hand and so comes away from the belt.
                  ((-0.65, -0.15, 0.97), (-0.60, -0.11, 0.81), 0.08, 'Hand_R'),
                  ((-0.60, -0.11, 0.81), (-0.45, -0.07, 0.73), 0.08, 'Hand_R')],
        'cloth': [('Skirt_1', 'Hips', (0.03, -0.20, 0.92), (0.04, -0.22, 0.68)),
                  ('Skirt_2', 'Skirt_1', (0.04, -0.22, 0.68), (0.05, -0.24, 0.42))],
        'stance': {'sink': 0.0, 'lean': 0.0},
    },
    'bm_pox': {
        'body': 'PlaguePoxling3D', 'height': 1.35, 'facing': -1, 'recentre': -0.2,
        'joints': {'pelvis': (0.0, 0.02, 0.75), 'waist': (0.0, 0.0, 0.92), 'chest': (0.0, -0.08, 1.18),
                   'neck': (0.0, -0.32, 1.45), 'head_top': (0.0, -0.52, 1.75),
                   'shoulder': (0.42, -0.06, 1.45), 'elbow': (0.67, -0.20, 1.17), 'wrist': (0.54, -0.50, 1.05),
                   'fingers': (0.40, -0.65, 0.88),
                   'hip': (0.20, 0.02, 0.72), 'knee': (0.46, -0.15, 0.52), 'ankle': (0.56, 0.20, 0.16),
                   'toe': (0.68, 0.0, 0.04)},
        'right': {'shoulder': (0.40, -0.04, 1.45), 'elbow': (0.58, 0.0, 1.12), 'wrist': (0.68, -0.19, 0.88),
                  'fingers': (0.72, -0.42, 0.62),
                  'knee': (0.34, -0.22, 0.52), 'ankle': (0.32, 0.0, 0.16), 'toe': (0.42, -0.22, 0.04)},
        'weigh': 'mob',
        'mob': {'arm_x': 0.38, 'arm_r': (0.14, 0.12, 0.14), 'head': 9.0, 'head_x': 0.0, 'head_back': 0.0,
                'shoulder_x': 0.34, 'kilt': 0.25, 'thigh': 0.15, 'skirt': (0.32, -0.30, 0.74)},
        # The head with its gaping jaws and the collar's bell; the hump of boils goes with the chest.
        'stiff': [((0.0, -0.45, 1.45), (0.0, -0.62, 1.50), 0.23, 'Head'),
                  ((0.0, -0.66, 1.05), (0.0, -0.64, 1.15), 0.10, 'Chest'),
                  # the right forearm and spread claws, which hang beside the thigh, and the left elbow's boils
                  ((-0.48, -0.02, 1.32), (-0.56, -0.01, 1.18), 0.14, 'Arm_R_Upper'),
                  ((-0.58, 0.0, 1.11), (-0.68, -0.18, 0.90), 0.17, 'Arm_R_Lower'),
                  ((-0.66, -0.23, 0.83), (-0.68, -0.50, 0.62), 0.21, 'Hand_R'),
                  ((0.66, -0.14, 1.24), (0.70, -0.22, 1.14), 0.17, 'Arm_L_Lower')],
        'boxes': [((-0.45, 0.0, 1.45), (0.45, 0.6, 2.0), 'Chest')],
        'cloth': [('Skirt_1', 'Hips', (0, -0.42, 0.72), (0, -0.43, 0.52)),
                  ('Skirt_2', 'Skirt_1', (0, -0.43, 0.52), (0, -0.42, 0.30))],
        'stance': {'sink': 0.0, 'lean': 0.0},
    },
    'bm_crag': {
        'body': 'MagmaCragling3D', 'height': 1.55, 'facing': -1, 'recentre': -0.2,
        'joints': {'pelvis': (0.0, 0.04, 0.72), 'waist': (0.0, 0.02, 0.90), 'chest': (0.0, -0.05, 1.18),
                   'neck': (0.0, -0.30, 1.36), 'head_top': (0.0, -0.52, 1.68),
                   'shoulder': (0.42, -0.08, 1.36), 'elbow': (0.66, -0.04, 0.98), 'wrist': (0.66, -0.20, 0.70),
                   'fingers': (0.60, -0.42, 0.42),
                   'hip': (0.22, 0.04, 0.70), 'knee': (0.38, -0.15, 0.46), 'ankle': (0.42, 0.08, 0.16),
                   'toe': (0.52, -0.18, 0.05)},
        'right': {'shoulder': (0.44, -0.08, 1.36), 'elbow': (0.68, -0.06, 0.98), 'wrist': (0.69, -0.24, 0.70),
                  'fingers': (0.62, -0.48, 0.42),
                  'knee': (0.34, -0.14, 0.46), 'ankle': (0.36, -0.04, 0.16), 'toe': (0.44, -0.28, 0.05)},
        'weigh': 'mob', 'unweld': True,
        'mob': {'arm_x': 0.40, 'arm_r': (0.21, 0.21, 0.24), 'head': 9.0, 'head_x': 0.0, 'head_back': 0.0,
                'shoulder_x': 0.30, 'kilt': 0.25, 'thigh': 0.17, 'hand_reach': 0.28},
        # The head; then each great forearm, fist and dangling chain, all of which hang beside the legs.
        'stiff': [((0.0, -0.52, 1.20), (0.0, -0.50, 1.52), 0.24, 'Head'),
                  ((0.67, -0.07, 0.93), (0.67, -0.21, 0.72), 0.23, 'Arm_L_Lower'),
                  ((0.66, -0.27, 0.66), (0.56, -0.48, 0.44), 0.20, 'Hand_L'),
                  ((0.76, -0.19, 0.60), (0.80, -0.14, 0.26), 0.10, 'Hand_L'),
                  ((-0.69, -0.09, 0.93), (-0.70, -0.25, 0.72), 0.23, 'Arm_R_Lower'),
                  ((-0.69, -0.29, 0.66), (-0.60, -0.50, 0.44), 0.20, 'Hand_R'),
                  ((-0.70, -0.16, 0.56), (-0.63, -0.11, 0.22), 0.10, 'Hand_R')],
        'cloth': [],
        'stance': {'sink': 0.0, 'lean': 0.0},
    },
    'bm_frost': {
        'body': 'FrostThrall3D', 'height': 1.75, 'facing': -1, 'recentre': -0.05,
        'joints': {'pelvis': (0.0, 0.03, 1.0), 'waist': (-0.02, 0.05, 1.14), 'chest': (-0.06, 0.01, 1.32),
                   'neck': (-0.12, -0.05, 1.55), 'head_top': (-0.20, -0.10, 1.88),
                   'shoulder': (0.24, -0.01, 1.48), 'elbow': (0.40, -0.05, 1.27), 'wrist': (0.46, -0.17, 1.02),
                   'fingers': (0.45, -0.22, 0.83),
                   'hip': (0.12, 0.03, 0.98), 'knee': (0.32, -0.09, 0.55), 'ankle': (0.46, -0.05, 0.14),
                   'toe': (0.52, -0.27, 0.04)},
        'right': {'shoulder': (0.30, 0.0, 1.46), 'elbow': (0.35, 0.13, 1.17), 'wrist': (0.47, 0.0, 1.0),
                  'fingers': (0.57, -0.07, 0.94),
                  'knee': (0.36, -0.05, 0.55), 'ankle': (0.36, 0.04, 0.14), 'toe': (0.42, -0.15, 0.04)},
        'weigh': 'mob',
        'mob': {'arm_x': 0.24, 'arm_r': (0.09, 0.11, 0.12), 'head': 9.0, 'head_x': 0.0, 'head_back': 0.0,
                'shoulder_x': 0.17, 'kilt': 0.45, 'thigh': 0.09, 'skirt': (0.20, -0.05, 1.02)},
        'stiff': [((-0.18, -0.10, 1.64), (-0.21, -0.10, 1.82), 0.17, 'Head')],
        'cloth': [('Skirt_1', 'Hips', (0, -0.08, 1.0), (0, -0.09, 0.74)),
                  ('Skirt_2', 'Skirt_1', (0, -0.09, 0.74), (0, -0.10, 0.50))],
        # The sword stays in the closed right fist, its blade up and outward as painted.
        'grips': {'R': (-0.54, -0.05, 0.96)},
        'stance': {'sink': 0.0, 'lean': 0.0},
        'blades': [{'side': 'R', 'file': 'Sword', 'grip': 0.86, 'blade': (-0.47, -0.30, 0.83),
                    'face': (0.707, -0.707, 0.0)}],
    },
    'bm_ember': {
        'body': 'EmberThrall3D', 'height': 1.5, 'facing': -1, 'recentre': -0.15,
        'joints': {'pelvis': (-0.02, 0.05, 0.92), 'waist': (-0.04, 0.05, 1.08), 'chest': (-0.08, -0.03, 1.32),
                   'neck': (-0.20, -0.20, 1.52), 'head_top': (-0.30, -0.35, 1.80),
                   'shoulder': (0.25, -0.01, 1.45), 'elbow': (0.28, -0.27, 1.12), 'wrist': (0.05, -0.49, 0.88),
                   'fingers': (-0.10, -0.59, 0.72),
                   'hip': (0.14, 0.05, 0.90), 'knee': (0.36, -0.17, 0.56), 'ankle': (0.50, -0.03, 0.18),
                   'toe': (0.62, -0.25, 0.05)},
        'right': {'shoulder': (0.38, -0.03, 1.45), 'elbow': (0.50, 0.10, 1.10), 'wrist': (0.53, -0.10, 0.90),
                  'fingers': (0.55, -0.20, 0.72),
                  'knee': (0.44, -0.05, 0.55), 'ankle': (0.42, 0.09, 0.18), 'toe': (0.55, -0.15, 0.05)},
        'weigh': 'mob', 'unweld': True,
        'mob': {'arm_x': 0.30, 'arm_r': (0.14, 0.14, 0.10), 'head': 9.0, 'head_x': 0.0, 'head_back': 0.0,
                'shoulder_x': 0.24, 'kilt': 0.30, 'thigh': 0.13, 'skirt': (0.18, -0.20, 0.95), 'hand_reach': 0.21},
        # The caged helm; then the left forearm and fist, which reach across the middle to the haft.
        'stiff': [((-0.29, -0.46, 1.46), (-0.30, -0.46, 1.66), 0.23, 'Head'),
                  ((0.28, -0.12, 1.36), (0.31, -0.24, 1.20), 0.13, 'Arm_L_Upper'),
                  ((0.30, -0.30, 1.12), (0.05, -0.52, 0.89), 0.18, 'Arm_L_Lower'),
                  ((-0.04, -0.54, 0.80), (-0.06, -0.57, 0.69), 0.13, 'Hand_L'),
                  ((-0.51, 0.14, 1.13), (-0.53, -0.10, 0.91), 0.17, 'Arm_R_Lower'),
                  ((-0.54, -0.12, 0.86), (-0.55, -0.17, 0.78), 0.12, 'Hand_R')],
        'cloth': [('Skirt_1', 'Hips', (-0.02, -0.27, 0.90), (-0.02, -0.29, 0.65)),
                  ('Skirt_2', 'Skirt_1', (-0.02, -0.29, 0.65), (-0.02, -0.31, 0.42))],
        'grips': {'R': (-0.54, -0.15, 0.81)},
        'stance': {'sink': 0.0, 'lean': 0.0},
        # The haft runs from the left fist through the right one to the head.
        'blades': [{'side': 'R', 'file': 'Axe', 'grip': 0.52, 'blade': (-0.78, 0.63, 0.05),
                    'face': (0.707, -0.707, 0.0)}],
    },
    'bm_einherjar': {
        'body': 'Einherjar3D', 'height': 1.85, 'facing': -1, 'recentre': (0.21, 0.2),
        'joints': {'pelvis': (-0.01, -0.02, 1.0), 'waist': (-0.01, -0.02, 1.12), 'chest': (-0.01, 0.0, 1.32),
                   'neck': (-0.03, 0.0, 1.52), 'head_top': (-0.03, -0.02, 1.88),
                   'shoulder': (0.18, 0.02, 1.45), 'elbow': (0.31, 0.0, 1.20), 'wrist': (0.40, -0.10, 1.04),
                   'fingers': (0.44, -0.14, 0.92),
                   'hip': (0.09, -0.02, 0.98), 'knee': (0.09, -0.14, 0.61), 'ankle': (0.11, -0.06, 0.20),
                   'toe': (0.11, -0.16, 0.03)},
        'right': {'shoulder': (0.21, 0.0, 1.45), 'elbow': (0.25, 0.04, 1.18), 'wrist': (0.32, 0.0, 1.02),
                  'fingers': (0.34, -0.04, 0.91),
                  'knee': (0.17, -0.12, 0.61), 'ankle': (0.08, -0.04, 0.25), 'toe': (0.06, -0.12, 0.09)},
        'weigh': 'mob',
        'mob': {'arm_x': 0.17, 'arm_r': (0.07, 0.085, 0.10), 'head': 9.0, 'head_x': 0.0, 'head_back': 0.0,
                'shoulder_x': 0.14, 'kilt': 0.25, 'thigh': 0.08, 'skirt': (0.30, 0.02, 1.02), 'hand_reach': 0.20},
        'stiff': [((-0.03, -0.04, 1.62), (-0.03, -0.03, 1.84), 0.18, 'Head')],
        'boxes': [((0.12, 0.10, 1.12), (0.90, 0.80, 1.90), 'Chest')],                              # the wing
        'cloth': [('Skirt_1', 'Hips', (0, -0.14, 1.0), (0, -0.16, 0.70)),
                  ('Skirt_2', 'Skirt_1', (0, -0.16, 0.70), (0, -0.18, 0.40))],
        'grips': {'R': (-0.33, -0.02, 0.95)},
        'stance': {'sink': 0.0, 'lean': 0.0},
        'blades': [{'side': 'R', 'file': 'Spear', 'grip': 0.445, 'blade': (-0.75, -0.45, -0.48),
                    'face': (0.707, -0.707, 0.0)}],
        'shield': {'file': 'Shield', 'side': 'L', 'normal': (0.35, -0.94, 0.0), 'out': 0.08, 'raise': 0.06},
    },
    # Batch 4c.
    'm_imp': {
        'body': 'FelImp3D', 'height': 1.1, 'facing': -1,
        'joints': {'pelvis': (0.0, 0.06, 0.88), 'waist': (0.0, 0.05, 1.01), 'chest': (0.0, 0.03, 1.17),
                   'neck': (0.0, 0.0, 1.36), 'head_top': (0.0, -0.08, 1.70),
                   'shoulder': (0.24, 0.02, 1.28), 'elbow': (0.34, 0.03, 1.07), 'wrist': (0.47, -0.04, 0.79),
                   'fingers': (0.52, -0.11, 0.55),
                   'hip': (0.13, 0.05, 0.85), 'knee': (0.26, -0.09, 0.52), 'ankle': (0.19, 0.11, 0.22),
                   'toe': (0.29, -0.12, 0.04)},
        'weigh': 'mob',
        'mob': {'arm_x': 0.22, 'arm_r': (0.08, 0.11, 0.12), 'head': 1.36, 'head_x': 0.20, 'head_back': 0.12,
                'shoulder_x': 0.19, 'kilt': 0.40, 'thigh': 0.09, 'skirt': (0.24, -0.02, 0.92)},
        # The jaws; each long ear and horn; the spiked bracers, whose points reach toward the belt; then the tail, traced
        # round its curl to the barb.
        'stiff': [((0.0, -0.21, 1.38), (0.0, -0.20, 1.52), 0.10, 'Head'),
                  ((0.39, -0.02, 0.98), (0.46, -0.06, 0.80), 0.15, 'Arm_L_Lower'),
                  ((-0.39, -0.02, 0.98), (-0.46, -0.06, 0.80), 0.15, 'Arm_R_Lower'),
                  ((0.11, -0.05, 1.50), (0.30, -0.06, 1.69), 0.07, 'Head'),
                  ((-0.11, -0.05, 1.50), (-0.30, -0.06, 1.69), 0.07, 'Head'),
                  ((0.09, -0.04, 1.68), (0.27, 0.0, 1.89), 0.08, 'Head'),
                  ((-0.09, -0.04, 1.68), (-0.27, 0.0, 1.89), 0.08, 'Head'),
                  ((0.0, 0.21, 0.85), (0.0, 0.23, 0.72), 0.045, 'Tail'),
                  ((0.0, 0.23, 0.72), (0.04, 0.25, 0.6), 0.05, 'Tail'),
                  ((0.04, 0.25, 0.6), (0.12, 0.23, 0.47), 0.055, 'Tail'),
                  ((0.12, 0.23, 0.47), (0.2, 0.28, 0.39), 0.055, 'Tail'),
                  ((0.2, 0.28, 0.39), (0.32, 0.26, 0.32), 0.055, 'Tail'),
                  ((0.32, 0.26, 0.32), (0.45, 0.245, 0.295), 0.055, 'Tail'),
                  ((0.45, 0.245, 0.295), (0.58, 0.195, 0.3), 0.055, 'Tail'),
                  ((0.58, 0.195, 0.3), (0.7, 0.155, 0.37), 0.055, 'Tail'),
                  ((0.7, 0.155, 0.37), (0.73, 0.152, 0.47), 0.055, 'Tail'),
                  ((0.73, 0.152, 0.47), (0.72, 0.155, 0.58), 0.055, 'Tail'),
                  ((0.72, 0.155, 0.58), (0.68, 0.155, 0.69), 0.085, 'Tail')],
        'boxes': [((0.24, 0.085, 1.15), (0.90, 0.40, 1.80), 'Wing_L'),
                  ((-0.90, 0.085, 1.15), (-0.24, 0.40, 1.80), 'Wing_R')],
        'cloth': [('Skirt_1', 'Hips', (0, -0.10, 0.88), (0, -0.11, 0.66)),
                  ('Skirt_2', 'Skirt_1', (0, -0.11, 0.66), (0, -0.12, 0.44)),
                  ('Wing_L', 'Chest', (0.20, 0.15, 1.32), (0.50, 0.17, 1.56)),
                  ('Wing_R', 'Chest', (-0.20, 0.15, 1.32), (-0.50, 0.17, 1.56)),
                  ('Tail', 'Hips', (0.0, 0.17, 0.89), (0.30, 0.27, 0.40))],
        # Crouched and leaning in, both clawed hands held out before it as it holds its fire in the painting.
        'stance': {'sink': 0.09, 'lean': 16.0,
                   'foot_L': (0.07, 0.12, 0.0), 'foot_R': (-0.05, -0.16, 0.0), 'turn_L': -30.0, 'turn_R': -28.0,
                   'arm_R': {'upper': (-0.40, -0.45, -0.80), 'fore': (-0.05, -0.94, 0.34)},
                   'arm_L': {'upper': (0.42, -0.34, -0.84), 'fore': (-0.42, -0.90, -0.06)}},
    },
    'bm_wraith': {
        'body': 'LanternWraith3D', 'height': 1.8, 'facing': -1, 'recentre': (0.07, 0.0),
        'joints': {'pelvis': (0.03, 0.04, 0.98), 'waist': (0.02, 0.04, 1.10), 'chest': (0.0, 0.05, 1.30),
                   'neck': (-0.07, 0.01, 1.56), 'head_top': (-0.10, -0.03, 1.88),
                   'shoulder': (0.19, 0.05, 1.47), 'elbow': (0.33, -0.05, 1.26), 'wrist': (0.43, -0.25, 1.40),
                   'fingers': (0.50, -0.33, 1.58),
                   'hip': (0.10, 0.03, 0.95), 'knee': (0.12, 0.02, 0.55), 'ankle': (0.13, 0.05, 0.14),
                   'toe': (0.14, -0.12, 0.03)},
        'right': {'shoulder': (0.19, 0.06, 1.41), 'elbow': (0.29, 0.08, 1.20), 'wrist': (0.42, -0.02, 1.10),
                  'fingers': (0.52, -0.09, 1.03),
                  'knee': (0.12, 0.02, 0.55), 'ankle': (0.13, 0.05, 0.14), 'toe': (0.14, -0.12, 0.03)},
        'weigh': 'mob', 'unweld': True,
        # It floats: no legs under the robe.
        'mob': {'arm_x': 0.21, 'arm_r': (0.13, 0.15, 0.12), 'head': 1.58, 'head_x': 0.26, 'head_back': 0.25,
                'shoulder_x': 0.22, 'kilt': 0.0, 'thigh': 0.09, 'skirt': (0.30, 0.20, 1.02), 'hand_reach': 0.24,
                'legless': True},
        # The skull in its hood, the lantern in the ribs, the raised hand and the loops of chain hung from it.
        'stiff': [((-0.11, -0.08, 1.66), (-0.11, -0.06, 1.80), 0.15, 'Head'),
                  ((0.01, -0.05, 1.18), (0.01, -0.05, 1.40), 0.11, 'Chest'),
                  ((0.46, -0.29, 1.48), (0.50, -0.36, 1.62), 0.10, 'Hand_L'),
                  ((0.55, -0.30, 1.24), (0.48, -0.30, 1.44), 0.11, 'Hand_L')],
        # Each sleeve hangs from its forearm and goes with it.
        'boxes': [((0.26, -0.45, 0.82), (0.80, 0.08, 1.30), 'Arm_L_Lower'),
                  ((-0.70, -0.30, 0.82), (-0.24, 0.30, 1.14), 'Arm_R_Lower')],
        'cloth': [('Skirt_1', 'Hips', (0.03, 0.0, 1.0), (0.03, -0.01, 0.62)),
                  ('Skirt_2', 'Skirt_1', (0.03, -0.01, 0.62), (0.03, -0.02, 0.25))],
        # The sickle stays in the closed right fist, its hook raised outward as painted.
        'grips': {'R': (-0.49, -0.08, 1.06)},
        'stance': {'sink': 0.0, 'lean': 0.0},
        'blades': [{'side': 'R', 'file': 'Sickle', 'grip': 0.75, 'blade': (-0.66, -0.35, 0.66),
                    'face': (0.707, -0.707, 0.0)}],
    },
    'bm_whelp': {
        'body': 'ObsidianWhelp3D', 'height': 1.25, 'facing': -1,
        # A level body: hips at the back, chest and neck forward (-y), the forelegs as its arms.
        'joints': {'pelvis': (0.0, -0.02, 0.63), 'waist': (0.0, -0.19, 0.70), 'chest': (0.0, -0.37, 0.79),
                   'neck': (0.0, -0.68, 0.90), 'head_top': (0.0, -1.02, 0.95),
                   'shoulder': (0.20, -0.45, 0.74), 'elbow': (0.27, -0.44, 0.59), 'wrist': (0.27, -0.66, 0.52),
                   'fingers': (0.25, -0.80, 0.45),
                   'hip': (0.15, -0.02, 0.62), 'knee': (0.22, -0.23, 0.45), 'ankle': (0.22, -0.02, 0.27),
                   'toe': (0.24, -0.17, 0.06)},
        'right': {'knee': (0.22, -0.23, 0.48), 'ankle': (0.22, -0.02, 0.34), 'toe': (0.24, -0.17, 0.16)},
        'weigh': 'beast',
        'beast': {'wing_x': (0.13, 0.27), 'wing_z': (0.82, 0.95), 'wing_joint': (0.34, 0.60),
                  'neck': (-0.62, -0.80), 'head_floor': 0.62, 'head_x': 0.27,
                  'jaw': ((-0.868, 0.892), (-1.06, 0.775)),      # the line between the jaws (y, z)
                  'arm_y': -0.30, 'arm_r': 0.17, 'leg_r': 0.17, 'tail': 0.06},
        'cloth': [('Jaw', 'Head', (0.0, -0.85, 0.885), (0.0, -1.02, 0.73)),
                  ('Tail_1', 'Hips', (0.0, 0.12, 0.58), (0.0, 0.48, 0.47)),
                  ('Tail_2', 'Tail_1', (0.0, 0.48, 0.47), (0.0, 0.82, 0.56)),
                  ('Tail_3', 'Tail_2', (0.0, 0.82, 0.56), (0.0, 1.13, 0.62)),
                  ('Wing_L_1', 'Chest', (0.14, -0.30, 0.95), (0.45, -0.40, 1.48)),
                  ('Wing_L_2', 'Wing_L_1', (0.45, -0.40, 1.48), (1.10, -0.04, 1.86)),
                  ('Wing_R_1', 'Chest', (-0.14, -0.30, 0.95), (-0.45, -0.40, 1.48)),
                  ('Wing_R_2', 'Wing_R_1', (-0.45, -0.40, 1.48), (-1.10, -0.04, 1.86))],
        'stance': {'sink': 0.0, 'lean': 0.0},
    },
    'bm_shard': {
        'body': 'VoidShardling3D', 'height': 1.45, 'facing': -1,
        'joints': {'pelvis': (0.0, 0.0, 0.78), 'waist': (0.0, 0.0, 0.94), 'chest': (0.0, 0.0, 1.22),
                   'neck': (0.0, 0.0, 1.30), 'head_top': (0.0, 0.0, 1.76),
                   'shoulder': (0.36, 0.0, 1.17), 'elbow': (0.53, 0.02, 0.96), 'wrist': (0.63, -0.04, 0.68),
                   'fingers': (0.65, -0.18, 0.42),
                   'hip': (0.1, 0.0, 0.75), 'knee': (0.1, 0.0, 0.5), 'ankle': (0.1, 0.0, 0.2), 'toe': (0.1, -0.1, 0.05)},
        'omit': ('Chest', 'Leg_', 'Foot_'),             # it floats: no legs, and one bone for the whole trunk
        'weigh': 'shard',
        'shard': {'arm_x': (0.30, 0.42), 'arm_z': (1.08, 1.22), 'head_z': (1.30, 1.48), 'head_x': (0.30, 0.45)},
        'cloth': [('Tail_1', 'Hips', (0.0, 0.0, 0.76), (0.0, 0.0, 0.55)),
                  ('Tail_2', 'Tail_1', (0.0, 0.0, 0.55), (0.0, 0.02, 0.33)),
                  ('Tail_3', 'Tail_2', (0.0, 0.02, 0.33), (0.08, 0.0, 0.03)),
                  ('Fx_Shards', 'Torso', (0.0, 0.0, 1.10), (0.0, 0.0, 1.30))],
        'stance': {'sink': 0.0, 'lean': 0.0},
        # The chips that float round it, measured off the painting: (x, y, z, long, wide, lean from upright toward +x).
        'chips': [(0.58, -0.05, 1.54, 0.18, 0.072, 43), (0.18, -0.14, 0.38, 0.175, 0.072, 33),
                  (-0.31, -0.10, 0.37, 0.125, 0.050, 17), (-0.51, 0.02, 1.47, 0.100, 0.042, -29),
                  (0.32, -0.22, 0.94, 0.097, 0.042, 27), (0.72, -0.08, 0.78, 0.090, 0.034, 30),
                  (-0.23, -0.16, 0.54, 0.083, 0.037, -15), (0.17, 0.10, 1.83, 0.070, 0.030, 27),
                  (0.36, 0.12, 0.74, 0.058, 0.030, 16), (-0.59, -0.06, 0.79, 0.065, 0.026, 9),
                  (0.60, 0.08, 1.30, 0.040, 0.019, 43), (0.07, -0.12, 0.28, 0.040, 0.019, 21)],
    },
    # Batch 4d: bodies that are no biped, each with a skeleton of its own ('trunk' and 'limbs'). The joints were read
    # off the slim models. A limb is (bone names, parent, joints from root to tip, radius, blend into the trunk).
    'm_hound': {
        'body': 'm_hound', 'height': 1.05, 'facing': -1, 'weigh': 'limbs', 'shares': 'hound', 'floor': 0.14,
        'trunk': [('Hips', 'Facing', (0.0, 0.78, 1.08), (0.0, 0.38, 1.15)),
                  ('Torso', 'Hips', (0.0, 0.38, 1.15), (0.0, -0.12, 1.18)),
                  ('Chest', 'Torso', (0.0, -0.12, 1.18), (0.0, -0.90, 1.22)),
                  ('Head', 'Chest', (0.0, -0.95, 1.22), (0.0, -1.50, 1.12)),
                  ('Jaw', 'Head', (0.0, -1.22, 1.01), (0.02, -1.48, 0.80))],
        'limbs': [
            (('Leg_FR_Upper', 'Leg_FR_Lower', 'Foot_FR'), 'Chest',
             [(-0.30, -0.50, 1.05), (-0.46, -0.52, 0.55), (-0.50, -0.92, 0.18), (-0.64, -1.22, 0.05)],
             [0.22, 0.16, 0.20], 0.30),
            (('Leg_FL_Upper', 'Leg_FL_Lower', 'Foot_FL'), 'Chest',
             [(0.28, -0.42, 1.05), (0.42, -0.34, 0.57), (0.45, -0.66, 0.17), (0.59, -0.96, 0.04)],
             [0.22, 0.16, 0.20], 0.30),
            (('Leg_BR_Upper', 'Leg_BR_Lower', 'Foot_BR'), 'Hips',
             [(-0.22, 0.82, 1.03), (-0.32, 0.68, 0.68), (-0.34, 0.88, 0.38), (-0.61, 0.62, 0.05)],
             [0.24, 0.17, 0.19], 0.26),
            (('Leg_BL_Upper', 'Leg_BL_Lower', 'Foot_BL'), 'Hips',
             [(0.22, 0.88, 1.03), (0.32, 0.83, 0.68), (0.38, 1.05, 0.38), (0.62, 0.83, 0.05)],
             [0.24, 0.17, 0.19], 0.26),
            (('Tail_1', 'Tail_2', 'Tail_3'), 'Hips',
             [(0.04, 0.95, 1.22), (0.10, 1.14, 1.12), (0.26, 1.38, 0.84), (0.45, 1.53, 0.45)],
             [0.17, 0.22, 0.22], 0.14)],
        'sockets': {'R_equip_joint': ('Jaw', 0.5), 'L_equip_joint': ('Head', 0.9), 'head_joint': ('Head', 0.55),
                    'chest_fx_joint': ('Chest', 0.4)},
    },
    'm_spider': {
        'body': 'm_spider', 'height': 1.15, 'facing': -1, 'weigh': 'limbs', 'shares': 'spider',
        'trunk': [('Hips', 'Facing', (0.0, 0.05, 0.72), (0.0, -0.12, 0.90)),
                  ('Torso', 'Hips', (0.0, -0.12, 0.90), (0.0, -0.38, 1.18)),
                  ('Head', 'Torso', (0.0, -0.40, 1.22), (0.0, -0.66, 1.30)),
                  ('Abdomen', 'Hips', (0.0, 0.08, 0.70), (0.0, 0.75, 0.45)),
                  ('Fx_Venom', 'Head', (0.0, -0.70, 1.05), (0.0, -0.72, 0.92))],
        # Nine legs, as the generator made it: five on its right, four on its left.
        'limbs': [(tuple('Leg_%s_%d' % (tag, i) for i in (1, 2, 3)), parent, joints, 0.11, 0.10) for tag, parent, joints in (
            ('R1', 'Torso', [(-0.24, -0.37, 1.12), (-0.40, -0.27, 1.47), (-0.55, -0.59, 1.71), (-0.60, -0.97, 1.49)]),
            ('L1', 'Torso', [(0.28, -0.33, 1.20), (0.26, -0.25, 1.50), (0.29, -0.55, 1.83), (0.22, -0.97, 1.79)]),
            ('R2', 'Torso', [(-0.25, -0.30, 1.02), (-0.52, -0.37, 1.27), (-0.69, -0.64, 1.08), (-0.63, -0.72, 0.76)]),
            ('L2', 'Torso', [(0.25, -0.30, 1.20), (0.47, -0.26, 1.33), (0.66, -0.48, 1.13), (0.56, -0.61, 0.88)]),
            ('R3', 'Hips', [(-0.18, -0.19, 0.75), (-0.42, -0.39, 0.68), (-0.57, -0.58, 0.22), (-0.66, -0.73, 0.03)]),
            ('L3', 'Hips', [(0.13, -0.17, 0.78), (0.43, -0.28, 0.68), (0.59, -0.43, 0.21), (0.70, -0.56, 0.03)]),
            ('R4', 'Hips', [(-0.17, -0.04, 0.68), (-0.46, 0.00, 0.64), (-0.67, 0.01, 0.19), (-0.81, -0.01, 0.03)]),
            ('L4', 'Hips', [(0.17, 0.04, 0.68), (0.50, 0.19, 0.73), (0.68, 0.33, 0.20), (0.80, 0.45, 0.04)]),
            ('R5', 'Hips', [(-0.16, 0.06, 0.63), (-0.40, 0.29, 0.63), (-0.47, 0.48, 0.22), (-0.47, 0.64, 0.03)]))],
        'sockets': {'R_equip_joint': ('Head', 0.9), 'L_equip_joint': ('Head', 0.9), 'head_joint': ('Head', 0.55),
                    'chest_fx_joint': ('Torso', 0.4)},
    },
    'm_rats': {
        'body': 'm_rats', 'facing': -1, 'weigh': 'limbs', 'shares': 'rat', 'floor': 0.22,
        'trunk': [('Body_1', 'Facing', (0.0, 0.85, 0.90), (0.0, -0.10, 1.02)),
                  ('Body_2', 'Body_1', (0.0, -0.10, 1.02), (0.0, -1.02, 1.06)),
                  ('Head', 'Body_2', (0.0, -1.05, 1.06), (0.0, -1.85, 0.90))],
        'limbs': [
            (('Leg_1_1', 'Leg_1_2'), 'Body_2', [(0.36, -0.62, 0.82), (0.50, -0.98, 0.32), (0.67, -1.46, 0.05)],
             [0.22, 0.20], 0.25),
            (('Leg_2_1', 'Leg_2_2'), 'Body_2', [(-0.36, -0.62, 0.82), (-0.55, -1.02, 0.24), (-0.64, -1.52, 0.05)],
             [0.22, 0.20], 0.25),
            (('Leg_3_1', 'Leg_3_2'), 'Body_1', [(-0.36, 0.45, 0.76), (-0.49, 0.82, 0.22), (-0.50, 1.12, 0.07)],
             [0.24, 0.19], 0.25),
            (('Leg_4_1', 'Leg_4_2'), 'Body_1', [(0.36, 0.62, 0.80), (0.50, 0.88, 0.24), (0.81, 0.79, 0.05)],
             [0.24, 0.19], 0.25),
            (('Tail_1', 'Tail_2', 'Tail_3', 'Tail_4', 'Tail_5'), 'Body_1',
             [(0.04, 1.02, 1.03), (0.17, 1.42, 0.91), (0.17, 1.85, 1.11), (-0.20, 1.91, 1.48), (-0.35, 1.89, 1.73),
              (-0.28, 2.09, 1.89)],
             [0.18, 0.14, 0.14, 0.14, 0.14], 0.12)],
        # The swarm as painted: one rat in front, one pouncing behind it, one above and behind that faces the other way.
        # (tag, where, turn about the vertical, pitch, size)
        'swarm': [('C', (0.14, -0.14, 0.0), 0, 0, 0.31), ('A', (-0.40, 0.23, 0.36), 0, -14, 0.29),
                  ('B', (-0.37, 0.76, 0.66), 127, -8, 0.26)],
        'sockets': {'R_equip_joint': ('Head_C', 0.9), 'L_equip_joint': ('Head_A', 0.9), 'head_joint': ('Head_C', 0.55),
                    'chest_fx_joint': ('Body_C_1', 0.6)},
    },
    'm_bats': {
        'body': 'm_bats', 'facing': -1, 'weigh': 'limbs', 'shares': 'bat',
        'trunk': [('Body', 'Facing', (0.0, 0.15, 0.42), (0.0, -0.12, 0.48)),
                  ('Head', 'Body', (0.0, -0.14, 0.48), (0.0, -0.52, 0.45)),
                  ('Wing_L_1', 'Body', (0.18, -0.05, 0.58), (0.56, -0.10, 1.18)),
                  ('Wing_L_2', 'Wing_L_1', (0.56, -0.10, 1.18), (1.28, -0.02, 1.86)),
                  ('Wing_R_1', 'Body', (-0.18, -0.05, 0.58), (-0.66, -0.10, 1.04)),
                  ('Wing_R_2', 'Wing_R_1', (-0.66, -0.10, 1.04), (-1.28, -0.02, 1.82))],
        'limbs': [],
        'swarm': [('A', (0.07, -0.28, 0.14), 0, 0, 0.40), ('B', (-0.57, 0.07, 0.70), 0, 0, 0.37),
                  ('C', (-0.32, 0.96, 0.52), 0, 0, 0.26)],
        'sockets': {'R_equip_joint': ('Head_A', 0.9), 'L_equip_joint': ('Head_B', 0.9), 'head_joint': ('Head_A', 0.55),
                    'chest_fx_joint': ('Body_A', 0.5)},
    },
    'm_ooze': {
        # The generator kept the painting's view as the front, so its mouth and arms point to its own right: turn it.
        'body': 'm_ooze', 'height': 1.5, 'facing': -1, 'turn': 90, 'weigh': 'limbs', 'shares': 'ooze',
        # The tongue hangs close above the lower hand, and must not be taken for part of it.
        'spare': lambda p: smooth(1.11, 1.17, p.z) * smooth(-0.26, -0.40, p.y),
        'trunk': [('Hips', 'Facing', (0.0, 0.0, 0.30), (0.0, 0.0, 0.72)),
                  ('Torso', 'Hips', (0.0, 0.0, 0.72), (0.0, 0.0, 1.03)),
                  ('Chest', 'Torso', (0.0, 0.0, 1.03), (0.0, -0.03, 1.30)),
                  ('Head', 'Chest', (0.0, -0.05, 1.32), (0.0, -0.40, 1.58)),
                  ('Fx_Spit', 'Head', (0.0, -0.45, 1.42), (0.0, -0.55, 1.36))],
        'limbs': [
            (('Arm_L_Upper', 'Arm_L_Lower', 'Hand_L'), 'Chest',
             [(0.06, 0.30, 1.35), (0.21, 0.45, 1.63), (0.42, 0.17, 1.78), (0.54, 0.00, 1.83)], [0.20, 0.18, 0.21], 0.20),
            (('Arm_R_Upper', 'Arm_R_Lower', 'Hand_R'), 'Chest',
             [(-0.10, -0.26, 0.82), (-0.05, -0.50, 0.82), (0.09, -0.69, 0.96), (0.21, -0.79, 1.06)],
             [0.20, 0.19, 0.22], 0.20)],
        'sockets': {'R_equip_joint': ('Hand_R', 0.5), 'L_equip_joint': ('Hand_L', 0.5), 'head_joint': ('Head', 0.55),
                    'chest_fx_joint': ('Chest', 0.4)},
    },
}


# The hanging cloth of an armoured hero: a tabard and a cape.
CLOTH = [('Skirt_1', 'Hips', (0, -0.17, 1.0), (0, -0.18, 0.74)),
         ('Skirt_2', 'Skirt_1', (0, -0.18, 0.74), (0, -0.19, 0.46)),
         ('Cape_1', 'Chest', (0, 0.13, 1.50), (0, 0.22, 0.94)),
         ('Cape_2', 'Cape_1', (0, 0.22, 0.94), (0, 0.25, 0.36))]


def smooth(a, b, x):
    t = min(max((x - a) / (b - a), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def segment_distance(p, a, b):
    ab = b - a
    t = min(max((p - a).dot(ab) / max(ab.length_squared, 1e-9), 0.0), 1.0)
    return (p - a - ab * t).length


def load(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(path))
    new = [o for o in bpy.data.objects if o not in before]
    obj = next(o for o in new if o.type == 'MESH')
    obj.data.transform(obj.matrix_world)
    obj.parent = None
    obj.matrix_world = Matrix.Identity(4)
    for o in new:
        if o is not obj:
            bpy.data.objects.remove(o)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(obj.data)
    bm.free()
    if obj.data.has_custom_normals:
        bpy.context.view_layer.objects.active = obj
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    return obj


def cut(obj, spec):
    """Remove the baked-on hip sword, the scraps it leaves, and close the holes."""
    line = [Vector(p) for p in spec['cut_line']]
    lo, hi = (Vector(p) for p in spec['cut_box'])
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    gone = [v for v in bm.verts
            if all(lo[i] <= v.co[i] <= hi[i] for i in range(3))
            or min(segment_distance(v.co, a, b) for a, b in zip(line, line[1:])) < spec['cut_radius']]
    bmesh.ops.delete(bm, geom=gone, context='VERTS')
    seen, islands = set(), []
    for v in bm.verts:
        if v in seen:
            continue
        stack, island = [v], []
        seen.add(v)
        while stack:
            a = stack.pop()
            island.append(a)
            for e in a.link_edges:
                b = e.other_vert(a)
                if b not in seen:
                    seen.add(b)
                    stack.append(b)
        islands.append(island)
    islands.sort(key=len, reverse=True)
    scraps = [v for island in islands[1:] if len(island) < 400 for v in island]
    bmesh.ops.delete(bm, geom=scraps, context='VERTS')
    edges = [e for e in bm.edges if e.is_boundary]
    bmesh.ops.holes_fill(bm, edges=edges, sides=0)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    print('CUT', len(gone), 'sword verts,', len(scraps), 'scrap verts,', len(islands), 'pieces')
    bm.to_mesh(obj.data)
    bm.free()


def colours(obj, albedo):
    """One sRGB colour per vertex, read from the texture."""
    image = bpy.data.images.load(str(albedo))
    w, h = image.size
    data = np.empty(w * h * 4, dtype=np.float32)
    image.pixels.foreach_get(data)
    data = data.reshape(h, w, 4)
    me = obj.data
    uv = me.uv_layers.active.data
    out = [None] * len(me.vertices)
    for loop in me.loops:
        if out[loop.vertex_index] is None:
            u, v = uv[loop.index].uv
            out[loop.vertex_index] = data[min(h - 1, int((v % 1.0) * h)), min(w - 1, int((u % 1.0) * w)), :3]
    return out


def weigh(obj, J, albedo):
    """Weights by body region: each region blends along its own chain of bones, then neighbours are averaged."""
    me = obj.data
    col = colours(obj, albedo)
    near = [[] for _ in me.vertices]
    for e in me.edges:
        a, b = e.vertices
        near[a].append(b)
        near[b].append(a)

    def red(i):
        c = col[i]
        return c is not None and c[0] > 0.09 and c[0] > c[1] * 1.55 and c[0] > c[2] * 1.35

    cape = [(red(i) and v.co.y > 0.045 and v.co.z < 1.6) or (v.co.y > 0.155 and v.co.z < 1.55)
            or (abs(v.co.x) > 0.37 and v.co.z < 0.9 and v.co.y > -0.03) for i, v in enumerate(me.vertices)]
    cape = [c and me.vertices[i].co.z > 0.25 for i, c in enumerate(cape)]        # below that is all boot
    for _ in range(6):
        cape = [(sum(cape[j] for j in near[i]) + 2 * cape[i]) * 2 > len(near[i]) + 2
                and me.vertices[i].co.z > 0.25 for i in range(len(cape))]

    weights = []
    for i, v in enumerate(me.vertices):
        p = v.co
        side = 'L' if p.x >= 0 else 'R'
        m = Vector((abs(p.x), p.y, p.z))                 # mirrored onto the left
        sh, el, wr, fi = (Vector(J[n]) for n in ('shoulder', 'elbow', 'wrist', 'fingers'))
        w = {}

        def add(bone, value):
            if value > 1e-4:
                w[bone] = w.get(bone, 0.0) + value

        upper_d, fore_d, hand_d = segment_distance(m, sh, el), segment_distance(m, el, wr), segment_distance(m, wr, fi)
        arm = (not cape[i] and abs(p.x) > 0.245 and 0.74 < p.z < 1.47
               and (upper_d < 0.165 or fore_d < 0.15 or hand_d < 0.11) and (p.y < 0.13 or min(upper_d, fore_d) < 0.09))
        pauldron = not cape[i] and abs(p.x) > 0.19 and 1.36 <= p.z < 1.80 and p.y < 0.17

        if cape[i]:
            z = p.z
            chest = smooth(1.30, 1.52, z)
            low = 1 - smooth(0.82, 1.08, z)
            add('Chest', chest)
            add('Cape_2', (1 - chest) * low)
            add('Cape_1', (1 - chest) * (1 - low))
        elif arm:
            # How far down the arm: blend across the elbow and the wrist.
            fore = smooth(-0.05, 0.05, (m - el).dot((wr - sh).normalized()))
            hand = smooth(-0.025, 0.035, (m - wr).dot((fi - el).normalized()))
            add('Arm_%s_Upper' % side, (1 - fore) * (1 - hand))
            add('Arm_%s_Lower' % side, fore * (1 - hand))
            add('Hand_%s' % side, hand)
        elif pauldron:
            out = smooth(0.20, 0.40, abs(p.x)) * 0.62
            add('Arm_%s_Upper' % side, out)
            add('Chest', 1 - out)
        elif p.z > 1.60 and abs(p.x) < 0.17 and p.y < 0.11:
            head = smooth(1.615, 1.665, p.z)
            add('Head', head)
            add('Chest', 1 - head)
        elif p.z < 1.035 and red(i) and p.y < -0.05 and abs(p.x) < 0.18:
            top = smooth(0.93, 1.04, p.z)
            low = 1 - smooth(0.62, 0.82, p.z)
            add('Hips', top)
            add('Skirt_2', (1 - top) * low)
            add('Skirt_1', (1 - top) * (1 - low))
        elif p.z < 1.03:
            hips = smooth(0.84, 1.03, p.z)
            middle = 1 - smooth(0.02, 0.10, abs(p.x))
            hips = max(hips, middle * smooth(0.72, 0.95, p.z))
            knee, ankle = J['knee'][2], J['ankle'][2]
            shin = 1 - smooth(knee - 0.05, knee + 0.06, p.z)
            foot = 1 - smooth(ankle - 0.02, ankle + 0.05, p.z)
            add('Hips', hips)
            add('Leg_%s_Upper' % side, (1 - hips) * (1 - shin))
            add('Leg_%s_Lower' % side, (1 - hips) * shin * (1 - foot))
            add('Foot_%s' % side, (1 - hips) * shin * foot)
        else:
            torso = smooth(1.03, 1.14, p.z)
            chest = smooth(1.20, 1.36, p.z)
            add('Hips', 1 - torso)
            add('Torso', torso * (1 - chest))
            add('Chest', torso * chest)
        total = sum(w.values()) or 1.0
        weights.append({k: x / total for k, x in w.items()} or {'Chest': 1.0})

    bind(obj, weights, near)


def bind(obj, weights, near):
    """Average each vertex's weights with its neighbours', then write the four strongest as vertex groups."""
    for _ in range(4):
        mixed = []
        for i in range(len(weights)):
            out = {k: x * 2.0 for k, x in weights[i].items()}
            for j in near[i]:
                for k, x in weights[j].items():
                    out[k] = out.get(k, 0.0) + x * 2.0 / max(1, len(near[i]))
            total = sum(out.values())
            mixed.append({k: x / total for k, x in out.items()})
        weights = mixed

    groups = {}
    for i, w in enumerate(weights):
        top = sorted(w.items(), key=lambda t: -t[1])[:4]
        total = sum(x for _, x in top)
        for bone, x in top:
            if bone not in groups:
                groups[bone] = obj.vertex_groups.new(name=bone)
            groups[bone].add([i], x / total, 'REPLACE')


def neighbours(me):
    near = [[] for _ in me.vertices]
    for e in me.edges:
        a, b = e.vertices
        near[a].append(b)
        near[b].append(a)
    return near


def weigh_robed(obj, J, albedo, spec, fingers):
    """Weights for a long coat: the cloth follows the spine, its own chains and a little of the legs; only what is not
    cloth and close to a leg bone follows the leg fully. The Wizard's coat is told apart from the trousers by being blue;
    the Priests are robed to the shins, so for them everything but skin is cloth."""
    robe = spec.get('robe', {})
    hem, floor = robe.get('hem', 0.19), robe.get('arm_floor', 0.82)
    blue_coat = robe.get('blue', True)
    has_cape = any(c[0].startswith('Cape') for c in spec['cloth'])
    me = obj.data
    col = colours(obj, albedo)
    near = neighbours(me)

    def is_blue(c):
        return c is not None and c[2] > 0.11 and c[2] > c[0] * 1.22

    def is_skin(c):
        return c is not None and c[0] > 0.25 and c[0] > c[2] * 1.08 and c[0] > c[1] * 1.1

    if blue_coat:
        blue = [is_blue(c) for c in col]
        for _ in range(5):                               # silver trim takes the label of the cloth around it
            blue = [(sum(blue[j] for j in near[i]) + 2 * blue[i]) * 2 > len(near[i]) + 2 for i in range(len(blue))]
    else:
        blue = [not is_skin(c) for c in col]             # "blue" reads as "is cloth" from here on

    sh, el, wr, fi, hp, kn, an, toe = (Vector(J[n]) for n in
                                       ('shoulder', 'elbow', 'wrist', 'fingers', 'hip', 'knee', 'ankle', 'toe'))
    weights = []
    for i, v in enumerate(me.vertices):
        p = v.co
        side = 'L' if p.x >= 0 else 'R'
        m = Vector((abs(p.x), p.y, p.z))
        w = {}

        def add(bone, value):
            if value > 1e-4:
                w[bone] = w.get(bone, 0.0) + value

        upper_d, fore_d = segment_distance(m, sh, el), segment_distance(m, el, wr)
        hand_d = segment_distance(m, wr, fi + (fi - wr) * 1.3)
        leg_d = min(segment_distance(m, hp, kn) / 0.125, segment_distance(m, kn, an) / 0.115,
                    segment_distance(m, an, toe) / 0.12)
        arm = (abs(p.x) > 0.235 and floor < p.z < 1.47 and (upper_d < 0.15 or fore_d < 0.17 or hand_d < 0.09)
               and (p.y < 0.07 or min(upper_d, fore_d) < 0.085))
        cloth = hem < p.z < 1.50 and not arm and (                             # below the hem is all boot
            (blue_coat and blue[i]) or leg_d > 1.0 or (not blue_coat and p.z > hem + 0.1))
        cape = has_cape and cloth and (p.y > 0.055 or (abs(p.x) > 0.34 and p.z < 1.05))

        if i in fingers:
            add('Hand_%s' % fingers[i], 1.0)
        elif (hand_d < 0.075 and abs(p.x) > robe.get('hand_x', 0.40) and 0.80 < p.z < 1.03
              and (not blue[i] or (not blue_coat and hand_d < 0.045))):
            add('Hand_%s' % side, 1.0)
        elif arm:
            fore = smooth(-0.06, 0.06, (m - el).dot((wr - sh).normalized()))
            hand = smooth(-0.02, 0.03, (m - wr).dot((fi - wr).normalized()))
            # The hanging part of a wide sleeve stays with the upper arm, so it drapes instead of swinging out.
            drape = smooth(0.075, 0.17, fore_d) * 0.8 if blue[i] else 0.0
            add('Arm_%s_Upper' % side, (1 - fore) * (1 - hand) + fore * (1 - hand) * drape)
            add('Arm_%s_Lower' % side, fore * (1 - hand) * (1 - drape))
            add('Hand_%s' % side, hand)
        elif (p.z > 1.575 and abs(p.x) < 0.17 and p.y < robe.get('head_back', 0.14)
              and (not blue_coat or not blue[i] or p.z > 1.69)):
            head = smooth(1.575, 1.63, p.z)
            add('Head', head)
            add('Chest', 1 - head)
        elif abs(p.x) > 0.19 and 1.30 <= p.z < 1.60 and p.y < 0.12:
            out = smooth(0.20, 0.36, abs(p.x)) * 0.55
            add('Arm_%s_Upper' % side, out)
            add('Chest', 1 - out)
        elif cape:
            chest = smooth(1.22, 1.46, p.z)
            low = 1 - smooth(0.70, 1.00, p.z)
            hips = (1 - smooth(0.98, 1.16, p.z)) * smooth(0.82, 0.96, p.z) * 0.5
            add('Chest', chest)
            add('Hips', (1 - chest) * hips)
            add('Cape_2', (1 - chest) * (1 - hips) * low)
            add('Cape_1', (1 - chest) * (1 - hips) * (1 - low))
        elif cloth and p.z < 1.04:
            top = smooth(0.90, 1.06, p.z)
            low = 1 - smooth(0.52, 0.76, p.z)
            # The sides of the coat move with the leg beside them, so a stride does not push a leg through it.
            share = smooth(0.06, 0.17, abs(p.x)) * 0.55 * (1 - top)
            shin = 1 - smooth(kn.z - 0.08, kn.z + 0.08, p.z)
            add('Hips', top)
            add('Leg_%s_Upper' % side, share * (1 - shin))
            add('Leg_%s_Lower' % side, share * shin)
            add('Robe_2', (1 - top - share) * low)
            add('Robe_1', (1 - top - share) * (1 - low))
        elif p.z < 1.03:
            hips = smooth(0.84, 1.03, p.z)
            middle = 1 - smooth(0.02, 0.09, abs(p.x))
            hips = max(hips, middle * smooth(0.72, 0.95, p.z))
            shin = 1 - smooth(kn.z - 0.05, kn.z + 0.06, p.z)
            foot = 1 - smooth(an.z - 0.02, an.z + 0.05, p.z)
            add('Hips', hips)
            add('Leg_%s_Upper' % side, (1 - hips) * (1 - shin))
            add('Leg_%s_Lower' % side, (1 - hips) * shin * (1 - foot))
            add('Foot_%s' % side, (1 - hips) * shin * foot)
        else:
            torso = smooth(1.03, 1.14, p.z)
            chest = smooth(1.19, 1.34, p.z)
            add('Hips', 1 - torso)
            add('Torso', torso * (1 - chest))
            add('Chest', torso * chest)
        total = sum(w.values()) or 1.0
        weights.append({k: x / total for k, x in w.items()} or {'Chest': 1.0})

    bind(obj, weights, near)


def weigh_leather(obj, J, albedo, spec, fingers):
    """The Rogue: close leather, a short torn cape off the shoulders and a knife sheath slung across the seat."""
    me = obj.data
    near = neighbours(me)
    sh, el, wr, fi = (Vector(J[n]) for n in ('shoulder', 'elbow', 'wrist', 'fingers'))
    knee, ankle = J['knee'][2], J['ankle'][2]
    weights = []
    for i, v in enumerate(me.vertices):
        p = v.co
        side = 'L' if p.x >= 0 else 'R'
        m = Vector((abs(p.x), p.y, p.z))
        w = {}

        def add(bone, value):
            if value > 1e-4:
                w[bone] = w.get(bone, 0.0) + value

        upper_d, fore_d = segment_distance(m, sh, el), segment_distance(m, el, wr)
        hand_d = segment_distance(m, wr, fi + (fi - wr) * 0.4)
        arm = (abs(p.x) > 0.265 and 0.80 < p.z < 1.47 and (upper_d < 0.12 or fore_d < 0.12 or hand_d < 0.10)
               and (p.y < 0.06 or min(upper_d, fore_d) < 0.075))
        cape = not arm and p.y > 0.05 and 1.03 < p.z < 1.53 and abs(p.x) < 0.38
        sheath = any(segment_distance(p, Vector(a), Vector(b)) < r for a, b, r in spec.get('stiff', []))

        if i in fingers:
            add('Hand_%s' % fingers[i], 1.0)
        elif sheath:
            add('Hips', 1.0)
        elif arm:
            fore = smooth(-0.05, 0.05, (m - el).dot((wr - sh).normalized()))
            hand = smooth(-0.025, 0.035, (m - wr).dot((fi - wr).normalized()))
            add('Arm_%s_Upper' % side, (1 - fore) * (1 - hand))
            add('Arm_%s_Lower' % side, fore * (1 - hand))
            add('Hand_%s' % side, hand)
        elif cape:
            chest = smooth(1.32, 1.50, p.z)
            low = 1 - smooth(1.16, 1.32, p.z)
            add('Chest', chest)
            add('Cape_2', (1 - chest) * low)
            add('Cape_1', (1 - chest) * (1 - low))
        elif p.z > 1.56 and abs(p.x) < 0.17 and p.y < 0.16:
            head = smooth(1.57, 1.64, p.z)
            add('Head', head)
            add('Chest', 1 - head)
        elif abs(p.x) > 0.19 and 1.33 <= p.z < 1.62 and p.y < 0.10:
            out = smooth(0.20, 0.38, abs(p.x)) * 0.62
            add('Arm_%s_Upper' % side, out)
            add('Chest', 1 - out)
        elif p.z < 1.03:
            hips = smooth(0.84, 1.03, p.z)
            middle = 1 - smooth(0.02, 0.10, abs(p.x))
            hips = max(hips, middle * smooth(0.72, 0.95, p.z))
            shin = 1 - smooth(knee - 0.05, knee + 0.06, p.z)
            foot = 1 - smooth(ankle - 0.02, ankle + 0.05, p.z)
            add('Hips', hips)
            add('Leg_%s_Upper' % side, (1 - hips) * (1 - shin))
            add('Leg_%s_Lower' % side, (1 - hips) * shin * (1 - foot))
            add('Foot_%s' % side, (1 - hips) * shin * foot)
        else:
            torso = smooth(1.03, 1.14, p.z)
            chest = smooth(1.20, 1.36, p.z)
            add('Hips', 1 - torso)
            add('Torso', torso * (1 - chest))
            add('Chest', torso * chest)
        total = sum(w.values()) or 1.0
        weights.append({k: x / total for k, x in w.items()} or {'Chest': 1.0})

    bind(obj, weights, near)


def hanging_behind(me, c):
    """The cape: below the shoulders, the clump of each thin slice that stands clear behind the body."""
    P = np.array([v.co[:] for v in me.vertices])
    cape = (P[:, 2] >= c['merge']) & (P[:, 2] < c['top']) & (P[:, 1] > c['y'])
    cell = 0.022
    for low in np.arange(c['low'], c['merge'], 0.02):
        inside = np.where((P[:, 2] >= low) & (P[:, 2] < low + 0.02))[0]
        cells = {}
        for i in inside:
            cells.setdefault((int(P[i, 0] // cell), int(P[i, 1] // cell)), []).append(i)
        seen = set()
        for first in cells:
            if first in seen:
                continue
            seen.add(first)
            stack, clump = [first], []
            while stack:
                a, b = stack.pop()
                clump += cells[(a, b)]
                for n in ((a + da, b + db) for da in (-1, 0, 1) for db in (-1, 0, 1)):
                    if n in cells and n not in seen:
                        seen.add(n)
                        stack.append(n)
            if P[clump, 1].mean() > c['clear']:
                cape[clump] = True
    return [bool(x) for x in cape]


def per_side(J, right=None):
    """Each side's joints, both written as a left side (x positive). A model that keeps its painting's pose has limbs that
    do not mirror, so its spec gives the right side's own under 'right'."""
    return {'L': J, 'R': {**J, **(right or {})}}


def whole_hands(me, near, J, reach=0.27, right=None):
    """Every vertex of each hand, thumb and all: the mesh connected to the fingertips, out beyond the wrist."""
    hands, joints = {}, per_side(J, right)
    for side, sign in (('L', 1), ('R', -1)):
        wrist, tip = mirrored(joints[side]['wrist'], side), mirrored(joints[side]['fingers'], side)
        along = (tip - wrist).normalized()

        def beyond(i):
            d = me.vertices[i].co - wrist
            return d.dot(along) > 0.0 and d.length < reach and me.vertices[i].co.x * sign > 0

        start = min((i for i in range(len(me.vertices)) if beyond(i)), key=lambda i: (me.vertices[i].co - tip).length)
        stack, seen = [start], {start}
        while stack:
            for j in near[stack.pop()]:
                if j not in seen and beyond(j):
                    seen.add(j)
                    stack.append(j)
        for i in seen:
            hands[i] = (side, (me.vertices[i].co - wrist).dot(along))
        print('HAND', side, len(seen), 'verts')
    return hands


def weigh_plate(obj, J, albedo, spec, fingers):
    """Armour, fur and leather with a cape, a tabard or a kilt (batch 3b)."""
    o = spec['plate']
    me = obj.data
    near = neighbours(me)
    sh, el, wr, fi, hp, kn, an, toe = (Vector(J[n]) for n in
                                       ('shoulder', 'elbow', 'wrist', 'fingers', 'hip', 'knee', 'ankle', 'toe'))
    cape = [False] * len(me.vertices)
    if o['cape']:
        cape = hanging_behind(me, o['cape'])
        if 'wide' in o['cape']:                              # torn edges that hang out past the legs
            x, z = o['cape']['wide']
            cape = [c or (abs(v.co.x) > x and v.co.z < z) for c, v in zip(cape, me.vertices)]
        for _ in range(3):
            cape = [(sum(cape[j] for j in near[i]) + 2 * cape[i]) * 2 > len(near[i]) + 2
                    and me.vertices[i].co.z > o['cape']['low'] for i in range(len(cape))]

    reach_u, reach_f, reach_h = o.get('arm_r', (0.15, 0.15, 0.11))       # how far from its bones a sleeve reaches
    hands = whole_hands(me, near, J)
    sash = [False] * len(me.vertices)
    if o.get('green_sash'):
        sash = [c is not None and c[1] > c[0] * 1.07 and c[1] > c[2] * 1.0 and c[1] > 0.12 and v.co.z < 1.22
                for c, v in zip(colours(obj, albedo), me.vertices)]
        green = sash
        for _ in range(2):
            sash = [(sum(sash[j] for j in near[i]) + 2 * sash[i]) * 2 > len(near[i]) + 2 for i in range(len(sash))]
        sash = [s and (i not in hands or green[i]) for i, s in enumerate(sash)]
        print('SASH', sum(sash), 'verts')
    weights = []
    for i, v in enumerate(me.vertices):
        p = v.co
        side = 'L' if p.x >= 0 else 'R'
        m = Vector((abs(p.x), p.y, p.z))
        w = {}

        def add(bone, value):
            if value > 1e-4:
                w[bone] = w.get(bone, 0.0) + value

        upper_d, fore_d = segment_distance(m, sh, el), segment_distance(m, el, wr)
        hand_d = segment_distance(m, wr, fi + (fi - wr) * 0.4)
        leg_d = min(segment_distance(m, hp, kn) / o['thigh'], segment_distance(m, kn, an) / 0.12,
                    segment_distance(m, an, toe) / 0.12)
        arm = (not cape[i] and abs(p.x) > o['arm_x'] and o['floor'] < p.z < 1.47
               and (upper_d < reach_u or fore_d < reach_f or hand_d < reach_h)
               and (p.y < 0.12 or min(upper_d, fore_d) < 0.09))
        head = (p.z > o['head'] and abs(p.x) < 0.17 and p.y < o.get('head_back', 0.13)) or p.z > 1.80
        tabard = o.get('tabard')
        stiff = next((s for s in spec.get('stiff', [])
                      if segment_distance(p, Vector(s[0]), Vector(s[1])) < s[2]), None)

        if i in fingers:
            add('Hand_%s' % fingers[i], 1.0)
        elif sash[i]:
            share = smooth(0.06, 0.17, abs(p.x)) * 0.35 * (1 - smooth(0.90, 1.06, p.z))
            add('Hips', 1 - share)
            add('Leg_%s_Upper' % side, share)
        elif i in hands:
            hand = smooth(0.0, 0.035, hands[i][1])
            add('Hand_%s' % hands[i][0], hand)
            add('Arm_%s_Lower' % hands[i][0], 1 - hand)
        elif stiff:
            add(stiff[3] if len(stiff) > 3 else 'Hips', 1.0)
        elif cape[i]:
            chest = smooth(1.24, 1.48, p.z)
            low = 1 - smooth(0.80, 1.06, p.z)
            add('Chest', chest)
            add('Cape_2', (1 - chest) * low)
            add('Cape_1', (1 - chest) * (1 - low))
        elif arm:
            fore = smooth(-0.05, 0.05, (m - el).dot((wr - sh).normalized()))
            hand = smooth(-0.025, 0.035, (m - wr).dot((fi - wr).normalized()))
            add('Arm_%s_Upper' % side, (1 - fore) * (1 - hand))
            add('Arm_%s_Lower' % side, fore * (1 - hand))
            add('Hand_%s' % side, hand)
        elif head:
            up = smooth(o['head'], o['head'] + 0.045, p.z)
            add('Head', up)
            add('Chest', 1 - up)
        elif abs(p.x) > 0.19 and 1.36 <= p.z < 1.80 and p.y < 0.17:
            out = smooth(0.20, 0.40, abs(p.x)) * 0.62
            add('Arm_%s_Upper' % side, out)
            add('Chest', 1 - out)
        elif tabard and p.z < tabard[2] and abs(p.x) < tabard[0] and p.y < tabard[1]:
            top = smooth(tabard[2] - 0.11, tabard[2] + 0.02, p.z)
            low = 1 - smooth(0.56, 0.78, p.z)
            add('Hips', top)
            add('Skirt_2', (1 - top) * low)
            add('Skirt_1', (1 - top) * (1 - low))
        elif o['kilt'] < p.z < 1.04 and leg_d > 1.0:
            # Mail, tassets, fur and coat tails: they hang from the belt and give a little to the leg beside them.
            share = smooth(0.06, 0.17, abs(p.x)) * o.get('share', 0.55) * (1 - smooth(0.90, 1.06, p.z))
            add('Hips', 1 - share)
            add('Leg_%s_Upper' % side, share)
        elif p.z < 1.03:
            hips = smooth(0.84, 1.03, p.z)
            middle = 1 - smooth(0.02, 0.10, abs(p.x))
            hips = max(hips, middle * smooth(0.72, 0.95, p.z))
            shin = 1 - smooth(kn.z - 0.05, kn.z + 0.06, p.z)
            foot = 1 - smooth(an.z - 0.02, an.z + 0.05, p.z)
            add('Hips', hips)
            add('Leg_%s_Upper' % side, (1 - hips) * (1 - shin))
            add('Leg_%s_Lower' % side, (1 - hips) * shin * (1 - foot))
            add('Foot_%s' % side, (1 - hips) * shin * foot)
        else:
            torso = smooth(1.03, 1.14, p.z)
            chest = smooth(1.20, 1.36, p.z)
            add('Hips', 1 - torso)
            add('Torso', torso * (1 - chest))
            add('Chest', torso * chest)
        total = sum(w.values()) or 1.0
        weights.append({k: x / total for k, x in w.items()} or {'Chest': 1.0})

    bind(obj, weights, near)


def weigh_mob(obj, J, spec, fingers):
    """An enemy of any build, bare or armoured (batch 4): every height comes from its own joints."""
    o = spec['mob']
    me = obj.data
    near = neighbours(me)
    limbs = {s: [Vector(j[n]) for n in ('shoulder', 'elbow', 'wrist', 'fingers', 'hip', 'knee', 'ankle', 'toe',
                                        'pelvis', 'waist', 'chest')] for s, j in per_side(J, spec.get('right')).items()}
    reach_u, reach_f, reach_h = o['arm_r']                              # how far from its bones the arm's flesh reaches
    hands = whole_hands(me, near, J, o.get('hand_reach', 0.30), spec.get('right'))
    skirt, cap = o.get('skirt'), o.get('cap')
    weights = []
    for i, v in enumerate(me.vertices):
        p = v.co
        side = 'L' if p.x >= 0 else 'R'
        m = Vector((abs(p.x), p.y, p.z))
        w = {}

        def add(bone, value):
            if value > 1e-4:
                w[bone] = w.get(bone, 0.0) + value

        sh, el, wr, fi, hp, kn, an, toe, pelvis, waist, chest = limbs[side]
        upper_d, fore_d = segment_distance(m, sh, el), segment_distance(m, el, wr)
        hand_d = segment_distance(m, wr, fi + (fi - wr) * 0.4)
        leg_d = min(segment_distance(m, hp, kn) / o['thigh'], segment_distance(m, kn, an) / 0.11,
                    segment_distance(m, an, toe) / 0.11)
        arm = (abs(p.x) > o['arm_x'] and p.z < sh.z + 0.04
               and (upper_d < reach_u or fore_d < reach_f or hand_d < reach_h))
        stiff = next((s for s in spec.get('stiff', [])
                      if segment_distance(p, Vector(s[0]), Vector(s[1])) < s[2]), None)
        # 'boxes' carry whole regions (wings, a hump) with one bone, as the 'stiff' capsules do
        box = next((b for b in spec.get('boxes', []) if all(b[0][k] <= p[k] <= b[1][k] for k in range(3))), None)

        if i in fingers:
            add('Hand_%s' % fingers[i], 1.0)
        elif stiff:
            add(stiff[3], 1.0)
        elif box and i not in hands:
            add(box[2], 1.0)
        elif i in hands:
            hand = smooth(0.0, 0.035, hands[i][1])
            add('Hand_%s' % hands[i][0], hand)
            add('Arm_%s_Lower' % hands[i][0], 1 - hand)
        elif arm:
            fore = smooth(-0.05, 0.05, (m - el).dot((wr - sh).normalized()))
            hand = smooth(-0.025, 0.035, (m - wr).dot((fi - wr).normalized()))
            add('Arm_%s_Upper' % side, (1 - fore) * (1 - hand))
            add('Arm_%s_Lower' % side, fore * (1 - hand))
            add('Hand_%s' % side, hand)
        elif cap and (p.z > cap[0] or (abs(p.x) > cap[1] and p.z > cap[2])):
            add('Head_Cap', 1.0)
        elif p.z > o['head'] and abs(p.x) < o['head_x'] and p.y < o['head_back']:
            up = smooth(o['head'], o['head'] + 0.045, p.z)
            add('Head', up)
            add('Chest', 1 - up)
        elif abs(p.x) > o['shoulder_x'] and sh.z - 0.09 <= p.z < sh.z + 0.2:
            out = smooth(o['shoulder_x'], o['shoulder_x'] + 0.2, abs(p.x)) * 0.6
            add('Arm_%s_Upper' % side, out)
            add('Chest', 1 - out)
        elif skirt and (o.get('legless') and p.z < skirt[2]           # no legs: all of it below the waist is robe
                        or o['kilt'] < p.z < skirt[2] and abs(p.x) < skirt[0] and p.y < skirt[1] and leg_d > 0.9):
            top = smooth(skirt[2] - 0.11, skirt[2] + 0.02, p.z)
            low = 1 - smooth(skirt[2] - 0.45, skirt[2] - 0.22, p.z)
            add('Hips', top)
            add('Skirt_2', (1 - top) * low)
            add('Skirt_1', (1 - top) * (1 - low))
        elif o['kilt'] < p.z < pelvis.z + 0.04 and leg_d > 1.0:
            # Cloth, pouches and pelvis: with the hips, giving a little to the leg beside them.
            share = smooth(0.06, 0.17, abs(p.x)) * 0.55 * (1 - smooth(pelvis.z - 0.1, pelvis.z + 0.06, p.z))
            add('Hips', 1 - share)
            add('Leg_%s_Upper' % side, share)
        elif p.z < pelvis.z + 0.03:
            hips = smooth(hp.z - 0.14, pelvis.z + 0.03, p.z)
            middle = 1 - smooth(0.02, 0.09, abs(p.x))
            hips = max(hips, middle * smooth(hp.z - 0.26, hp.z - 0.03, p.z))
            shin = 1 - smooth(kn.z - 0.05, kn.z + 0.06, p.z)
            foot = 1 - smooth(an.z - 0.02, an.z + 0.05, p.z)
            add('Hips', hips)
            add('Leg_%s_Upper' % side, (1 - hips) * (1 - shin))
            add('Leg_%s_Lower' % side, (1 - hips) * shin * (1 - foot))
            add('Foot_%s' % side, (1 - hips) * shin * foot)
        else:
            torso = smooth(pelvis.z + 0.01, waist.z, p.z)
            upper = smooth(waist.z + 0.06, chest.z + 0.04, p.z)
            add('Hips', 1 - torso)
            add('Torso', torso * (1 - upper))
            add('Chest', torso * upper)
        total = sum(w.values()) or 1.0
        weights.append({k: x / total for k, x in w.items()} or {'Chest': 1.0})

    fused = []
    if spec.get('unweld'):
        # A forearm or hand that rests on the body comes fused to it, and the skin between stretches into a web once the arm
        # moves. No forearm joins a hip or a leg, so the faces that bridge them are cut and no weight bleeds across.
        lead = [max(w, key=w.get) for w in weights]
        limb = {'Arm_L_Lower', 'Arm_R_Lower', 'Hand_L', 'Hand_R'}
        trunk = {'Hips', 'Torso', 'Skirt_1', 'Skirt_2', 'Leg_L_Upper', 'Leg_R_Upper', 'Leg_L_Lower', 'Leg_R_Lower'}

        def bridge(a, b):
            return (lead[a] in limb and lead[b] in trunk) or (lead[b] in limb and lead[a] in trunk)

        fused = [f.index for f in me.polygons if any(bridge(a, b) for a in f.vertices for b in f.vertices if a < b)]
        near = [[j for j in near[i] if not bridge(i, j)] for i in range(len(near))]
    bind(obj, weights, near)
    if fused:
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[bm.faces[i] for i in fused], context='FACES_ONLY')   # the vertices keep their numbers
        bm.to_mesh(me)
        bm.free()
        print('UNWELDED', len(fused), 'faces')


def weigh_beast(obj, J, spec):
    """A hatchling with a level body (batch 4c): wings, a jaw that opens, a long tail. Each part is told by where
    it lies."""
    o = spec['beast']
    me = obj.data
    limbs = {s: {k: Vector(v) for k, v in one.items()} for s, one in per_side(J, spec.get('right')).items()}
    (hinge_y, hinge_z), (front_y, front_z) = o['jaw']
    weights = []
    for v in me.vertices:
        p = v.co
        side = 'L' if p.x >= 0 else 'R'
        m = Vector((abs(p.x), p.y, p.z))
        sh, el, wr, fi, hp, kn, an, toe = (limbs[side][n] for n in
                                           ('shoulder', 'elbow', 'wrist', 'fingers', 'hip', 'knee', 'ankle', 'toe'))
        w = {}

        def add(bone, value):
            if value > 1e-4:
                w[bone] = w.get(bone, 0.0) + value

        arm_d = min(segment_distance(m, sh, el), segment_distance(m, el, wr),
                    segment_distance(m, wr, fi + (fi - wr) * 0.6))
        leg_d = min(segment_distance(m, hp, kn), segment_distance(m, kn, an) * 1.2,
                    segment_distance(m, an, toe + (toe - an) * 0.4) * 1.2)
        wing = smooth(*o['wing_x'], m.x) * smooth(*o['wing_z'], p.z)
        if m.x < 0.3:
            wing *= smooth(-0.70, -0.55, p.y)                       # the horns and cheek spikes are no wing
        if wing > 0:
            hand = smooth(*o['wing_joint'], m.x)
            add('Wing_%s_1' % side, wing * (1 - hand))
            add('Wing_%s_2' % side, wing * hand)
        rest = 1 - wing
        line = hinge_z + (p.y - hinge_y) * (front_z - hinge_z) / (front_y - hinge_y)
        if p.y < o['neck'][0] and p.z > o['head_floor'] and m.x < o['head_x']:
            head = smooth(*o['neck'], p.y)
            jaw = smooth(hinge_y + 0.04, hinge_y - 0.04, p.y) if p.z < line and m.x < 0.2 else 0.0
            add('Jaw', rest * jaw)
            add('Head', rest * (1 - jaw) * head)
            add('Chest', rest * (1 - jaw) * (1 - head))
        elif arm_d < o['arm_r'] and p.y < o['arm_y'] and p.z < sh.z + 0.06:
            k = 0.3 + 0.7 * smooth(0.0, 0.10, (m - sh).dot((el - sh).normalized()))
            fore = smooth(-0.04, 0.04, (m - el).dot((wr - sh).normalized()))
            hand = smooth(-0.025, 0.035, (m - wr).dot((fi - wr).normalized()))
            add('Chest', rest * (1 - k))
            add('Arm_%s_Upper' % side, rest * k * (1 - fore) * (1 - hand))
            add('Arm_%s_Lower' % side, rest * k * fore * (1 - hand))
            add('Hand_%s' % side, rest * k * hand)
        elif leg_d < o['leg_r'] and p.y > o['arm_y'] and p.z < hp.z + 0.06 and m.x > 0.07:
            k = smooth(-0.02, 0.14, (m - hp).dot((kn - hp).normalized()))
            shin = 1 - smooth(kn.z - 0.05, kn.z + 0.05, p.z)
            foot = 1 - smooth(an.z - 0.03, an.z + 0.04, p.z)
            add('Hips', rest * (1 - k))
            add('Leg_%s_Upper' % side, rest * k * (1 - shin))
            add('Leg_%s_Lower' % side, rest * k * shin * (1 - foot))
            add('Foot_%s' % side, rest * k * shin * foot)
        elif p.y > o['tail']:
            a, b, c = smooth(o['tail'], 0.20, p.y), smooth(0.38, 0.58, p.y), smooth(0.72, 0.92, p.y)
            add('Hips', rest * (1 - a))
            add('Tail_1', rest * a * (1 - b))
            add('Tail_2', rest * a * b * (1 - c))
            add('Tail_3', rest * a * b * c)
        else:
            back, hips = smooth(-0.38, -0.20, p.y), smooth(-0.20, -0.02, p.y)
            add('Chest', rest * (1 - back))
            add('Torso', rest * back * (1 - hips))
            add('Hips', rest * back * hips)
        total = sum(w.values()) or 1.0
        weights.append({k: x / total for k, x in w.items()} or {'Torso': 1.0})
    bind(obj, weights, neighbours(me))


def weigh_shard(obj, J, spec):
    """A floating horror of crystal (batch 4c): a trunk of shards over a trailing wisp, two long arms, no legs."""
    o = spec['shard']
    me = obj.data
    limbs = {s: {k: Vector(v) for k, v in one.items()} for s, one in per_side(J, spec.get('right')).items()}
    weights = []
    for v in me.vertices:
        p = v.co
        side = 'L' if p.x >= 0 else 'R'
        m = Vector((abs(p.x), p.y, p.z))
        sh, el, wr, fi = (limbs[side][n] for n in ('shoulder', 'elbow', 'wrist', 'fingers'))
        w = {}

        def add(bone, value):
            if value > 1e-4:
                w[bone] = w.get(bone, 0.0) + value

        arm = smooth(*o['arm_x'], m.x) * smooth(o['arm_z'][1], o['arm_z'][0], p.z)
        if arm > 0:
            fore = smooth(-0.05, 0.05, (m - el).dot((wr - sh).normalized()))
            hand = smooth(-0.025, 0.035, (m - wr).dot((fi - wr).normalized()))
            add('Arm_%s_Upper' % side, arm * (1 - fore) * (1 - hand))
            add('Arm_%s_Lower' % side, arm * fore * (1 - hand))
            add('Hand_%s' % side, arm * hand)
        rest = 1 - arm
        head = smooth(*o['head_z'], p.z) * smooth(o['head_x'][1], o['head_x'][0], m.x)
        add('Head', rest * head)
        trunk = rest * (1 - head)
        torso = smooth(0.84, 1.00, p.z)
        add('Torso', trunk * torso)
        low = trunk * (1 - torso)
        a, b, c = 1 - smooth(0.66, 0.80, p.z), 1 - smooth(0.48, 0.62, p.z), 1 - smooth(0.26, 0.40, p.z)
        add('Hips', low * (1 - a))
        add('Tail_1', low * a * (1 - b))
        add('Tail_2', low * a * b * (1 - c))
        add('Tail_3', low * a * b * c)
        total = sum(w.values()) or 1.0
        weights.append({k: x / total for k, x in w.items()} or {'Torso': 1.0})
    bind(obj, weights, neighbours(me))


def float_chips(body, chips):
    """Loose crystal chips as flat-faced spindles, each face taking its colour from a face of the body's top crystals.
    They ride the Fx_Shards bone."""
    source = body.data
    uv = source.uv_layers.active
    top = max(v.co.z for v in source.vertices)
    crystals = [f for f in source.polygons if f.center.z > top - 0.3]
    pick = random.Random(7)
    made = []
    for x, y, z, long, wide, lean in chips:
        h, w, d = long / 2, wide / 2, wide * 0.32
        points = [(0, 0, h), (0, 0, -h), (w, 0, h * 0.2), (0, d, h * 0.05), (-w, 0, -h * 0.15), (0, -d, h * 0.1)]
        turned = Matrix.Rotation(math.radians(lean), 4, 'Y') @ Matrix.Rotation(math.radians(pick.uniform(0, 70)), 4, 'Z')
        faces = [(0, 2, 3), (0, 3, 4), (0, 4, 5), (0, 5, 2), (1, 3, 2), (1, 4, 3), (1, 5, 4), (1, 2, 5)]
        me = bpy.data.meshes.new('chip')
        me.from_pydata([Vector((x, y, z)) + turned @ Vector(c) for c in points], [], faces)
        layer = me.uv_layers.new(name=uv.name)
        for f in me.polygons:
            colour = pick.choice(crystals)
            for k, loop in enumerate(f.loop_indices):
                layer.data[loop].uv = uv.data[colour.loop_indices[k % colour.loop_total]].uv.copy()
        me.materials.append(source.materials[0])
        chip = bpy.data.objects.new('chip', me)
        bpy.context.scene.collection.objects.link(chip)
        rigid(chip, 'Fx_Shards')
        made.append(chip)
    bpy.ops.object.select_all(action='DESELECT')
    for o in made + [body]:
        o.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()


def hound_trunk(p, add):
    head = smooth(-0.90, -1.06, p.y) * smooth(0.55, 0.68, p.z)
    if head > 0:
        line = 1.02 + (p.y + 1.25) * 0.2                                  # between the jaws
        jaw = smooth(-1.17, -1.27, p.y) if p.z < line and abs(p.x) < 0.3 else 0.0
        add('Jaw', head * jaw)
        add('Head', head * (1 - jaw))
    torso, hips = smooth(-0.30, -0.06, p.y), smooth(0.22, 0.46, p.y)
    add('Chest', (1 - head) * (1 - torso))
    add('Torso', (1 - head) * torso * (1 - hips))
    add('Hips', (1 - head) * torso * hips)


def spider_trunk(p, add):
    head = smooth(-0.30, -0.46, p.y) * smooth(0.78, 0.92, p.z)
    add('Head', head)
    abdomen = smooth(0.02, 0.20, p.y)
    add('Abdomen', (1 - head) * abdomen)
    low, up = Vector((0, 0.05, 0.72)), Vector((0, -0.40, 0.43))
    torso = smooth(0.25, 0.55, (p - low).dot(up) / up.length_squared)
    add('Torso', (1 - head) * (1 - abdomen) * torso)
    add('Hips', (1 - head) * (1 - abdomen) * (1 - torso))


def rat_trunk(p, add):
    head = smooth(-0.95, -1.18, p.y) * smooth(0.35, 0.50, p.z)
    add('Head', head)
    back = smooth(-0.30, 0.10, p.y)
    add('Body_2', (1 - head) * (1 - back))
    add('Body_1', (1 - head) * back)


def bat_trunk(p, add):
    x, side = abs(p.x), 'L' if p.x >= 0 else 'R'
    wing = smooth(0.20, 0.34, x) * max(smooth(0.62, 0.78, p.z), smooth(0.36, 0.48, x))
    if wing > 0:
        wrist, tip = ((0.56, 1.18), (1.28, 1.86)) if side == 'L' else ((0.66, 1.04), (1.28, 1.82))
        along = Vector((tip[0] - 0.18, tip[1] - 0.58)).normalized()
        outer = smooth(-0.08, 0.08, Vector((x - wrist[0], p.z - wrist[1])).dot(along))
        add('Wing_%s_1' % side, wing * (1 - outer))
        add('Wing_%s_2' % side, wing * outer)
    head = smooth(-0.12, -0.28, p.y) * smooth(0.15, 0.25, p.z)
    add('Head', (1 - wing) * head)
    add('Body', (1 - wing) * (1 - head))


def ooze_trunk(p, add):
    ground = 1 - smooth(0.10, 0.34, p.z)                                  # the puddle it stands in stays on the floor
    add('Root', ground)
    head = smooth(1.22, 1.40, p.z) * smooth(0.02, -0.14, p.y)
    head = max(head, smooth(1.09, 1.17, p.z) * smooth(-0.40, -0.55, p.y))  # the tongue
    add('Head', (1 - ground) * head)
    torso, chest = smooth(0.66, 0.84, p.z), smooth(0.98, 1.16, p.z)
    up = (1 - ground) * (1 - head)
    add('Hips', up * (1 - torso))
    add('Torso', up * torso * (1 - chest))
    add('Chest', up * torso * chest)


SHARES = {'hound': hound_trunk, 'spider': spider_trunk, 'rat': rat_trunk, 'bat': bat_trunk, 'ooze': ooze_trunk}


def weigh_limbs(obj, spec):
    """What lies near a limb's line of joints is that limb; the rest is shared out along the trunk."""
    me = obj.data
    limbs = [(names, [Vector(q) for q in points], radius if isinstance(radius, list) else [radius] * len(names), blend)
             for names, _, points, radius, blend in spec['limbs']]
    weights = []
    for v in me.vertices:
        p = v.co
        w = {}

        def add(bone, value):
            if value > 1e-4:
                w[bone] = w.get(bone, 0.0) + value

        best = None
        for limb in limbs:
            names, points, radius, _ = limb
            for i in range(len(names)):
                a, b = points[i], points[i + 1]
                if i == len(names) - 1:
                    b = b + (b - a) * 0.35                                  # on past the last joint, to the claws
                d = segment_distance(p, a, b) / radius[i]
                if best is None or d < best[0]:
                    best = (d, i, limb)
        share = 0.0
        sole = 1 - smooth(spec['floor'], spec['floor'] + 0.08, p.z) if 'floor' in spec else 0.0
        if best and (best[0] < 1.25 or sole > 0):
            d, i, (names, points, radius, blend) = best
            share = max(1 - smooth(0.85, 1.25, d), sole)
            if 'spare' in spec:
                share *= 1 - spec['spare'](p)

            def past(k):                                                    # beyond joint k, toward the tip
                axis = (points[k] - points[k - 1]).normalized() + (points[k + 1] - points[k]).normalized()
                return smooth(-0.05, 0.05, (p - points[k]).dot(axis.normalized()))

            part = [0.0] * len(names)
            part[i] = 1.0
            if i > 0:
                t = past(i)
                part[i], part[i - 1] = t, 1 - t
            if i < len(names) - 1:
                t = past(i + 1)
                part[i + 1], part[i] = part[i] * t, part[i] * (1 - t)
            k = smooth(-0.3 * blend, blend, (p - points[0]).dot((points[1] - points[0]).normalized()))
            for j, name in enumerate(names):
                add(name, share * part[j] * (k if j == 0 else 1.0))
            share *= 1 - part[0] * (1 - k)
        rest = 1 - share
        if rest > 1e-4:
            SHARES[spec['shares']](p, lambda bone, value: add(bone, value * rest))
        total = sum(w.values()) or 1.0
        weights.append({k: x / total for k, x in w.items()} or {'Root': 1.0})
    bind(obj, weights, neighbours(me))


def creature_bones(spec):
    """(name, parent, head, tail) for a skeleton of the creature's own."""
    out = [('Root', None, Vector(), Vector((0, 0, 0.12))), ('Facing', 'Root', Vector(), Vector((0, 0, 0.1)))]
    out += [(name, parent, Vector(head), Vector(tail)) for name, parent, head, tail in spec['trunk']]
    for names, parent, points, _, _ in spec['limbs']:
        for i, name in enumerate(names):
            out.append((name, names[i - 1] if i else parent, Vector(points[i]), Vector(points[i + 1])))
    return out


def swarm(body, bones, copies):
    """Several of one creature, each with its own copy of the skeleton, tagged with its letter: Leg_1_2 of rat A is
    Leg_A_1_2."""
    def tagged(name, tag):
        word, _, rest = name.partition('_')
        return '_'.join(part for part in (word, tag, rest) if part)

    shared = ('Root', 'Facing')
    out, made = [bone for bone in bones if bone[0] in shared], []
    for tag, at, turned, pitch, size in copies:
        m = (Matrix.Translation(at) @ Matrix.Rotation(math.radians(turned), 4, 'Z')
             @ Matrix.Rotation(math.radians(pitch), 4, 'X') @ Matrix.Scale(size, 4))
        one = body.copy()
        one.data = body.data.copy()
        bpy.context.scene.collection.objects.link(one)
        one.data.transform(m)
        for group in one.vertex_groups:
            group.name = tagged(group.name, tag)
        made.append(one)
        out += [(tagged(name, tag), parent if parent in shared else tagged(parent, tag), m @ head, m @ tail)
                for name, parent, head, tail in bones if name not in shared]
    name = body.name
    bpy.data.objects.remove(body)
    bpy.ops.object.select_all(action='DESELECT')
    for one in made:
        one.select_set(True)
    bpy.context.view_layer.objects.active = made[0]
    bpy.ops.object.join()
    made[0].name = made[0].data.name = name
    return made[0], out


def mirrored(v, side):
    return Vector((v[0] if side == 'L' else -v[0], v[1], v[2]))


def curl(obj, spec, side):
    """Bend the four fingers of an open hand round an arc, toward the palm. Returns the arc's centre (the grip) and the
    vertices that moved.

    A finger is a piece of mesh beyond the knuckle line that reaches finger length on the fingers' side of the hand
    (the thumb does neither). Choosing whole pieces, whatever their colour, leaves no vertex behind to stretch into a
    shard."""
    hand, c = spec['hand'], spec['curl'][side]
    knuckle = mirrored(hand['knuckle'], side)
    f = mirrored(hand['fingers'], side).normalized()
    n = mirrored(hand['palm'], side)
    n = (n - f * n.dot(f)).normalized()
    across = f.cross(n).normalized()
    if across.dot(mirrored(hand['thumb'], side)) < 0:
        across = -across                                          # positive toward the thumb
    total, length = math.radians(c['angle']), c['length']
    radius = length / total

    me = obj.data
    near = neighbours(me)
    local = {}
    for i, v in enumerate(me.vertices):
        d = v.co - knuckle
        t, off, u = d.dot(f), d.dot(n), d.dot(across)
        if 0.0 < t < c.get('reach', 0.14) and -0.055 < off < 0.095 and abs(u) < c.get('across', 0.085):
            local[i] = (t, off, u)

    moved, seen = [], set()
    for first in local:
        if first in seen:
            continue
        seen.add(first)
        stack, piece = [first], []
        while stack:
            a = stack.pop()
            piece.append(a)
            for b in near[a]:
                if b in local and b not in seen:
                    seen.add(b)
                    stack.append(b)
        if max(local[i][0] for i in piece) > c.get('tip', 0.045) and sum(local[i][2] for i in piece) / len(piece) < c.get('thumb', 0.048):
            moved += piece

    if c.get('straighten'):
        # A relaxed hand's fingers already bend into the palm. Measure 'off' from each finger's own middle line, or its
        # inner side is carried through the middle of the new arc and out the far side as a sliver.
        flat = {}
        for i in moved:
            t, off, u = local[i]
            beside = [local[j][1] for j in moved if abs(local[j][0] - t) < 0.008 and abs(local[j][2] - u) < 0.012]
            flat[i] = (t, max(-0.9 * radius, min(0.9 * radius, off - (max(beside) + min(beside)) / 2)), u)
        local.update(flat)

    for i in moved:
        t, off, u = local[i]
        v = me.vertices[i]
        a = min(t, length) / radius
        side_ways = across * u
        q = knuckle + n * radius + (f * math.sin(a) - n * math.cos(a)) * (radius - off) + side_ways
        if t > length:
            q += (f * math.cos(a) + n * math.sin(a)) * (t - length)
        v.co = v.co.lerp(q, smooth(0.0, 0.012, t))
    print('CURL', side, len(moved), 'finger verts')
    return knuckle + n * radius, moved


def bones_for(J, cloth=None, right=None):
    """(name, parent, head, tail) for the A-pose body."""
    joints = {s: {k: Vector(v) for k, v in one.items()} for s, one in per_side(J, right).items()}
    j = joints['L']
    up = Vector((0, 0, 0.1))
    out = [('Root', None, Vector(), Vector((0, 0, 0.12))), ('Facing', 'Root', Vector(), up),
           ('Hips', 'Facing', j['pelvis'], j['waist']), ('Torso', 'Hips', j['waist'], j['chest']),
           ('Chest', 'Torso', j['chest'], j['neck']), ('Head', 'Chest', j['neck'], j['head_top'])]
    for side, s in (('L', 1), ('R', -1)):
        m = lambda n: Vector((joints[side][n].x * s, joints[side][n].y, joints[side][n].z))
        out += [('Arm_%s_Upper' % side, 'Chest', m('shoulder'), m('elbow')),
                ('Arm_%s_Lower' % side, 'Arm_%s_Upper' % side, m('elbow'), m('wrist')),
                ('Hand_%s' % side, 'Arm_%s_Lower' % side, m('wrist'), m('fingers')),
                ('Leg_%s_Upper' % side, 'Hips', m('hip'), m('knee')),
                ('Leg_%s_Lower' % side, 'Leg_%s_Upper' % side, m('knee'), m('ankle')),
                ('Foot_%s' % side, 'Leg_%s_Lower' % side, m('ankle'), m('toe'))]
    out += [(n, parent, Vector(head), Vector(tail)) for n, parent, head, tail in (CLOTH if cloth is None else cloth)]
    return out


def add_bones(rig, bones):
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    for name, parent, head, tail in bones:
        e = rig.data.edit_bones.new(name)
        e.head, e.tail = head, tail
        y = (tail - head).normalized()
        e.align_roll(Vector((0, -1, 0)) if abs(y.y) < 0.95 else Vector((0, 0, 1)))
        if parent:
            e.parent = rig.data.edit_bones[parent]
    bpy.ops.object.mode_set(mode='OBJECT')


def turn(rig, name, rotation, move=None):
    """Rotate a posed bone about its own head, in the armature's frame (and optionally shift it)."""
    pb = rig.pose.bones[name]
    head = pb.head.copy()
    pb.matrix = (Matrix.Translation(head + (move or Vector())) @ rotation.to_4x4()
                 @ Matrix.Translation(-head) @ pb.matrix)
    bpy.context.view_layer.update()


def aim(rig, name, direction):
    pb = rig.pose.bones[name]
    turn(rig, name, (pb.tail - pb.head).normalized().rotation_difference(Vector(direction).normalized()).to_matrix())


def basis(f, a):
    f = f.normalized()
    a = (a - f * a.dot(f)).normalized()
    return Matrix((f, a, f.cross(a))).transposed()


def orient(rig, side, spec, want):
    """Set a hand by where its fingers and thumb should point; the forearm takes most of the twist."""
    hand, lower = rig.pose.bones['Hand_%s' % side], rig.pose.bones['Arm_%s_Lower' % side]
    rest_f = mirrored(spec['hand']['fingers'], side)
    rest_a = mirrored(spec['hand']['thumb'], side)
    turned = basis(Vector(want['fingers']), Vector(want['thumb'])) @ basis(rest_f, rest_a).transposed()

    def delta():
        return (turned @ hand.bone.matrix_local.to_3x3()) @ hand.matrix.to_3x3().inverted()

    q = delta().to_quaternion()
    axis = (lower.tail - lower.head).normalized()
    twist = 2 * math.atan2(Vector((q.x, q.y, q.z)).dot(axis), q.w)
    twist = (twist + math.pi) % (2 * math.pi) - math.pi
    turn(rig, lower.name, Matrix.Rotation(twist * 0.65, 3, axis))
    turn(rig, hand.name, delta())


def posed(rig, bone, point):
    """Where a rest-pose point carried by a bone is now."""
    pb = rig.pose.bones[bone]
    return pb.matrix @ pb.bone.matrix_local.inverted() @ point


def reach(rig, side, spec, want, grip):
    """Put the middle of a fist at a point: a two-bone solve with the elbow toward a hint. With an 'axis' the hand holds
    along it (thumb up the axis, fingers following the forearm); otherwise 'fingers' and 'thumb' say where they point."""
    upper, lower, hand = 'Arm_%s_Upper' % side, 'Arm_%s_Lower' % side, 'Hand_%s' % side
    target, hint = Vector(want['at']), Vector(want['elbow']).normalized()
    wrist = target.copy()
    for _ in range(8):
        shoulder = rig.pose.bones[upper].head.copy()
        l1, l2 = rig.pose.bones[upper].length, rig.pose.bones[lower].length
        to = wrist - shoulder
        d = min(max(to.length, abs(l1 - l2) + 0.002), l1 + l2 - 0.002)
        u = to.normalized()
        bend = (hint - u * hint.dot(u)).normalized()
        a = math.acos(max(-1.0, min(1.0, (l1 * l1 + d * d - l2 * l2) / (2 * l1 * d))))
        elbow = shoulder + (u * math.cos(a) + bend * math.sin(a)) * l1
        aim(rig, upper, elbow - shoulder)
        aim(rig, lower, shoulder + u * d - rig.pose.bones[lower].head)
        if 'axis' in want:
            axis = Vector(want['axis']).normalized()
            fore = (rig.pose.bones[lower].tail - rig.pose.bones[lower].head).normalized()
            # A given finger direction wins: a forearm that lies along the blade says nothing about the wrist.
            fingers = Vector(want['fingers']) if 'fingers' in want else fore
            orient(rig, side, spec, {'fingers': fingers - axis * fingers.dot(axis), 'thumb': axis})
        else:
            orient(rig, side, spec, want)
        offset = posed(rig, hand, grip) - rig.pose.bones[hand].head
        wrist = target - offset
    print('REACH', side, 'wanted', tuple(round(c, 3) for c in target), 'got',
          tuple(round(c, 3) for c in posed(rig, hand, grip)))


def pose_stance(rig, J, spec, grips):
    st = spec['stance']
    turn(rig, 'Hips', Matrix.Identity(3), Vector((0, 0, -st['sink'])))
    turn(rig, 'Torso', Matrix.Rotation(math.radians(st['lean']), 3, 'X'))
    turn(rig, 'Head', Matrix.Rotation(math.radians(-st['lean'] * 0.7), 3, 'X'))

    for side, s in (('L', 1), ('R', -1)):
        if 'foot_' + side not in st:
            continue
        upper, lower, foot = ('Leg_%s_Upper' % side), ('Leg_%s_Lower' % side), ('Foot_%s' % side)
        rest_ankle = mirrored(per_side(J, spec.get('right'))[side]['ankle'], side)
        target = rest_ankle + Vector(st['foot_' + side])
        hip = rig.pose.bones[upper].head.copy()
        l1, l2 = rig.pose.bones[upper].length, rig.pose.bones[lower].length
        to = target - hip
        d = min(to.length, l1 + l2 - 0.002)
        u = to.normalized()
        forward = Vector((s * 0.22, -1, 0))
        bend = (forward - u * forward.dot(u)).normalized()
        a = math.acos(max(-1.0, min(1.0, (l1 * l1 + d * d - l2 * l2) / (2 * l1 * d))))
        knee = hip + (u * math.cos(a) + bend * math.sin(a)) * l1
        aim(rig, upper, knee - hip)
        aim(rig, lower, target - rig.pose.bones[lower].head)
        # The foot stays flat on the ground, toed out.
        pb = rig.pose.bones[foot]
        flat = Matrix.Rotation(math.radians(st['turn_' + side] * s * -1), 3, 'Z') @ pb.bone.matrix_local.to_3x3()
        pb.matrix = Matrix.Translation(pb.head.copy()) @ flat.to_4x4()
        bpy.context.view_layer.update()

    thumb = Vector((0, -1, 0))
    for side in ('R', 'L'):
        if 'grip_' + side in st:
            # An open hand has no arc to sit in: aim the middle of the palm instead.
            joints = per_side(J, spec.get('right'))[side]
            palm = mirrored(joints['wrist'], side).lerp(mirrored(joints['fingers'], side), 0.45)
            reach(rig, side, spec, st['grip_' + side], grips.get(side, palm))
            continue
        if 'arm_' + side not in st:
            continue
        arm = st['arm_' + side]
        upper, lower, hand = 'Arm_%s_Upper' % side, 'Arm_%s_Lower' % side, 'Hand_%s' % side
        aim(rig, upper, arm['upper'])
        aim(rig, lower, arm['fore'])
        if 'hand_' + side in st:
            orient(rig, side, spec, st['hand_' + side])
        elif side == 'R' and 'sword' in spec:
            # Roll the forearm so the thumb side of the fist leads toward the blade, then cock the wrist the rest of
            # the way.
            blade = Vector(spec['sword']['blade']).normalized()
            pb = rig.pose.bones[lower]
            axis = (pb.tail - pb.head).normalized()
            now = pb.matrix.to_3x3() @ pb.bone.matrix_local.to_3x3().inverted() @ thumb
            a, b = now - axis * now.dot(axis), blade - axis * blade.dot(axis)
            angle = a.angle(b)
            if axis.dot(a.cross(b)) < 0:
                angle = -angle
            turn(rig, lower, Matrix.Rotation(angle, 3, axis))
            pb = rig.pose.bones[hand]
            now = pb.matrix.to_3x3() @ pb.bone.matrix_local.to_3x3().inverted() @ thumb
            turn(rig, hand, now.normalized().rotation_difference(blade).to_matrix())


def freeze(obj, rig):
    """The posed shape becomes the mesh, and the pose becomes the rest pose."""
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier='Armature')
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='POSE')
    bpy.ops.pose.armature_apply(selected=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    mod = obj.modifiers.new('Armature', 'ARMATURE')
    mod.object = rig


def rigid(obj, bone):
    obj.vertex_groups.clear()
    g = obj.vertex_groups.new(name=bone)
    g.add(list(range(len(obj.data.vertices))), 1.0, 'REPLACE')


def material(obj, name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)        # two daggers share one
    obj.data.materials.clear()
    obj.data.materials.append(m)
    for p in obj.data.polygons:
        p.material_index = 0


def textured(name, albedo, mask_normal=None):
    m = bpy.data.materials[name]
    m.use_nodes = True
    nodes, links = m.node_tree.nodes, m.node_tree.links
    bsdf = next(n for n in nodes if n.bl_idname == 'ShaderNodeBsdfPrincipled')
    tex = nodes.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(str(albedo))
    links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Roughness'].default_value = 0.55


def renders(obj, out, facing=1, size=1.0):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x, scene.render.resolution_y = 700, 800
    scene.view_settings.view_transform = 'Standard'
    world = bpy.data.worlds.new('w')
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs['Color'].default_value = (0.16, 0.18, 0.22, 1)
    scene.world = world
    for rot, energy in (((55, 0, -35), 3.2), ((65, 0, 60), 1.6), ((60, 0, 180), 2.2)):
        light = bpy.data.lights.new('sun', 'SUN')
        light.energy = energy
        o = bpy.data.objects.new('sun', light)
        o.rotation_euler = [math.radians(a) for a in rot]
        scene.collection.objects.link(o)
    cam = bpy.data.cameras.new('cam')
    cam.type = 'ORTHO'
    cam.ortho_scale = 2.5 * size
    camera = bpy.data.objects.new('cam', cam)
    scene.collection.objects.link(camera)
    scene.camera = camera
    centre = Vector((0, 0, 0.98 * size))
    out.mkdir(parents=True, exist_ok=True)
    # The model faces +X (or -X) now. 'game' is the arena's 3/4 view (the Facing bone turned 45 degrees to the camera).
    for name, azimuth in (('game', 45), ('side', 0), ('front', 90), ('back', -90)):
        a = math.radians(azimuth * facing)
        direction = Vector((math.sin(a), -math.cos(a), 0.0))
        camera.location = centre + direction * 10
        across = Vector((-direction.y, direction.x, 0.0))
        widest = max(abs((obj.matrix_world @ v.co).dot(across)) for v in obj.data.vertices)
        cam.ortho_scale = max(2.5 * size, 2.08 * widest * 800 / 700)
        camera.rotation_euler = (-direction).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = str(out / ('%s.png' % name))
        bpy.ops.render.render(write_still=True)


def main():
    key, work, out = sys.argv[sys.argv.index('--') + 1:][:3]
    work, out = Path(work), Path(out)
    spec, slim = SPECS[key], work / 'slim'
    J = spec.get('joints')
    export.reset_scene()

    body = load(slim / (spec['body'] + '.glb'))
    body.name = body.data.name = key
    if 'turn' in spec:
        body.data.transform(Matrix.Rotation(math.radians(spec['turn']), 4, 'Z'))
    if 'recentre' in spec:
        slide = spec['recentre']                                     # along y, or (x, y)
        body.data.transform(Matrix.Translation((*slide, 0) if isinstance(slide, tuple) else (0, slide, 0)))
    albedo = slim / (spec['body'] + '_Albedo.png')
    if 'cut_line' in spec:
        cut(body, spec)
    grips, fingers = {}, {}                                          # fingers: vertex -> the hand it belongs to
    for side in spec.get('curl', {}):
        grips[side], moved = curl(body, spec, side)
        fingers.update(dict.fromkeys(moved, side))
    grips.update({side: Vector(at) for side, at in spec.get('grips', {}).items()})   # fists already closed on a haft
    if spec.get('weigh') == 'robed':
        weigh_robed(body, J, albedo, spec, fingers)
    elif spec.get('weigh') == 'leather':
        weigh_leather(body, J, albedo, spec, fingers)
    elif spec.get('weigh') == 'plate':
        weigh_plate(body, J, albedo, spec, fingers)
    elif spec.get('weigh') == 'mob':
        weigh_mob(body, J, spec, fingers)
    elif spec.get('weigh') == 'beast':
        weigh_beast(body, J, spec)
    elif spec.get('weigh') == 'shard':
        weigh_shard(body, J, spec)
    elif spec.get('weigh') == 'limbs':
        weigh_limbs(body, spec)
    else:
        weigh(body, J, albedo)
    own = None
    if 'trunk' in spec:
        own = creature_bones(spec)
        if 'swarm' in spec:
            body, own = swarm(body, own, spec['swarm'])
    material(body, 'Body')

    arm = bpy.data.armatures.new('Rig')
    rig = bpy.data.objects.new('Rig', arm)
    bpy.context.scene.collection.objects.link(rig)
    bones = own or bones_for(J, spec.get('cloth'), spec.get('right'))
    if 'omit' in spec:
        parent = {name: up for name, up, _, _ in bones}
        gone = {name for name in parent if name.startswith(spec['omit'])}

        def kept(name):
            while name in gone:
                name = parent[name]
            return name

        bones = [(name, kept(up), head, tail) for name, up, head, tail in bones if name not in gone]
    add_bones(rig, bones)
    body.parent = rig
    body.modifiers.new('Armature', 'ARMATURE').object = rig
    if 'stance' in spec:
        pose_stance(rig, J, spec, grips)
    held = {side: posed(rig, 'Hand_%s' % side, at) for side, at in grips.items()}    # each fist's middle, posed
    staff_axis = None
    if 'staff' in spec:
        side = spec['staff'].get('side', 'R')
        pb = rig.pose.bones['Hand_%s' % side]
        along = spec['stance'].get('grip_' + side, {}).get('axis')
        staff_axis = (Vector(along) if along else
                      pb.matrix.to_3x3() @ pb.bone.matrix_local.to_3x3().inverted()
                      @ mirrored(spec['hand']['thumb'], side)).normalized()
    freeze(body, rig)
    # An enemy's height is that of its body as it stands, without the gear.
    scale = (spec['height'] / (max(v.co.z for v in body.data.vertices) - min(v.co.z for v in body.data.vertices))
             if 'height' in spec else 1.0)

    if 'chips' in spec:
        float_chips(body, spec['chips'])

    b = rig.data.bones
    trunk = 'Chest' if 'Chest' in b else 'Torso'
    gear, extra = [], []                              # (spec entry, object, part name), extra bones
    if 'sockets' not in spec:                         # a body with a skeleton of its own holds nothing
        hand_r, tip_r = b['Hand_R'].head_local.copy(), b['Hand_R'].tail_local.copy()
        hand_l, tip_l = b['Hand_L'].head_local.copy(), b['Hand_L'].tail_local.copy()
        hold = {'R': hand_r.lerp(tip_r, 0.46), 'L': hand_l.lerp(tip_l, 0.4)}
    if 'sword' in spec:
        # The sword: its grip in the right fist, blade along the stance's line, flat toward the front.
        s = spec['sword']
        sword = load(slim / (s['file'] + '.glb'))
        height = max(v.co.z for v in sword.data.vertices)
        blade = Vector(s['blade']).normalized()
        grip = hold['R']
        flat = Vector((0, -1, 0))
        flat = (flat - blade * flat.dot(blade)).normalized()
        z, y = -blade, -flat
        turned = Matrix((y.cross(z), y, z)).transposed()
        sword.data.transform(Matrix.Translation(grip) @ turned.to_4x4() @ Matrix.Translation((0, 0, -height * s['grip'])))
        rigid(sword, 'Weapon_R')
        gear.append((s, sword, 'Weapon'))
        extra.append(('Weapon_R', 'Hand_R', grip, grip + blade * 0.3))

    if 'staff' in spec:
        # The staff: its shaft through the curled fist, head up on the thumb side.
        s = spec['staff']
        staff = load(slim / (s['file'] + '.glb'))
        height = max(v.co.z for v in staff.data.vertices)
        at = height * s['grip']
        shaft = [v.co.copy() for v in staff.data.vertices if abs(v.co.z - at) < 0.04]
        middle = sum(shaft, Vector()) / len(shaft)
        side = s.get('side', 'R')
        grip = hold[side] = held[side]
        z = staff_axis
        flat = Vector(s['face'])
        flat = (flat - z * flat.dot(z)).normalized()
        y = -flat
        turned = Matrix((y.cross(z), y, z)).transposed()
        staff.data.transform(Matrix.Translation(grip) @ turned.to_4x4()
                             @ Matrix.Translation((-middle.x, -middle.y, -at)))
        rigid(staff, 'Weapon_%s' % side)
        gear.append((s, staff, 'Weapon'))
        extra.append(('Weapon_%s' % side, 'Hand_%s' % side, grip, grip + z * 0.3))
        print('STAFF foot', round(min(v.co.z for v in staff.data.vertices), 3),
              'head', round(max(v.co.z for v in staff.data.vertices), 3))

    for s in spec.get('blades', []):
        # A blade in each named fist, held by the grip, pointing along its own line.
        side = s['side']
        knife = load(slim / (s['file'] + '.glb'))
        height = max(v.co.z for v in knife.data.vertices)
        at = height * s['grip']
        shaft = [v.co.copy() for v in knife.data.vertices if abs(v.co.z - at) < 0.02]
        middle = sum(shaft, Vector()) / len(shaft)
        grip = hold[side] = held[side]
        z = -Vector(s['blade']).normalized()
        flat = Vector(s['face'])
        y = -(flat - z * flat.dot(z)).normalized()
        turned = Matrix((y.cross(z), y, z)).transposed()
        knife.data.transform(Matrix.Translation(grip) @ turned.to_4x4() @ Matrix.Translation((-middle.x, -middle.y, -at)))
        rigid(knife, 'Weapon_%s' % side)
        first = next((g['file'] for g, _, part in gear if part == 'Weapon'), s['file'])
        gear.append((s, knife, 'Weapon' if first == s['file'] else 'Offhand'))
        extra.append(('Weapon_%s' % side, 'Hand_%s' % side, grip, grip - z * 0.3))

    if 'shield' in spec:
        # The shield: just outside the hand that carries it (the left, unless named), face forward and a little out.
        s = spec['shield']
        shield = load(slim / (s['file'] + '.glb'))
        height = max(v.co.z for v in shield.data.vertices)
        normal = Vector(s['normal']).normalized()
        side = s.get('side', 'L')
        fist, tip = (hand_l, tip_l) if side == 'L' else (hand_r, tip_r)
        centre = fist.lerp(tip, 0.4) + normal * s['out'] + Vector((0, 0, s['raise']))
        y, z = -normal, Vector((0, 0, 1))
        turned = Matrix((y.cross(z), y, z)).transposed()
        shield.data.transform(Matrix.Translation(centre) @ turned.to_4x4() @ Matrix.Translation((0, 0, -height / 2)))
        rigid(shield, 'Shield_%s' % side)
        gear.append((s, shield, 'Shield'))
        extra.append(('Shield_%s' % side, 'Hand_%s' % side, fist.lerp(tip, 0.4), fist.lerp(tip, 0.4) + Vector((0, 0, 0.2))))

    if 'book' in spec:
        # The open book floats under the casting hand, pages toward the reader. It rides the chest, not the hand.
        s = spec['book']
        book = load(slim / (s['file'] + '.glb'))
        height = max(v.co.z for v in book.data.vertices)
        centre = hand_l + Vector(s['from_hand'])
        book.data.transform(Matrix.Translation(centre) @ Matrix.Rotation(math.radians(s['turn']), 4, 'Z')
                            @ Matrix.Rotation(math.radians(s['tilt']), 4, 'X')
                            @ Matrix.Translation((0, 0, -height / 2)))
        rigid(book, 'Book')
        gear.append((s, book, 'Book'))
        extra.append(('Book', 'Chest', centre, centre + Vector((0, 0, 0.1))))

    for _, o, part in gear:
        material(o, part)

    def stub(head, length=0.06):
        return head, head + Vector((0, 0, length))

    top = max(v.co.z for v in body.data.vertices)
    if 'sockets' in spec:
        at = {name: (bone, b[bone].head_local.lerp(b[bone].tail_local, t)) for name, (bone, t) in spec['sockets'].items()}
        add_bones(rig, [(name, bone, *stub(point)) for name, (bone, point) in at.items()]
                  + [('overhead_joint', 'Root', *stub(Vector((0, 0, top + 0.12))))])
    else:
        add_bones(rig, extra + [
        ('R_equip_joint', 'Hand_R', *stub(hold['R'] + Vector((0, -0.02, 0)))),
        ('L_equip_joint', 'Hand_L', *stub(hold['L'] + Vector((0, -0.02, 0)))),
        ('head_joint', 'Head', *stub(b['Head'].head_local.lerp(b['Head'].tail_local, 0.55) + Vector((0, -0.02, 0)))),
        ('chest_fx_joint', trunk, *stub(b[trunk].head_local.lerp(b[trunk].tail_local, 0.4)
                                        + Vector((0, -0.02, 0)))),
        ('overhead_joint', 'Root', *stub(Vector((0, 0, top + 0.12)))),
        ])

    # One skinned mesh, one material for the body and one for each piece of gear.
    bpy.ops.object.select_all(action='DESELECT')
    for o in [o for _, o, _ in gear] + [body]:
        o.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    body.data.polygons.foreach_set('use_smooth', [True] * len(body.data.polygons))
    if 'chips' in spec:                                              # cut crystal keeps its hard facets
        loose = body.vertex_groups['Fx_Shards'].index
        for f in body.data.polygons:
            if all(any(g.group == loose and g.weight > 0.99 for g in body.data.vertices[i].groups) for i in f.vertices):
                f.use_smooth = False

    facing = spec.get('facing', 1)                  # heroes face +X in the game, enemies -X
    side_on = Matrix.Rotation(math.radians(90 * facing), 4, 'Z')
    body.data.transform(Matrix.Scale(scale, 4) @ side_on)
    rig.data.transform(Matrix.Scale(scale, 4) @ side_on)
    bpy.context.view_layer.update()

    out.mkdir(parents=True, exist_ok=True)
    export.export_fbx(str(out / (key + '.fbx')), [rig, body])
    parts = {part: g['file'] for g, _, part in gear}
    textures = [(spec['body'], '', 2048, 'Body')] + [(file, '_' + part, 1024, part) for part, file in parts.items()]
    for source, suffix, size, _ in textures:
        for kind in ('Albedo', 'Normal', 'MaskMap'):
            target = out / ('%s%s_%s.png' % (key, suffix, kind))
            image = bpy.data.images.load(str(slim / ('%s_%s.png' % (source, kind))))
            if image.size[0] == size:
                shutil.copyfile(slim / ('%s_%s.png' % (source, kind)), target)
                continue
            image.scale(size, size)
            image.filepath_raw = str(target)
            image.file_format = 'PNG'
            image.save()

    for _, suffix, _, name in textures:
        textured(name, out / ('%s%s_Albedo.png' % (key, suffix)))
    print('MATERIALS', [m.name for m in body.data.materials])
    tris = sum(len(p.vertices) - 2 for p in body.data.polygons)
    low = min(v.co.z for v in body.data.vertices)
    print('RIGGED', key, 'tris', tris, 'verts', len(body.data.vertices), 'bones', len(rig.data.bones),
          'lowest', round(low, 3))
    for n in (n for n in ('Hips', 'Hand_R', 'Hand_L', 'Foot_R', 'Foot_L', 'Weapon_R', 'Weapon_L') if n in rig.data.bones):
        print('BONE', n, tuple(round(c, 3) for c in rig.data.bones[n].head_local))
    renders(body, work / 'rig', facing, scale)


main()
