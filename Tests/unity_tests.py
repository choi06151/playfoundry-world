"""Checks that need a real Unity: python Tests/unity_tests.py [determinism] [play] [name ...]
determinism  regenerates every Output/<name>/Source/level_spec.json inside the Unity editor and compares map hashes with .NET
play         runs the play-mode tests: a character body walks every Output map from spawn to goal; runtime regeneration
Uses the project of unity.project (default UnityTestProject); it must not be open. Results: Workspace/UnityTests/."""
import json
import pathlib
import re
import shutil
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent.parent
WORK = ROOT / "Workspace" / "UnityTests"
sys.stdout.reconfigure(encoding="utf-8")


def cli(*args):
    exe = next(p for p in (ROOT / "src/WorldStudio.Cli/bin/Debug/net10.0").glob("worldstudio*") if p.suffix in ("", ".exe"))
    return json.loads(subprocess.run([str(exe), *args, "--json", "--root", str(ROOT)], capture_output=True, encoding="utf-8").stdout)


def unity(name, *args):
    check = next(c for c in cli("doctor")["checks"] if c["id"] == "unity")
    if check["status"] != "ok":
        sys.exit("Unity editor not available: " + check["message"])
    project = pathlib.Path(json.loads((ROOT / "worldstudio.json").read_text(encoding="utf-8"))["unity"]["project"])
    log, t = WORK / f"{name}.log", time.time()
    code = subprocess.run([check["message"], "-batchmode", "-projectPath", str(ROOT / project), "-logFile", str(log), *map(str, args)], stdin=subprocess.DEVNULL).returncode
    print(f"unity {name}: exit {code} after {time.time() - t:.0f} s")
    return code


def collect(names):
    for d in ("specs", "maps"):
        shutil.rmtree(WORK / d, ignore_errors=True)
        (WORK / d).mkdir(parents=True)
    want = {}
    for a in sorted((ROOT / "Output").glob("*/artifact.json")):
        if names and a.parent.name not in names:
            continue
        m = json.loads(a.read_text(encoding="utf-8"))
        shutil.copy(a.parent / "Source/level_spec.json", WORK / "specs" / f"{a.parent.name}.json")
        shutil.copy(a.parent / "Source/map_data.json", WORK / "maps" / f"{a.parent.name}.json")
        want[a.parent.name + ".json"] = m["map_hash"]
    if not want:
        sys.exit("no artifacts in Output/")
    return want


def determinism(want):
    out = WORK / "determinism.json"
    out.unlink(missing_ok=True)
    unity("determinism", "-nographics", "-executeMethod", "WorldStudio.UnityAdapter.EditorTools.BatchExport.VerifyDeterminism", "-worldstudioSpecs", WORK / "specs", "-worldstudioResult", out)
    bad = 0
    for m in json.loads(out.read_text(encoding="utf-8"))["maps"]:
        same = m.get("map_hash") == want[m["file"]]
        bad += not same
        print(f"  {'same' if same else 'DIFFERENT':9} {m['file']:36} {m.get('error') or ''}")
    return bad == 0


def play():
    xml, out = WORK / "play.xml", WORK / "play.json"
    for f in (xml, out):
        f.unlink(missing_ok=True)
    unity("play", "-runTests", "-testPlatform", "PlayMode", "-testResults", xml, "-wsMap", WORK / "maps", "-wsOut", out, "-wsRegenOut", WORK / "regeneration.json")
    if not xml.exists():
        sys.exit("no test result; see " + str(WORK / "play.log"))
    cases = re.findall(r'<test-case [^>]*?name="([^"]+)"[^>]*?result="([^"]+)"', xml.read_text(encoding="utf-8"))
    for c in cases:
        print("  ", *c)
    data = json.loads(out.read_text(encoding="utf-8")) if out.exists() else []
    for r in data if isinstance(data, list) else [data]:
        a = r.get("agent") or {}
        print(f"  {pathlib.Path(r['map']).stem:32} reached={a.get('reached')} {a.get('route_source')} {a.get('seconds')} s, {a.get('distance_travelled')} m, jumps {a.get('jumps', 0)}, dashes {a.get('dashes', 0)}, falls {a.get('fall_count', 0)}, stuck {a.get('stuck_count', 0)}, render p95 {(r.get('render_ms') or {}).get('p95')} ms, batches {(r.get('render_peak') or {}).get('batches')} {a.get('failure') or r.get('error') or ''}")
    return bool(cases) and all(r == "Passed" for _, r in cases)


if __name__ == "__main__":
    modes = [a for a in sys.argv[1:] if a in ("determinism", "play")] or ["determinism", "play"]
    want = collect([a for a in sys.argv[1:] if a not in ("determinism", "play")])
    results = [determinism(want) if m == "determinism" else play() for m in modes]
    sys.exit(0 if all(results) else 1)
