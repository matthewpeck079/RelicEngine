"""Three ruined towers round the Prologue's field station, ours (not in the Roblox game), built as dump-style parts by
Art/port_prologue_edits.py, so the converter bakes them and gives them collision like everything else.

Old concrete-and-stone towers decades into a desert war, each in a different state:
  Hollow (north-west, 16 m):  the shell stands, one floor left inside, a corner of the roof.
  Fallen (west, 22 m):        the west half has come down into a mound of blocks; the east half stands.
  Split  (north-east, 18.5 m): cracked right through; the west half sheared off lower, its floor dropped.
Walls are axis-aligned blocks (so collision is exactly what you see): 1 m columns with windows, a broken top, breaches.

The way up each is broken stones (port_prologue_edits.hold, the one "grab this" look): a column of stones up the
outside into a breach at the remaining floor (the rest, halfway), along the floor and out through a second breach onto a
broken floor lip, then a second column to the roof's remnant at the top (the view). The first stone of a column is 2.2 m
over what you stand on (a standing jump's grab), then at most 1.3 m apart (0.7 of the measured 1.86 m leap up); each
column ends flush with the floor or roof it climbs onto.
"""
import math, random, zlib
from port_prologue_edits import part, hold, rot_axis, mul

WALL = 0.6                       # wall thickness
ROOF = 0.35                      # roof slab thickness
STOREY = 4.0
PALETTE = ['b8a88a', 'ad9c7f', 'a49478', 'bfb092', 'b2a284', '9f8f73']
RUBBLE = ['9c8c70', 'a89878', '8f8068', 'b0a084']
SLAB = 'a89a80'
IDENT_ROT = [1, 0, 0, 0, 1, 0, 0, 0, 1]


def seed_of(*xs):
    return zlib.crc32('/'.join(map(str, xs)).encode()) & 0xffff


