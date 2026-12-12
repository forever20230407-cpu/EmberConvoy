"""Run with blender -b --factory-startup -P Tools/Foundry/build.py -- [--only hull|module|device|catalog] [--proof PATH]."""
import argparse
import json
import sys
import time
from pathlib import Path
import bpy
import numpy as np
from math import tau

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path[:0] = [str(HERE),str(HERE.parent)]
sys.dont_write_bytecode = True
from menu_sprite_stack_baker import write_png
import forge
import press
import rolling_stock as stock
import equipment
import devices

SPRITES = ROOT/'Assets/Sprites/Prerendered'
MODELS = ROOT/'Assets/Models/Foundry'
MANIFEST = SPRITES/'prerender_manifest.json'
SIZES = {'hull':208,'module':160,'scrap':56}
DENSITY = .264
KITS = {'module':equipment, 'device':devices}


def make_collections(kind):
    forge.setup()
    kit = KITS.get(kind)
    if kit:
        keys = list(kit.MODULES)
    else:
        keys = list(stock.HULLS)+['scrap_pile']
    for i,key in enumerate(keys):
        offset = ((i-.5)*4,0,0) if kind=='device' else ((i%3-1)*7,(i//3-1)*6,0)
        forge.begin(key,offset)
        if key=='scrap_pile': stock.salvage()
        elif kit: kit.build(key)
        elif key=='ram_t1': stock.tractor()
        else: stock.carriage(key)
        col = forge.finish()
        if kit:
            col['outlet'] = kit.MODULES[key]
        elif key in stock.HULLS:
            x,z,*_ = stock.HULLS[key]
            col['socket'] = (x,0.,z)
    bpy.context.view_layer.update()
    return keys


def texture(key,kind):
    if key=='scrap_pile': return 'scrap_pile_px_4dir.png'
    part = 'chassis' if kind=='hull' else 'turret'
    return f'{key}_px_{part}_32dir.png'


def bake(key,kind,proof):
    if key=='scrap_pile': kind='scrap'
    n = SIZES[kind]
    col = bpy.data.collections[key]
    dirs,cols,tiers = (4,4,1) if kind=='scrap' else (32,8,3)
    out = np.zeros((tiers*(dirs//cols)*n,cols*n,4),dtype=np.uint8)
    start = time.time()
    for tier in range(1,tiers+1):
        geo = press.surface(col,tier)
        for i in range(dirs):
            if proof and i not in (0,3,8,13,20,24,29): continue
            x,y = (i%cols)*n,((tier-1)*dirs//cols+i//cols)*n
            out[y:y+n,x:x+n] = press.frame(geo,n,tau*i/dirs)
    dest = proof or SPRITES
    write_png(dest/texture(key,kind),out)
    print(f'{key}: {time.time()-start:.2f}s',flush=True)


def entry(key,kind):
    n = SIZES[kind]
    return dict(texture=texture(key,kind),frame_w=n,frame_h=n,ortho_scale=n/press.PPM)


def catalog():
    modules = equipment.MODULES | devices.MODULES
    data = json.loads(MANIFEST.read_text(encoding='utf8'))
    data['vehicles']={}
    base=dict(pixel_art=True,directions=32,anim_frames=1,cols=8,rows=12,tiers=3,
              camera_tilt_deg=38,world_scale=DENSITY)
    for key in dict.fromkeys([*stock.HULLS,*modules]):
        carrier = key if key in stock.HULLS else ('car_gun_t1' if key.startswith('car_') else 'ram_t1')
        x,z,length,w,radius = stock.HULLS[carrier]
        node = dict(**base,chassis=entry(carrier,'hull'),collision_radius=radius,
                    hitch_x=length,hitch_z=.52,pivot_x=x,pivot_y=0,pivot_z=z)
        if key in modules:
            tip,height = modules[key]
            node['turret']=dict(**entry(key,'module'),outlet_x=tip,outlet_z=height)
        data['vehicles'][key]=node
    data['scrap_pile']=dict(pixel_art=True,directions=4,cols=4,rows=1,camera_tilt_deg=38,
                            world_scale=DENSITY,chassis=entry('scrap_pile','scrap'))
    MANIFEST.write_text(json.dumps(data,indent=2,ensure_ascii=False)+'\n',encoding='utf8')


if __name__=='__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--only',choices=('hull',*KITS,'catalog'))
    parser.add_argument('--proof',type=Path)
    parser.add_argument('--from-blend',action='store_true')
    parser.add_argument('--key',nargs='+')
    opts = parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    for kind in ('hull',*KITS):
        if opts.only and kind!=opts.only: continue
        model = MODELS/f'{kind}.blend'
        if opts.from_blend:
            bpy.ops.wm.open_mainfile(filepath=str(model))
            keys = [c.name for c in bpy.context.scene.collection.children]
        else:
            keys = make_collections(kind)
            if not opts.proof:
                bpy.ops.wm.save_as_mainfile(filepath=str(model),compress=True)
        for key in keys:
            if not opts.key or key in opts.key: bake(key,'module' if kind in KITS else kind,opts.proof)
    if not opts.proof and opts.only in (None,'device','catalog'): catalog()
