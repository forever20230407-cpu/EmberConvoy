"""Build all seven active enemy meshes, shape-key walks and combat atlases.

blender --background --factory-startup --python-exit-code 1 --python Tools/bake_bestiary.py
Append -- --preview DIR for a single pose contact sheet without changing any assets.
Append -- --manifest FILE to emit the enemies section for a manifest rebuild.
Use -- --from-blend after manual edits to either source file. Keep object and material
names, mesh-local pivots, and animation topology intact. Frame 1 is the braced pose,
frames 2–7 form one stride. The default run replaces both generated .blend sources.

The mesh data feeds both Blender and a deterministic orthographic CPU rasterizer.
Axes match PrerenderSpriteAsset (+X nose, +Y port, +Z up, clockwise yaw).
"""
import argparse
import json
import sys
from math import sin, cos, tau, radians
from pathlib import Path

import bpy
from mathutils import Euler, Vector
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'Tools'))
sys.dont_write_bytecode = True
import bake_siege_beast as siege  # noqa: E402
from menu_sprite_stack_baker import write_png  # noqa: E402

OUT = ROOT / 'Assets' / 'Sprites' / 'Prerendered'
MATS = {
    'tar': '201e25', 'ash': '42444b', 'iron': '55585b', 'nickel': '9c9484',
    'rust': 'a45135', 'paint': 'c58337', 'copper': 'aa6b48', 'stencil': 'dfc994',
    'boot': '433636', 'cloth': '576259', 'wrap': 'a59172', 'cloth2': '92906e',
    'bruise': '59313b', 'raw': '974348', 'hide': 'b78772', 'scar': 'cd7054',
    'blood': '761f2e', 'scab': 'b33726', 'horn': 'd7bd87', 'tooth': 'eee0ae',
    'soot': '32262c', 'chitin': '675456', 'moss': '656740', 'acid': '94a84f',
    'sap': 'bed169', 'flare': 'ff8c39', 'coal': 'ed4a21', 'eye': 'ffe99b',
}
LUT = np.array([list(bytes.fromhex(c)) for c in MATS.values()], np.float32)
IDS = {name: i for i, name in enumerate(MATS)}
EMISSION = np.array([name in {'sap', 'eye', 'coal', 'flare'} for name in MATS])
METAL = np.array([name in {'iron', 'ash', 'nickel', 'paint', 'rust', 'copper'} for name in MATS])
TILT = radians(38)


class Mesh:
    """Lofted rings with continuously changing sections and optional bevels."""

    def __init__(self):
        self.v, self.f, self.m = [], [], []

    def rings(self, mat, loops):
        n, base = len(loops[0]), len(self.v)
        for j, loop in enumerate(loops):
            self.v.extend(loop)
            if j == 0:
                continue
            for i in range(n):
                a, b = base + i, base + (i + 1) % n
                self.f.extend(((a, b, b+n), (a, b+n, a+n)))
                self.m.extend([IDS[mat]] * 2)
            base += n
        first = base - (len(loops)-1)*n
        for i in range(1, n-1):
            self.f.extend(((first, first+i+1, first+i), (base, base+i, base+i+1)))
            self.m.extend([IDS[mat]] * 2)

    def form(self, mat, pos, radii, rot=(0, 0, 0), *, plate=False):
        transform = Euler(rot).to_matrix()
        if plate:
            rim = [(-.76, -1), (.76, -1), (1, -.72), (1, .72), (.76, 1), (-.76, 1), (-1, .72), (-1, -.72)]
            taper = [(-1, .87), (-.62, 1), (.62, 1), (1, .87)]
        else:
            rim = [(cos(a*tau/10), sin(a*tau/10)) for a in range(10)]
            taper = [(-.98, .23), (-.72, .7), (-.32, .95), (.24, .975), (.73, .70), (.98, .21)]
        x, y, z = radii
        self.rings(mat, [[tuple(Vector(pos)+transform @ Vector((u*x*r, v*y*r, h*z)))
                          for u, v in rim] for h, r in taper])

    def plate(self, *args):
        self.form(*args, plate=True)

    def spine(self, mat, *sections, n=9):
        """Parallel-transport a profile along bones, tendons and curved tips."""
        points = [Vector(s[:3]) for s in sections]
        loops = []
        for j, (p, s) in enumerate(zip(points, sections)):
            t = (points[min(j+1, len(points)-1)] - points[max(0, j-1)]).normalized()
            if not j:
                u = Vector((0, 1, 0)) if abs(t.y) < .9 else Vector((1, 0, 0))
            v = t.cross(u).normalized()
            u = v.cross(t).normalized()
            loops.append([tuple(p + (u * (s[3]*cos(i*tau/n)) + v * (s[-1]*sin(i*tau/n)))) for i in range(n)])
        self.rings(mat, loops)

    def arrays(self):
        return np.array(self.v, np.float32), np.array(self.f, np.int32), np.array(self.m, np.int32)


