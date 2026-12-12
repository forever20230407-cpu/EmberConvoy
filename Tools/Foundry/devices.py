"""Fixed deck machines. +X faces the tractor. Outlet markers are on the centreline.
Rebuild just these models, their 32-direction tier atlases and the catalog with
blender -b --factory-startup -P Tools/Foundry/build.py -- --only device
"""
from math import cos, sin, tau
from forge import box, cyl, part, pipe, vent, SIDES
from equipment import turntable


MODULES = {'car_cinder':(-1.32,.49), 'car_coil':(0,1.93)}


def cinder():
    part('Cooling trough')
    box('plate',-.06,0,.36,1.98,1.66,.31,.17,.048)
    box('oil',-.94,0,.478,.868,1.24,.227,.09,.037,rot=(0,-11,0))
    for i in (-1,0,1):
        box('ember',-1.05,i*.35,.583,.581,.206,.053,rot=(0,-11,0))
    for s in SIDES:
        box('ash',-.978,s*.601,.599,.837,.145,.217,.067,.04,rot=(0,-11,0))
        box('oxide',-.091,s*.892,.632,1.602,.22,.818,.178,.062,shift=.087)
        for x in (-.697,.548):
            cyl('lip',x,s*1.011,.608,.078,.053,'y',6)

    part('Slag drum')
    x,z = -.092,1.042
    cyl('ember',x,0,z,.581,1.408,'y',20)
    cyl('gold',x,0,z,.586,.184,'y',20)
    # The recessed, luminous slits remain visible between the broad cast ribs.
    for i in range(10):
        a=i*tau/10
        box('oil',x+.573*cos(a),0,z+.573*sin(a),.119,1.286,.229,.03,.018,rot=(0,-36*i,0))
        box('plate',x+.628*cos(a),0,z+.628*sin(a),.029,1.16,.096,rot=(0,-36*i,0))
    for s in SIDES:
        for y,r,w,m in [(.491,.651,.066,'copper'),(.633,.696,.134,'plate'),
                        (.704,.673,.058,'nickel'),(.799,.539,.164,'kiln'),
                        (.944,.405,.153,'oil'),(1.033,.294,.061,'ash'),
                        (1.074,.191,.053,'ember'),(1.106,.089,.045,'gold')]:
            cyl(m,x,s*y,z,r,w,'y',16)
    box('kiln',.723,0,.768,.462,1.529,.658,.114,.06,shift=-.027)
    vent(.724,.142,1.094,.321,.942,3,'ash')
    box('gold',.746,-.496,1.113,.192,.225,.046)

    part('Flywheels and flame guard',2)
    for s in SIDES:
        cyl('plate',x,s*1.03,z,.474,.128,'y',16)
        cyl('copper',x,s*1.102,z,.349,.059,'y',16)
        cyl('recess',x,s*1.141,z,.282,.051,'y',16)
        cyl('gold',x,s*1.171,z,.167,.057,'y',8)
        for i in range(10):
            a=i*tau/10
            box('ash',x+.477*cos(a),s*1.03,z+.477*sin(a),.17,.147,.135,rot=(0,-36*i,0))
        pipe('ochre',.078,(-1.223,s*.76,.476),(-.919,s*.76,1.275),
             (-.499,s*.76,1.743),(.462,s*.76,1.743),(.832,s*.76,1.082))
    box('oxide',-.882,0,1.262,.308,1.637,.313,.075,.045,shift=.096)
    for i in range(-2,3):
        box('ochre',-.791,i*.279,1.425,.208,.139,.034,rot=(0,0,24))

    part('Stack pair and quench lines',3)
    for s in SIDES:
        for height,r,h,m in [(1.18,.266,.586,'plate'),(1.409,.286,.206,'kiln'),
                             (1.658,.197,.335,'copper'),(1.856,.224,.169,'ash'),
                             (1.948,.166,.046,'recess'),(1.974,.105,.025,'ember')]:
            cyl(m,.928,s*.529,height,r,h,n=10)
        pipe('nickel',.062,(1.05,s*.528,1.471),(1.246,s*.528,1.471),
             (1.246,s*.528,.689),(.751,s*.942,.536))
    box('plate',.958,0,1.235,.574,.624,.641,.076,.037)
    for i in (-1,0,1):
        box('gold',.958,.157*i,1.566,.362,.084,.037)


def coil():
    part('Flux bridge')
    box('slate',0,0,.444,1.619,1.867,.426,.22,.062)
    box('teal',0,0,.563,1.357,1.973,.367,.201,.061)
    for s in SIDES:
        box('oxide',s*.664,0,.59,.407,1.323,.311,.116,.055)
        for i in (-1,0,1):
            box('copper',s*.714,i*.353,.742,.269,.162,.119,.035,.032)
        pipe('mint',.066,(s*.873,-.48,.514),(s*.873,.48,.514))
    pipe('ash',.109,(-.617,0,.649),(-.423,0,1.082),(.423,0,1.082),(.617,0,.649))

    part('Paired windings')
    for s in SIDES:
        x,y = -.14*s,.588*s
        cyl('oil',x,y,.747,.471,.25)
        cyl('nickel',x,y,.872,.414,.091)
        cyl('mint',x,y,1.22,.305,.658)
        for i in range(4):
            cyl('copper',x,y,.941+i*.185,.337,.094)
        for height,r,h,m in [(1.535,.439,.147,'slate'),(1.636,.462,.092,'teal'),
                             (1.718,.393,.089,'mint'),(1.811,.338,.139,'copper'),
                             (1.891,.268,.044,'oil'),(1.93,.155,.089,'mint')]:
            cyl(m,x,y,height,r,h,n=10)

    part('Polar shoes',2)
    for s in SIDES:
        box('oil',s*.799,0,.783,.522,1.66,.527,.153,.055)
        box('teal',s*.882,0,.931,.441,1.572,.426,.129,.065)
        box('ivory',s*.881,0,1.153,.306,.172,.03)
        for y in (-.535,.535):
            cyl('nickel',s*.861,y,1.154,.163,.105,n=8)
            cyl('mint',s*.861,y,1.231,.099,.061,n=8)
        pipe('copper',.068,(s*.918,s*.641,.89),(s*.918,s*1.074,1.15),
             (s*.16,s*1.09,1.353),(-s*.107,s*.827,1.638))

    part('Collector crown',3)
    for s in SIDES:
        box('slate',s*.916,0,1.199,.333,.643,.873,.068,.054,shift=.117*s)
        pipe('ash',.102,(s*1.015,0,1.496),(s*1.021,0,1.921),
             (s*.685,0,2.26),(s*.351,0,2.26))
        for i in range(3):
            box('copper',s*.985,0,1.362+i*.152,.43,.53,.069,.097,.015)
        cyl('teal',s*.475,0,2.26,.227,.367,'x',10)
        cyl('nickel',s*.322,0,2.26,.249,.097,'x',10)
        cyl('mint',s*.201,0,2.26,.152,.173,'x',10)
    # A single arc bridges the two collector tips.
    cyl('ice',0,0,2.26,.049,.251,'x',8)


def build(key):
    turntable()
    {'car_cinder':cinder, 'car_coil':coil}[key]()
