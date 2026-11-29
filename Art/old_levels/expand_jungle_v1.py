"""Adds the jungle's hidden hollow, the atmosphere and the treasures to the level gen_jungle.py writes.
gen_jungle.py runs this on its output; on its own: python expand_jungle.py ../Content/Levels/jungle_level.json
(run it once on a freshly generated file: it opens the squeeze by taking out two edge rocks)."""
import sys, json, random, math, re

def load(p):
    t = open(p).read()
    t = '\n'.join(re.sub(r'\s//.*$', '', l) if not l.strip().startswith('//') else '' for l in t.split('\n'))
    t = re.sub(r',(\s*[\]}])', r'\1', t)
    return json.loads(t)

P = sys.argv[1]
text=open(P).read()
L=load(P)
rng=random.Random(2026)
def f(v): return float(f"{v:.2f}")
def V(*a): return "["+", ".join(str(f(x)) for x in a)+"]"

# ---- 1. open the squeeze: take out the two edge rocks between the east rocks at z -45..-31
for z in ("-41.4]","-33.06]"):
    lines=[l for l in text.split('\n') if '"edge-rock"' in l and z in l]
    assert len(lines)==1, z
    text=text.replace(lines[0]+'\n','')

# the old cliff-rocks stuck to the west cliff (most of them float): big rocks along its faces replace them
cl=[l for l in text.split('\n') if '"cliff-rock"' in l]
assert len(cl)==6, len(cl)
for l in cl: text=text.replace(l+'\n','')

# ---- 2. lighting + ambience
old='''  "lighting": { "sunDirection": [0.35, 0.85, 0.3], "sunColor": "#FFE6B8", "sunStrength": 0.75,
                "ambientColor": "#8E9C84", "fogStart": 20, "fogEnd": 115 },'''
assert old in text
text=text.replace(old,'''  "lighting": { "sunDirection": [0.35, 0.85, 0.3], "sunColor": "#FFE6B8", "sunStrength": 0.75,
                "ambientColor": "#8E9C84", "fogStart": 20, "fogEnd": 115,
                // Calmer forest floor with moss patches, and low mist lying in the hollows.
                "groundCalm": 0.55, "moss": 0.75, "mist": 0.5, "mistHeight": 1.4, "mistFloor": 0, "mistColor": "#CFD8C2" },
  // Falling leaves, butterflies over the plants, birds crossing the sky, drifting mist.
  "ambience": "jungle",''')
text=text.replace('''// pass the rock slabs, climb the old wall (or the steps on the right) and enter the temple.''','''// pass the rock slabs, climb the old wall (or the steps on the right) and enter the temple.
// Off the path: a squeeze through the rocks on the right of the clearing leads to a hidden hollow
// with an old shrine, a second waterfall and a cliff you can climb for a look over the canopy.
// Eight treasure glints are tucked away around the level.''')

boxes=[]; decor=[]; glints=[]
def box(pos,size,color,tag,**kw):
    d={"position":list(map(f,pos)),"size":list(map(f,size)),"color":color}
    d.update(kw); d["tag"]=tag; boxes.append(d); return d
def dec(shape,**kw):
    d={"shape":shape}; d.update(kw); decor.append(d); return d

def rock(pos,size,tag="edge-rock",**kw):
    return box(pos,size,rng.choice(["#6F6A5C","#77735F","#7C7666","#857E6C","#8D8572"]),tag,style="rock",**kw)

# ---- 3. the squeeze: two big rocks narrowing the way in to a gap you squeeze through
rock((31,3.5,-42),(7,7,5),"squeeze-rock")
rock((31,4.0,-33.5),(7,8,4.5),"squeeze-rock")

# ---- 4. walls round the hollow
for p,s in [((40,6,-59.5),(10,14,8)),((49,6,-60),(10,13,9)),((58,6,-59),(10,15,9)),          # south
            ((40,6,-0.5),(10,13,6)),((49,6.5,-0.8),(10,14,6.5)),((57.5,9,-0.5),(10,16,6)),    # north
            ((63.5,9,-48),(5,14,18)),((63.5,9,-30),(5,14,18)),((63.5,9,-12),(5,14,20))]:      # behind the cliff top
    rock(p,s)
