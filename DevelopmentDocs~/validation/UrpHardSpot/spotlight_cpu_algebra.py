import math, struct, itertools
f=lambda x:struct.unpack('f',struct.pack('f',x))[0]
sat=lambda x:max(0.,min(1.,x))
def pack(inner,outer):
    outer=max(2.6,outer)
    ci=f(math.cos(f(f(f(math.pi/180)*inner)*.5)))
    co=f(math.cos(f(f(f(math.pi/180)*outer)*.5)))
    inv=f(1/max(f(.001),f(ci-co)))
    return inv,f(-co*inv)
def source(ci,co,s,d,r):
    a=sat(f(f(s*ci)+co))
    z=f(d/max(f(.0001),f(r*r)))
    b=sat(f(1-f(z*z)))
    return f(f(a*a)*f(b*b))
def ref(inner,outer,s,d,r):
    c1=math.cos(math.radians(inner/2))
    c2=math.cos(math.radians(max(2.6,outer)/2))
    a=sat((s-c2)/max(.001,c1-c2))
    b=sat(1-(d/max(.0001,r*r))**2)
    return a*a*b*b
rows=positive=zero=0; max_abs=max_old_gain=0.; old_errors=0
for outer in [1,2.6,3,7,15,30,45,60,89,120,160,179]:
  for ratio,range_,dist,angle in itertools.product([0,.1,.25,.5,.75,.9,1],[.005,.01,.1,1,10,100],[.006,.008,.01,.1,.25,.5,.75,.99,1,1.1,2],[0,.05,.1,.2,.3,.4,.5,.6,.75,1,1.1,2]):
    inner=outer*ratio; d2=f((dist*range_)**2)
    if d2<.00006103515625:continue
    s=f(math.cos(math.radians(outer*angle/2)))
    x,y=pack(inner,outer)
    got=source(x,y,s,d2,range_); want=ref(inner,outer,s,d2,range_)
    assert math.isfinite(got) and 0<=got<=1
    max_abs=max(max_abs,abs(got-want)); assert abs(got-want)<.00025,(inner,outer,s,got,want)
    if got>0:positive+=1; assert got/d2>0
    else:zero+=1
    # Native spot update packs a fixed one degree inner angle, linear falloff,
    # angular scale from coefficients + extra emitter cosine, no range fade.
    ox=1/max(.001,math.cos(math.radians(.5))-math.cos(math.radians(outer/2)))
    oy=-math.cos(math.radians(outer/2))*ox
    old=sat(sat(s)*ox+oy)*max(0,s)*((1-oy*.0174533)+(ox*.0174533-oy*.0174533)/2)/(math.pi**2)
    old_errors+=abs(old-want)>.01
    rows+=1
print(f'CPU algebra PASS rows={rows} positive={positive} zero={zero} maxAbs={max_abs:.9g} oldAbsErrorGt.01={old_errors}')
# Ordinary 60 deg, 40 deg inner, range10m, midway in cone, distance5m.
s=math.cos(math.radians(25)); d=25; r=10
pair=pack(40,60)
print(f'cone60/40 distance5m/10m reference={ref(40,60,s,d,r):.9f} candidate={source(*pair,s,d,r):.9f}')