def gait(frame):
    angle = tau * (frame-1) / 6
    return (cos(angle), sin(angle), .045 * sin(2*angle-.5)) if frame else (.12, 0, 0)


def laborer(kind, frame):
    # Three former road crew. The shoulder yoke and ankle restraints still match.
    mesh = Mesh()
    oval, line, plate = mesh.form, mesh.spine, mesh.plate
    brute, fuel = kind == 'brute', kind == 'boomer'
    step, lift, bob = gait(frame)
    w = .47 if brute else .37 if fuel else .265
    h = 1.32 + bob
    oval('boot', (0, 0, .70+bob), (.24, w, .24))
    line('bruise', (-.07, 0, .65+bob, w*.8, .15), (-.09, 0, h-.27, w*1.1, .32),
         (.08, 0, h, w*1.45, .4), (.20, 0, h+.18, w, .23))
    oval('ash' if brute else 'blood' if fuel else 'cloth', (-.10, 0, h-.16), (.33, w*1.47, .46), (0, .24, 0))
    plate('boot', (0, 0, .84+bob), (.30, w*1.19, .073))
    plate('nickel', (.28, 0, .84+bob), (.04, .087, .054))
    for s in (-1, 1):
        dx, dz = s * step * .36, max(0, s*lift)*.22
        ankle = (dx-.07, s*w*.86, .12+dz)
        knee = (.16+dx*.58+dz, s*w, .44+.52*dz)
        line('ash', (-.03, s*w*.63, .71+bob, .18), (*knee, .137), (*ankle, .10))
        plate('boot', (dx, s*w*.86, .10+dz), (.22, .13, .113), (0, -dz, 0))
        line('wrap' if s == 1 else 'rust', (*knee, .142), (knee[0]-.08, knee[1], knee[2]-.11, .132))
        shoulder = (0, s*w*1.28, h+.02)
        hand = (.46-dx*(.43 if brute else .60), s*(w*1.72+.10), h-(.69 if brute else .42 if fuel else .14)-dx*.29)
        elbow = (.09-dx*.40, hand[1], h-.36)
        r = .253 if brute else .128
        line('raw', (*shoulder, r*1.23), (*elbow, r*.90), (*hand, r*.71))
        oval('iron' if brute else 'rust' if s < 0 else 'cloth2', shoulder, (1.19*r, r*1.28, r*1.25))
        oval('bruise', hand, (r*1.14, r, r*1.06))
        x, y, z = hand
        for j in (-1, 1):
            line('horn' if brute else 'hide', (x+.03, y+j*r*.52, z, r*.48), (x+r*1.43, y+j*r*.54, z-.03, r*.35),
                 (x+r*1.65, y+j*r*.42, z-r, .017))
        if brute:
            plate('ash', (.02, s*.66, h+.14), (.42, .39, .17), (-s*.29, .14, 0))
            plate('paint' if s < 0 else 'rust', (.07, s*.69, h+.26), (.34, .32, .11), (-s*.30, .16, 0))
            for k in (-1, 1):
                plate('nickel', (.04+k*.16, s*.68, h+.37-k*.03), (.034, .29, .03), (-s*.30, .18, 0))
            line('iron', (*elbow, .311), (x, y, z+.08, .275))
            line('copper', (x-.06, y, z+.16, .292), (x, y, z+.07, .282))
            # One shoulder still has a numbered work plate, the other is split.
            if s < 0:
                plate('tar', (.02, -.704, h+.375), (.115, .158, .043), (.3, .16, 0))
                plate('stencil', (-.026, -.694, h+.422), (.038, .114, .018), (.30, .16, 0))
                line('boot', (-.18, -.53, h+.22, .086), (-.46, -.49, h+.53, .063), (-.57, -.05, h+.33, .065))
            else:
                for j in (-1, 1):
                    line('blood', (.098*j, .71, h+.206, .102),
                         (.13*j, .78, h+.367, .118), (.12*j-.155, .86, h+.51, .06))
                    line('horn', (.12*j, .78, h+.39, .076), (.12*j-.24, .917, h+.61, .01))
        elif not fuel:
            # Torn poncho and exposed shoulder growths.
            line('cloth2', (-.25, 0, h+.13, .06), (-.28, s*.27, h, .18), (-.31, s*.30, h-.53-dx*.23, .038))
            oval('scar' if s > 0 else 'scab', (-.20, s*.22, h+.18), (.13, .12, .11))
            line('wrap', (.12, s*.376, h-.24, .126), (x-.04, y, z-.029, .103))
            line('raw', (-.1, s*.198, h+.14, .096), (-.371, s*.264, h+.362, .086), (-.526, s*.403, h+.38, .016))
            oval('coal', (-.245, s*.217, h+.313), (.068, .077, .064))
            plate('wrap', (-.237, s*.111, h+.238), (.157, .094, .068), (-s*.31, -.35, 0))
    # Hood, dark filter cavity and warm pinpoints in the shattered visor.
    x = .51 if brute else .44 if fuel else .355
    z = h + (.01 if brute else .12 if fuel else .18)
    oval('soot', (x-.07, 0, z), (.28, .28, .268))
    oval('horn' if brute else 'wrap' if fuel else 'stencil', (x-.045, 0, z+.077), (.251, .247, .228))
    plate('tar', (x+.196, 0, z+.06), (.107, .225, .141), (0, -.45, 0))
    plate('coal' if brute else 'flare', (x+.274, 0, z+.113), (.053, .156, .047), (0, -.42, 0))
    line('iron' if fuel else 'bruise', (x+.20, 0, z, .15), (x+.28, 0, z-.148, .097))
    if brute:
        for s in (-1, 1):
            line('horn', (x+.26, s*.17, z-.11, .09), (x+.39, s*.24, z-.06, .07), (x+.44, s*.25, z+.10, .016))
        for i in range(3):
            plate('iron', (-.40, 0, h+.22-i*.207), (.14, .48, .09), (0, -.31+i*.35, 0))
            plate('stencil', (-.49, 0, h+.27-i*.207), (.049, .16, .05))
    elif fuel:
        # A fractured red tank caged into the back, white-hot split, iron lugs.
        line('scab', (-.37, 0, .78+bob, .325), (-.42, 0, h, .47),
             (-.32, 0, h+.52, .435), (-.28, 0, h+.615, .35), n=14)
        for q in (-.33, .36):
            x0 = -.404+q*.1
            line('iron', (x0, 0, h+q, .474), (x0+.01, 0, h+q+.09, .467), n=14)
        line('tar', (-.28, 0, h+.59, .259), (-.28, 0, h+.66, .25))
        oval('flare', (-.26, 0, h+.647), (.183, .165, .094))
        oval('eye', (-.23, 0, h+.72), (.093, .107, .05))
        for s in (-1, 1):
            oval('coal', (-.46, s*.431, h+.08), (.195, .125, .203))
            line('flare', (-.83, .13*s, h+.11, .054), (-.85, -.08*s, h-.06, .059), (-.76, .04*s, h-.29, .025))
            line('boot', (-.29, s*.35, h+.38, .055), (.0, s*.39, h+.15, .067), (.28, s*.24, h-.14, .038))
    return mesh


