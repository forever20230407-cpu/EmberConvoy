"""Industrial set for the arena. From the repository root run
blender -b --factory-startup --python-exit-code 1 -P Tools/build_transfer_station.py -- <scratch-dir>
python Tools/bake_transfer_station.py <scratch-dir>
The model sheet and footprint data share an origin at the foot of each asset.
"""
from pathlib import Path
import json
import sys

import bpy
import bmesh
from mathutils import Vector, Euler
from math import cos, sin, radians, tau, sqrt

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Tools"))
from build_menu_convoy import clear_scene, create_palette
from menu_sprite_stack_baker import _setup_clean_studio_lighting_and_camera

out = Path(sys.argv[sys.argv.index("--") + 1])
out.mkdir(exist_ok=True, parents=True)
clear_scene()
scene = bpy.context.scene
mats = create_palette()
# Each 14 m square has a local ground origin two metres below the centre.
span, ppm, cols, rows = 14, 36, 4, 3
tilt = radians(38)
shadow_polys = {}
index = {}
collection = None
offset = Vector()
yaw = 0.0


def module(name, angle=0):
    global collection, offset, yaw
    i = len(index)
    assert i < rows * cols
    index[name] = i
    shadow_polys[name] = []
    collection = bpy.data.collections.new(name)
    scene.collection.children.link(collection)
    offset = Vector(((i % cols + .5 - cols / 2) * span,
                     ((rows / 2 - i // cols - .5) * span - 2) / cos(tilt), 0))
    yaw = Euler((0, 0, radians(angle))).to_matrix()


def geometry(mat, centre, rotation, dims=None, radii=None, bevel=0):
    mesh = bpy.data.meshes.new(mat)
    obj = bpy.data.objects.new(mat, mesh)
    collection.objects.link(obj)
    bm = bmesh.new()
    if radii:
        r, h, r2 = radii
        bmesh.ops.create_cone(bm, segments=24 if r > .25 else 10,
                              radius1=r, radius2=r2, depth=h, cap_ends=True, cap_tris=False)
    else:
        bmesh.ops.create_cube(bm, size=1)
        bmesh.ops.scale(bm, vec=Vector(dims), verts=bm.verts[:])
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(mats[mat])
    obj.location = offset + yaw @ Vector(centre)
    basis = yaw @ rotation
    obj.rotation_euler = basis.to_euler()
    if bevel:
        mod = obj.modifiers.new("Worn seams", "BEVEL")
        mod.limit_method = "ANGLE"
        mod.width = bevel
        mod.segments = 1

    def project(v):
        x, y, z = obj.location - offset + basis @ v.co
        return round(x - z * .80, 3), round(-y * cos(tilt) + z * .48, 3)

    vertices = [project(v) for v in mesh.vertices]
    polygons = shadow_polys[collection.name]
    for face in mesh.polygons:
        polygons.append([vertices[i] for i in face.vertices])


def box(m, position, size, rot=(0, 0, 0), b=0):
    geometry(m, position, Euler(tuple(map(radians, rot))).to_matrix(), dims=size, bevel=b)


def drum(m, position, r, h, end=None, rot=(0, 0, 0)):
    geometry(m, position, Euler(tuple(map(radians, rot))).to_matrix(), radii=(r,h,r if end is None else end))


def strut(m, a, b, r):
    a, b = Vector(a), Vector(b)
    geometry(m, (a+b)/2, (b-a).to_track_quat('Z', 'Y').to_matrix(), radii=(r,(b-a).length,r))


def tank():
    drum("steel", (0,0,.22), 2.33,.44)
    drum("sheet", (0,0,1.87), 2.1,3.2)
    drum("drum_rust", (0,0,2.45),2.13,.72)
    drum("tarp", (0,0,2.91),2.13,.11)
    for z in (.45,1.44,3.48):
        drum("patch", (0,0,z),2.17,.12)
    drum("sheet",(0,0,3.66),2.15,.28,1.1)
    drum("steel",(0,0,3.82),.66,.12)
    drum("rim",(0,0,3.96),.6,.18)
    drum("rust",(0,0,4.11),.26,.12)
    for i in range(18):
        a, b = i*tau/18, (i+1)*tau/18
        x, y = 2.11*cos(a),2.11*sin(a)
        strut("rust",(x,y,3.5),(x,y,4.1),.036)
        if i not in (7,8,12,13):
            strut("drum_ochre",(x,y,4.1),(2.11*cos(b),2.11*sin(b),4.1),.035)
        if i%2==0:
            strut("steel",(x,y,.54),(x,y,3.43),.038)
    for x in (-.29,.29):
        box("steel_hi",(x,-2.24,2.1),(.063,.085,4.2))
    for i in range(14):
        box("rust",(0,-2.24,.18+.29*i),(.58,.08,.05))
    for y,z in ((-.8,.8),(-.25,.65)):
        strut("rust",(1.6,y,z),(3.24,y,z),.18)
        strut("steel",(3.24,y,.02),(3.24,y,z),.16)
        for x in (2.2,3.2):
            strut("rim",(x,y,z),(x+.12,y,z),.22)


def container(colour):
    box(colour,(0,0,1.1),(5.86,2.4,2.2),b=.05)
    for x in (-2.96,2.96):
        for y in (-1.2,1.2):
            box("steel",(x,y,1.1),(.15,.15,2.24))
        for y in (-.8,-.36,.36,.8):
            box("rim",(x,y,1.1),(.1,.062,2.04))
            box("steel",(x,y,1),(.15,.27,.09))
        for z in (.08,2.12):
            box("rust",(x,0,z),(.13,2.4,.15))
    for i in range(18):
        x = i*.31-2.63
        box(colour,(x,0,2.2),(.15,2.2,.084),b=.025)
        box(colour,(x,-1.21,1.1),(.138,.126,2.1),b=.027)
    for y in (-1.2,1.2):
        for z in (.08,2.12):
            box("patch",(0,y,z),(6,.17,.16))
    for i in range(3):
        box("tarp",(-2.2+i*.34,-1.31,1.52),(.16,.04,.69),(0,24,0))
    box("steel",(1.86,-1.31,1.6),(1.1,.05,.61))
    for i in range(3):
        box("tarp",(1.84,-1.35,1.72-.14*i),(.87,.04,.068))


def vents():
    box("patch",(0,0,.17),(4.3,2.4,.34),b=.09)
    box("rust",(0,0,.73),(4.2,2.27,.8),b=.03)
    box("sheet",(0,0,1.06),(4.2,2.37,.15),b=.04)
    for x in (-1,1):
        drum("steel",(x,0,1.18),.92,.15)
        drum("tire",(x,0,1.27),.82,.08)
        for i in range(7):
            a = tau*i/7
            box("rim",(x+.47*cos(a),.47*sin(a),1.37),(.59,.22,.05),(20,0,12+i*360/7))
        drum("drum_ochre",(x,0,1.42),.27,.14)
        for i in range(-4,5):
            box("steel",(x+.167*i,0,1.57),(.034,2*sqrt(.84**2-(.167*i)**2),.043))
        for z in (.5,.7,.9):
            box("steel",(x,-1.16,z),(1.5,.16,.116))


def derrick():
    for i in range(4):
        def point(z,turn=0):
            a = (i+turn+.5)*tau/4
            r = (1.9-z*.227)
            return r*cos(a),r*sin(a),z
        x,y,_ = point(0)
        box("sheet",(x,y,.21),(.74,.74,.42),b=.05)
        strut("rust",point(0),point(6),.091)
        for j in range(4):
            h = 1.34*j+.43
            strut("patch",point(h),point(h,1),.078)
            strut("steel_hi",point(h),point(h+1.34,1),.057)
            strut("rim",point(h,1),point(h+1.34),.053)
    for z,w in ((4.45,3.63),(5.87,2.58)):
        box("steel",(0,0,z),(w*2,.25,.17))
        for sign in (-1,1):
            strut("rim",(sign*w,0,z),(sign*.3,0,z+.81),.06)
            strut("rust",(sign*w,0,z),(sign*.3,.55,z),.05)
            for i in range(4):
                drum("drum_slate",(sign*(w-.15),0,z-.15-.13*i),.162,.103)
    box("drum_rust",(0,-1,2.6),(1.54,.13,.82))


def fence():
    for i in range(4):
        x = i*2-3
        box("sheet",(x,0,.59),(1.975,.69,1.18),b=.08)
        box("patch",(x,0,.16),(1.96,.89,.32),b=.06)
        box("steel",(x,-.357,.76),(1.83,.043,.56))
        for j in range(4):
            box("drum_ochre",(x-.69+.44*j,-.39,.76),(.21,.05,.59),(0,26,0))
        box("tarp",(x,0,1.17),(.71,.36,.056))
        for j in (-.72,.72):
            drum("steel",(x+j,0,1.18),.072,.04)


def station():
    box("sheet",(0,0,.1),(6.54,2.78,.2),b=.11)
    for x in (-2.17,2.17):
        box("patch",(x,0,1.78),(.3,.28,3.5))
        box("drum_rust",(x,0,.51),(.53,.51,.91))
        for side in (-1,1):
            strut("steel_hi",(x,0,2.61),(x+side*.75,0,3.47),.073)
    for x in (-1.04,.82):
        box("rust",(x,-.5,.82),(.94,.56,1.59),b=.09)
        box("tarp",(x,-.5,1.51),(.96,.61,.78),b=.08)
        box("glass",(x,-.82,1.54),(.68,.08,.43))
        for j in range(3):
            box("drum_ochre",(x-.18+j*.18,-.87,1.59),(.1,.03,.1))
        for a,b in [((.46,1.64),(.73,.87)),((.73,.87),(.58,.57)),((.58,.57),(.41,.7))]:
            strut("tire",(x+a[0],-.68,a[1]),(x+b[0],-.68,b[1]),.054)
    box("patch",(0,0,3.46),(7.8,4.28,.3),b=.08)
    box("drum_rust",(0,0,3.72),(7.91,4.31,.38),b=.08)
    box("tarp",(0,0,3.86),(7.95,4.36,.084))
    for i in range(15):
        if i not in (4,5,10):
            box("sheet",(-3.5+i*.5,0,3.94),(.48,3.93,.11))
    for i in range(3):
        box("drum_ochre",(-2.38+i*.53,0,4.04),(.31,2.47,.06),(0,0,27))
    box("patch",(1.6,.1,4.02),(2.18,1.76,.17))
    for i in range(8):
        box("rim",(.88+.2*i,.1,4.16),(.084,1.48,.14))


def boiler():
    drum("steel",(0,0,.17),1.45,.34)
    drum("drum_rust",(0,0,2.91),1.08,5.4,.65)
    for i in range(5):
        z = 1+i
        drum("patch",(0,0,z),1.15-.079*z,.18)
        if i%2==0:
            drum("tarp",(0,0,z+.33),1.10-.079*z,.41)
    drum("steel",(0,0,5.66),.72,.22)
    drum("tire",(0,0,5.78),.52,.023)
    for s in (-1,1):
        strut("rust",(s*1.21,0,.08),(s*1.21,0,3.32),.142)
        strut("patch",(s*.54,0,3.32),(s*1.37,0,3.32),.182)
        for z in (.45,2,3.11):
            drum("rim",(s*1.21,0,z),.185,.17)


def wreckage():
    for i in range(8):
        a = i*137.5
        x,y = 1.37*cos(radians(a)),.8*sin(radians(a))
        box(("rust","patch","sheet")[i%3],(x,y,.16+i*.052),(1.3,.63,.14),
            (3*i-12,-7+i*2,a),b=.04)
    for x in (-.43,-.22,0,.22,.43):
        box("steel_hi",(x,-.53,.54),(.052,2.43,.056),(13,0,-35))
    for z in (.13,.37):
        drum("tire",(-1.68,-.7,z),.44,.22)
        drum("steel",(-1.68,-.7,z+.12),.27,.03)
    drum("drum_rust",(1.05,.91,.41),.38,.82)
    for z in (.18,.71):
        drum("patch",(1.05,.91,z),.41,.067)


module("tank",-23)
tank()
module("boxcar",-8)
container("drum_rust")
module("switchgear",9)
vents()
module("derrick",11)
derrick()
module("barrier")
fence()
module("station",-9)
station()
module("stack")
boiler()
module("heap",12)
wreckage()
module("northbound",74)
container("drum_slate")
module("pump",-66)
vents()
module("barrier_side",90)
fence()
module("collapsed",-41)
wreckage()

cam = _setup_clean_studio_lighting_and_camera(scene,cols*span*ppm,rows*span*ppm,cols*span)
cam.location = (0,-42*sin(tilt),42*cos(tilt))
cam.rotation_euler = (tilt,0,0)
bpy.data.objects["StudioKey"].rotation_euler = Vector((.8,.61,1)).to_track_quat("Z","Y").to_euler()
scene.render.engine = "CYCLES"
scene.cycles.samples = 9
scene.cycles.max_bounces = 2
scene.cycles.use_denoising = True
scene.render.filter_size = .55
scene.render.threads_mode = "FIXED"
scene.render.threads = 6
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/"Assets/Models/transfer_station.blend"), compress=True)
scene.render.filepath = str(out/"station.png")
(out/"station.json").write_text(json.dumps(dict(index=index,span=span,ppm=ppm,cols=cols,polys=shadow_polys)))
bpy.ops.render.render(write_still=True)
