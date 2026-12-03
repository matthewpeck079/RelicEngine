# Convert the KeyframeSequence .rbxmx files written by export_roblox.py into Roblox's binary .rbxm format (Open Cloud
# only accepts binary for animations). Handles exactly the property types those files use: string, bool, token, float,
# CoordinateFrame. Format: the Roblox binary model format (INST / PROP / PRNT / END chunks, uncompressed).
# Run: python rbxmx2rbxm.py <in.rbxmx> [<more.rbxmx> ...]   ->   writes <in>.rbxm next to each
import struct, sys, xml.etree.ElementTree as ET

def u32(n): return struct.pack("<I", n)
def rstr(s): b = s.encode("utf-8"); return u32(len(b)) + b
def interleave(words):           # n big-endian 4-byte words -> byte-planes
    raw = b"".join(words)
    n = len(words)
    return bytes(raw[i * 4 + k] for k in range(4) for i in range(n))
def zig(n): return ((n << 1) ^ (n >> 31)) & 0xFFFFFFFF
def ints(vals): return interleave([struct.pack(">I", zig(v)) for v in vals])
def refs(vals):
    out, prev = [], 0
    for v in vals: out.append(v - prev); prev = v
    return ints(out)
def rfloat(f):
    b = struct.unpack(">I", struct.pack(">f", f))[0]
    return struct.pack(">I", ((b << 1) | (b >> 31)) & 0xFFFFFFFF)
def floats(vals): return interleave([rfloat(v) for v in vals])
def tokens(vals): return interleave([struct.pack(">I", v) for v in vals])
def chunk(name, data): return name + u32(0) + u32(len(data)) + u32(0) + data

TYPES = {"string": 0x01, "bool": 0x02, "float": 0x04, "CoordinateFrame": 0x10, "token": 0x12}
CF_TAGS = ["X", "Y", "Z", "R00", "R01", "R02", "R10", "R11", "R12", "R20", "R21", "R22"]

def convert(path):
    root = ET.parse(path).getroot()
    insts = []                    # (class, props {name: (type, value)}, parent index)
    def walk(item, parent):
        idx = len(insts)
        props = {}
        for p in item.find("Properties"):
            t, n = p.tag, p.get("name")
            if t == "CoordinateFrame": props[n] = (t, [float(p.find(k).text) for k in CF_TAGS])
            elif t == "bool": props[n] = (t, p.text == "true")
            elif t == "float": props[n] = (t, float(p.text))
            elif t == "token": props[n] = (t, int(p.text))
            else: props[n] = ("string", p.text or "")
        insts.append((item.get("class"), props, parent))
        for c in item.findall("Item"): walk(c, idx)
    for it in root.findall("Item"): walk(it, -1)
    classes = []
    for c, _, _ in insts:
        if c not in classes: classes.append(c)
    by_class = {c: [i for i, x in enumerate(insts) if x[0] == c] for c in classes}
    body = b""
    for cid, c in enumerate(classes):
        ids = by_class[c]
        body += chunk(b"INST", u32(cid) + rstr(c) + b"\x00" + u32(len(ids)) + refs(ids))
    for cid, c in enumerate(classes):
        ids = by_class[c]
        names = []
        for i in ids:
            for n in insts[i][1]:
                if n not in names: names.append(n)
        for n in names:
            t = insts[ids[0]][1][n][0]
            vals = [insts[i][1][n][1] for i in ids]
            if t == "string": data = b"".join(rstr(v) for v in vals)
            elif t == "bool": data = bytes(1 if v else 0 for v in vals)
            elif t == "float": data = floats(vals)
            elif t == "token": data = tokens(vals)
            elif t == "CoordinateFrame":
                data = b""
                for v in vals:   # full rotation (id 0) then 9 little-endian floats, row-major
                    data += b"\x00" + struct.pack("<9f", *v[3:])
                data += floats([v[0] for v in vals]) + floats([v[1] for v in vals]) + floats([v[2] for v in vals])
            body += chunk(b"PROP", u32(cid) + rstr(n) + bytes([TYPES[t]]) + data)
    kids = list(range(len(insts)))
    body += chunk(b"PRNT", b"\x00" + u32(len(insts)) + refs(kids) + refs([insts[i][2] for i in kids]))
    body += b"END\x00" + u32(0) + u32(9) + u32(0) + b"</roblox>"
    head = b"<roblox!\x89\xff\x0d\x0a\x1a\x0a" + struct.pack("<H", 0) + struct.pack("<i", len(classes)) + struct.pack("<i", len(insts)) + b"\x00" * 8
    out = path[:-len(".rbxmx")] + ".rbxm"
    with open(out, "wb") as fh: fh.write(head + body)
    print("[rbxm]", out, len(insts), "instances", len(head + body) // 1024, "KB")

for p in sys.argv[1:]: convert(p)