# The east cliff: the hollow's back wall, with the second waterfall and a climb to the top.
box((57,4.5,-29),(10,9,54),"#6E6B5C","east-cliff",blocksCamera=True,surface="rock")
# Big mossy rocks along the foot of the cliff break up its face (gaps left for the climb and the waterfall).
for z0,z1 in [(-56,-49),(-49.5,-42.5),(-43,-36.5),(-29.5,-23),(-23.5,-17),(-17.5,-12.6),(-7.4,-2)]:
    zc=(z0+z1)/2; h=rng.uniform(8.6,10.2)
    rock((52.2+rng.uniform(-0.3,0.3),h/2,zc),(rng.uniform(2.6,3.4),h,z1-z0+rng.uniform(0.4,1.2)),"cliff-rock")
# The climb: an old carved stone facing built into the cliff, handholds up it, and a lip at the top.
box((52.4,4.5,-33),(1.0,9,6.6),"#8A8670","carved-face",style="ruin")
for i,(y,z) in enumerate([(1.85,-33),(3.65,-33.4),(5.45,-32.6),(7.25,-33)]):
    box((51.65,y,z),(0.5,0.3,3),"#77735F","cliff ledge %d"%(i+1),style="ruin",climbable=True)
box((51.85,8.85,-33),(1.1,0.3,4),"#7F7B66","cliff top lip",style="ruin",climbable=True)
dec("glyphs",position=[51.88,4.6,-35.4],size=[0.06,3.2,1.2],color="#918C75",seed=33)
dec("glyphs",position=[51.88,4.6,-30.6],size=[0.06,3.2,1.2],color="#918C75",seed=34)

# ---- 4b. the west cliff (the waterfall): big mossy rocks along its faces so it reads as a cliff, not a box
for z0,z1 in [(-24.5,-18.5),(-19,-12.3),(-7.7,-2),(-2.5,4.5)]:            # east face (x = -12), gap for the waterfall
    h=rng.uniform(13.5,16.6)
    rock((-12.3+rng.uniform(-0.3,0.3),h/2,(z0+z1)/2),(rng.uniform(2.8,3.6),h,z1-z0+rng.uniform(0.3,1.0)),"cliff-face-rock")
for x0,x1 in [(-26.5,-20.5),(-21,-14.5),(-15,-10.8)]:                      # south and north faces
    for zf in (-24.0,4.0):
        h=rng.uniform(12.5,16.4)
        rock(((x0+x1)/2,h/2,zf+rng.uniform(-0.3,0.3)),(x1-x0+rng.uniform(0.3,1.0),h,rng.uniform(2.8,3.6)),"cliff-face-rock")

# ---- 5. the shrine
box((44,0.17,-40),(10.5,0.34,10.5),"#7F7B66","shrine-step",style="ruin")
box((44,0.5,-40),(8,0.32,8),"#8A8670","shrine-floor",style="ruin")
box((44,1.16,-40.6),(2.0,1.0,1.3),"#918C75","shrine-altar",style="ruin",model="carved_block")
for x,z,h in [(40.6,-43.4,3.0),(47.4,-43.4,2.2),(40.6,-36.6,3.6),(47.4,-36.6,1.3)]:
    box((x,0.66+h/2,z),(1.0,h,1.0),"#7F7B66","shrine-pillar",style="ruin",model="pillar_broken")
box((44,2.6,-45.6),(9,5.2,1),"#8A8670","shrine-wall",style="ruin")
box((38.6,0.35,-45.2),(2.0,0.7,1.4),"#918C75","rubble",style="ruin",model="rubble")
box((49.8,0.35,-34.2),(1.6,0.7,1.2),"#918C75","rubble",style="ruin",model="rubble")
box((47.6,0.95,-46.6),(1.4,1.9,1.4),"#7F7B66","fallen-block",style="ruin",model="carved_block")
dec("glyphs",position=[44,2.9,-45.07],size=[5.2,2.2,0.06],color="#918C75",seed=31)
dec("glyphs",position=[44,1.2,-39.93],size=[1.4,0.6,0.06],color="#918C75",seed=32)