class Tower:
    def __init__(self, origin, name, cx, cz, hx, hz, ground, seed):
        self.o, self.name, self.cx, self.cz, self.hx, self.hz = origin, name, cx, cz, hx, hz
        self.ground = ground
        self.b = min(ground(cx + dx, cz + dz) for dx in (-hx, 0, hx) for dz in (-hz, 0, hz)) - 0.2
        self.rng = random.Random(seed)
        self.parts = []
        self.x0, self.x1, self.z0, self.z1 = cx - hx, cx + hx, cz - hz, cz + hz
        self.roof = None              # (x0, x1, z0, z1, top): the remnant the last column climbs onto
        self.openings = {}
        self.spans = []               # (face, u0, u1, y0, y1) of every solid piece of wall
        self.extra = []               # (face, u) of stone columns off the main route (kept clear of dressing)

    def box(self, kind, lo, hi, color=None, collide=True):
        if min(hi[i] - lo[i] for i in range(3)) <= 0.01: return
        c = [(lo[i] + hi[i]) / 2 for i in range(3)]
        s = [hi[i] - lo[i] for i in range(3)]
        self.parts.append(part(self.o, f'Prologue/Ruins/{self.name}/{kind}', c, s, color or self.rng.choice(PALETTE), collide=collide))

    def faces(self):
        """(name, the axis it runs along, u range, outward sign, the outer face's coordinate)."""
        t = WALL
        return [('S', 'x', (self.x0, self.x1), -1, self.z0), ('N', 'x', (self.x0, self.x1), 1, self.z1),
                ('W', 'z', (self.z0 + t, self.z1 - t), -1, self.x0), ('E', 'z', (self.z0 + t, self.z1 - t), 1, self.x1)]

    def face(self, name):
        return next(f for f in self.faces() if f[0] == name)

    def at(self, face, u, out, y):
        """A point on a face: u along it, `out` metres out from its outer surface, height y."""
        name, along, _, sgn, coord = face
        return [u, y, coord + sgn * out] if along == 'x' else [coord + sgn * out, y, u]

    def under_roof(self, face, u):
        if not self.roof: return False
        x, _, z = self.at(face, u, -WALL / 2, 0)
        x0, x1, z0, z1, _ = self.roof
        return x0 <= x <= x1 and z0 <= z <= z1

    def near_route(self, name, u, d=0.8):
        cols = [(self.info['face'], self.info['u1']), (self.info['face'], self.info['u2'])] + self.extra
        return any(f == name and abs(u - c) < d for f, c in cols)

    def tone(self, name, u):
        """The wall's value across its face: a slow swell between lighter and darker stone, so no wall is one flat brown."""
        ph = seed_of(self.name, name) % 628 / 100
        t = 0.5 + 0.32 * math.sin(u * 0.55 + ph) + 0.18 * math.sin(u * 1.9 + 2 * ph)
        return mix('c0b296', '8f7f66', min(1.0, max(0.0, t + self.rng.uniform(-0.12, 0.12))))

    def walls(self, top):
        """Every face as 0.5 m columns of stone, solid from below the sand to its top except where an opening is.
        Columns under the roof's remnant stop under its slab; the rest end at top(face name, u), made ragged a stone or
        two at a time (0.25 m steps), with the odd stone left hanging on. Window edges are ragged the same way; the
        route's breaches are exact (the body and the stones need them so)."""
        for f in self.faces():
            name, along, (u0, u1), sgn, coord = f
            n = max(1, round((u1 - u0) / 0.5)); w = (u1 - u0) / n
            for i in range(n):
                ua, ub = u0 + i * w, u0 + (i + 1) * w
                um = (ua + ub) / 2
                if self.under_roof(f, um):
                    ytop = self.roof[4] - ROOF
                else:
                    ytop = top(name, um) + self.rng.choice((-0.5, -0.25, -0.25, 0, 0, 0.25))
                    if self.near_route(name, um): ytop = max(ytop, self.info['floor'] + 0.5)
                    ytop = self.b + round((ytop - self.b) / 0.25) * 0.25
                cuts = []
                for (a, b, y0, y1, ragged) in self.openings.get(name, []):
                    if not a < um < b: continue
                    if ragged:
                        # Ground-floor sills stay up: lower than ~1 m you'd clamber in just by walking into the wall.
                        if y0 > self.b + 2.0: y0 -= self.rng.choice((0, 0, 0.25, 0.5))
                        y1 += self.rng.choice((0, 0.25, 0.25))
                    cuts.append((y0, y1))
                y = self.b - 0.6                      # down into the sand
                color = self.tone(name, um)
                for y0, y1 in sorted(cuts) + [(ytop, ytop)]:
                    if min(y0, ytop) > y + 0.05: self.span(f, ua, ub, y, min(y0, ytop), color)
                    y = max(y, y1)
                    if y >= ytop: break
                # A stone hanging on over the break, half over the next column's lower top.
                if not self.under_roof(f, um) and not self.near_route(name, um, 1.2) and self.rng.random() < 0.18:
                    s = self.rng.uniform(0.3, 0.45)
                    c = self.at(f, ub if self.rng.random() < 0.5 else ua, -WALL / 2, ytop + s * 0.3)
                    self.parts.append(part(self.o, f'Prologue/Ruins/{self.name}/Hanging', c, [s, s * 0.7, s * 1.2] if along == 'x' else [s * 1.2, s * 0.7, s],
                                           color, rot=rot_axis('y', self.rng.uniform(-12, 12)), collide=False))

    def span(self, f, ua, ub, ya, yb, color=None):
        self.spans.append((f, ua, ub, max(ya, self.b), yb))     # the solid wall, for the surface and cracks
        name, along, _, sgn, coord = f
        a, b = sorted((coord, coord - sgn * WALL))
        if along == 'x': self.box('Wall' + name, [ua, ya, a], [ub, yb, b], color)
        else: self.box('Wall' + name, [a, ya, ua], [b, yb, ub], color)

    def slab(self, kind, top, x0, x1, z0, z1, thick=0.3):
        self.box(kind, [x0, top - thick, z0], [x1, top, z1], SLAB)

    def open(self, name, u0, u1, y0, y1, ragged=True):
        self.openings.setdefault(name, []).append((u0, u1, y0, y1, ragged))

    # ------------------------------------------------------------ the way up
    def column(self, face_name, u, tops):
        f = self.face(face_name)
        normal = ('+' if f[3] > 0 else '-') + ('z' if f[1] == 'x' else 'x')
        for i, top in enumerate(tops):
            self.parts += hold(self.o, f'{self.name}/{face_name}{i + 1}', normal, f[4], u, top, seed=seed_of(self.name, face_name, i))

    def lip(self, face_name, u, top, depth=1.5, width=2.0):
        """A broken floor slab sticking out of a breach (somewhere to stand outside the wall), rebar out of its end."""
        f = self.face(face_name)
        _, along, _, sgn, coord = f
        a, b = sorted((coord, coord + sgn * depth))
        if along == 'x': self.box('Lip', [u - width / 2, top - 0.3, a], [u + width / 2, top, b], SLAB)
        else: self.box('Lip', [a, top - 0.3, u - width / 2], [b, top, u + width / 2], SLAB)
        for k in range(3):
            c = self.at(f, u - width / 2 + 0.3 + k * (width - 0.6) / 2, depth + 0.1, top - 0.15)
            rot = rot_axis('y', 90) if along == 'x' else IDENT_ROT        # a Roblox cylinder runs along its own x
            self.parts.append(part(self.o, f'Prologue/Ruins/{self.name}/Rebar', c, [0.3, 0.025, 0.025], '6a3c24',
                                   rot=rot, shape='Cylinder', collide=False))

    def route(self, face, u1, u2, floor_top):
        """Stones at u1 into a breach at the floor; a breach at u2 onto a lip; stones from the lip to the roof."""
        # The first stone 2.2 m over the sand at the wall's foot (the highest of it there: the hanging body clears it).
        f = self.face(face)
        sand = max(self.ground(p[0], p[2]) for p in (self.at(f, u1 + du, out, 0) for du in (-0.4, 0, 0.4) for out in (0.3, 0.9, 1.5)))
        self.column(face, u1, spaced(sand + 2.2, floor_top))
        # Breaches 2 m tall (the body is 1.8): the lintel over the second one holds its column's first stone.
        self.open(face, u1 - 0.75, u1 + 0.75, floor_top, floor_top + 2.0, ragged=False)
        self.open(face, u2 - 0.75, u2 + 0.75, floor_top, floor_top + 2.0, ragged=False)
        self.lip(face, u2, floor_top)
        self.column(face, u2, spaced(floor_top + 2.2, self.roof[4]))
        self.info = dict(face=face, u1=u1, u2=u2, floor=floor_top, top=self.roof[4],
                         foot=self.at(self.face(face), u1, 0.9, sand), lip=self.at(self.face(face), u2, 0.9, floor_top))

    def corner(self):
        """A second way up round the south-east corner (the round-the-corner leap): beside the upper column's first
        stone, a stone on the south face 0.4 m short of the corner; round it, level, a stone on the east face 0.4 m past
        it, and that face's column on to the roof. No south stone lies past the corner stone, so jump + toward the
        corner goes round; the east stones stick out past the corner's edge, so from the south you see the way on."""
        top = self.info['floor'] + 2.2                      # level with the upper column's first stone
        s, e = self.face('S'), self.face('E')
        us, ue = self.x1 - 0.5 - 0.31, self.z0 + 0.5 + 0.31  # stone centres: near ends 0.5 m from the corner
        self.parts += hold(self.o, f'{self.name}/SCorner', '-z', s[4], us, top, seed=seed_of(self.name, 'SCorner'))
        self.column('E', ue, spaced(top, self.roof[4]))
        self.extra += [('S', us), ('E', ue)]
        self.info['corner'] = dict(stone=[us, top, s[4]], target=[e[4], top, ue])

    def windows(self, storeys, top_y):
        """Window holes every other column, one a storey, away from the stone columns and breaches."""
        busy = {(self.info['face'], self.info['u1']), (self.info['face'], self.info['u2'])} | set(self.extra)
        for name, along, (u0, u1), sgn, coord in self.faces():
            n = max(1, round(u1 - u0)); w = (u1 - u0) / n
            for i in range(1, n - 1, 2):
                um = u0 + (i + 0.5) * w
                if any(f == name and abs(um - s) < 1.3 for f, s in busy): continue
                for k in range(storeys):
                    y0 = self.b + k * STOREY + 1.1
                    if y0 + 1.5 < top_y: self.open(name, um - w / 2 + 0.1, um + w / 2 - 0.1, y0, y0 + 1.5)

    # ------------------------------------------------------------ dressing
    def rubble(self, n, spread, on_sand=True):
        for _ in range(n):
            ang = self.rng.uniform(0, math.tau); r = self.rng.uniform(0.3, spread + 0.3)
            x = self.cx + math.cos(ang) * (self.hx + r); z = self.cz + math.sin(ang) * (self.hz + r)
            s = self.rng.uniform(0.25, 0.7)
            y = (self.ground(x, z) if on_sand else self.b) + s * 0.2
            rot = mul(rot_axis('y', self.rng.uniform(0, 360)), rot_axis('x', self.rng.uniform(-30, 30)))
            self.parts.append(part(self.o, f'Prologue/Ruins/{self.name}/Rubble', [x, y, z], [s, s * 0.6, s * 0.8],
                                   self.rng.choice(RUBBLE), rot=rot, collide=False))

    def solid(self, f, u, y):
        return any(s[0][0] == f[0] and s[1] <= u <= s[2] and s[3] <= y <= s[4] for s in self.spans)

    def cracks(self, n, y0, y1):
        """Dark zig-zag cracks a few mm off the faces: only on wall that's there, and not on the stone columns."""
        for f in self.faces():
            name, along, (u0, u1), sgn, coord = f
            for _ in range(n):
                u = self.rng.uniform(u0 + 0.4, u1 - 0.4); y = self.rng.uniform(y0, y1)
                if self.near_route(name, u, 0.9): continue
                for k in range(self.rng.randint(3, 6)):
                    du = self.rng.uniform(-0.25, 0.25); dy = self.rng.uniform(0.3, 0.6)
                    if not (self.solid(f, u, y) and self.solid(f, u + du, y + dy)): break
                    c = self.at(f, u + du / 2, 0.004, y + dy / 2)
                    s = [abs(du) + 0.03, dy, 0.006] if along == 'x' else [0.006, dy, abs(du) + 0.03]
                    self.parts.append(part(self.o, f'Prologue/Ruins/{self.name}/Crack', c, s, '5e5446', collide=False))
                    u += du; y += dy

    # ------------------------------------------------------------ the walls' surface
    def decal(self, kind, f, u0, u1, y0, y1, out, color, inside=False):
        """A flat patch on a face, `out` metres off it (inside=True: on the wall's inner face)."""
        if u1 - u0 < 0.02 or y1 - y0 < 0.02: return
        name, along, _, sgn, coord = f
        o = -WALL - out if inside else out
        c = self.at(f, (u0 + u1) / 2, o, (y0 + y1) / 2)
        s = [u1 - u0, y1 - y0, 0.004] if along == 'x' else [0.004, y1 - y0, u1 - u0]
        self.parts.append(part(self.o, f'Prologue/Ruins/{self.name}/{kind}', c, s, color, collide=False))

    def clipped(self, kind, f, u0, u1, y0, y1, out, color):
        """A patch on a face, kept to the wall that's there (cut to each solid piece it crosses)."""
        for g, ua, ub, ya, yb in self.spans:
            if g[0] != f[0] or self.near_route(f[0], (ua + ub) / 2, 0.9): continue
            self.decal(kind, f, max(u0, ua), min(u1, ub), max(y0, ya), min(y1, yb), out, color)

    def surface(self):
        """Stone courses (0.35 m) with staggered joints, stones proud and sunk, render left in patches, a darker band
        at the foot, stains run down from under openings, the inner faces in shadow. Not round the route's stones (their
        broken render is there), and in colours that are never a hold's pale cap or yellow edge."""
        rng = self.rng
        for f, ua, ub, ya, yb in self.spans:
            name = f[0]
            if self.near_route(name, (ua + ub) / 2, 0.9): continue
            base = self.tone(name, (ua + ub) / 2)
            row = math.floor((ya - self.b) / 0.35) + 1
            while self.b + row * 0.35 < yb - 0.05:
                y = self.b + row * 0.35
                self.decal('Course', f, ua, ub, y - 0.015, y + 0.015, 0.003, '7c6d56')
                off = 0.3 if row % 2 else 0.0               # joints stagger course to course, a stone (0.6 m) apart
                j = math.ceil((ua - off) / 0.6) * 0.6 + off
                while j < ub:
                    self.decal('Joint', f, j - 0.012, j + 0.012, y, min(y + 0.35, yb), 0.003, '7c6d56')
                    j += 0.6
                r = rng.random()
                if r < 0.07 and y + 0.35 < yb:              # a stone standing proud
                    self.decal('Proud', f, ua + 0.03, ub - 0.03, y + 0.02, y + 0.33, 0.02, mix(base, 'cfc0a2', 0.25))
                elif r < 0.12 and y + 0.35 < yb:            # a stone gone soft and dark
                    self.decal('Sunk', f, ua + 0.03, ub - 0.03, y + 0.02, y + 0.33, 0.005, mix(base, '5e5242', 0.5))
                row += 1
            # Its inner face: in shadow.
            if yb > self.b + 0.5:
                self.decal('Shade', f, ua, ub, max(ya, self.b + 0.3), yb - 0.02, 0.004, '5a5042', inside=True)
        for f in self.faces():
            name, along, (u0, u1), sgn, coord = f
            # The darker band at the foot, where sand and damp rubbed it.
            self.clipped('Foot', f, u0, u1, self.b - 0.1, self.b + 1.1 + rng.uniform(0, 0.4), 0.006, '75684f')
            # Render still on in patches, its edges broken in steps.
            for _ in range(3):
                pu = rng.uniform(u0, u1 - 1.0); py = rng.uniform(self.b + 1.5, self.b + 10.0)
                w, h = rng.uniform(1.0, 2.6), rng.uniform(0.8, 2.2)
                for k in range(3):
                    du, dy = rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3)
                    self.clipped('Render', f, pu + du, pu + w * rng.uniform(0.6, 1.0) + du, py + dy, py + h * rng.uniform(0.6, 1.0) + dy,
                                 0.007 + 0.001 * k, 'b4a78f')
            # Stains run down from under each opening.
            for (a, b, y0, y1, ragged) in self.openings.get(name, []):
                if not ragged or y0 > self.b + 40: continue
                w = (b - a) * 0.7; m = (a + b) / 2
                for k in range(3):
                    seg = rng.uniform(0.5, 0.9)
                    self.clipped('Stain', f, m - w * (1 - 0.25 * k) / 2, m + w * (1 - 0.25 * k) / 2, y0 - seg * (k + 1), y0 - seg * k,
                                 0.008, ['665a48', '6e624f', '786b57'][k])

    # ------------------------------------------------------------ insides and the off-grid pieces
    def interior(self, storeys):
        """What shows through a breach: floor stubs on the inner faces, a beam come down, a stair fragment."""
        rng = self.rng
        for f in self.faces():
            name, along, (u0, u1), sgn, coord = f
            if name == self.info['face']: continue
            inner = coord - sgn * WALL
            for k in range(1, storeys):
                y = self.b + k * STOREY
                if not self.solid(f, (u0 + u1) / 2, y + 0.3): continue
                w = rng.uniform(1.2, 2.4); um = rng.uniform(u0 + w / 2, u1 - w / 2); d = rng.uniform(0.6, 1.3)
                a, b = sorted((inner, inner - sgn * d))
                lo, hi = ([um - w / 2, y - 0.3, a], [um + w / 2, y, b]) if along == 'x' else ([a, y - 0.3, um - w / 2], [b, y, um + w / 2])
                self.box('FloorStub', lo, hi, SLAB)
        # A beam come down from a stub to the ground, and a fragment of stair against the back wall.
        f = self.face('N')
        bx = self.cx + rng.uniform(-1.0, 1.0)
        self.parts.append(part(self.o, f'Prologue/Ruins/{self.name}/Beam', [bx, self.b + 1.8, self.cz + 0.8], [0.25, 0.3, 4.4], 'a08f72',
                               rot=mul(rot_axis('y', rng.uniform(-25, 25)), rot_axis('x', -42)), collide=False))
        for s in range(5):
            x = self.x0 + WALL + 0.4 + s * 0.32
            self.box('Stair', [x, self.b - 0.2, self.z1 - WALL - 1.0], [x + 0.32, self.b + 0.28 * (s + 1), self.z1 - WALL], SLAB)

    def offgrid(self, windward='W'):
        """Something off the grid in every outline: a wall panel leaning on the base, a slab tipped against it, a beam
        across the rubble, sand drifted up the windward side. None of them is a hold (nothing slanted is climbable); panels, slabs and drifts are solid (the converter gives\n        turned parts stepped box collision), beams walk-through."""
        rng = self.rng
        sides = [f for f in self.faces() if f[0] != self.info['face']]
        for kind, f, size, tilt, out in (('LeaningPanel', sides[0], (2.4, 3.2, 0.4), 14, 0.9),
                                         ('TippedSlab', sides[-1], (2.2, 1.8, 0.3), 58, 1.2)):
            name, along, (u0, u1), sgn, coord = f
            um = rng.uniform(u0 + 1.4, u1 - 1.4)
            # Turn about the wall's own direction so the top leans in toward it.
            R = rot_axis('x', tilt * -sgn) if along == 'x' else rot_axis('z', tilt * sgn)
            s = [size[0], size[1], size[2]] if along == 'x' else [size[2], size[1], size[0]]
            c = self.at(f, um, out, self.ground(*self.at(f, um, out, 0)[::2]) + size[1] * 0.42)
            self.parts.append(part(self.o, f'Prologue/Ruins/{self.name}/{kind}', c, s, self.tone(name, um), rot=R))
        f = sides[1]
        um = (f[2][0] + f[2][1]) / 2
        c = self.at(f, um, 2.0, self.ground(*self.at(f, um, 2.0, 0)[::2]) + 0.9)
        self.parts.append(part(self.o, f'Prologue/Ruins/{self.name}/Beam', c, [0.28, 0.3, 4.2], 'a08f72',
                               rot=mul(rot_axis('y', rng.uniform(20, 70)), rot_axis('x', 24)), collide=False))
        # Sand drifted up the windward face.
        f = self.face(windward)
        if f[0] != self.info['face']:
            name, along, (u0, u1), sgn, coord = f
            for k in range(3):
                L = rng.uniform(2.0, 3.4); um = u0 + (u1 - u0) * (k + 0.5) / 3
                R = rot_axis('z', 24 * -sgn) if along == 'z' else rot_axis('x', 24 * sgn)
                s = [2.6, 0.7, L] if along == 'z' else [L, 0.7, 2.6]
                c = self.at(f, um, 0.9, self.ground(*self.at(f, um, 0.9, 0)[::2]) + 0.25)
                self.parts.append(part(self.o, f'Prologue/Ruins/{self.name}/Drift', c, s, 'c8b48c', rot=R))

    def dress(self, storeys):
        self.cracks(4, self.b + 1, self.b + 12)
        self.surface()
        self.interior(storeys)
        self.offgrid()


