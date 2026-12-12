"""The Sector 07 salvage train. Shared castings and five different frame profiles."""
from forge import box, cyl, pipe, part, pad, vent, SIDES, loft
from math import cos, sin, tau

# Socket coordinates match PartCatalog, including each individual deck height.
HULLS = {
    'ram_t1':     (-.86, 2.06, 2.36, 1.30, 16.5),
    'car_gun_t1': (-.22, 1.38, 1.87, 1.05, 14),
    'car_gun_t3': (-.28, 1.92, 2.26, 1.34, 19),
    'car_gen_t2': (-.22, 1.82, 2.03, 1.15, 16),
    'car_saw_t2': (-.26, 1.76, 2.05, 1.06, 17),
    'car_sup_t2': (-.22, 1.76, 2.02, 1.12, 16),
}


def bogies(xs, width, radius, length):
    part('Axles and split rims')
    for x in xs:
        cyl('oil',x,0,radius,.105,2*width,'y')
        for s in SIDES:
            y=s*(width-.18)
            cyl('tyre',x,y,radius,radius,.47,'y',20)
            for i in range(14):
                a=i*tau/14
                box('tread',x+radius*cos(a),y,radius*(1+sin(a)),.065,.47,.14,rot=(0,-360*i/14,0))
            for r,offset,m in [(.68,.24,'oil'),(.55,.26,'nickel'),(.42,.285,'plate'),(.23,.30,'oxide')]:
                cyl(m,x,y+s*offset,radius,radius*r,.05,'y')
            for i in range(5):
                a=i*tau/5
                cyl('ash',x+.17*cos(a),y+.317*s,radius+.17*sin(a),.04,.05,'y',6)
    part('Drawbar and hook')
    for s in SIDES:
        box('oil',0,s*.55,.49,2*length,.22,.27,.06)
        for end in SIDES:
            pipe('plate',.085,(end*(length-.4),s*.55,.5),(end*(length+.1),0,.52))
        box('nickel',s*length,0,.52,.3,.47,.2,.075,.03)
        cyl('recess',s*(length+.09),0,.52,.105,.25)
        cyl('copper',s*(length+.09),0,.68,.095,.06)
        box('oil',-length,s*.72,.75,.24,.38,.24,.055)
        box('tail',-length-.11,s*.72,.78,.07,.23,.11)


