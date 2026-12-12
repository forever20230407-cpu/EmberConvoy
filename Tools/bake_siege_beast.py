"""The kiln beast. Geometry for bake_bestiary.py and BossController's visual origin."""
from math import tau, cos, sin

KEY = 'corrupted_siege_beast'
PIVOT = (-.35, 0, 2.0)
MOUTH = 2.83


def body(mesh, frame):
    oval, line, plate = mesh.form, mesh.spine, mesh.plate
    # The walking ironworks. Its spinal cavity surrounds a fixed saddle.
    angle = tau*(frame-1)/6
    breath = .056*sin(angle*2) if frame else 0
    line('bruise', (-2.96, 0, .61, .26), (-2.38, 0, .86, .97, .60), (-.97, 0, 1, 1.52, .92),
         (.56, 0, 1, 1.62, 1.0), (1.80, 0, 1, 1.22, .85), (2.26, 0, .82, .49), n=16)
    for i in range(4):
        x = -2.55+i*.43
        plate('chitin' if i % 2 == 0 else 'ash', (x, 0, 1.16+i*.137), (.41, .76+.13*i, .27), (0, -.32, 0))
        plate('copper', (x-.245, 0, 1.33+i*.135), (.077, .55+.14*i, .095), (0, -.32, 0))
    for s in (-1, 1):
        # Crustacean gait with three feet planted as their counterparts lift.
        for i in range(3):
            x, spread = (1.42, -.06, -1.47)[i], (.79, 0, -.61)[i]
            phase = angle + (i + (s < 0))*tau/2
            stride = .386*cos(phase) if frame else .025
            lift = .31*max(0, sin(phase)) if frame else 0
            elbow = (x-.13+.45*stride, s*(1.81 if i != 1 else 2.16), 1.21+lift*.45)
            wrist = (x+spread*.64+stride, s*(2.17 if i != 1 else 2.76), .35+lift)
            foot = (wrist[0]+spread*.25, wrist[1], .17+lift)
            line('raw', (x, s*.91, 1.04, .58), (*elbow, .48),
                 (wrist[0], wrist[1], wrist[2]+.34, .29), (*foot, .237))
            oval('soot', foot, (.405, .39, .177))
            oval('chitin', elbow, (.558, .436, .435))
            line('iron', (*elbow, .435), (wrist[0], wrist[1], wrist[2]+.17, .297), (*wrist, .34))
            line('rust', (wrist[0], wrist[1], wrist[2]+.18, .352), (*wrist, .357))
            for j in (-1, 0, 1):
                x0, y0, z0 = foot
                line('horn', (x0+.10, y0+j*.17, z0, .111), (x0+.33, y0+j*.179, z0+.035, .118),
                     (x0+.57, y0+j*.224, z0-.123, .027))
            plate('ash' if i != 1 else 'rust', (elbow[0], elbow[1], elbow[2]+.297),
                  (.51, .484, .207), (-s*.38, .13, s*spread*.47))
            line('horn', (elbow[0]-.21, elbow[1], elbow[2]+.34, .156),
                 (elbow[0]-.49, elbow[1]+s*.16, elbow[2]+.56, .082),
                 (elbow[0]-.71, elbow[1]+s*.22, elbow[2]+.64, .012))
            # Broken lines of yellow paint and countersunk rivets on the upper shield.
            plate('paint', (elbow[0]+.178, elbow[1], elbow[2]+.47),
                  (.078, .429, .043), (-s*.38, .13, s*spread*.47))
            for j in (-1, 1):
                oval('nickel', (elbow[0]+.322, elbow[1]+j*.265, elbow[2]+.465-s*j*.101), (.062,)*3)

        for i in range(6):
            x = -2.08+i*.686
            y = s*(1.2+.188*sin(i*.775))
            z = 1.44+breath+.15*sin(i*.658)
            oval('raw', (x, y, z), (.397, .378, .334))
            oval('scab', (x, y, z+.164), (.297, .25, .285))
            oval('flare' if i in (1, 4) else 'coal', (x, y+.039*s, z+.334), (.16, .145, .15))
            line('wrap', (x+.27, y+.16*s, z-.12, .143), (x+.207, y, z+.20, .123),
                 (x+.064, y-.40*s, z+.36, .092), (x-.17, y-.61*s, z+.405, .027))
        # Arched manifold embracing the infected ribcage.
        line('iron', (-2.35, s*.71, 1.19, .13), (-2.0, s*.91, 1.81, .13), (-1.32, s*.96, 1.93, .13),
             (.47, s*.92, 1.99, .13), (1.26, s*.91, 1.70, .13))
        for x in (-1.29, -.63, .03, .66):
            plate('copper', (x, s*.94, 1.96), (.073, .165, .148))
        # Split skull with an underbite and swept horns.
        line('wrap', (1.16, s*.69, 1.57, .386), (1.74, s*.91, 1.84, .296),
             (2.41, s*1.204, 1.882, .18), (2.992, s*1.24, 1.298, .042))
        line('horn', (2.165, s*1.079, 1.892, .215), (2.48, s*1.213, 1.84, .181), (2.994, s*1.24, 1.297, .032))
        line('horn', (2.17, s*.658, .73, .239), (2.62, s*.884, .576, .222),
             (3.16, s*.854, .753, .143), (3.49, s*.724, 1.217, .024))
        oval('tar', (2.295, s*.56, 1.30), (.501, .338, .292))
        oval('coal', (2.414, s*.635, 1.432), (.294, .239, .188))
        oval('eye', (2.476, s*.666, 1.523), (.173, .128, .101))
        plate('rust', (2.085, s*.529, 1.643), (.436, .304, .145), (-s*.32, .27, -s*.37))
    oval('tar', (2.47, 0, .88), (.579, .653, .409))
    oval('raw', (2.428, 0, .592), (.672, .629, .245))
    for i in range(-3, 4):
        x = 2.941-.047*abs(i)
        line('tooth', (x, i*.143, 1.18, .097), (x+.046, i*.143, .878+.057*(i % 2), .021))
        line('horn', (x+.07, i*.14, .646, .086), (x+.074, i*.14, .823+.115*(i % 2), .022))
    line('wrap', (1.41, 0, 1.424, .826, .49), (2.139, 0, 1.51, .54, .413),
         (2.62, 0, 1.31, .465, .31), (3.04, 0, 1.19, .393, .209))
    plate('iron', (2.213, 0, 1.813), (.595, .31, .134), (0, .33, 0))
    for i in range(3):
        plate('copper', (1.972+i*.232, 0, 2.028-i*.078), (.056, .241, .055), (0, .28, 0))
        plate('soot', (2.881, i*.214-.214, 1.425), (.131, .061, .051), (0, .31, 0))
    line('tar', (-.35, 0, 1.55, 1.18), (-.35, 0, 1.933, 1.16), n=24)
    line('iron', (-.35, 0, 1.88, 1.184), (*PIVOT, 1.142), n=24)
    for i in range(18):
        a = i*tau/18
        plate('nickel', (-.35+1.083*cos(a), 1.083*sin(a), 2.005), (.062, .101, .06), (0, 0, a))
    return mesh