def mix(a, b, t):
    """Two colours ('rrggbb') blended: t 0 is a, 1 is b."""
    ca = [int(a[i:i + 2], 16) for i in (0, 2, 4)]; cb = [int(b[i:i + 2], 16) for i in (0, 2, 4)]
    return '%02x%02x%02x' % tuple(round(ca[i] + (cb[i] - ca[i]) * t) for i in range(3))


def crown(lo, hi, u, ph):
    """A broken wall top between lo and hi along u: slow swells and dips, no two columns the same."""
    t = 0.5 + 0.3 * math.sin(u * 0.8 + ph) + 0.2 * math.sin(u * 2.1 + 1.7 * ph)
    return lo + (hi - lo) * min(1.0, max(0.0, t))


def spaced(y0, y1, step=1.15):   # 1.15: inside the comfortable 0.8-1.4 m, clear of a 1.2-1.3 m reach dead zone
    """Stone tops from y0 to y1 (both included), evenly, at most `step` apart."""
    n = max(1, math.ceil((y1 - y0) / step - 1e-6))
    return [round(y0 + (y1 - y0) * k / n, 3) for k in range(n + 1)]


# ---------------------------------------------------------------- the three towers
def hollow(origin, ground):
    t = Tower(origin, 'Hollow', -24.0, 28.0, 3.5, 3.5, ground, seed=11)
    floor_top = t.b + 8.0
    t.roof = (t.cx + 0.5, t.x1, t.z0, t.cz + 0.5, t.b + 16.0)      # the roof's south-east corner
    t.route('S', t.cx - 1.5, t.cx + 2.0, floor_top)
    t.corner()
    t.windows(4, t.roof[4])
    t.open('N', t.cx - 1.2, t.cx + 0.8, t.b + 5.0, t.b + 11.5)      # a shell hole through the back
    def top(name, u):   # more gone than standing: only the south-east corner reaches the roof (the walls under it)
        if name == 'S': return t.b + crown(8.4, 10.5, u, 0.3)     # just over the floor the first stones climb to
        if name == 'E': return t.b + crown(8.0, 12.0, u, 1.1)
        if name == 'W': return t.b + crown(4.5, 9.5, u, 2.0)
        return t.b + crown(2.5, 7.0, u, 2.9)                        # the north wall: mostly down
    t.walls(top)
    t.slab('Floor', floor_top, t.x0 + WALL, t.x1 - WALL, t.z0 + WALL, t.cz + 0.8)   # the one floor left, broken off
    t.slab('Roof', t.roof[4], *t.roof[:4], thick=ROOF)
    t.dress(4)
    t.rubble(26, 3.0)
    return t


