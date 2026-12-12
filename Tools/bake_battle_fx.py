"""Bake EmberConvoy's combustion, electric discharge and ground decals.

Run with Python 3 + numpy + Pillow, from any directory. This atlas is sampled
directly by CombatOverlayRenderer and GroundDecalLayer, without interpolation.
Motion is generated from fixed fields advected through successive frames.
"""
from pathlib import Path

import numpy as np
from PIL import Image

DEST = Path(__file__).resolve().parents[1] / "Assets" / "Sprites" / "FX"
DEST.mkdir(exist_ok=True)
SIZE, FRAMES = 112, 12
Y, X = (np.indices((SIZE, SIZE)) + .5) * (2 / SIZE) - 1
R = np.hypot(X, Y)
A = np.arctan2(Y, X)
TAU = np.pi * 2
atlas = np.zeros((SIZE * 16, SIZE * FRAMES, 4), dtype=np.uint8)
field = np.random.default_rng(625).uniform(-1, 1, (128, 128))


def sat(x):
    return np.clip(x, 0, 1)


def noise(x, y, freq, seed):
    x, y = x * freq + seed * 17, y * freq - seed * 23
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    u, v = x - i, y - j
    u, v = u*u*(3 - 2*u), v*v*(3 - 2*v)
    def f(a, b):
        return field[(j + b) % 128, (i + a) % 128]
    return (1-v)*((1-u)*f(0, 0) + u*f(1, 0)) + v*((1-u)*f(0, 1) + u*f(1, 1))


def ramp(colors, value):
    rgb = np.array([list(bytes.fromhex(c)) for c in colors.split()])
    return rgb[(sat(value)*len(rgb)).astype(int).clip(0, len(rgb)-1)]


def put(row, frame, rgb, alpha):
    tile = atlas[row*SIZE:(row+1)*SIZE, frame*SIZE:(frame+1)*SIZE]
    tile[:, :, :3] = rgb
    tile[:, :, 3] = np.rint(255*sat(alpha))
    tile[tile[:, :, 3] == 0] = 0


def billow(frame, t, seed):
    # Rolls pull apart as the core cools. Use the same field for silhouette,
    # occlusion and bounced light to keep small puffs legible at game scale.
    x = X + .14*np.sin(4*Y + seed + 2*t)
    y = Y + t*.54 - .12*np.cos(6*X + seed)
    plume = noise(x, y, 3.5, seed) + .48*noise(x, y, 9, seed+3)
    grain = noise(x, y, 19, seed-1) + .6*noise(x, y, 41, seed)
    roll = .11*plume + .028*grain
    cloud = .66 - R + roll + .085*np.sin(A*6 + seed + t)
    for i in range(7):
        a = TAU*i/7 + seed + .23*t
        size = .29 + .07*np.sin(12*seed + 3*i + t)
        lobe = size - np.hypot(X - .52*np.cos(a), Y - .52*np.sin(a))
        cloud = np.maximum(cloud, lobe + .42*roll)
    cloud = np.minimum(cloud, (.98-R)*1.6)
    edge = cloud - .17*t*t
    light = (.5 + .2*(X-Y) + .21*plume + .065*grain
             + .14*np.sin(15*cloud) - .13*np.cos(5*X + 7*Y))
    smoke = ramp("191a21 26252b 333035 423b3b 534844 665749 806b58 a48868", light)
    density = sat(edge*28)*(.75 + .22*sat(edge*4)) * sat(1.3 - t*.85 + plume*.28)
    put(3+seed, frame, smoke, density)
    if seed < 2:
        fog = ramp("24312a 394432 505935 727c47 98a456 b7bf71 ddd48a", light)
        put(6+seed, frame, fog, density*sat(.76 - .4*t + .58*plume))

    hot = .97 - 1.08*t + .47*cloud + .24*plume + .053*grain - .18*R
    fire = ramp("28232a 3b2b2e 5a322c 803934 a74a2c c15b2b e37931 f0903d ffa943 ffc665 ffdd8b ffe9ac fff4ce fff9df", hot)
    put(seed, frame, fire, sat(edge*34)*sat(1.4 - t**3 + .54*plume*t))


def flare(frame, t):
    # The cold discharges are recoloured by the renderer.
    rays = .5 + .26*np.sin(A*7 + .5) + .17*np.sin(A*16) + .12*np.cos(A*21 + 2)
    jag = .07*noise(X, Y, 9, 40) + .03*noise(X, Y, 22, 59)
    front = .46 + .46*rays**3 - R + jag - .21*t
    energy = 1.3*front + .1 - .4*t
    color = ramp("a7452b ed7935 ffa74d ffd376 ffeeb2 fff9e0", energy + .4)
    put(8, frame, color, np.maximum(sat(front*18), sat(.98-R)*.44))
    put(9, frame, ramp("61656e a6aeb3 e6e6e6 ffffff", energy+.42),
        np.maximum(.28*sat(.98-R), sat((front-.08)*12)))

    # Leading jet, two shorter diagonal tongues and a recessed hot root.
    u = (X+.78)/1.78
    v = Y + .024*np.sin(16*u+t*8)*u
    length = .91 - t*.42
    jet = .27*sat((u+.03)*8)*sat(1 - (sat(u)/length)**1.4) - abs(v)
    fringe = .12*sat((u+.02)*12)*sat(1-u*2.5) - abs(abs(v)-u*1.08)
    plasma = np.maximum(jet, np.minimum(fringe, .45-u)) + .35*jag + .036*noise(X+t*.35, Y, 12, 36)
    plasma = np.minimum(plasma, np.minimum(length-u, u+.02))
    pressure = sat(plasma*32)*sat(1.7 - t*1.15 + .22*noise(X,Y,10,4))
    put(10, frame, ramp("b04e25 ed7b33 ffa347 ffcc62 ffea99 fff4c8 fffbe4", plasma*6), pressure)
    put(11, frame, ramp("647478 8eaea9 c7e9e2 ffffff", plasma*6), pressure)


