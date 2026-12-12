"""Composite Sector 07, a buried refinery interchange. Requires Pillow + NumPy.
Run build_transfer_station.py first, then pass its scratch directory as argv[1].
Menu props are sampled read-only. The collision square is exactly +/-680 units.
"""
from __future__ import annotations
from pathlib import Path
from math import cos, sin, radians, ceil, hypot, pi
import json
import random
import sys
from functools import lru_cache

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageEnhance, ImageChops

sys.dont_write_bytecode = True
DIR = Path(__file__).resolve().parents[1]/"Assets/Sprites"
MENU = DIR/"Menu"
OUT = DIR/"Ground"
OUT.mkdir(parents=True,exist_ok=True)
temp = Path(sys.argv[1])
manifest = json.loads((MENU/"menu_stacks_manifest.json").read_text())
sheet = Image.open(temp/"station.png").convert("RGBA")
models = json.loads((temp/"station.json").read_text())
size = 3200
scale = 2
origin = size//2
random.seed(7107)
uniform, choice, normal = random.uniform, random.choice, random.gauss
rng = np.random.default_rng(7107)
flat, cubic = Image.Resampling.NEAREST, Image.Resampling.BICUBIC


def noise(x, y=None, w=size):
    # Correlated erosion along the wind. Only sparse breaks receive individual gravel.
    g = rng.standard_normal((ceil(w/(y or x)),ceil(w/x)),dtype=np.float32)
    return np.asarray(Image.fromarray(g).resize((w,w),cubic))


def mask(field):
    return Image.fromarray(np.uint8(field.clip(0,255)))


def stepped(a,n=5):
    return np.round(a/n)*n


def fabric(rgb, value):
    return Image.merge("RGB", tuple(mask(value+c) for c in rgb))


def point(x, y):
    return round(origin+scale*x), round(origin+scale*y)


class Local:
    """Local ground-space transform, in Godot units, positive Y south."""
    def __init__(self, im, x=0, y=0, angle=0):
        self.draw = ImageDraw.Draw(im,"RGBA")
        self.x, self.y = x, y
        self.c, self.s = cos(radians(angle)), sin(radians(angle))

    def pos(self,x,y):
        return point(self.x + x*self.c-y*self.s,self.y + x*self.s+y*self.c)

    def polygon(self,p,c):
        self.draw.polygon([self.pos(x,y) for x,y in p],c)

    def box(self,x,y,w,h,c):
        self.polygon([(x,y),(x+w,y),(x+w,y+h),(x,y+h)],c)

    def line(self,p,c,w=.5):
        self.draw.line([self.pos(x,y) for x,y in p],c,max(1,round(w*scale)))

    def oval(self,x,y,w,h,c,edge=0):
        u,v = self.pos(x,y)
        bounds = (u-round(w*scale),v-round(h*scale),u+round(w*scale),v+round(h*scale))
        if edge:
            self.draw.ellipse(bounds,outline=c,width=max(1,round(edge*scale)))
        else:
            self.draw.ellipse(bounds,c)