def fallen(origin, ground):
    t = Tower(origin, 'Fallen', -31.0, -2.0, 4.0, 3.5, ground, seed=23)
    floor_top = t.b + 11.0
    t.roof = (t.x1 - 2.8, t.x1, t.cz - 0.5, t.z1, t.b + 22.0)
    t.route('E', t.cz - 1.8, t.cz + 1.6, floor_top)                # the east face, toward the station (u runs along z)
    t.windows(5, t.roof[4])
    rng = t.rng
    def top(name, u):   # the west half is down: tops fall from 21-22 m at the east to ~3 m at the west
        x = u if name in ('S', 'N') else (t.x1 if name == 'E' else t.x0)
        k = (x - t.x0) / (t.x1 - t.x0)
        h = 3.0 + (22.0 - 3.0) * min(1.0, max(0.0, (k - 0.25) / 0.6)) ** 1.4
        if name == 'E': h = crown(12.0, 17.0, u, 0.7)     # the standing face, broken off well below the roof's corner
        if name == 'N': h -= 6.0                          # the back fell too
        return t.b + max(2.5, h - crown(0.2, 1.6, u, 1.9))
    t.walls(top)
    t.slab('Floor', floor_top, t.cx - 0.6, t.x1 - WALL, t.z0 + WALL, t.z1 - WALL)     # the east half's floor
    t.slab('Roof', t.roof[4], *t.roof[:4], thick=ROOF)
    # The fallen half: slabs and stones of every size lying at angles against the west, half buried in the sand.
    for i in range(12):
        x = t.x0 - rng.uniform(0.5, 7.0); z = rng.uniform(t.z0 - 1.0, t.z1 + 1.0)
        w, d, th = rng.uniform(1.4, 3.2), rng.uniform(1.0, 2.4), rng.uniform(0.3, 0.6)
        tilt = rng.uniform(8, 40) * (1 if x > t.x0 - 3 else 0.5)          # steeper where they came down against the wall
        R = mul(rot_axis('y', rng.uniform(0, 180)), rot_axis('z', tilt))
        y = t.ground(x, z) + th * 0.2 + math.sin(math.radians(tilt)) * w * 0.25
        t.parts.append(part(origin, 'Prologue/Ruins/Fallen/MoundSlab', [x, y, z], [w, th, d], rng.choice(RUBBLE + PALETTE), rot=R))
    for i in range(30):
        x = t.x0 - rng.uniform(0.3, 8.0); z = rng.uniform(t.z0 - 1.5, t.z1 + 1.5)
        s = rng.uniform(0.25, 0.9)
        t.parts.append(part(origin, 'Prologue/Ruins/Fallen/MoundStone', [x, t.ground(x, z) + s * 0.15, z], [s, s * 0.7, s * 0.9],
                            rng.choice(RUBBLE), rot=mul(rot_axis('y', rng.uniform(0, 180)), rot_axis('x', rng.uniform(-35, 35))), collide=s > 0.6))
    t.dress(5)
    t.rubble(40, 5.0)
    return t


