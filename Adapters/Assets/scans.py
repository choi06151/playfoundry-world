"""Scanned materials and models of a theme -> local files. Python 3.10+, no packages.

python Adapters/Assets/scans.py <theme or layout .json> [folder, default Workspace/Scans]
python Adapters/Assets/scans.py --catalogue          every name that a theme can use

Sources: Poly Haven (https://polyhaven.com) and, for names that start with "ambientcg:", ambientCG (https://ambientcg.com). The assets are CC0. The API of
Poly Haven asks that users are told where the assets come from: CREDITS.md in the folder does that, keep it with the game. Files of Poly Haven are checked
against the published MD5; ambientCG publishes none, so there the archive's own checksums are used. What is there and correct is not fetched again.
"""
import hashlib
import io
import json
import sys
import urllib.request
import zipfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path, PurePosixPath
from urllib.parse import urlparse

import scene_check

API, HOST, AGENT = "https://api.polyhaven.com", "dl.polyhaven.org", {"User-Agent": "PlayFoundry-WorldStudio/1.0"}
MAPS = {"diff": "Diffuse", "nor": "nor_dx", "arm": "arm", "disp": "Displacement"}          # arm: occlusion, roughness, metal


def get(url: str) -> bytes:
    with urllib.request.urlopen(urllib.request.Request(url, headers=AGENT), timeout=120) as r:
        return r.read()


def fetch(row: dict, target: Path) -> int:
    if target.exists() and hashlib.md5(target.read_bytes()).hexdigest() == row["md5"]:
        return 0
    if urlparse(row["url"]).scheme != "https" or urlparse(row["url"]).hostname != HOST:
        raise SystemExit(f"unexpected address: {row['url']}")
    data = get(row["url"])
    if hashlib.md5(data).hexdigest() != row["md5"]:
        raise SystemExit(f"{target.name}: the checksum is wrong")
    target.parent.mkdir(parents=True, exist_ok=True)
    tmp = target.with_name(target.name + ".part")
    tmp.write_bytes(data)
    tmp.replace(target)
    return len(data)


def inside(folder: Path, name: str) -> Path:
    p = PurePosixPath(name)
    if p.is_absolute() or ".." in p.parts or "\\" in name or ":" in name:
        raise SystemExit(f"unexpected file name: {name}")
    return folder / p


def atlas(name: str, root: Path, want: str) -> dict:
    """Leaves of ambientCG: colour, opacity, normal and roughness of many leaves on one sheet."""
    key, maps = name.split(":")[1], {"color": "Color", "opacity": "Opacity", "nor": "NormalDX", "rough": "Roughness"}
    if not key.isalnum():
        raise SystemExit(f"unexpected asset name: {name}")
    out = {k: f"{key}/{key}_{k}.jpg" for k in maps}
    if not all((root / f).exists() for f in out.values()):
        z = zipfile.ZipFile(io.BytesIO(get(f"https://ambientcg.com/get?file={key}_{want.upper()}-JPG.zip")))
        for k, end in maps.items():                                # only the known maps are taken out, under names of our own
            data = z.read(next(n for n in z.namelist() if n.endswith(f"_{end}.jpg")))
            (root / key).mkdir(parents=True, exist_ok=True)
            (root / out[k]).write_bytes(data)
    return {"type": "atlas", "maps": out, "name": key, "authors": ["ambientCG"], "license": "CC0-1.0", "source": f"https://ambientcg.com/a/{key}"}


def pick(sizes: dict, want: str) -> str:
    return want if want in sizes else max((s for s in sizes if int(s[:-1]) <= int(want[:-1])), key=lambda s: int(s[:-1]))


ATLASES = {"ambientcg:LeafSet029": "ivy leaves, cells [3, 3]", "ambientcg:LeafSet028": "maple leaves in autumn colours, cells [4, 4]"}


def catalogue() -> dict:
    """Every name that a theme can use, so nobody has to guess: textures with their size in metres, models with their triangles."""
    tex, mod = (json.loads(get(f"{API}/assets?type={k}")) for k in ("textures", "models"))
    kind = lambda d: ",".join(d.get("categories", [])[:3])
    return {"textures": {n: f"{kind(d)} {d['dimensions'][0] / 1000:g}m" if d.get("dimensions") else kind(d) for n, d in sorted(tex.items())}, "models": {n: f"{kind(d)} {d.get('polycount') or '?'}" for n, d in sorted(mod.items())}, "atlases": ATLASES}


def main() -> None:
    if sys.argv[1] == "--catalogue":
        print(json.dumps(catalogue(), ensure_ascii=False))
        return
    theme = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8"))
    if theme.get("format") == "worldstudio.layout":
        try:
            _, theme = scene_check.load(Path(sys.argv[1]))
        except ValueError as e:
            raise SystemExit(f"MISFIT {e}") from None
    root = Path(sys.argv[2] if len(sys.argv) > 2 else "Workspace/Scans").resolve()
    want = theme.get("resolution", "4k")
    textures = sorted({m for m in theme.get("materials", {}).values() if ":" not in m})
    leaves = sorted({m for m in theme.get("materials", {}).values() if m.startswith("ambientcg:")})
    models = sorted({m for group in theme.get("models", {}).values() for m in group})
    with ThreadPoolExecutor(6) as pool:
        info = dict(zip(textures + models, pool.map(lambda n: json.loads(get(f"{API}/info/{n}")), textures + models)))
        files = dict(zip(textures + models, pool.map(lambda n: json.loads(get(f"{API}/files/{n}")), textures + models)))
        jobs, index = [], {}
        for n in textures:
            f = files[n]
            maps = {}
            for k, src in MAPS.items():
                kind = "png" if k == "disp" else "jpg"                     # relief needs the 16 bits of a png
                row = f[src][pick(f[src], want)][kind]
                maps[k] = f"{n}/{n}_{k}.{kind}"
                jobs.append((row, root / maps[k]))
            index[n] = {"type": "material", "maps": maps, "metres": [d / 1000 for d in info[n]["dimensions"][:2]]}
        for n in models:
            row = files[n]["gltf"][pick(files[n]["gltf"], want)]["gltf"]
            main_file = f"{n}/{PurePosixPath(urlparse(row['url']).path).name}"
            jobs.append((row, inside(root, main_file)))
            jobs += [(r, inside(root / n, name)) for name, r in row.get("include", {}).items()]
            index[n] = {"type": "model", "file": main_file, "triangles": info[n].get("polycount")}
        size = sum(pool.map(lambda j: fetch(*j), jobs))
    for n, row in index.items():
        row.update(name=info[n]["name"], authors=sorted(info[n]["authors"]), license="CC0-1.0", source=f"https://polyhaven.com/a/{n}")
    index.update({n: atlas(n, root, want) for n in leaves})
    known = json.loads((root / "scans.json").read_text(encoding="utf-8")) if (root / "scans.json").exists() else {}
    known.update(index)
    (root / "scans.json").write_text(json.dumps(known, indent=1, ensure_ascii=False), encoding="utf-8", newline="\n")
    lines = [f"- [{r['name']}]({r['source']}): {', '.join(r['authors'])} ({r['license']})" for _, r in sorted(known.items())]
    (root / "CREDITS.md").write_text("# Scanned assets\n\n" + "\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    print(json.dumps({"materials": len(textures), "models": len(models), "files": len(jobs), "downloaded_mb": round(size / 1e6, 1), "folder": str(root)}, ensure_ascii=False))


main()