def predator(kind, frame):
    crawler = kind == 'runner'
    acid = kind == 'spitter'
    ram = kind == 'charger'
    mesh = Mesh()
    oval, line, plate = mesh.form, mesh.spine, mesh.plate
    step, lift, bob = gait(frame)
    h = (.72 if crawler else .82 if acid else .87) + bob
    w = .26 if crawler else .328 if acid else .465
    # A low slung torso and an articulated diagonal gait.
    line('raw' if crawler else 'moss' if acid else 'bruise',
         (-.78, 0, h-.07, .112), (-.46, 0, h, w, .26), (.01, 0, h, w*.81, .28), (.32, 0, h, w*1.23, w), (.52, 0, h-.07, w*.92, .20))
    for s in (-1, 1):
        for front in (-1, 1):
            x, y = front*.384, s*w
            dx = .308*s*front*step
            dz = max(0, .208*s*front*lift)
            joint = (x-.23+dx*.54, y*1.55, .363+dz*.80)
            toe = (x+dx+front*.068, s*(w*1.58+.06), .10+dz)
            r = .203 if ram else .120
            line('raw' if not acid else 'cloth', (x, y*.71, h-.04, r*1.5),
                 (*joint, r), (*toe, .078 if not ram else .14))
            oval('ash' if ram else 'bruise' if crawler else 'moss', toe, (r*1.28, r, r*.91))
            oval('chitin' if not acid else 'cloth2', (x-.03, y, h), (.211, r*1.35, r*1.22))
            line('horn', (*toe, r*.56), (toe[0]+r*1.59, toe[1], toe[2]-.067, .014))
            if ram:
                plate('rust', (x, y*1.03, h+.06), (.284, .22, .21), (-s*.53, .27, 0))
                plate('paint', (x, y*1.23, h+.202), (.066, .17, .061), (-s*.53, .25, 0))
        if crawler:
            # The red torn ridge tapers to two whisker-like barbs over the flanks.
            line('scab', (.30, s*.24, h+.05, .108), (-.34, s*.374, h+.224, .10),
                 (-.969, s*.464, h+.145+step*.12, .021))
            line('tooth', (.55, s*.164, h-.12, .066), (.73, s*.19, h-.25, .047), (.82, s*.19, h-.14, .011))
        if acid:
            line('moss', (-.426, s*.195, h, .141), (.19, s*.239, h+.26, .098), (.57, s*.204, h+.49, .062))
            for j in range(3):
                oval('acid' if j % 2 else 'sap', (-.51+j*.219, s*.244, h+.224+.071*j), (.177, .181, .206))
    if crawler:
        for k in range(4):
            line('scar' if k < 3 else 'scab', (.23-k*.212, 0, h+.124, .12),
                 (.096-k*.216, 0, h+.406, .112), (-.144-k*.238, 0, h+.49-k*.058, .014))
        oval('soot', (.566, 0, h), (.369, .249, .202))
        oval('horn', (.61, 0, h+.083), (.31, .199, .192), (0, .22, 0))
        for s in (-1, 1):
            oval('coal', (.69, s*.17, h+.09), (.133, .065, .076))
            line('bruise', (-.41, s*.075, h, .08), (-.87, s*.11, h-.12+step*.12, .054), (-1.11, s*.24, h+step*.2, .012))
    elif acid:
        # Translucent bile-filled crop climbing to a split tubular beak.
        oval('acid', (-.33, 0, h+.16), (.453, .375, .419))
        oval('sap', (-.355, 0, h+.44), (.278, .252, .205))
        line('cloth', (.18, 0, h, .252), (.31, 0, h+.42, .209), (.61, 0, h+.60, .201), (.84, 0, h+.62, .167))
        line('acid', (.27, 0, h, .151), (.578, 0, h+.343, .178), (.78, 0, h+.484, .109))
        line('tar', (.807, 0, h+.62, .151), (.90, 0, h+.673, .147))
        oval('sap', (.914, 0, h+.676), (.056, .082, .106))
        for s in (-1, 1):
            line('horn', (.47, s*.137, h+.66, .071), (.85, s*.16, h+.741, .051), (.986, s*.138, h+.74, .012))
            oval('eye', (.629, s*.162, h+.69), (.072, .055, .066))
    else:
        oval('iron', (.70, 0, h-.02), (.432, .444, .332))
        for i in range(4):
            plate('ash' if i % 2 else 'iron', (.60-.384*i, 0, h+.224),
                  (.25, .442-i*.042, .171), (0, -.42+i*.22, 0))
            plate('paint', (.69-.384*i, 0, h+.379), (.068, .343-i*.053, .051), (0, -.42+i*.22, 0))
        plate('rust', (.928, 0, h-.02), (.205, .451, .25), (0, -.28, 0))
        for s in (-1, 1):
            line('horn', (.69, s*.356, h-.112, .157), (1.079, s*.434, h-.114, .12),
                 (1.322, s*.419, h+.132, .081), (1.425, s*.36, h+.372, .018))
            oval('flare', (1.079, s*.293, h+.12), (.107, .082, .07))
        line('stencil', (.832, 0, h+.191, .208), (1.26, 0, h+.409, .108), (1.462, 0, h+.677, .018))
    return mesh