def split(origin, ground):
    t = Tower(origin, 'Split', 27.0, 25.0, 3.5, 3.5, ground, seed=37)
    floor_top = t.b + 9.5
    crack = (t.cx - 1.5, t.cx - 0.5)                          # one 1 m column gone, through the whole tower down to 3 m
    t.roof = (t.cx + 0.3, t.x1, t.z0, t.cz + 0.6, t.b + 18.5)
    t.route('S', t.cx + 0.6, t.cx + 2.5, floor_top)
    t.windows(4, t.roof[4])
    for name in ('S', 'N'): t.open(name, crack[0], crack[1], t.b + 3.0, t.b + 30)
    def top(name, u):
        if name in ('S', 'N') and u < crack[0] or name == 'W': return t.b + crown(5.0, 9.0, u, 0.5)   # the west half, mostly down
        if name == 'N': return t.b + crown(8.0, 13.0, u, 1.4)
        return t.b + crown(10.0, 14.0, u, 2.2)            # the east half, broken off below the roof's corner
    t.walls(top)
    t.slab('Floor', floor_top, crack[1], t.x1 - WALL, t.z0 + WALL, t.z1 - WALL)
    t.slab('Floor', t.b + 4.6, t.x0 + WALL, crack[0], t.z0 + WALL, t.z1 - WALL - 1.5)   # the other half's, dropped
    t.slab('Roof', t.roof[4], *t.roof[:4], thick=ROOF)
    t.dress(4)
    t.rubble(30, 3.5)
    return t


TOWERS = (hollow, fallen, split)


def build(origin, ground):
    parts, info = [], {}
    for make in TOWERS:
        t = make(origin, ground)
        parts += t.parts
        info[t.name] = t.info
    return parts, info