# ---- 6. the stream through the hollow, the second waterfall
for i,(x,z) in enumerate([(44.2,-11.7),(44.0,-10.0),(44.3,-8.3)]):
    rock((x,-0.38,z),(1.4,1.05,1.2),"stepping-stone")
for x in (38.5,41.2,47.6,50.3):
    rock((x,-0.1,-12.8+rng.uniform(-0.15,0.15)),(rng.uniform(1.3,2.3),rng.uniform(0.5,0.8),rng.uniform(0.9,1.3)),"bank-rock")
    rock((x+rng.uniform(-0.6,0.6),-0.1,-7.1+rng.uniform(-0.15,0.15)),(rng.uniform(1.3,2.3),rng.uniform(0.5,0.8),rng.uniform(0.9,1.3)),"bank-rock")
dec("waterfall",position=[51.7,9.0,-10],size=[0.45,9.4,3.0])
dec("flow",position=[44,-0.36,-10],size=[16,0.01,4.4])
dec("cylinder",position=[50.6,-0.39,-10],radius=2.3,height=0.02,color="#EEF4F270",outline=False)
for x,z in [(44.2,-11.7),(44.0,-10.0),(44.3,-8.3)]:
    dec("cylinder",position=[x,-0.39,z],radius=0.95,height=0.02,color="#E8F0EE55",outline=False)

# ---- 7. trees, vines, sunbeams
trees=[(38,-50,17),(49.5,-24,19),(38.5,-27,16),(48,-53.5,15),(37.5,-17,18),(41,-4,16)]
for x,z,h in trees:
    box((x,h/2,z),(1.2,h,1.2),rng.choice(["#6B5640","#77624A","#5E4B37"]),"tree",style="tree")
for x,z,h in [(59,-46,14),(59.5,-20,13)]:          # on the cliff top
    box((x,9+h/2,z),(1.1,h,1.1),"#6B5640","tree",style="tree")
def liana(a,b,r,c="#3A5224"): dec("liana",points=[list(map(f,a)),list(map(f,b))],radius=r,color=c)
T=[(x,z) for x,z,h in trees]
liana((38,10,-50),(48,9.5,-53.5),0.06)
liana((38.5,10.5,-27),(49.5,11,-24),0.05,"#33461F")
liana((38.5,9.2,-27),(37.5,10,-17),0.06,"#4A5A2A")
liana((38,11,-50),(38.5,9.8,-27),0.05)
liana((49.5,9.8,-24),(52.2,8.6,-19),0.05,"#33461F")
liana((48,10.4,-53.5),(52.2,8.7,-47),0.05,"#4A5A2A")
# A curtain of vines across the squeeze.
for x in (29.6,31.0,32.4):
    liana((x,6.8,-39.6),(x+rng.uniform(-0.3,0.3),7.3,-35.9),0.05,rng.choice(["#3A5224","#33461F","#4A5A2A"]))
dec("lightshaft",points=[[46.6,22,-43],[44,0.66,-39.2]],radius=1.5,color="#FFF0C026")
dec("lightshaft",points=[[41.8,22,-26],[39.2,0,-23]],radius=1.8,color="#FFF0C01C")
dec("lightshaft",points=[[48.4,22,-53],[45.8,0,-50]],radius=1.4,color="#FFF0C01C")

# ---- 8. the lookout on the cliff top: an old watch post
box((55.6,9.15,-33),(4,0.3,4),"#8A8670","lookout-floor",style="ruin")
box((57.1,10.6,-31.6),(0.9,2.6,0.9),"#7F7B66","lookout-pillar",style="ruin",model="pillar_broken")
box((57.1,10.0,-34.5),(0.9,1.4,0.9),"#7F7B66","lookout-pillar",style="ruin",model="pillar_broken")
box((54.3,9.75,-34.7),(1.6,0.9,1.0),"#918C75","lookout-block",style="ruin",model="carved_block")
box((53.4,9.45,-29.6),(1.6,0.6,1.2),"#918C75","rubble",style="ruin",model="rubble")