def raster(mesh, size, ortho, angle, center, rest):
    """Barycentric Z buffer. Resolve a 2x grid to a hard alpha pixel footprint."""
    ss = 2
    n = size * ss
    k = n / ortho
    v, f, mat = mesh
    c, s = cos(angle), sin(angle)
    ct, st = cos(TILT), sin(TILT)
    axes = np.array(((c, s, 0), (s*ct, -c*ct, -st), (s*st, -c*st, ct)), np.float32)
    p = ((v-[0, 0, center]) @ axes.T * k + [n/2-.5, n/2-.5, 0]).astype(np.float32)
    tri = p[f]
    norm = np.cross(tri[:, 1]-tri[:, 0], tri[:, 2]-tri[:, 0])
    # Screen has reversed handedness; the near faces have negative 2D area.
    front = norm[:, 2] < -1e-6
    tri, norm, mat = tri[front], -norm[front], mat[front]
    norm /= np.linalg.norm(norm, axis=1, keepdims=True)
    lower = np.ceil(np.clip(tri[:, :, :2].min(1), 0, n-1)).astype(np.int32)
    upper = np.floor(np.clip(tri[:, :, :2].max(1), 0, n-1)).astype(np.int32)
    counts = upper - lower + 1
    areas = counts[:, 0] * counts[:, 1]
    idx = np.repeat(np.arange(len(tri)), areas)
    seq = np.arange(idx.size) - (np.cumsum(areas)-areas)[idx]
    x = lower[idx, 0] + seq % counts[idx, 0]
    y = lower[idx, 1] + seq // counts[idx, 0]
    a, b, d = tri[:, 0], tri[:, 1]-tri[:, 0], tri[:, 2]-tri[:, 0]
    dx, dy = x-a[idx, 0], y-a[idx, 1]
    det = (b[:, 0]*d[:, 1]-b[:, 1]*d[:, 0])[idx]
    u = (dx*d[idx, 1]-dy*d[idx, 0])/det
    w = (dy*b[idx, 0]-dx*b[idx, 1])/det
    in_tri = (u >= -1e-5) & (w >= -1e-5) & (u+w <= 1.00001)
    point = (y*n+x)[in_tri]
    face = idx[in_tri]
    z = (a[face, 2]+u[in_tri]*b[face, 2]+w[in_tri]*d[face, 2]).astype(np.float32)
    depth = np.full(n*n, -1e6, np.float32)
    np.maximum.at(depth, point, z)
    near = z == depth[point]
    pixels, faces = point[near], face[near]
    surface = norm[faces]
    palette = mat[faces]
    # Warm upper-right key, cool steel fill and occlusion at relief changes.
    bright = np.maximum(0, surface @ np.array([.53, -.725, .437], np.float32))
    shine = np.maximum(0, surface @ np.array([.302, -.441, .845], np.float32)) ** 14
    light = .51 + .10 * surface[:, 2] + .58 * bright
    # Interpolate the braced pose to keep corrosion fixed on the walking meshes.
    left, right, top = rest[f[front][faces]].transpose(1, 0, 2)
    position = left + (right-left)*u[in_tri][near, None] + (top-left)*w[in_tri][near, None]
    a, b, c = position.T
    grain = np.sin(11*a-3*b) * np.sin(16*b+4.1*c) + .52 * np.cos(37*a+7*c)*np.sin(48*c-12*a+17*b)
    metal = METAL[palette]
    exposed = np.zeros_like(light)
    cavity = np.zeros_like(light)
    depth = depth.reshape(n, n)
    for offset in (-ss, ss):
        for axis in (0, 1):
            dz = np.roll(depth, offset, axis).ravel()[pixels] - z[near]
            cavity += np.clip(dz/ss-.53, 0, 1) * .133
            exposed += np.clip(-dz/ss-.81, 0, 1) * (.92 if (axis == 1) == (offset < 0) else .31)
    light = np.round(light*9.0)/9.0 * (1-cavity)
    pigment = LUT[palette] * (1+grain[:, None]*.071)
    pigment[metal & (grain < -.984)] *= [.65, .57, .54]
    pigment[metal & (grain > 1.16)] = [143, 118, 90]
    color = pigment*light[:, None] * [1.04, 1, .97] + (1-bright[:, None])*[1, 4, 9]
    color += (exposed*(10+metal*15)*(1+.31*grain))[:, None] * [1, .93, .77]
    color += (shine*(13+32*METAL[palette]))[:, None] * [1, .91, .78]
    lit = EMISSION[palette]
    color[lit] = LUT[palette[lit]] + 17*bright[lit, None]
    canvas = np.zeros((n*n, 3), np.float32)
    canvas[pixels] = color
    rgb = canvas.reshape(size, ss, size, ss, 3).sum((1, 3))
    coverage = (depth > -1e5).reshape(size, ss, size, ss).sum((1, 3))
    solid = coverage >= 2
    rgba = np.zeros((size, size, 4), np.uint8)
    rgba[solid, :3] = np.clip(np.rint(rgb[solid] / coverage[solid, None] / 4)*4, 0, 255)
    rgba[solid, 3] = 255
    outline = np.logical_or.reduce([np.roll(solid, s, a) for s in (-1, 1) for a in (0, 1)]) & ~solid
    rgba[outline] = (27, 23, 28, 217)
    if rgba[[0, -1], :, 3].any() or rgba[:, [0, -1], 3].any():
        raise ValueError(f"Clipped frame at {size}px, angle {angle:.3f}")
    return rgba