def crater(frame, size):
    Y, X = (np.indices((size, size)) + .5) * (2 / size) - 1
    R = np.hypot(X, Y)
    powder = noise(X,Y,6,frame) + .56*noise(X,Y,14,frame+8) + .28*noise(X,Y,31,frame+6)
    chips = noise(X,Y,41,frame+4)
    d = R + .056*powder + .024*chips
    cracks = np.zeros_like(R)
    trails = np.zeros_like(R)
    rng = np.random.default_rng(frame)
    for i in range(15):
        a = TAU*(i+rng.random())/15
        lateral = X*np.sin(a) - Y*np.cos(a)
        depth = X*np.cos(a) + Y*np.sin(a)
        ray = rng.uniform(.5, .95) - depth
        trail = sat((ray*.068 - abs(lateral + .012*powder))*75)*sat(depth*5)*sat(ray*6)
        trails = np.maximum(trails, trail)
        if i%2:
            crack = abs(lateral + .048*powder + .01*chips)
            cracks = np.maximum(cracks, sat((.024 - crack)*82)*sat(depth*10)*sat((.46-d)*12))

    # Collapse the centre. The lower left inner wall catches the sunset.
    wall = sat(1 - abs(d-.36)*12)
    soil = .17 + .10*powder + .12*chips + .30*wall + .21*wall*(Y-X) + .18*sat(d*3)
    rgb = ramp("0f1116 18161b 211d21 292225 382c2c 503b32 685044 886c56 a68a69", soil)
    alpha = sat((.73 - d)*2.1 + .08*chips)
    soot = np.maximum(alpha, .74*trails)*sat((1-R)*8)
    heat = np.maximum(.75*sat((.24-d)*4), cracks)
    embers = sat((powder*.46 + chips - .94)*5) * sat((.52-d)*9)
    lava = ramp("ac3c26 e85f23 f89739 ffd57a", .3*powder+heat*.65+embers*.5)
    return (rgb, soot), (lava, np.maximum(heat, embers)*sat((.59-R)*12))


def earth(frame):
    for row, tile in enumerate(crater(frame, SIZE), 12):
        put(row, frame, *tile)
    powder = noise(X,Y,6,frame) + .56*noise(X,Y,14,frame+8) + .28*noise(X,Y,31,frame+6)
    chips = noise(X,Y,41,frame+4)
    d = R + .056*powder + .024*chips
    spill = sat((.48 - d + .13*powder + .05*np.cos(A*5+frame))*26)
    dots = sat((powder*.55 + chips - 1.03)*8)*sat((.92-R)*6)
    put(14, frame, ramp("464646 626262 898989 cccccc ffffff", d+.24*powder),
        np.maximum(spill, dots)*sat((.98-R)*12))


    # Insulated plates turn on in sequence as the field collapses.
    facet = np.cos((A % (TAU/12)) - TAU/24)
    panel = R * facet
    seam = abs(np.sin(6*A))
    band = sat((.92-panel)*80)*sat((panel-.46)*5)
    seams = sat((seam-.085)*34)
    edge = sat((panel-.86)*24)
    joint = sat((.22-seam)*12)
    sweep = np.cos(A*3 - frame*.25)
    light = .42 + .33*edge + .22*sweep + .12*powder
    put(15, frame, ramp("2d5159 48717b 88bec0 b0ddda dcf3dc", light),
        band*seams*(.13 + .57*edge + .12*sweep + .23*joint))


for col in range(FRAMES):
    for variant in range(3):
        billow(col, col/(FRAMES-1), variant)
    flare(col, col/(FRAMES-1))
    earth(col)

alpha = atlas[:, :, 3].reshape(-1, SIZE, FRAMES, SIZE)
assert not alpha[:, [0, -1], :, :].any() and not alpha[:, :, :, [0, -1]].any()
Image.fromarray(atlas).save(DEST / "combustion.png")

# The finale can span most of the visible arena. Re-evaluate the field at 4x.
scorch = [np.dstack([rgb, np.rint(255 * sat(a))]).astype(np.uint8)
          for rgb, a in crater(16, SIZE * 4)]
Image.fromarray(np.hstack(scorch)).save(DEST / "siege_scorch.png")
