"""Twelve fictional game pieces. Coordinates below are sprite anchors in model space."""
from forge import box, cyl, pipe, part, vent, SIDES
from math import cos,sin,tau

# Keys are historical PartCatalog IDs, not ranks. Each has three actual geometry sets.
MODULES = {
    'ram_t1':(1.93,.65), 'dps_t2':(2.23,.63), 'dps_t3':(2.04,.64), 'eng_t2':(1.24,1.12),
    'car_gun_t1':(1.88,.61), 'car_gun_t2':(2.13,.57), 'car_saw_t2':(1.49,.65),
    'car_saw_t3':(1.38,1.55), 'car_gun_t3':(1.91,.59),
    'car_gen_t1':(-.09,1.45), 'car_gen_t3':(0,1.56), 'car_sup_t2':(.31,1.64)
}


def turntable():
    part('Cast pedestal')
    for m,r,h,z in [('oil',.776,.203,.067),('nickel',.716,.073,.177),('plate',.67,.178,.28)]:
        cyl(m,0,0,z,r,h,n=18)
    for s in SIDES:
        box('oxide',-.19,s*.664,.289,.94,.298,.267,.077,.042)


def paired():
    part('Twin ember')
    box('oil',-.163,0,.509,1.484,1.43,.61,.22,.083)
    for s in SIDES:
        for x,r,l,m in [(.139,.329,1.224,'ash'),(.997,.231,.844,'plate'),(1.243,.25,.105,'nickel'),
                        (1.622,.287,.521,'oil'),(1.547,.299,.128,'enamel'),(1.874,.299,.116,'nickel'),
                        (1.942,.219,.032,'recess')]:
            cyl(m,x,s*.347,.65,r,l,'x')
        box('kiln',-.195,s*.679,.646,1.19,.418,.695,.12,.079,shift=-.24)
        for x in (-.48,-.29,-.10):
            box('ochre',x,s*.678,1.001,.081,.243,.031,rot=(0,0,16))
    box('ash',-.549,0,.913,.873,.859,.356,.079,.043)
    vent(-.574,0,1.103,.612,.63,5,'ash')
    box('gold',.197,0,.896,.42,.116,.071)


def rotary(main):
    part('Cyclone')
    z = .63 if main else .57
    end = MODULES['dps_t2' if main else 'car_gun_t2'][0]
    cyl('plate',-.166,0,z,.56,1.502,'x')
    for i in range(6):
        a=tau*i/6
        cyl('nickel',end/2,.224*cos(a),z+.224*sin(a),.085,end,'x',8)
        cyl('recess',end,.224*cos(a),z+.224*sin(a),.055,.035,'x',8)
    for x,m,r,l in [(.54,'oil',.409,.243),(.731,'ochre',.353,.121),(1.392,'plate',.329,.141),(end-.195,'oil',.351,.226)]:
        cyl(m,x,0,z,r,l,'x')
    cyl('olive' if not main else 'ochre',-.048,-.681,z,.421,1.22,'x')
    for x in (-.51,.388):
        cyl('oil',x,-.681,z,.443,.11,'x')
    box('oxide' if not main else 'slate',-.19,.637,.567,1.287,.544,.64,.138,.054)
    for i in range(6):
        box('copper',-.646+i*.184,.637,.923,.105,.435,.083,.017)
    if main:
        box('ash',-.231,0,1.116,1.34,.842,.258,.151,.043)
        box('ochre',.23,0,1.254,.196,.686,.026)
        vent(-.396,0,1.254,.63,.547,5)
    else:
        for x in (-.68,-.233,.19): cyl('oxide',x,0,z,.581,.122,'x')
        pipe('nickel',.049,(-.69,.742,1.04),(-.4,.352,1.233),(.325,.28,1.104))