# ---- 9. a dirt path in from the clearing to the shrine
pts=[(24.5,-38.0),(27.5,-37.8),(30.5,-37.6),(33.5,-37.7),(36.3,-38.2),(38.6,-39.0)]
for x,z in pts: dec("cylinder",position=[f(x),0.003,f(z)],radius=f(rng.uniform(1.25,1.6)),height=0.004,color="#5A4B30",outline=False)

# ---- 10. plants: thick undergrowth everywhere it fits
solid=[b for b in L["boxes"] if b["size"][1]>0.3 and b.get("tag")!="ground" and b.get("solid",True)]+boxes
def free(x,z,y,m):
    for b in solid:
        (px,py,pz),(sx,sy,sz)=b["position"],b["size"]
        if py-sy/2>y+1.5 or py+sy/2<y-0.05+ (0 if y==0 else 0): pass
        if abs(x-px)<sx/2+m and abs(z-pz)<sz/2+m and py+sy/2>y+0.05 and py-sy/2<y+1.5: return False
    for (px,pz) in pts:
        if math.hypot(x-px,z-pz)<1.8: return False
    if 39<x<49 and -45.5<z<-34.5: return False      # keep the shrine floor clear
    if -13.2<z<-6.8: return False                    # not in the stream
    return True
def scatter(n,region,shape,y=0.0,**kw):
    x0,x1,z0,z1=region; k=0; tries=0
    while k<n and tries<n*60:
        tries+=1
        x,z=rng.uniform(x0,x1),rng.uniform(z0,z1)
        r=rng.uniform(*kw["r"])
        if not free(x,z,y,r*0.5): continue
        d={"position":[f(x),y,f(z)],"radius":f(r)}
        if "count" in kw: d["count"]=rng.randint(*kw["count"])
        dec(shape,**d); k+=1
hollow=(36.5,51.5,-56,-13.5); bank=(36.5,51.5,-6.5,-3.2); gap=(25,36,-40,-36); top=(52.8,60.5,-55,-3.5)
scatter(28,hollow,"fern",r=(1.0,1.8),count=(5,8))
scatter(30,hollow,"grass",r=(0.8,1.6),count=(30,50))
scatter(14,hollow,"bush",r=(1.0,1.6))
scatter(22,hollow,"groundcover",r=(1.2,2.2),count=(16,24))
scatter(8,hollow,"pebbles",r=(0.6,1.5),count=(6,9))
scatter(6,bank,"fern",r=(0.9,1.5),count=(5,7))
scatter(6,bank,"grass",r=(0.8,1.3),count=(30,44))
scatter(3,bank,"bush",r=(0.9,1.3))
scatter(4,gap,"fern",r=(0.8,1.3),count=(5,7))
scatter(4,gap,"grass",r=(0.7,1.1),count=(26,36))
scatter(10,top,"grass",y=9.0,r=(0.8,1.4),count=(30,46))
scatter(7,top,"fern",y=9.0,r=(0.9,1.5),count=(5,7))
scatter(4,top,"bush",y=9.0,r=(1.0,1.4))
scatter(6,top,"groundcover",y=9.0,r=(1.2,2.0),count=(14,20))

# ---- 10b. firelight: torches in the temple chamber and at its door, lanterns at the shrine and the lookout
for x, z in [(-9.55, 45.5), (9.55, 45.5), (-9.55, 56.5), (9.55, 56.5), (-3.5, 39.3), (3.5, 39.3)]:
    dec("torch", position=[x, 3.2, z], radius=9.0, color="#FFA050", intensity=1.7)
dec("lantern", position=[6.4, 4.8, 57.3], radius=6.0, color="#FFC878", intensity=1.2)
dec("lantern", position=[41.6, 0.66, -37.6], radius=6.0, color="#FFC878", intensity=1.1)
dec("lantern", position=[55.4, 9.3, -31.4], radius=6.0, color="#FFC878", intensity=1.1)
dec("light", position=[0, 8.5, 51], radius=12.0, color="#FFB070", intensity=0.35)