def crown(mesh):
    oval, line, plate = mesh.form, mesh.spine, mesh.plate
    # A furnace-like crown grafted into the beast's back. The iris is a separate
    # dark inset so its open throat is legible head on as well as in profile.
    line('iron', (0, 0, -.145, .97), (0, 0, .224, .91), n=20)
    oval('bruise', (-.456, 0, .357), (1.071, .95, .598))
    plate('ash', (-.526, 0, .716), (.826, .739, .249), (0, -.075, 0))
    plate('iron', (-.574, 0, .896), (.723, .561, .127), (0, -.075, 0))
    for i in range(4):
        x = -1.026+i*.312
        plate('tar', (x, 0, 1+.025*i), (.11, .412, .044))
        plate('coal' if i % 2 else 'flare', (x, 0, 1.041+.025*i), (.053, .338, .025))
    line('iron', (.0, 0, .06, .594), (.821, 0, 0, .478), (2.408, 0, 0, .398), (2.67, 0, 0, .435), n=14)
    for x, r, mat in ((.36, .637, 'rust'), (.588, .59, 'nickel'), (1.314, .514, 'ash'), (2.162, .534, 'rust'), (2.355, .612, 'iron')):
        line(mat, (x, 0, 0, r), (x+.136, 0, 0, r), n=14)
    line('ash', (2.386, 0, 0, .595), (2.683, 0, 0, .641), (MOUTH, 0, 0, .558), n=14)
    line('tar', (MOUTH-.02, 0, 0, .453), (MOUTH+.001, 0, 0, .421), n=14)
    line('coal', (MOUTH, 0, 0, .27), (MOUTH+.005, 0, 0, .22), n=14)
    for s in (-1, 1):
        line('raw', (.214, s*.458, .016, .159), (1.251, s*.409, .017, .116), (2.524, s*.511, .008, .094))
        plate('rust', (-.501, s*.671, .778), (.856, .147, .206), (-s*.44, 0, 0))
        for i in range(4):
            x = -1.15+i*.384
            oval('blood', (x, s*.797, .484), (.24, .269, .297))
            oval('flare' if i % 2 else 'coal', (x, s*.863, .553), (.142, .229, .174))
        line('horn', (.287, s*.609, .61, .151), (.786, s*.721, .554, .134), (1.416, s*.643, .36, .015))
        for i in range(4):
            plate('copper', (.80+i*.321, s*.285, .383), (.088, .13, .117), (-s*.5, .22, 0))
    return mesh


def mote(mesh, name):
    oval, line, plate = mesh.form, mesh.spine, mesh.plate
    if name == 'bio_round':
        line('moss', (-.73, 0, 0, .044), (-.11, 0, 0, .348), (.359, 0, 0, .322), (.649, 0, 0, .11))
        oval('acid', (.213, 0, .096), (.428, .338, .287))
        oval('sap', (.292, 0, .251), (.262, .227, .155))
    elif name == 'heavy_round':
        line('ash', (-.776, 0, 0, .331), (.226, 0, 0, .428), (.737, 0, 0, .165))
        line('rust', (-.476, 0, 0, .406), (-.202, 0, 0, .414))
        oval('flare', (.369, 0, .043), (.391, .33, .359))
        oval('eye', (.506, 0, .176), (.233, .166, .162))
    elif name == 'fragment':
        plate('iron', (0, 0, 0), (.524, .376, .21), (.19, .224, .33))
        plate('rust', (.218, 0, .17), (.244, .351, .084), (.19, .224, .33))
    else:
        toxic = name == 'spore'
        oval('moss' if toxic else 'ash', (0, 0, 0), (.605, .605, .252))
        for i in range(6):
            a = tau*i/6
            oval('acid' if toxic else 'rust', (.44*cos(a), .44*sin(a), .09), (.193, .193, .17))
            if not toxic:
                line('horn', (.502*cos(a), .502*sin(a), .105, .111), (.899*cos(a), .899*sin(a), .34, .029))
        oval('sap' if toxic else 'flare', (0, 0, .231), (.296, .296, .213))
        oval('eye', (0, 0, .351), (.146, .146, .154))
    return mesh


if __name__ == '__main__':
    raise SystemExit('This is a geometry module. Run Blender with --python Tools/bake_bestiary.py instead.')