def prism(main):
    part('Split prism')
    end,z = MODULES['dps_t3' if main else 'car_gun_t3']
    box('slate',-.15,0,.528,1.43,1.484,.662,.243,.067)
    box('recess',.671,0,z,2.044,.531,.335,.075,.031)
    box('ice',1.251,0,z+.136,1.601,.131,.154)
    for s in SIDES:
        box('ash' if main else 'sea',1.006,s*.244,z+.038,end-.064,.237,.415,.106,.056)
        for x in (.663,.84,1.014,1.188):
            box('copper',x,s*.254,z+.258,.079,.211,.079)
        box('oil',end-.174,s*.223,z+.042,.36,.273,.487,.087,.037)
        box('ice',end-.172,s*.223,z+.29,.136,.188,.048)
        if main:
            box('slate',-.142,s*.747,.63,1.504,.555,.92,.119,.069,shift=-.16)
            box('chalk',-.311,s*.749,1.097,.223,.417,.046)
            for zz in (.48,.815):
                cyl('oil',.593,s*.758,zz,.181,.165,'x',8)
                cyl('ember',.684,s*.758,zz,.094,.041,'x',8)
        else:
            for zz in (.484,.85):
                cyl('sea',-.136,s*.722,zz,.211,1.279,'x')
                cyl('nickel',.471,s*.722,zz,.219,.146,'x')
                cyl('recess',.559,s*.722,zz,.143,.073,'x')
    for m,r,h in [('oil',.425,.867),('copper',.329,.985),('ice',.269,1.05),('plate',.179,1.12)]:
        cyl(m,-.421,0,h,r,.144,n=8)


def induction():
    part('Tuning forks')
    cyl('oil',-.231,0,.529,.68,.546,n=10)
    for s in SIDES:
        pipe('plate',.146,(-.252,s*.42,.633),(.389,s*.714,.724),(1.144,s*.446,1.079))
        for i in range(4):
            cyl('copper' if i%2 else 'ochre',.395+i*.174,s*(.716-i*.063),.732+i*.076,
                .225,.108,(0,66,-s*20))
        cyl('nickel',1.161,s*.423,1.104,.198,.229,n=8)
        cyl('gold',1.161,s*.423,1.238,.113,.095,n=8)
    for i in range(5):
        cyl('gold',-.336,0,.811+i*.123,.299,.118)
        cyl('ash' if i%2 else 'plate',-.336,0,.874+i*.123,.491-i*.025,.078)
    cyl('ochre',-.336,0,1.477,.258,.15,n=8)
    cyl('white',-.336,0,1.575,.125,.081,n=8)


def scout():
    part('Picket')
    box('olive',-.15,0,.61,1.377,.987,.713,.095,.046)
    for s in SIDES:
        cyl('nickel',1.096,s*.272,.61,.112,1.552,'x')
        cyl('oil',1.709,s*.272,.61,.158,.352,'x')
        cyl('recess',1.892,s*.272,.61,.107,.034,'x')
        box('plate',.458,s*.426,.606,.461,.241,.517,.048,.022)
    box('oxide',-.21,-.692,.682,.877,.49,.6,.068,.033)
    for i in range(5):
        cyl('copper',-.549+i*.166,.56,.797,.066,.461,'y',7)
    box('nickel',-.189,0,.984,.86,.538,.065,.066)
    box('olive',-.251,0,1.029,.673,.424,.061,.035)
    box('lamp',.256,0,1.013,.108,.169,.079)


def bellow():
    part('Bell housing')
    box('kiln',-.284,0,.596,1.345,1.417,.738,.186,.065,shift=-.126)
    for x,r,l,m,t in [(.515,.394,.516,'oil',.422),(.983,.385,.598,'ash',.622),
                      (1.339,.657,.255,'oxide',.655),(1.483,.657,.082,'nickel',.642),
                      (1.53,.524,.032,'recess',.521)]:
        cyl(m,x,0,.65,r,l,'x',10,t)
    for s in SIDES:
        for i in range(3):
            cyl('copper',-.613+i*.323,s*.703,.831,.146,.49,n=8)
            cyl('ochre',-.613+i*.323,s*.703,1.064,.152,.076,n=8)
    vent(-.329,0,.987,.801,.74,6,'plate')


def lobber():
    part('Chimney')
    box('plate',-.117,0,.524,1.61,1.55,.46,.209,.052)
    for s in SIDES:
        box('oxide',-.236,s*.612,.809,1.074,.278,.816,.109,.038,shift=-.204)
        cyl('nickel',-.083,s*.782,.825,.238,.121,'y')
        cyl('copper',-.083,s*.859,.825,.145,.075,'y')
    for x,r,l,m in [(.081,.426,1.405,'ash'),(.63,.472,.198,'oil'),(.958,.424,.819,'plate'),
                    (1.209,.523,.36,'kiln'),(1.401,.529,.132,'nickel'),(1.468,.393,.031,'recess')]:
        cyl(m,.22+x*.8,0,.691+x*.6,r,l,(0,53,0))


