#!/usr/bin/env python3
"""Fetch CC0 photo-scanned textures and models (Poly Haven and ambientCG copies
kept on GitHub by zuujis-cc0; the original sites are blocked from this machine).

  python3 /home/claude/cc0/cc0.py find <regex>            list matching assets
  python3 /home/claude/cc0/cc0.py files <asset>           list an asset's files
  python3 /home/claude/cc0/cc0.py get <asset> [res]       download (res 1k|2k|4k, default 2k
                                                          for textures; models get all files
                                                          of that res plus the gltf+bin)
  python3 /home/claude/cc0/cc0.py ref <asset>             save the source's preview picture

Every download is checked against the SHA-256 in the mirror's MANIFEST.tsv.
Files land in /home/claude/cc0/assets/<asset>/ (shared cache: helpers reuse it).
"""
import hashlib, os, re, subprocess, sys

ROOT = '/home/claude/cc0'
MAN = os.path.join(ROOT, 'manifests')
OUT = os.path.join(ROOT, 'assets')
RAW = 'https://raw.githubusercontent.com/zuujis-cc0/{repo}/HEAD/{path}'


def rows():
    for f in sorted(os.listdir(MAN)):
        if not f.endswith('.tsv'):
            continue
        repo = f[:-4]
        with open(os.path.join(MAN, f), encoding='utf-8') as fh:
            next(fh, None)
            for line in fh:
                p = line.rstrip('\n').split('\t')
                if len(p) >= 3:
                    yield repo, p[0], int(p[1] or 0), p[2]


def asset_rows(asset):
    out = [r for r in rows() if r[1].split('/')[0] == asset]
    if not out:
        sys.exit(f'no asset named {asset}; try: cc0.py find {asset}')
    return out


def fetch(repo, path, size, sha, dest):
    if os.path.exists(dest) and os.path.getsize(dest) == size:
        if hashlib.sha256(open(dest, 'rb').read()).hexdigest() == sha:
            return dest
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    tmp = dest + '.part'
    url = RAW.format(repo=repo, path=path)
    subprocess.run(['curl', '-s', '-f', '-L', '-m', '600', '--retry', '3', '-o', tmp, url], check=True)
    got = hashlib.sha256(open(tmp, 'rb').read()).hexdigest()
    if got != sha:
        os.remove(tmp)
        raise SystemExit(f'checksum mismatch for {path}')
    os.replace(tmp, dest)
    return dest


def main():
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    cmd, arg = sys.argv[1], sys.argv[2]
    if cmd == 'find':
        rx = re.compile(arg, re.I)
        seen = set()
        for repo, path, *_ in rows():
            a = path.split('/')[0]
            if (repo, a) not in seen and rx.search(a):
                seen.add((repo, a))
                print(repo, a)
    elif cmd == 'files':
        for repo, path, size, _ in asset_rows(arg):
            print(f'{size:>10}  {path}')
    elif cmd == 'get':
        res = sys.argv[3] if len(sys.argv) > 3 else '2k'
        rs = asset_rows(arg)
        pick = [r for r in rs if f'/{res}/' in r[1] or f'_{res}.' in r[1].lower()
                or f'/{res.upper()}-' in r[1] or r[1].endswith('.bin')]
        if not pick:
            res_avail = sorted({p.split('/')[1] for _, p, *_ in rs if '/' in p})
            sys.exit(f'no {res} files; folders: {res_avail}')
        for repo, path, size, sha in pick:
            if path.lower().endswith(('.blend', '.mtlx', '.tres', '.usdc', '.fbx', '.exr')):
                continue
            print(fetch(repo, path, size, sha, os.path.join(OUT, path)))
    elif cmd == 'ref':
        rs = asset_rows(arg)
        repo = rs[0][0]
        dest = os.path.join(OUT, arg, 'preview.webp')
        url = RAW.format(repo=repo, path=f'previews/{arg}.webp')
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        subprocess.run(['curl', '-s', '-f', '-L', '-m', '120', '-o', dest, url], check=True)
        png = dest[:-5] + '.png'
        from PIL import Image
        Image.open(dest).convert('RGB').save(png)
        print(png)
    else:
        sys.exit(__doc__)


import signal; signal.signal(signal.SIGPIPE, signal.SIG_DFL)

if __name__ == "__main__":
    main()
