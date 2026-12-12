"""Draw the workshop's 48 x 40 enamel insignia. Cell order follows RigId in RigCatalog.cs."""
from pathlib import Path
from math import cos, sin, tau
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[1] / "Assets/Sprites/UI/rig_icons.png"
atlas = Image.new("RGBA", (240, 240))
# Ramps: shadow, painted surface, bevel, glint.
iron = ("#25222a", "#56545a", "#96918a", "#e6dbc8")
steel = ("#262830", "#535c66", "#939eaa", "#dadbd3")
rust = ("#512a26", "#ac4c28", "#ee853b", "#ffd79a")
red = ("#4f2227", "#9e3830", "#f06039", "#ffcf88")
mint = ("#17343a", "#306764", "#62bcb1", "#afffea")
gold = ("#503022", "#9b6737", "#da9d49", "#ffdf95")
blue = ("#223242", "#486580", "#79a8c9", "#ccf8fb")
sage = ("#2a3631", "#556855", "#a2b582", "#f2efba")
black = "#141419"
white = "#fff3ca"


def badge(index, palette):
    global img, d, paint
    img = Image.new("RGBA", (48, 40))
    paint = palette
    d = ImageDraw.Draw(img)
    draw(index)
    atlas.paste(img, (index % 5 * 48, index // 5 * 40))


def stroke(points, color, width=1):
    d.line(points, color, width=width)


def chamfer(x, y, w, h, cut):
    a, b = x+w-1, y+h-1
    return [(x+cut,y),(a-cut,y),(a,y+cut),(a,b-cut),(a-cut,b),(x+cut,b),(x,b-cut),(x,y+cut)]


def box(x, y, w, h, p=iron, cut=2):
    k = min(cut, w//3, h//3)
    d.polygon(chamfer(x-1,y-1,w+2,h+3,k+1), black)
    d.polygon(chamfer(x,y,w,h+1,k), p[0])
    d.polygon(chamfer(x,y,w,h-1,k), p[1])
    stroke([(x,y+h-2-k),(x,y+k),(x+k,y),(x+w-1-k,y)], p[2])
    stroke([(x+k+1,y),(x+k+min(5,w//2),y)], p[3])
    stroke([(x+w-1,y+k),(x+w-1,y+h-2-k)], p[0])
    if w > 13:
        stroke([(x+w-6,y+1),(x+w-4,y+1)], p[2])
        stroke([(x+3,y+h-3),(x+w-5,y+h-3)], p[0])


def hub(x, y, r, p=iron):
    for dy,dr,c in [(1,1,black),(0,0,p[0]),(-1,-1,p[2]),(0,-2,p[1])]:
        n = r+dr
        d.ellipse((x-n,y+dy-n,x+n,y+dy+n), c)
    if r > 4:
        d.arc((x-r+1,y-r,x+r-1,y+r-2), 201, 278, p[3])
        d.arc((x-r+2,y-r+2,x+r-2,y+r-1), 28, 119, p[0])


def stud(x, y):
    d.rectangle((x-1,y-1,x+1,y+1), black)
    stroke([(x-1,y-1),(x,y-1)], iron[3])
    d.point((x,y), iron[1])


def lead(points, p=rust):
    for size,c in [(6,black),(4,p[0]),(3,p[1]),(1,p[2])]:
        stroke(points, c, size)


def vents(x, y, count, p=iron):
    for n in range(count):
        a = x+n*4
        stroke([(a,y+5),(a+2,y)], black, 2)
        stroke([(a+1,y+6),(a+3,y+1)], p[2])


def tank(x, y, w, h, p):
    box(x+3,y-4,w-6,6,iron,1)
    box(x,y,w,h,p,3)
    stroke([(x+2,y+4),(x+2,y+h-4)],p[2],2)
    stroke([(x+4,y+3),(x+4,y+h-7)],p[3])
    stroke([(x+w-3,y+3),(x+w-3,y+h-4)],p[0],2)
    for a in (y+2,y+h-5):
        box(x-1,a,w+2,4,iron,1)


def arrow(x,y,p,side=1):
    for k in (0,6):
        s=x+k*side
        points=[(s,y-6),(s+6*side,y),(s,y+6)]
        stroke(points,black,5)
        stroke(points,p[2],3)
        stroke(points[:2],p[3])


def bolt(x,y,p):
    pts=[(x+1,y-10),(x+7,y-10),(x+1,y-2),(x+6,y-2),(x-4,y+10),
         (x-2,y+2),(x-6,y+2)]
    d.polygon([(a,b+2) for a,b in pts], black)
    d.polygon(pts,p[2])
    stroke(pts[:3],p[3],2)
    stroke(pts[3:5],p[3])


def shield(x,y,p):
    pts=[(x-10,y-8),(x,y-11),(x+10,y-8),(x+9,y+4),(x,y+11),(x-9,y+4)]
    d.polygon(pts,p[0],black,2)
    pts=[(x-8,y-6),(x,y-9),(x+8,y-6),(x+7,y+3),(x,y+9),(x-7,y+3)]
    d.polygon(pts,p[1],p[2],2)
    stroke(pts[:3],p[3])
    stroke([(x-4,y),(x,y+4),(x+5,y-3)],p[3],2)


def crate(x,y,w,h,p):
    box(x,y,w,h,p,3)
    for i in (x+3,x+w-7):
        box(i,y-1,4,h+2,steel,1)
        stud(i+1,y+3)
    box(x+8,y+4,w-16,h-9,p,1)


def draw(n):
    p = paint
    if n == 0:  # Compression piston
        lead([(29,12),(39,17),(39,28),(31,31)])
        box(19,13,10,19)
        box(22,17,4,12,gold)
        hub(24,29,7,steel)
        hub(24,29,3,rust)
        box(11,6,25,13,rust,3)
        for y in (5,9,15): box(10,y,27,3,iron,1)
        stud(15,13)
    elif n == 1:
        lead([(10,21),(5,15),(10,7),(21,7),(24,12)],mint)
        lead([(22,23),(22,30),(30,35),(39,28)],gold)
        tank(9,14,12,18,rust)
        tank(26,10,13,19,mint)
        hub(24,21,7)
        hub(24,21,4,gold)
    elif n == 2:
        for x,y in ((29,10),(21,15),(13,20)):
            hub(x,y,8)
            hub(x,y,5,p)
            d.ellipse((x-2,y-2,x+2,y+2),black)
        box(7,25,24,8,iron)
        arrow(29,25,rust)
    elif n == 3:
        lead([(12,26),(7,22),(7,12),(14,8)],red)
        tank(13,9,21,25,red)
        box(18,14,12,15,red)
        bolt(23,21,red)
        for i in range(3): box(33,13+6*i,6,4,mint,1)
    elif n == 4:
        hub(23,20,16,p)
        hub(23,20,12,steel)
        for i in range(6):
            a=i*tau/6
            stroke([(23,20),(23+round(11*cos(a)),20+round(11*sin(a)))],black,4)
        hub(23,20,6,gold)
        stud(23,20)
    elif n == 5:
        for i in range(2):
            x,y = 6+i*8,9+i*11
            box(x,y,24,10,steel)
            box(x+4,y-2,7,14,rust)
            for k in (0,4): box(x+15+k,y-1,3,12,iron,1)
            hub(x+23,y+5,7,iron)
            hub(x+23,y+5,4,red)
            d.point((x+24,y+5),white)
    elif n == 6:
        tank(8,11,17,22,iron)
        box(12,18,9,9,rust)
        box(23,10,12,9,steel)
        box(31,8,6,13,rust)
        for k in (-1,0,1):
            for s in (0,4):
                stroke([(39+s,14+k*(4+s)),(40+s,14+k*(5+s))],gold[3],2)
        lead([(22,30),(29,32),(35,25)])
    elif n == 7:
        box(7,6,18,8)
        hub(18,10,6,gold)
        for i in range(3): hub(22+i*4,15+i*4,4,steel)
        hub(33,27,9,iron)
        box(27,24,12,6,rust,1)
        stud(32,26)
        for k in range(3): stroke([(9+k*4,19+k*4),(16+k*4,19+k*4)],rust[2])
    elif n == 8:
        box(12,8,24,23,iron,4)
        for k in (8,32): box(k,6,7,28,gold)
        for y in (10,23): box(5,y,38,7,steel)
        box(14,13,20,14,rust)
        vents(16,16,4,rust)
    elif n == 9:
        hub(24,12,8,iron)
        hub(24,12,4,steel)
        box(11,14,26,16,steel,4)
        box(6,24,36,9,iron)
        box(14,17,20,10,gold)
        vents(16,18,4,gold)
        stud(10,28)
        stud(38,28)
    elif n == 10:
        box(6,15,36,11,mint)
        for x in (5,35): box(x,13,7,15,gold)
        box(19,9,10,24,steel)
        hub(24,20,9,mint)
        hub(24,20,4,iron)
        stroke([(15,8),(33,8)],gold[2],4)
        arrow(18,20,mint)
    elif n == 11:
        box(9,8,30,23,steel,3)
        for k in range(6): box(11+k*5,6,3,23,iron,1)
        box(8,22,32,10,mint)
        for x in range(13,39,7): box(x,28,3,7,gold,1)
        bolt(24,16,mint)
    elif n == 12:
        shield(14,21,blue)
        shield(34,21,mint)
        arrow(29,20,gold,-1)
    elif n == 13:
        for x,y in ((7,19),(27,8)):
            box(x,y,13,12,iron)
            box(x+2,y-2,8,16,red)
            stud(x+5,y+6)
        stroke([(17,21),(22,15),(23,22),(30,16)],gold[3],2)
        for x,y in [(17,10),(24,5),(32,27),(28,32)]:
            stroke([(x,y),(x+1,y+3)],red[2],2)
    elif n == 14:
        box(21,9,20,14,iron)
        box(36,7,6,20,rust)
        hub(20,21,14,rust)
        hub(20,21,11,iron)
        for i in range(8):
            a=i*tau/8
            stroke([(20+round(4*cos(a)),21+round(4*sin(a))),
                    (20+round(9*cos(a+.5)),21+round(9*sin(a+.5)))],iron[2],2)
        hub(20,21,4,rust)
    elif n == 15:
        for i in range(3):
            stroke([(5,11+i*6),(18-i*3,11+i*6)],gold[2],2)
        hub(24,21,12,steel)
        hub(24,21,7,iron)
        hub(24,21,4,rust)
        arrow(30,20,p)
    elif n == 16:
        lead([(7,25),(41,25)],iron)
        for x in (10,24,38):
            box(x-5,11,11,13,p)
            box(x-4,14,9,4,gold,1)
            hub(x,26,5,steel)
            stud(x,26)
    elif n == 17:
        box(8,9,32,22,steel,3)
        for x in (9,34): box(x,12,5,16,red)
        shield(24,19,p)
    elif n == 18:
        crate(8,12,32,21,gold)
        vents(18,20,3,gold)
        box(18,6,11,8,iron)
        stroke([(20,9),(26,9)],white,2)
    elif n == 19:
        for i in range(8):
            a=i*tau/8
            x,y=23+round(13*cos(a)),20+round(13*sin(a))
            box(x-3,y-3,7,6,iron,1)
        hub(23,20,13,iron)
        hub(23,20,9,gold)
        hub(23,20,5,steel)
        stud(23,20)
    elif n == 20:
        for x,h in ((7,2),(25,5)):
            for i in range(h):
                y=27-i*4
                box(x,y,16,6,gold)
                stroke([(x+4,y+1),(x+4,y+3)],gold[3])
            d.ellipse((x,y-2,x+15,y+2),gold[1],gold[3])
        stud(33,11)
    elif n == 21:
        stroke([(11,15),(16,4)],iron[3],3)
        box(8,13,30,19,iron,3)
        box(12,16,14,7,gold)
        hub(32,21,4,mint)
        for x in range(13,35,4): stroke([(x,25),(x,28)],black,2)
        for r in (5,9): d.arc((25-r,13-r,25+r,13+r),275,355,gold[3],2)
    elif n == 22:
        for x in (8,19,30):
            box(x+2,7,6,20,mint,3)
            box(x,15,10,16,steel)
            box(x-1,21,12,6,blue)
            stroke([(x+3,10),(x+3,13)],white)
    elif n == 23:
        tank(11,10,22,24,mint)
        hub(32,12,7,steel)
        stroke([(32,12),(34,9)],red[2],2)
        for a in (0,1,2):
            t=tau*a/6
            x,y=round(6*cos(t)),round(6*sin(t))
            stroke([(21-x,22-y),(21+x,22+y)],mint[3],2)
    elif n == 24:
        for x,y,k in ((8,16,iron),(13,11,steel),(18,6,sage)):
            box(x,y,21,18,k,4)
        shield(28,19,sage)
    elif n == 25:
        for x in (11,29): box(x,7,8,8,iron)
        box(7,12,34,20,sage)
        box(9,15,30,13,iron)
        for x in (11,18,25,32): box(x,17,5,9,mint,1)
        stroke([(12,9),(16,9)],red[2],2)
        stroke([(14,7),(14,11)],red[2],2)
    elif n == 26:
        crate(6,11,32,20,iron)
        shield(31,22,gold)


if __name__ == "__main__":
    ramps = [rust, mint, gold, red, rust, red, rust, gold, rust, iron,
             mint, mint, blue, red, rust, blue, blue, blue, gold, gold,
             gold, gold, blue, mint, sage, mint, gold]
    for index, palette in enumerate(ramps):
        badge(index, palette)
    atlas.save(OUT)