def tractor():
    bogies([-1.72,-.61,1.53],1.29,.515,2.29)
    part('Spine')
    box('plate',-.03,0,.91,4.41,1.95,.63,.22,.08)
    box('oil',-1.14,0,1.27,2.29,2.22,.27,.18,.045)
    box('ash',-1.04,0,1.57,2.08,1.87,.46,.19,.08,shift=.10)
    box('plate',-.88,0,1.8,1.94,1.90,.16,.22,.04)
    pad(-.86,2.06,.89)
    vent(-2.07,0,1.481,.41,1.17,4,'ash')
    part('Pilothouse')
    box('oxide',.58,0,1.36,1.39,2.03,.53,.13,.055,shift=-.16)
    box('glass',.48,0,1.78,1.35,1.98,.65,.12,.02,shift=-.51)
    box('oil',.22,0,2.12,1.27,2.16,.14,.11,.03)
    box('ash',.22,0,2.20,1.14,2.04,.105,.11,.03)
    box('kiln',.81,0,2.18,.19,2.07,.12,.04,.022)
    for s in SIDES:
        box('glint',1.019,s*.53,1.822,.063,.26,.695,rot=(0,-38,0))
        for yy in (.05,.92):
            box('oil',1.03,s*yy,1.79,.115,.11,.84,rot=(0,-38,0))
        box('nickel',.32,s*.98,2.25,.97,.063,.066)
        box('ash',.22,s*1.024,1.75,.155,.108,.77)
        box('oxide',.65,s*1.024,1.41,.84,.115,.39,.045)
        pipe('nickel',.04,(.75,s*.96,1.78),(.74,s*1.34,1.91))
        box('oil',.74,s*1.35,1.93,.14,.18,.29,.035,.02)
        for i in range(2):
            box('gold',.896,s*(.66+.18*i),2.203,.068,.102,.076)
    # A permanent rescue stripe connects the cab to the divided prow.
    box('enamel',.25,-.56,2.258,1.08,.28,.018)
    box('chalk',.24,-.34,2.26,1.04,.066,.018)
    box('plate',.29,.42,2.28,.64,.68,.068,.07,.016)
    vent(.29,.42,2.322,.47,.48,4)
    part('Radiator and prow')
    box('ash',1.637,0,1.25,1.135,1.73,.425,.13,.065)
    box('oil',2.196,0,1.041,.12,1.48,.71,.045)
    for i in range(-4,5):
        box('nickel',2.263,i*.145,1.078,.07,.058,.59)
    vent(1.65,.30,1.47,.77,.756,6,'ash')
    box('kiln',1.67,-.52,1.473,.981,.35,.054,.046,.018)
    for s in SIDES:
        box('oxide' if s<0 else 'plate',1.59,s*1.093,1.13,1.39,.62,.23,.127,.045)
        box('nickel',1.58,s*1.383,1.18,1.12,.05,.093)
        box('recess',2.18,s*1.03,1.232,.22,.61,.362,.068,.04)
        for y,r in [(.918,.157),(1.186,.10)]:
            cyl('nickel',2.276,s*y,1.232,r,.079,'x')
            cyl('lamp',2.322,s*y,1.232,r*.8,.077,'x')
        box('plate',2.402,s*.687,.665,.237,1.517,.56,.084,.05,rot=(0,-12,-s*15))
        box('nickel',2.47,s*.687,.93,.12,1.51,.09,rot=(0,0,-s*15))
        for k in range(3):
            box('ochre',2.48-.083*k,s*(.74+k*.211),.645,.126,.103,.44,rot=(s*23,0,-s*15))
        pipe('oil',.075,(2.42,s*.646,.66),(2.36,s*.69,1.44),(2.38,s*.12,1.44))
        box('plate',-1.176,s*1.134,1.158,2.36,.497,.25,.09,.037)
        for x in (-1.80,-.67):
            box('oxide' if s>0 else 'ash',x,s*1.16,1.326,.989,.42,.15,.08,.032)
            for xx in (-.34,.34):
                cyl('nickel',x+xx,s*1.225,1.415,.052,.045,n=6)
        part('Exhaust jackets')
        for m,r,z,h in [('oil',.188,1.475,.85),('copper',.168,1.662,.77),('nickel',.187,1.96,.10),
                        ('plate',.141,2.156,.375),('ash',.162,2.343,.076),('recess',.124,2.383,.025)]:
            cyl(m,-.164,s*1.197,z,r,h)
        cyl('oxide',.44,s*1.138,.737,.207,.844,'x')
        for x in (.13,.75):
            cyl('nickel',x,s*1.138,.737,.216,.071,'x')
        box('plate',.423,s*1.24,.459,1.019,.346,.11,.042)
        part('Recovery cages',2)
        box('kiln',-1.35,s*1.20,1.55,1.56,.39,.27,.097,.04)
        pipe('nickel',.051,(-2.13,s*1.22,1.59),(-1.95,s*1.22,1.8),(-.79,s*1.22,1.8),(-.56,s*1.22,1.59))
        part('Storm shields',3)
        box('ochre',1.63,s*1.245,1.417,1.022,.295,.192,.08,.05)
        box('plate',.49,s*1.217,1.19,.861,.29,.491,.075,.04)
        for x in (.25,.47,.69):
            box('nickel',x,s*1.371,1.19,.066,.064,.36,rot=(0,-18,0))
        part('Wings')