# Frame size, walking stride distance (world units), vertical centering,
# per-character stature in the shared 12.903 pixels / model unit projection.
KINDS = {
    'walker': (36, 28, .78, 1),
    'runner': (36, 36, .49, 1),
    'boomer': (44, 28, .85, 1.21),
    'spitter': (40, 31, .78, 1.075),
    'brute': (52, 34, .75, 1.252),
    'charger': (48, 32, .73, 1),
}
EXTRAS = {'bio_round': (20, 1.9, 8), 'heavy_round': (24, 2.1, 8),
          'spore': (22, 2.05, 1), 'mine': (32, 2.25, 1), 'fragment': (16, 1.6, 1)}


def create_scene(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.name = name
    scene.frame_start, scene.frame_end = 1, 7
    scene.view_settings.view_transform = 'Standard'
    scene.display.shading.color_type = 'MATERIAL'
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.show_cavity = True
    scene.display.shading.cavity_type = 'BOTH'
    scene.display.shading.studio_light = 'paint.sl'
    scene.render.film_transparent = True
    scene.render.resolution_x = 960
    scene.render.resolution_y = 960
    camera = bpy.data.objects.new('Projection / 38 degrees', bpy.data.cameras.new('Combat'))
    scene.collection.objects.link(camera)
    camera.location = (0, -sin(TILT)*20, 1 + cos(TILT)*20)
    camera.rotation_euler = (Vector((0, 0, 1)) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    camera.data.type, camera.data.ortho_scale = 'ORTHO', 11.5
    scene.camera = camera
    for label, pos, power, color in (
        ('Dusk', (.51, .57, .79), 3.2, (1, .84, .71)),
        ('Fill', (-.45, -.61, .43), 1.3, (.68, .79, 1)),
    ):
        sun = bpy.data.objects.new(label, bpy.data.lights.new(label, type='SUN'))
        scene.collection.objects.link(sun)
        sun.data.energy, sun.data.color = power, color
        sun.location = Vector(pos) * 8
        sun.rotation_euler = (-sun.location).to_track_quat('-Z', 'Y').to_euler()
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == 'VIEW_3D':
                view = area.spaces.active
                view.shading.color_type = 'MATERIAL'
                view.shading.show_cavity = True
                view.shading.light = 'STUDIO'
                view.shading.type = 'SOLID'
                view.region_3d.view_rotation = Vector((-.67, .92, -1.16)).to_track_quat('-Z', 'Y')
                view.region_3d.view_location = Vector((0, 0, 1))
                view.region_3d.view_distance = 10
    for key, index in IDS.items():
        mat = bpy.data.materials.new(key)
        mat.diffuse_color = (*((LUT[index]/255)**2.2), 1)
        mat.roughness = .61 if METAL[index] else .84
        mat.metallic = .48 if METAL[index] else 0
        shader = mat.node_tree.nodes.get("Principled BSDF")
        shader.inputs['Base Color'].default_value = mat.diffuse_color
        shader.inputs['Metallic'].default_value = mat.metallic
        shader.inputs['Roughness'].default_value = mat.roughness
        if EMISSION[index]:
            shader.inputs["Emission Color"].default_value = mat.diffuse_color
            shader.inputs["Emission Strength"].default_value = .83


def open_source(name):
    bpy.ops.wm.open_mainfile(filepath=str(ROOT/'Assets'/'Models'/(name+'.blend')), use_scripts=False)
    for key, index in IDS.items():
        srgb = np.asarray(bpy.data.materials[key].diffuse_color[:3]) ** (1./2.2)
        LUT[index] = np.rint(srgb * 255)


def sample_model(name, poses):
    """Read edited mesh data in pivot-local space, including evaluated shape keys."""
    sequence = []
    obj = bpy.data.objects[name]
    for frame in poses:
        bpy.context.scene.frame_set(frame + 1)
        evaluated = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
        mesh = evaluated.to_mesh()
        try:
            mesh.calc_loop_triangles()
            points = np.empty(3 * len(mesh.vertices), np.float32)
            mesh.vertices.foreach_get('co', points)
            faces = np.empty(3 * len(mesh.loop_triangles), np.int32)
            mesh.loop_triangles.foreach_get('vertices', faces)
            slots = np.empty(len(mesh.loop_triangles), np.int32)
            mesh.loop_triangles.foreach_get('material_index', slots)
            palette = np.array([IDS[m.name] for m in mesh.materials], np.int32)
            triangles = faces.reshape(-1, 3)
            if sequence and not np.array_equal(sequence[0][1], triangles):
                raise ValueError(f'{name} changes topology at frame {frame+1}')
            sequence.append((points.reshape(-1, 3), triangles, palette[slots]))
        finally:
            evaluated.to_mesh_clear()
    return sequence


def save_scene(name):
    bpy.context.scene.frame_set(1)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Assets'/'Models'/(name+'.blend')), compress=True)


def add_mesh(name, sequence, pos):
    vertices, faces, mats = sequence[0]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    for key in MATS:
        mesh.materials.append(bpy.data.materials[key])
    mesh.polygons.foreach_set('material_index', mats)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = pos
    if len(sequence) > 1:
        obj.shape_key_add(name='Braced')
        for frame, (verts, faces_i, mats_i) in enumerate(sequence[1:], start=2):
            assert np.array_equal(faces_i, faces) and np.array_equal(mats_i, mats)
            pose = obj.shape_key_add(name='Stride %02d' % (frame-1), from_mix=False)
            pose.data.foreach_set('co', verts.ravel())
            for i in (-1, 0, 1):
                pose.value = float(i == 0)
                pose.keyframe_insert(data_path='value', frame=frame+i)


def render_sheet(name, sequence, size, ortho, center=0, directions=16, *, preview=False):
    count = len(sequence)*directions
    cols = min(8, directions)
    out = np.zeros((size*count//cols, size*cols, 4), np.uint8)
    for i in range(count):
        if preview and i not in (0, 2, 4, 7, 11, 14):
            continue
        yaw = tau*(i % directions)/directions
        tile = raster(sequence[i//directions], size, ortho, yaw, center, sequence[0][0])
        y, x = i//cols*size, i % cols*size
        out[y:y+size, x:x+size] = tile
    if not preview:
        write_png(OUT/(name+'.png'), out)
    print(f'{name}: {directions} directions x {len(sequence)} frames', flush=True)
    return out


def preview_grid(path, tiles):
    grid = np.zeros((640, 1430, 4), np.uint8)
    grid[:, :] = (82, 69, 61, 255)

    def put(tile, x, y, scale=1):
        if scale != 1:
            tile = np.repeat(np.repeat(tile, scale, 0), scale, 1)
        region = grid[y:y+tile.shape[0], x:x+tile.shape[1]]
        mask = tile[:, :, 3] > 0
        region[mask] = tile[mask]
    for j, i in enumerate((0, 2, 4, 7, 11, 14)):
        for k, (kind, (size, *_)) in enumerate(KINDS.items()):
            x, y = i % 8*size, i//8*size
            tile = tiles[kind][y:y+size, x:x+size]
            put(tile, j*130+52-size, 91*k, 2)
            put(tile, j*130+83, 91*k, 1)
        if j < 4:
            x, y = i % 8*232, i//8*232
            offset = np.array(siege.PIVOT)
            a = tau*i/16
            dx = round(232/9 * offset[0]*cos(a))
            dy = round(232/9 * (offset[0]*sin(a)*cos(TILT)-offset[2]*sin(TILT)))
            px, py = 840+j % 2*298, 40+j//2*254
            put(tiles['boss'][y:y+232, x:x+232], px, py)
            put(tiles['crown'][y:y+232, x:x+232], px+dx, py+dy)
    for i, (name, (size, *_)) in enumerate(EXTRAS.items()):
        put(tiles[name][:, :size], i*100+36, 565, 2)
    write_png(path/'bestiary.png', grid)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--preview', type=Path)
    parser.add_argument('--manifest', type=Path)
    parser.add_argument('--from-blend', action='store_true')
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    preview = bool(args.preview)
    poses = range(1 if preview else 7)
    enemies, tiles = {}, {}
    if args.from_blend:
        open_source('road_crew')
    else:
        create_scene('Ember Convoy | Lost road crew')

    def entry(key, file, label, stride, size, ortho, radius):
        enemies[key] = dict(enabled=True, display_name=label, pixel_art=True, directions=16, anim_frames=7,
                            cols=8, rows=14, camera_tilt_deg=38, world_scale=.264 if size == 232 else .528,
                            collision_radius=radius, walk_cycle_distance=stride,
                            chassis=dict(texture=file+'.png', frame_w=size, frame_h=size, ortho_scale=ortho))
    specs = [('感染者', 6.5), ('迅捷感染者', 6.5), ('燃料自爆体', 9), ('酸液喷吐体', 7.5), ('重型突变体', 11.5), ('冲锋者', 9.5)]
    for i, (kind, (size, stride, center, height)) in enumerate(KINDS.items()):
        key = 'zombie_'+kind
        if args.from_blend:
            seq = sample_model(key, poses)
        else:
            ctor = laborer if kind in {'walker', 'brute', 'boomer'} else predator
            seq = [ctor(kind, f).arrays() for f in poses]
            for v, _, _ in seq:
                v *= height
            add_mesh(key, seq, ((i % 3-1)*3.3, (i//3-.5)*3, 0))
        file = key+'_px_16dir'
        ortho = round(size*.0775, 4)
        tiles[kind] = render_sheet(file, seq, size, ortho, center*height, preview=preview)
        entry(key, file, specs[i][0], stride, size, ortho, specs[i][1])
    if args.from_blend:
        open_source(siege.KEY)
    else:
        if not preview:
            save_scene('road_crew')
        create_scene('Ember Convoy | Kiln beast')
    for name, file, pos in (('boss', 'body_16dir', (0, 0, 0)), ('crown', 'cannon_16dir', siege.PIVOT)):
        if args.from_blend:
            seq = sample_model(name, poses if name == 'boss' else range(1))
        else:
            seq = [siege.body(Mesh(), f).arrays() for f in poses] if name == 'boss' else [siege.crown(Mesh()).arrays()]
            add_mesh(name, seq, pos)
        tiles[name] = render_sheet(siege.KEY+'_'+file, seq, 232, 9, preview=preview)
    entry(siege.KEY, siege.KEY+'_body_16dir', '腐化重炮兽', 64, 232, 9, 23)
    enemies[siege.KEY]['turret'] = dict(texture=siege.KEY+'_cannon_16dir.png', frame_w=232, frame_h=232,
                                        pivot_x=siege.PIVOT[0], pivot_y=0, pivot_z=siege.PIVOT[2])
    for i, (name, (size, ortho, count)) in enumerate(EXTRAS.items()):
        if args.from_blend:
            seq = sample_model(name, range(1))
        else:
            seq = [siege.mote(Mesh(), name).arrays()]
            add_mesh(name, seq, ((i-2)*2, 4.75, .32))
        tiles[name] = render_sheet(siege.KEY+'_'+name, seq, size, ortho, directions=count, preview=preview)
    if preview:
        preview_grid(args.preview, tiles)
    elif not args.from_blend:
        save_scene(siege.KEY)
    if args.manifest:
        args.manifest.write_text(json.dumps(enemies, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')


if __name__ == '__main__':
    main()
