"""Reusable Blender fabrication vocabulary. +X is forward, +Y is port, Z is height."""
import bpy
from math import sin, cos, tau, radians
from mathutils import Vector, Euler

# Display-referred colours for the dusk key. Emissive swatches have a leading *.
PAINT = dict(
    tyre='24232a', tread='393639', recess='16151c', oil='35343a', plate='585459',
    ash='736c64', nickel='a9a298', lip='d3c4a8', oxide='8c4935', kiln='b55c37',
    enamel='d07942', ochre='cb974d', cloth='968064', olive='767352', chalk='d5c396',
    glass='344959', glint='7495a0', slate='475961', sea='58787a', ivory='d6c6aa',
    copper='b87947', wine='873b35', teal='46847f', gold='*ffae43', tail='*fe4925',
    lamp='*ffe1a1', ice='*77deea', mint='*8ae5b5', ember='*ff7029', white='*fff1ce')
SIDES = (-1, 1)
materials = {}
collection = None
group = 'Frame'
stage = 1
pieces = {}


def setup():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    materials.clear()
    for key, html in PAINT.items():
        m = bpy.data.materials.new(key)
        srgb = bytes.fromhex(html.lstrip('*'))
        m.diffuse_color = (*[(v/255)**2.2 for v in srgb], 1)
        m.metallic = .0 if key in ('tyre', 'tread', 'cloth') else .42
        m.roughness = .24 if key in ('glass', 'glint') else .78
        if html.startswith('*'):
            m.use_nodes = True
            node = m.node_tree.nodes.get('Principled BSDF')
            node.inputs['Emission Color'].default_value = m.diffuse_color
            node.inputs['Emission Strength'].default_value = 1.4
        materials[key] = m


def begin(name, offset):
    global collection, stage
    collection = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(collection)
    collection['offset'] = offset
    pieces.clear()
    stage = 1
    part('Frame')


def part(name, tier=1):
    global group, stage
    group, stage = name, tier


def solid(vertices, faces, mat, loc=(0,0,0), rot=(0,0,0)):
    points, polygons, paints = pieces.setdefault((group,stage), ([],[],[]))
    transform = Euler(tuple(map(radians,rot))).to_matrix() if isinstance(rot,tuple) else rot
    base = len(points)
    p = Vector(loc)
    points.extend(transform @ Vector(v) + p for v in vertices)
    polygons.extend(tuple(base+i for i in f) for f in faces)
    paints.extend([mat]*len(faces))


def finish():
    for (title,tier),(vs,fs,paints) in pieces.items():
        name = f'{collection.name} / {tier} / {title}'
        data = bpy.data.meshes.new(name)
        data.from_pydata(vs, [], fs)
        mats = {m:i for i,m in enumerate(dict.fromkeys(paints))}
        for m in mats:
            data.materials.append(materials[m])
        data.polygons.foreach_set('material_index', [mats[m] for m in paints])
        data.update()
        obj = bpy.data.objects.new(name,data)
        obj['tier'] = tier
        obj.location = collection['offset']
        collection.objects.link(obj)
    return collection


def loft(rings, mat, loc=(0,0,0), rot=(0,0,0)):
    n = len(rings[0])
    top = (len(rings)-1)*n
    fs = [tuple(reversed(range(n))), tuple(range(top,top+n))]
    for k in range(0,top,n):
        for i in range(n):
            a,b=k+i,k+(i+1)%n
            fs.append((a,b,b+n,a+n))
    solid(sum(rings,[]),fs,mat,loc,rot)


def box(mat,x,y,z,l,w,h,c=.0,b=.0,rot=(0,0,0),shift=0):
    """Clipped corners, facet bevel and raked upper hull, in local axes."""
    l,w,h=l/2,w/2,h/2
    b=min(b,l*.45,w*.45,h*.8)
    def profile(z,d):
        a,f=l-d,w-d
        e=min(c,a*.96,f*.96)
        pts=[(-a,-f),(a,-f),(a,f),(-a,f)] if not e else [
            (-a+e,-f),(a-e,-f),(a,-f+e),(a,f-e),(a-e,f),(-a+e,f),(-a,f-e),(-a,-f+e)]
        return [(u+shift*(z/h+1)/2,v,z) for u,v in pts]
    rings=[profile(-h,0)]
    if b: rings.append(profile(h-b,0))
    loft(rings+[profile(h,b)],mat,(x,y,z),rot)


def cyl(mat,x,y,z,r,h,axis='z',n=12,top=None):
    rot={'x':(0,90,0),'y':(-90,0,0),'z':(0,0,0)}[axis] if isinstance(axis,str) else axis
    loft([[(rad*cos(i*tau/n),rad*sin(i*tau/n),d) for i in range(n)]
          for rad,d in [(r,-h/2),(r if top is None else top,h/2)]],mat,(x,y,z),rot)


def pipe(mat,r,*path,n=8):
    for start,end in zip(path,path[1:]):
        delta = Vector(end)-Vector(start)
        center = Vector(start)+delta*.5
        cyl(mat,*center,r,delta.length+r*.42,delta.to_track_quat('Z','Y').to_matrix(),n)


def vent(x,y,z,l,w,count,mat='nickel'):
    box('recess',x,y,z,l,w,.055,.04)
    for i in range(count):
        box(mat,x+l*((i+.5)/count-.5),y,z+.042,.42*l/count,w*.86,.05,rot=(0,18,0))


def pad(x,z,r):
    for m,d,size,h in [('oil',-.155,1.04,.21),('nickel',-.064,1,.085),('recess',-.022,.85,.05)]:
        cyl(m,x,0,z+d,r*size,h,n=20)
    for i in range(10):
        a=i*tau/10
        cyl('lip' if i%5 else 'ochre',x+.93*r*cos(a),.93*r*sin(a),z-.01,.042,.06,n=6)