def carriage(key):
    x,z,length,w,_ = HULLS[key]
    flat = key=='car_gun_t1'
    heavy = key=='car_gun_t3'
    bus = key=='car_gen_t2'
    saw = key=='car_saw_t2'
    bogies([-1.52,-.36,1.17] if heavy else [-1.11,1.04] if not flat else [-.89,.62],
            w,.52 if heavy else .445,length)
    part('Deck')
    box('plate',0,0,.799,length*1.932,1.65,.469,.13,.046)
    box('oil',0,0,z-.425,length*1.918,w*1.63,.38,.184,.044)
    if flat:
        for i in range(7):
            box('cloth' if i%3 else 'copper',0,(i-3)*.222,z-.215,3.45,.196,.103,.03,.013)
        for s in SIDES:
            box('ash',s*1.456,0,z-.14,.127,1.74,.088)
            box('oxide',0,s*.919,z-.268,3.67,.267,.28,.072,.033)
            for xx in (-1.54,-.81,.12,1.47):
                box('nickel',xx,s*.944,z-.13,.121,.298,.073)
        box('olive',1.197,0,z+.036,.633,1.23,.38,.08,.034)
        for s in SIDES: box('oil',1.197,s*.405,z+.047,.683,.075,.417)
    elif heavy:
        part('Citadel interlocking skirts')
        box('ash',-.106,0,1.45,4.08,2.056,.554,.391,.064)
        for s in SIDES:
            for i in range(4):
                xx=-1.566+i*1.044
                box('oil',xx,s*1.131,1.166,1.056,.575,.545,.091,.064)
                box('slate' if i!=1 else 'oxide',xx,s*1.166,1.469,.99,.612,.391,.123,.056,rot=(-s*18,0,0))
                box('nickel',xx,s*1.404,1.523,.721,.097,.064)
                for xx1 in (-.302,.302): cyl('lip',xx+xx1,s*1.078,1.72,.051,.057,n=6)
            box('oxide',s*1.724,0,1.76,.499,1.72,.213,.085,.034)
            vent(s*1.7,0,1.876,.398,1.205,4)
    elif bus:
        part('Porcelain bus bars')
        for s in SIDES:
            cyl('slate',0,s*.933,1.251,.382,3.42,'x',18)
            for i in range(8):
                cyl('copper' if i%3 else 'ash',-1.48+i*.421,s*.933,1.251,.399,.106,'x',16)
            pipe('oil',.115,(-1.744,s*.75,1.228),(-1.42,s*.916,1.713),(1.42,s*.916,1.713),(1.744,s*.75,1.228))
            pipe('ice',.044,(-1.347,s*.916,1.797),(1.36,s*.916,1.797))
            for xx in (-1.33,1.33):
                for m,rr,zz in [('oil',.272,1.51),('copper',.244,1.687),('chalk',.184,1.825),('gold',.106,1.932)]:
                    cyl(m,xx,s*.524,zz,rr,.171)
        vent(1.38,0,1.574,.69,.484,6)
    elif saw:
        part('Rotary scarifiers')
        for s in SIDES:
            box('oxide',0,s*.819,1.285,3.41,.467,.493,.14,.05)
            for xx in (-1.31,1.31):
                pipe('nickel',.128,(xx,s*.91,1.337),(.036,s*1.595,1.202))
                box('kiln',xx,s*.859,1.591,.59,.45,.162,.074,.04)
            for m,r,zz in [('nickel',.813,1.224),('plate',.667,1.27),('oxide',.503,1.337),
                           ('ochre',.302,1.409),('oil',.139,1.472)]:
                cyl(m,.03,1.428*s,zz,r,.105,n=22)
            for i in range(14):
                a=tau*i/14
                pts=[(.03+r*cos(a+d*s),1.428*s+r*sin(a+d*s)) for r,d in [(.73,-.126),(.972,.108),(.745,.164)]]
                if s<0: pts.reverse()
                loft([[(u,v,h) for u,v in pts] for h in (1.17,1.281)],'lip')
    else:
        part('Rescue panniers')
        for s in SIDES:
            for xx in (-1.26,1.26):
                box('teal',xx,s*.788,1.334,1.15,.949,.65,.218,.105)
                box('ivory',xx,s*.788,1.661,.834,.627,.085,.087,.015)
                for a,b in ((.49,.141),(.139,.492)): box('wine',xx,s*.788,1.713,a,b,.031)
            cyl('sea',0,s*1.02,1.381,.227,1.286,'x')
            for xx in (-.45,.45): cyl('nickel',xx,s*1.02,1.381,.25,.104,'x')
            box('mint',0,s*1.044,1.609,.63,.091,.063)
            pipe('ash',.058,(-1.544,s*1.174,1.535),(-1.267,s*1.247,1.727),(1.262,s*1.247,1.727),(1.55,s*1.174,1.527))
    part('Turntable')
    pad(x,z,.697)
    for s in SIDES:
        part('Cargo lockers',2)
        box('plate',s*(length-.159),0,z-.081,.369,1.79,.494,.058,.035)
        for yy in (-.71,-.53,.53,.71):
            box('ochre',s*(length-.159),yy,z+.175,.317,.092,.043,rot=(0,0,17))
        part('Outriggers',3)
        for xx in (length-.61,-length+.61):
            box('oxide',xx,s*(w+.087),1.133,.556,.395,.701,.081,.05)
            cyl('nickel',xx,s*(w+.087),1.618,.195,.35,n=8)
            cyl('gold',xx,s*(w+.087),1.807,.095,.061,n=8)


def salvage():
    part('Recoverable scrap')
    box('oxide',0,0,.18,1.32,.89,.26,.08,.033,rot=(0,0,-21))
    for y in (-.283,0,.283):
        cyl('copper',.185,y,.366,.15,1.01,'x',8)
        cyl('recess',.69,y,.366,.089,.076,'x',8)
    box('ochre',-.28,.092,.565,.74,1.039,.118,.069,.026,rot=(3,-13,11))
    for m,r,z in [('oil',.375,.674),('gold',.289,.744),('plate',.154,.812)]:
        cyl(m,-.22,.089,z,r,.088,n=8)