# ---- 11. treasure glints, tucked away
glints=[[-6.2,0,-50.0],[-9.4,0,-15.8],[-6.2,2.86,14.0],[13.0,3.2,37.4],[34.8,0,-36.2],[44,0.66,-39.0],[56.5,9.0,-31.2],[49.5,0,-4.2]]

def emit(items):
    out=[]
    for d in items:
        out.append("    "+json.dumps(d,separators=(", ",": ")).replace('false','false')+",")
    return "\n".join(out)

# insert boxes before the end of the boxes list, decor before the end of decor
lines=text.split('\n')
dec_i=next(i for i,l in enumerate(lines) if l.startswith('  "decor": ['))
box_end=max(i for i in range(dec_i) if lines[i]=='  ],')
lines.insert(box_end,"    // ---- The hidden hollow (east, through the squeeze in the rocks): shrine, waterfall, cliff lookout\n"+emit(boxes))
dec_i=next(i for i,l in enumerate(lines) if l.startswith('  "decor": ['))
dec_end=next(i for i in range(dec_i,len(lines)) if lines[i]=='  ],')
lines.insert(dec_end,"    // ---- The hidden hollow: path in, shrine carvings, waterfall, vines, sunbeams, undergrowth\n"+emit(decor))
text='\n'.join(lines)
gl="  // Hidden treasure: behind the boulders at the start, by the waterfall, on top of the big boulder,\n  // behind a pillar on the terrace, past the squeeze, at the shrine, at the lookout, across the hollow's stream.\n  \"glints\": [\n"+"\n".join("    "+json.dumps(g)+"," for g in glints)+"\n  ],\n"
assert text.rstrip().endswith('}')
text=text.rstrip()[:-1].rstrip()+"\n"+gl+"}\n"
open(P,'w').write(text)
L2=load(P)
print(len(L2['boxes']),len(L2['decor']),len(L2['glints']),L2['ambience'],L2['lighting'])

# ---- 12. the plants become painted foliage (FoliageLayer): faster, swaying, parting round the player
text = open(P).read()
frng = random.Random(77)
foliage = {}
def plant(kind, x, y, z, size, yaw):
    foliage.setdefault(kind, []).append([f(x), f(y), f(z), f(size), float(round(yaw))])
kept = []
for line in text.split('\n'):
    m = re.match(r'\s*(\{"shape": "(bush|fern|grass)".*\}),\s*$', line)
    if not m:
        kept.append(line); continue
    d = json.loads(m.group(1)); x, y, z = d["position"]; r = d.get("radius", 0.5)
    if d["shape"] == "bush":
        plant("bush", x, y, z, r, frng.uniform(0, 360))
    elif d["shape"] == "fern":
        plant("fern" if frng.random() < 0.55 else "broadleaf", x, y, z, r, frng.uniform(0, 360))
    else:
        for i in range(max(1, d.get("count", 40) // 16)):
            a, rr = frng.uniform(0, math.tau), math.sqrt(frng.random()) * r
            plant("grass", x + math.cos(a) * rr, y, z + math.sin(a) * rr, frng.uniform(0.8, 1.5), frng.uniform(0, 360))
text = '\n'.join(kept)
block = ["  // Painted foliage (the editor's Foliage tool): per kind, plants as [x, y, z, size, yaw].", '  "foliage": {']
for kind, plants in foliage.items():
    block.append(f'    "{kind}": [')
    for i in range(0, len(plants), 4):
        block.append("      " + " ".join(json.dumps(p) + "," for p in plants[i:i + 4]))
    block.append("    ],")
block.append("  },")
text = text.rstrip()[:-1].rstrip() + "\n" + "\n".join(block) + "\n}\n"
open(P, 'w').write(text)
L3 = load(P)
print("foliage", {k: len(v) for k, v in L3["foliage"].items()}, "decor left", len(L3["decor"]))