def diesel():
    part('Dynamo')
    box('oil',0,0,.553,1.79,1.536,.72,.115,.043)
    box('ochre',.106,.172,.984,1.571,.979,.591,.134,.081)
    vent(.111,.184,1.283,1.089,.661,7,'plate')
    cyl('oxide',-.03,-.529,.936,.319,1.633,'x')
    for x in (-.602,.526):
        cyl('ash',x,-.529,.936,.349,.121,'x')
    for i in range(4):
        x=-.57+.339*i
        pipe('copper',.065,(x,.343,1.222),(x,.772,1.139),(x,.829,.53))
    for z,r,m in [(.997,.244,'oil'),(1.191,.181,'nickel'),(1.413,.18,'plate'),(1.53,.152,'recess')]:
        cyl(m,-.707,-.584,z,r,.214)
    box('gold',.812,.147,1.262,.129,.508,.092)


def core():
    part('Helix')
    cyl('oil',0,0,.637,.764,.777,n=12)
    for i in range(8):
        a=tau*i/8
        box('sea',.681*cos(a),.681*sin(a),.786,.391,.405,.898,.082,.053,rot=(0,0,45*i))
        pipe('copper',.054,(.864*cos(a),.864*sin(a),.601),(.864*cos(a),.864*sin(a),1.197),
             (.576*cos(a),.576*sin(a),1.404))
    for m,r,z,h in [('ash',.646,1.136,.192),('ice',.541,1.29,.25),('plate',.495,1.473,.14),
                    ('copper',.389,1.534,.087),('ice',.258,1.584,.13),('recess',.137,1.658,.08)]:
        cyl(m,0,0,z,r,h,n=12)


def beacon():
    part('Rescue semaphore')
    box('teal',-.051,0,.635,1.284,1.263,.84,.148,.054)
    cyl('oil',0,0,1.16,.295,.476)
    for s in SIDES:
        pipe('nickel',.081,(-.303,s*.277,.708),(-.671,s*.708,1.251),(-.793,s*.73,1.752))
        cyl('mint',-.797,s*.73,1.811,.108,.225,n=8)
        box('ivory',.078,s*.641,.81,.818,.419,.748,.117,.045)
        for a,b in ((.54,.123),(.123,.358)): box('wine',.078,s*.641,1.193,a,b,.043)
    for m,r,z in [('ash',.521,1.311),('mint',.367,1.485),('plate',.469,1.667),('ivory',.314,1.797)]:
        cyl(m,0,0,z,r,.169,n=8)
    box('mint',.405,0,1.584,.247,.419,.155)


def build(key):
    turntable()
    {'ram_t1':paired,'dps_t2':lambda:rotary(True),'car_gun_t2':lambda:rotary(False),
     'dps_t3':lambda:prism(True),'car_gun_t3':lambda:prism(False),'eng_t2':induction,
     'car_gun_t1':scout,'car_saw_t2':bellow,'car_saw_t3':lobber,'car_gen_t1':diesel,
     'car_gen_t3':core,'car_sup_t2':beacon}[key]()
    support = key in ('car_gen_t1','car_gen_t3','car_sup_t2')
    part('Second shift / side guards',2)
    for s in SIDES:
        box('teal' if support else 'oxide',-.093,s*.964,.516,1.367,.239,.769,.092,.039,shift=-.161)
        box('nickel',-.17,s*.968,.922,1.041,.148,.087,.046)
        for x in (-.58,.219):
            box('oil',x,s*.964,.939,.133,.174,.107)
    part('Third shift / auxiliary pack',3)
    box('plate',-.977,0,.707,.478,1.694,.866,.139,.048,shift=-.107)
    vent(-1.061,0,1.154,.321,.86,3)
    for s in SIDES:
        cyl('teal' if support else 'ochre',-.783,s*.878,.888,.25,.771,n=8)
        cyl('nickel',-.783,s*.878,1.269,.265,.126,n=8)
        cyl('mint' if support else 'gold',-.783,s*.878,1.366,.145,.08,n=8)
