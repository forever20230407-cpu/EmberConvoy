"""Orthographic pixel press. Actual mesh intersections in local space via Blender's BVH.
No Cycles/GPU dependency. Surface weathering is locked to object coordinates, not the frame."""
import math
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np
from forge import PAINT

PPM = 160 / 6.2
TILT = math.radians(38)
KEY = Vector((.51,.57,.79)).normalized()


def surface(col,tier):
    vertices,faces,colors = [],[],[]
    for obj in col.objects:
        if obj['tier'] > tier: continue
        mesh = obj.data
        origin = Vector(col['offset'])
        start = len(vertices)
        vertices.extend(obj.matrix_world @ v.co - origin for v in mesh.vertices)
        faces.extend(tuple(i+start for i in f.vertices) for f in mesh.polygons)
        for poly in mesh.polygons:
            m = mesh.materials[poly.material_index].name
            html = PAINT[m]
            colors.append([*bytes.fromhex(html.lstrip('*')),int(html.startswith('*'))])
    return BVHTree.FromPolygons(vertices, faces), np.array(colors,dtype=np.float32), np.array(vertices)


def frame(geo, size, angle, quality=1):
    tree,palette,vertices=geo
    c,s = math.cos(angle),math.sin(angle)
    right,far = Vector((c,s,0)),Vector((-s,c,0))
    up = far * math.cos(TILT) + Vector((0,0,math.sin(TILT)))
    eye = right.cross(up)
    key = right * KEY.x + far * KEY.y + Vector((0,0,KEY.z))
    half = (key+eye).normalized()
    n = size*quality
    ppm = PPM*quality
    bounds = vertices @ np.array([right,-up]).T * ppm + n/2
    x0,y0 = np.maximum(0,np.floor(bounds.min(axis=0)).astype(int))
    x1,y1 = np.minimum(n,np.ceil(bounds.max(axis=0)).astype(int))
    if min(x0,y0,n-x1,n-y1) < quality:
        raise ValueError(f'Frame touches border at {angle}: {bounds.min(0)}, {bounds.max(0)} / {n}')
    hits=[]
    dx = right/ppm
    cast = tree.ray_cast
    for y in range(y0,y1):
        o = (eye*10 + up*((n*.5-.5-y)/ppm) + right*((x0+.5-n*.5)/ppm))
        for x in range(x0,x1):
            point,normal,idx,depth=cast(o,-eye,16)
            if point is not None:
                sun = cast(point+normal*.004,key,5)[0] is None
                hits.append((y,x,idx,depth,normal.dot(key),normal.dot(half),sun,*point))
            o += dx
    y,x,idx,z,diff,spec,sun,u,v,w = np.array(hits,dtype=np.float32).T
    y,x,idx=y.astype(int),x.astype(int),idx.astype(int)
    # Small depth discontinuities darken recesses. Keep a thin, lit edge on exposed steel.
    depth = np.full((n,n),20,dtype=np.float32)
    depth[y,x] = z
    ao = rim = 0
    for dx,dy in [(0,1),(0,-1),(-1,0),(1,0)]:
        delta = depth[y+dy*quality,x+dx*quality]-z
        ao += np.clip(-delta*5-.22,0,1)
        rim += np.clip(delta*6-.25,0,1)*(.95 if dx>0 or dy<0 else .32)
    albedo = palette[idx,:3]
    light = palette[idx,3]
    mottling = np.sin(8*u+2*v)*np.sin(v*11+w*7) + .5*np.sin(39*v+10*u)*np.cos(29*w+31*u)
    value = .63 + .5*np.maximum(0,diff)*sun + .036*mottling - .098*ao
    chroma = value[:,None]*np.array([1.04,.98,.91])+np.array([-.032,.006,.072])
    wear = (rim*(.6+.2*mottling)*34 + 36*np.maximum(0,spec)**20*sun)
    rgb = albedo*chroma+wear[:,None]+np.array([1,0,4])
    rgb = np.where(light[:,None]>0,albedo,rgb)
    result = np.zeros((n,n,4),dtype=np.uint8)
    result[y,x,:3] = np.clip(rgb,0,255)
    result[y,x,3] = 255
    if quality > 1:
        pixels = result.reshape(size,quality,size,quality,4).mean(axis=(1,3))
        pixels[:,:,:3] *= (255/np.maximum(1,pixels[:,:,3:]))
        result = np.where(pixels[:,:,3:]>=105,pixels,0).astype(np.uint8)
        result[:,:,3] = np.where(result[:,:,3],255,0)
    return result