def terrain():
    broad = noise(360,220)
    shelf = noise(109,68)
    fingers = noise(57,15)
    fine = noise(7,4)
    field = broad*7+shelf*4+fingers*2+fine*1.3
    sand = fabric((72,54,42),stepped(field,3))
    shade = fabric((50,42,38),stepped(field*.62,3))
    sand.paste(shade,mask((noise(179,136)+shelf*.4-.38)*410))
    # Iron-bearing strata in crosswind, with small lee slopes.
    dunes = noise(180,51)+.45*fingers+.08*fine
    terraces = mask((dunes-.48)*150)
    sand.paste((44,34,30),terraces.point(lambda p:p//4))
    lip = ImageChops.subtract(ImageChops.offset(terraces,-3,4),terraces)
    sand.paste((130,96,65),lip.point(lambda p:p//2))

    grit = Local(sand)
    for _ in range(540):
        x,y = uniform(-800,800),uniform(-800,800)
        for j in range(20):
            xx,yy = normal(x,12),normal(y,6)
            l = uniform(.3,2.8)
            grit.line([(xx,yy),(xx-l,yy+l*.1)],(28,23,24,80),uniform(.4,.7))
            if j%3:
                grit.line([(xx,yy-.5),(xx+l,yy-.5-l*.1)],(164,129,95,50))

    # Final wear mask applied across concrete, steel and old road paint.
    erosion = broad*.28+noise(140,82)*.50+fingers*.28+noise(28,9)*.18+fine*.11+noise(2)*.044
    return sand, erosion, field


def bays(yard):
    # Weighbridge apron west of the road, and derelict pipe works beyond the sidings.
    for x,y,w,h,rot in [(-518,-140,560,225,0),(-691,-555,598,326,0),
                        (308,-723,433,506,0),(199,288,523,339,0),
                        (-738,458,505,290,0),(-268,-767,525,272,0)]:
        a = Local(yard,x,y,rot)
        a.box(0,0,w,h,(49,46,45))
        for j in range(0,h,56):
            for i in range(0,w,78):
                a.box(i,j,76.5,55,choice([(59,55,51),(62,56,51),(60,56,52),(56,52,49)]))
                a.box(i,j,76,.5,(73,67,58))
                if uniform(0,1)>.64:
                    a.box(i+2,j+3,3,1.5,(39,37,34))
                    a.box(i+69,j+3,3,1.5,(39,37,34))


def roads(yard):
    # Northbound, matching the width, dark asphalt and oxidised lane paint in the menu.
    asphalt = (39,38,42)
    tar = (31,30,34)
    ochre = (111,90,56)
    white = (88,79,65)
    for x,y,length,rot,w in [(223,35,1300,-8,37),(282,498,1272,21,29),
                             (-419,-446,798,-3,33)]:
        a = Local(yard,x,y,rot)
        a.box(-length/2,-w-3,length,2*w+6,tar)
        a.box(-length/2,-w,length,2*w,(49,46,46))
        for k in (-1,1):
            a.box(-length/2,k*(w-7),length,1.2,white)
        for i in range(-int(length/2),int(length/2),40):
            a.box(i,0,23,1.5,ochre)
    a = Local(yard)
    a.box(-62,-800,124,1600,tar)
    a.box(-58,-800,116,1600,asphalt)
    for x in (-52,51):
        a.box(x,-800,1.5,1600,white)
        for k in range(-790,801,12):
            if uniform(0,1)>.31:
                a.box(x+(-4 if x<0 else 4),k,1,5,(68,61,55))
    for i in range(-780,801,57):
        if abs(i-65)>50:
            a.box(-1.6,i,3.2,29,ochre)
    for x in (-36,-17,17,36):
        a.box(x-2,-800,4,1600,(24,24,26,90))
        a.box(x+2,-800,1,1600,(60,59,61,70))
    for y in (-625,-382,-108,250,512):
        a.polygon([(16,y),(28,y-14),(40,y),(32,y-3),(32,y+19),(24,y+19),(24,y-3)],(92,81,68))
        a.box(-51,y-29,102,1.8,white)
        for j in range(6):
            a.box(-50+8*j,y-26,5,8,white)
    for i in range(10):
        a.box(-504,-123+21*i,41,1.2,white)
        a.box(592,330+28*i,96,1.5,ochre)
    for x,y,length,angle in [(320,-539,302,90),(-470,98,202,-7),(265,236,301,21),
                             (-538,586,317,0),(-573,-353,266,-3),(-171,-575,299,0)]:
        a = Local(yard,x,y,angle)
        a.box(0,-1,length,2,ochre)
        a.box(0,13,length,1,ochre)
        for k in range(0,length,12):
            a.polygon([(k,1),(k+6,1),(k,13),(k-6,13)],ochre)


def sector(yard,x,y,angle,s):
    # Bespoke cut stencil: winged ember inside the Sector 07 loading mark.
    a = Local(yard,x,y,angle)
    sand = (110,95,74)
    gold = (126,82,47)
    def shape(p,col=sand):
        a.polygon([(u*s,v*s) for u,v in p],col)
    for sign in (-1,1):
        shape([(sign*3,-37),(sign*38,0),(sign*3,37),(sign*3,25),(sign*26,0),(sign*3,-25)],gold)
        shape([(sign*22,-19),(sign*53,-19),(sign*48,-13),(sign*29,-13)],gold)
        shape([(sign*35,-7),(sign*66,-7),(sign*61,-1),(sign*41,-1)],gold)
        shape([(sign*35,5),(sign*55,5),(sign*49,11),(sign*29,11)],gold)
    shape([(0,-17),(14,2),(0,17),(-14,2)],gold)
    for side in (-1,1):
        shape([(86,-27*side),(108,-27*side),(114,-21*side),(114,-2*side),(104,-2*side),
               (104,-17*side),(90,-17*side),(90,-2*side),(80,-2*side),(80,-21*side)])
    shape([(121,-27),(155,-27),(155,-17),(137,-17),(137,-16),(121,-16)])
    shape([(144,-14),(155,-14),(140,27),(128,27)])
    shape([(79,34),(154,34),(154,38),(79,38)],gold)


def fractures(yard):
    a = Local(yard)
    def crack(x,y,d,l,w,depth):
        for j in range(int(l)):
            d += uniform(-.6,.6)
            length = uniform(1.4,7)
            xx,yy = x+length*cos(d),y+length*sin(d)
            a.line([(x+1,y-.5),(xx+1,yy-.5)],(130,119,112,26),w)
            a.line([(x,y),(xx,yy)],(19,18,21,112),w)
            if depth>0 and uniform(0,1) < .24:
                crack(xx,yy,d+choice([-1,1])*1,6,w*.62,depth-1)
            x,y = xx,yy
    for i in range(356):
        x,y = uniform(-740,740),uniform(-740,740)
        if i%11==0:
            x = choice([-1,1])*uniform(24,62)
        crack(x,y,uniform(-pi,pi),uniform(3,21),uniform(.42,1.4),2 if i%7==0 else 1)


def siding(yard,x,y,angle):
    a = Local(yard,x,y,angle)
    for j in range(-1100,1100,10):
        if abs(j)>24 and uniform(0,1)>.09:
            l = uniform(-3,3)
            a.box(j-2,-19+l,4.5,38,(34,28,27))
            a.box(j-2,-18+l,3.5,36,choice([(63,48,41),(56,43,38),(50,42,39)]))
            a.box(j-1,-18+l,.6,36,(80,60,45))
    for s in (-1,1):
        for j in range(-1100,1100,55):
            if j in (-385,275) and s<0:
                continue
            a.box(j,s*11-2,55,4,(29,25,25))
            a.box(j,s*11-1.8,54.5,2.4,(76,54,44))
            a.box(j,s*11-1.8,54,.72,(102,86,69))
            a.box(j,s*11-1.4,4,2.7,(57,46,43))


def ember_vents(im):
    # The decommissioned exchanger below the loading bays still glows through
    # flush, drive-over iron gratings. See Atmosphere for moving heat and dust.
    rng = random.Random(707)
    for x,y,angle in [(-159,-330,-3),(294,-52,-8),(411,-498,1),(-529,501,0),(509,354,1)]:
        a = Local(im,x,y,angle)
        for w,h,c in [(47,18,(30,26,29)),(45,17,(66,63,57)),(44,15,(36,36,38)),(42,13,(56,53,51))]:
            a.box(-w,-h,2*w,2*h,c)
        a.box(-43,-15,87,1,(91,79,67))
        a.box(-46,15,90,1,(27,25,25))
        for sx in (-1,1):
            for sy in (-1,1):
                a.oval(43*sx,14*sy,1.4,1.2,(26,25,25))
                a.oval(43*sx+.3,14*sy-.4,.68,.56,(96,86,76))
        for xc in (-27,0,27):
            a.box(xc-12,-11,24,22,(25,22,25))
            a.box(xc-11,-9,22,18,(42,28,28))
            a.box(xc-10,-8,20,15,(52,30,25))
            for j in range(-4,5,2):
                a.box(xc-10,j,20,1,(95,46,29))
            for dx in range(-10,11,4):
                xx = xc+dx
                a.box(xx-1,-11,2,22,(33,33,34))
                a.box(xx+.5,-11,.5,21,(73,64,55))
                a.box(xx+.5,rng.uniform(-8,1),.5,rng.uniform(2,8),(106,67,42))
            for j in (-8,7):
                a.box(xc-12,j,24,1,(74,62,52))
        for k in range(-40,40,8):
            a.polygon([(k,13),(k+4,13),(k+1,16),(k-3,16)],(108,78,45))


def weave(yard,field):
    bays(yard)
    roads(yard)
    sector(yard,-275,-65,-6,.417)
    sector(yard,372,468,21,.83)
    sector(yard,-344,-532,-3,.57)
    siding(yard,-157,0,69)
    siding(yard,413,0,-69)
    siding(yard,458,0,-69)
    fractures(yard)
    # Substrate wear, spills and wind-blown mineral patches break straight roads up.
    texture = stepped(field*.30+noise(32,18)*2.1+noise(6)*.95,2)
    tar = Image.merge("RGB",tuple(mask(np.asarray(band)+texture) for band in yard.split()))
    oil = noise(88,43)+noise(35,22)*.72+noise(10,6)*.4
    tar.paste((21,20,24),mask((oil-1.5)*170).point(lambda p:p*0.5))
    return tar


def scars(im):
    a = Local(im)
    # Paired old turning arcs, breaking from the lanes into the pump bays.
    for x,y,r,start,end in [(-276,-169,138,2,88),(260,-110,170,71,168),
                              (30,527,220,180,289),(-203,517,174,-110,21),(340,-589,131,-7,130)]:
        for dr in (-10,10):
            for i in range(start,end):
                if uniform(0,1)>.87:
                    continue
                p = [(x+(r+dr)*cos(radians(t)),y+.87*(r+dr)*sin(radians(t))) for t in (i,i+1)]
                a.line(p,(19,17,20,choice([41,57,66])),2.8)
    # Debris collects along asphalt margins, below the scarps and along the rail ties.
    for _ in range(780):
        x,y = uniform(-790,790),uniform(-790,790)
        if _%4==0:
            x = choice([-1,1])*normal(66,6)
        for i in range(15):
            xx,yy = normal(x,8),normal(y,5)
            l = uniform(.38,3.3 if i<4 else 1.6)
            a.polygon([(xx-l,yy),(xx-.4*l,yy-l*.55),(xx+.3*l,yy),(xx,yy+l*.42)],(23,20,22,119))
            a.line([(xx-.4*l,yy-l*.55),(xx+.3*l,yy)],(120,99,78,88),l*.36)
    for x,y,r in [(-280,305,72),(113,-355,40),(-529,-210,30),(573,165,59),(-420,532,39),
                  (252,33,27),(-107,2,15),(508,-600,38)]:
        for i in range(42):
            d = uniform(0,2*pi)
            l = uniform(.2,1.17)
            u,v = cos(d),sin(d)*.72
            a.oval(x+.42*r*l*u,y+.42*r*l*v,r*uniform(.17,.46),r*uniform(.17,.35),(24,21,23,21))
            a.line([(x+.42*r*u,y+.42*r*v),(x+r*l*u,y+r*l*v)],(25,23,24,82),uniform(.4,2))
        for i in range(48):
            d = uniform(0,2*pi)
            l = uniform(.53,.87)
            xx, yy = x+cos(d)*r*l,y+sin(d)*r*l*.70
            u,v = cos(d)*r*.13,sin(d)*r*.082
            a.polygon([(xx,yy),(xx+u,yy+v),(xx+v,yy-u*.32)],
                      choice([(33,27,26,130),(86,67,53,128)]))
        a.oval(x,y,r*.27,r*.19,(21,20,24,88))


def base():
    sand, erosion, field = terrain()
    yard = Image.new("RGB",sand.size)
    tar = weave(yard,field)
    alpha = np.asarray(yard.getchannel("R"))>14
    # Distance to exposed edges drives road breakup; more abrasion at the shoulders.
    density = np.asarray(Image.fromarray(np.uint8(alpha)*255).filter(ImageFilter.BoxBlur(28)))
    erosion += np.maximum(0,220-density.astype(np.float32))*.013+noise(11)*.071
    # Rubble on jagged edges. Broken shoulders keep lane markings legible.
    wear = np.uint8(np.clip(stepped(256-226*erosion,40),0,255))
    exposed = Image.fromarray(np.where(alpha,wear,0).astype("uint8"))
    sand.paste(tar,exposed)
    ember_vents(sand)
    scars(sand)
    return sand


def stack(name,angle):
    # Flatten the same slices used by MainMenuWorld. At ground scale a slice
    # is compressed by cos(38°); Z is projected at sin(38°), not as another Y.
    item = manifest["prop_"+name]
    ww,hh = item["frame_w"],item["frame_h"]
    atlas = Image.open(MENU/item["texture"]).convert("RGBA")
    shadow = Image.new("L",(400,400))
    sprite = Image.new("RGBA",shadow.size)
    for i in range(item["slices"]):
        layer = atlas.crop((ww*i,0,ww*(i+1),hh)).rotate(angle,expand=True)
        layer = layer.resize((layer.width,round(layer.height*.788)),flat)
        z = i*item["layer_step"]/.725
        x = 200-layer.width//2
        y = 200-layer.height//2
        sprite.alpha_composite(layer,(x,y-round(z*.616)))
        shadow.paste(255,(x-round(z*.80),y+round(z*.48)),layer.getchannel("A"))
    return sprite,shadow


@lru_cache(maxsize=12)
def model(name):
    res = models["ppm"]
    side = models["span"]*res
    idx = models["index"][name]
    x = side*(idx%models["cols"])
    y = side*(idx//models["cols"])
    cell = sheet.crop((x,y,x+side,y+side))
    bounds = cell.getbbox()
    if not bounds or min(bounds[:2]) <= 0 or max(bounds[2:]) >= side:
        raise ValueError(f"Missing or clipped station module {name!r}: {bounds}")
    frame = Image.new("RGBA",(side*2,side*2))
    frame.alpha_composite(cell,(side//2,side//2-res*2))
    shade = Image.new("L",frame.size)
    draw = ImageDraw.Draw(shade)
    for poly in models["polys"][name]:
        draw.polygon([(round(side+u*res),round(side+v*res)) for u,v in poly],255)
    return frame,shade


def place(im,name,x,y,s,angle,level):
    # Shared 18 px/m projection, modulated for forced perspective. All
    # low-lying ruins and scrap within the driveable area are dust embedded.
    if name in models["index"]:
        sprite,shade = model(name)
        scale = 18/models["ppm"]
        sprite = ImageEnhance.Contrast(sprite).enhance(1.34)
    else:
        sprite,shade = stack(name,angle)
        scale = 18/29
    side = round(sprite.width*s*scale)
    sprite = sprite.resize((side,side),Image.Resampling.LANCZOS)
    shade = shade.resize((side,side),Image.Resampling.LANCZOS)
    # Pin silhouette edges to the native pixel grid. Reduce noisy highlights.
    data = np.asarray(sprite).copy()
    data[:,:,3] = np.where(data[:,:,3]>125,255,0)
    color = data[:,:,:3].astype(np.float32)
    color *= np.array([.92,.86,.83])*level
    data[:,:,:3] = np.clip(stepped(color+np.array([4,4,6]),4),0,255)
    sprite = Image.fromarray(data)
    u,v = point(x,y)
    pos = u-side//2,v-side//2
    inside = max(abs(x),abs(y))<674
    im.paste((16,14,20),pos,shade.filter(ImageFilter.GaussianBlur(1)).point(lambda p:p*(.37 if inside else .62)))
    im.paste((17,16,19),pos,shade.filter(ImageFilter.GaussianBlur(8)).point(lambda p:p*.34))
    if inside:
        sprite.putalpha(sprite.getchannel("A").point(lambda p:p*.80))
    im.paste(sprite,pos,sprite)


def furniture(im):
    # Outer yards. Each mini-scene has a first read and a secondary echo.
    objects = []
    def put(name,x,y,s=1,angle=0,level=.78):
        objects.append((name,x,y,s,angle,level))
    def weeds(x,y,density=6,scale=1):
        for i in range(density):
            kind = choice(["rubble_a","rubble_b","dry_grass_a","dry_grass_a","dry_grass_b"])
            put(kind,normal(x,16),normal(y,9),scale*uniform(.50,1.27),uniform(-180,180),uniform(.65,1.12))

    # Tank farms and smokestacks. Clockwise from the north gate.
    for x,y in [(-608,-723),(-548,-734),(-572,-709),(733,-337),(726,-396),(720,-300),(-734,522)]:
        put("tank",x,y,1.14)
    for x,y in [(-498,-708),(711,-360),(754,-261),(-715,468)]:
        put("stack",x,y,1.12)
    put("station",-120,-705,1.46)
    put("highway_sign_gantry",0,-697,1.32)
    put("rusted_car_wreck",-194,-718,1.29,9)
    put("switchgear",-258,-707)
    put("boxcar",132,-712,1.32)
    put("boxcar",78,-742,.92)
    put("boxcar",344,-722,1.40)
    put("northbound",393,-713,1.15)
    put("derrick",552,-709,1.45)
    put("derrick",718,175,1.46)
    put("switchgear",722,-223,1.4)
    put("northbound",736,24,1.37)
    put("northbound",706,91,1.36)
    put("rusted_car_wreck",719,318,1.34,82)
    put("station",741,484,1.39)
    put("northbound",733,587,1.43)
    put("pump",722,631,1.0)
    put("station",418,747,1.35)
    put("switchgear",504,736,1.24)
    put("tank",565,742,1.13)
    put("stack",622,746)
    put("highway_sign_gantry",0,732,1.34)
    put("boxcar",-404,729,1.3)
    put("boxcar",-467,748,1.14)
    put("derrick",-210,758,1.52)
    put("rusted_car_wreck",-323,716,1.34,-18)
    put("tank",-720,561)
    put("pump",-720,408,1.3)
    put("derrick",-727,146,1.49)
    put("northbound",-724,3,1.09)
    put("northbound",-743,-41,1.03)
    put("rusted_car_wreck",-731,-288,1.23,-34)
    put("station",-735,-441,1.38)
    put("boxcar",-714,-577,1.07)

    for x,y in [(-663,-710),(-372,-721),(272,-714),(461,-718),(653,-706),
                (715,-597),(728,-43),(727,378),(708,681),(299,731),(-106,718),
                (-568,719),(-728,639),(-722,217),(-718,-205),(-710,-628)]:
        put(choice(["dead_tree_a","dead_tree_b"]),x,y,uniform(1.17,1.85),uniform(-80,80),1.15)
        weeds(x,y+9,8,1.17)

    # Collapsed crossing gear and wrecked fuel rigs.
    # No upright structures in the driving square.
    for x,y,a,s in [(-109,-500,48,1.06),(164,-118,-53,.94),(-493,-52,81,.95),
                    (313,366,121,1.03),(-329,369,-33,.85),(-524,567,-51,1.04),
                    (545,-439,155,1.06),(-101,594,-137,1)]:
        put("rusted_car_wreck",x,y,s,a,.89)
        put("collapsed",x-20,y+7,.72,0,.76)
        weeds(x-17,y-3,6,.81)
    for x,y in [(-433,-302),(-313,-147),(-566,270),(87,-531),(-74,-198),(91,72),
                (358,-195),(496,124),(575,483),(-143,312),(45,433),(394,-620)]:
        put(choice(["heap","collapsed"]),x,y,uniform(.66,1.14),0,.79)
        weeds(x+10,y,6,.83)

    for x,y in [(639,-39),(436,47),(263,182),(488,-238),(352,-536),(-242,-428),
                (-634,-525),(-441,-622),(198,-432),(191,-307),(-70,-23),(-504,-200),
                (-620,125),(-391,51),(-469,362),(-142,168),(127,224),(-115,474),
                (-372,623),(387,578),(173,631),(638,276),(-585,596),(-276,157)]:
        weeds(x,y,9,uniform(.78,1.2))
    for x,y in [(-102,-13),(-302,-345),(292,-458),(371,13),(-508,309),(-438,456),(-190,434),
                (471,215),(318,590),(591,-86),(94,361),(228,88),(-358,274),(-616,-128),(-302,-543)]:
        weeds(x,y,5,.75)
    for item in sorted(objects,key=lambda p:p[2]):
        place(im,*item)


def perimeter(im):
    # Seam at the exact playable limit. Lines outside this band are visual only.
    d = Local(im)
    for sign in (-1,1):
        for distance,colour in [(683,(21,19,22)),(692,(37,33,32)),(695,(38,32,32)),(699,(85,61,46))]:
            d.line([(-696,sign*distance),(696,sign*distance)],colour,4)
            d.line([(sign*distance,-696),(sign*distance,696)],colour,4)
        for i in range(-680,680,80):
            level = choice([.75,.87,.95])
            place(im,"barrier",i+40,sign*686,1.10,0,level)
            place(im,"barrier_side",sign*685,i+40,1.39,0,level)
            for j in range(3):
                k = i+4+4*j
                d.box(k,sign*679,2,1,(133,94,49))
                d.box(sign*679,k,1,2,(133,94,49))
    for x in (-680,680):
        for y in (-680,680):
            d.oval(x,y,9,7,(29,24,22))
            d.oval(x,y-2,7,5,(99,74,51))
            d.oval(x,y-2,5,3,(40,37,37))
            d.oval(x,y-2,2,1.5,(159,81,39))


def cables(im):
    a = Local(im)
    for x,y,next_y in [(-728,114,-181),(-728,114,411),(722,137,359),(722,137,-145),
                       (716,-515,-645),(-193,705,775)]:
        for j in (-4,4):
            pts = [(x+j-sin(t*pi/20)*12,y+(next_y-y)*t/20) for t in range(21)]
            a.line(pts,(14,15,17,192),.8)
    # Fallen steel lattice impression, near the boot of the western pylon.
    for x,y,rot,length in [(-579,160,-15,129),(277,-565,132,94),(-247,202,17,86),(400,200,-33,112)]:
        a = Local(im,x,y,rot)
        for side in (-1,1):
            a.line([(-3,side*16+3),(length-3,side*5+3)],(19,17,20,53),5)
            a.line([(0,side*16),(length,side*5)],(27,21,22,196),2)
            a.line([(0,side*16-1),(length,side*5-1)],(76,55,43,209),1)
            a.box(0,side*16-2,7,4,(40,36,33))
            for k in range(7):
                u,v = length*k/7,length*(k+1)/7
                a.line([(u,side*(16-11*k/7)),(v,-side*(16-11*(k+1)/7))],(33,26,27,182),1)
                a.box(u,-16+11*k/7,2,2*(16-11*k/7),(72,57,45,150))
            a.line([(length-19,side*7),(length-8,side*30),(length-3,0)],(30,24,23,208),1.1)
            a.line([(length-19,side*7-1),(length-8,side*30-1)],(84,63,46,197),.63)
            for i in range(3):
                a.oval(length-8-i*2,side*26,1,2.1,(47,47,43))
                a.oval(length-8-i*2,side*26-1,.5,1,(85,82,73))
            a.line([(length-8,side*26),(length+5,side*24),(length+22,side*17),
                    (length+28,side*17),(length+47,side*31)],(28,24,25,143))


def effects():
    # Quantised falloff, soft only at the rim. One texture for all airborne wisps.
    coords = np.arange(96,dtype=np.float32)/48-1
    x,y = coords[None,:],coords[:,None]
    bands = noise(11,w=96)*.07+noise(27,w=96)*.09
    puffs = np.maximum(0,1-np.sqrt(x*x+y*y)+bands)
    dust = Image.new("RGBA",(96,96),"white")
    dust.putalpha(mask(stepped(255*puffs**1.4,18)))
    dust.save(OUT/"wind.png")
    # Match the map border palette during the widest boss pans.
    from bake_menu_road_and_logo import periodic_noise_2d
    value = periodic_noise_2d(256,256,6,5,41)*11 + periodic_noise_2d(256,256,33,14,87)*6
    fabric((30,23,20),stepped(value,2)).save(OUT/"outer_sand_tile.png")


if __name__ == "__main__":
    bg = base()
    cables(bg)
    furniture(bg)
    perimeter(bg)
    bg.save(OUT/"arena_tile.png")
    effects()
    bg.resize((1520,1520)).save(temp/"overview.png")
    for x,y,name in [(0,0,"start"),(0,-587,"north"),(-453,-590,"nw"),(390,581,"se"),
                     (452,-289,"east"),(0,-329,"drive"),(-374,218,"sink")]:
        i,j = point(x,y)
        bg.crop((i-640,j-360,i+640,j+360)).save(temp/(name+".png"))
