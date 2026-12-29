"""Compiles the Unity adapter without starting Unity: the C# of core, runtime and editor against the installed editor's libraries, and every pass
of the shaders with the Windows SDK compiler.

Finds typos, wrong Unity or URP calls and broken keyword variants in seconds. It does not replace Tests/unity_tests.py: nothing is run or drawn here.
Needs Windows, the Unity editor, dxc.exe and a UnityTestProject that was opened once. Exit 0 = compiled, 1 = errors, 3 = cannot run here.
"""
import itertools
import json
import os
import re
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CACHE = ROOT / "UnityTestProject" / "Library" / "PackageCache"
SHADERS = sorted((ROOT / "Adapters" / "Unity").rglob("*.shader"))
PACKAGES = ["com.unity.render-pipelines.core", "com.unity.render-pipelines.universal", "com.unity.render-pipelines.universal-config"]
# Each line is one build of the pass; a pass uses the keywords it declares.
VARIANTS = [
    [],
    ["_MAIN_LIGHT_SHADOWS", "_ADDITIONAL_LIGHTS", "FOG_EXP2"],
    ["_MAIN_LIGHT_SHADOWS_CASCADE", "_ADDITIONAL_LIGHTS", "_ADDITIONAL_LIGHT_SHADOWS", "_SHADOWS_SOFT", "FOG_EXP"],
    ["_MAIN_LIGHT_SHADOWS_SCREEN", "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP", "_SCREEN_SPACE_OCCLUSION", "FOG_LINEAR"],
    ["INSTANCING_ON", "_CASTING_PUNCTUAL_LIGHT_SHADOW"],
]


def blocked(text):
    print("BLOCKED", text)
    return 3


def passes(text):
    common = "".join(re.findall(r"HLSLINCLUDE(.*?)ENDHLSL", text, re.S))
    for m in re.finditer(r'Name\s+"(\w+)".*?HLSLPROGRAM(.*?)ENDHLSL', text, re.S):
        yield m.group(1), common + m.group(2)


def scripts():
    """Compiles core, runtime and editor code the way the assembly definitions split them. Returns the number of failures."""
    exe = next(iter(sorted((ROOT / "src/WorldStudio.Cli/bin").rglob("worldstudio.exe"), key=lambda p: -p.stat().st_mtime)), None)
    if exe is None:
        return blocked("build src/WorldStudio.Cli first") and None
    checks = json.loads(subprocess.run([str(exe), "doctor", "--json", "--root", str(ROOT)], capture_output=True, encoding="utf-8").stdout)["checks"]
    editor = Path(next((c["message"] for c in checks if c["id"] == "unity"), ""))
    data = editor.parent / "Data"
    if not data.is_dir():
        return blocked("Unity editor not found") and None
    version = re.match(r"(\d+)\.(\d+)", editor.parent.parent.name)
    built = ROOT / "UnityTestProject/Library/ScriptAssemblies"
    system = [p for p in (data / "NetStandard/ref/2.1.0").glob("*.dll")] + [p for p in (data / "NetStandard/compat/2.1.0/shims/netfx").glob("*.dll")]
    json_net = next(p for p in CACHE.glob("com.unity.nuget.newtonsoft-json@*/Runtime/Newtonsoft.Json.dll"))
    engine = list((data / "Managed/UnityEngine").glob("UnityEngine*.dll"))
    packages = [p for p in built.glob("Unity.*.dll") if not p.name.startswith("Unity.Burst.CodeGen")] + list(built.glob("UnityEngine.*.dll"))
    core, unity = ROOT / "Packages/com.worldstudio.core/Runtime", ROOT / "Adapters/Unity/com.worldstudio.unity"
    failed = 0
    with tempfile.TemporaryDirectory() as tmp:
        steps = [
            ("WorldStudio.Core", core, [*system, json_net, *core.rglob("*.dll")], []),
            ("WorldStudio.Unity", unity / "Runtime", [*system, json_net, *engine, *packages], ["WorldStudio.Core"]),
            ("WorldStudio.Unity.Editor", unity / "Editor", [*system, json_net, *engine, *(data / "Managed/UnityEngine").glob("UnityEditor*.dll"), *packages], ["WorldStudio.Core", "WorldStudio.Unity"]),
        ]
        for name, folder, refs, own in steps:
            args = ["/nologo", "/target:library", "/langversion:9.0", "/nostdlib+", "/noconfig", "/nowarn:0169,0649,0618,1701,1702,0108", f"/out:{tmp}/{name}.dll"]
            args += ["/define:UNITY_5_3_OR_NEWER;UNITY_2022_1_OR_NEWER;UNITY_6000_0_OR_NEWER;UNITY_%s;UNITY_%s_%s;UNITY_STANDALONE_WIN;WORLDSTUDIO_AUDIO" % (version[1], version[1], version[2]) + (";UNITY_EDITOR" if name.endswith("Editor") else "")]
            args += [f'/reference:"{r}"' for r in refs] + [f'/reference:"{tmp}/{o}.dll"' for o in own] + [f'"{p}"' for p in folder.rglob("*.cs")]
            rsp = Path(tmp, name + ".rsp")
            rsp.write_text("\n".join(args), encoding="utf-8")
            run = subprocess.run(["dotnet", str(data / "DotNetSdkRoslyn/csc.dll"), "/noconfig", f"@{rsp}"], capture_output=True, encoding="utf-8", errors="replace")
            print("ok  " if run.returncode == 0 else "FAIL", name)
            if run.returncode:
                failed += 1
                print("     " + "\n     ".join([line for line in run.stdout.splitlines() if "error" in line][:8]))
                break
    return failed


def main():
    if os.name != "nt":
        return blocked("dxc.exe exists on Windows only")
    kits = sorted(Path(os.environ.get("ProgramFiles(x86)", "C:/Program Files (x86)"), "Windows Kits/10/bin").glob("10.*/x64/dxc.exe"))
    if not kits:
        return blocked("no Windows SDK with dxc.exe")
    found = {p: next(iter(sorted(CACHE.glob(p + "@*"))), None) for p in PACKAGES}
    if not all(found.values()):
        return blocked("package cache of UnityTestProject is empty; open the project once")
    broken = scripts()
    if broken is None:
        return 3
    failed = 0
    with tempfile.TemporaryDirectory() as tmp:
        links = Path(tmp, "Packages")
        links.mkdir()
        for name, target in found.items():
            subprocess.run(["cmd", "/c", "mklink", "/J", str(links / name), str(target)], check=True, capture_output=True)
        try:
            jobs = []
            for shader in SHADERS:
                for (name, code), (n, wanted) in itertools.product(passes(shader.read_text(encoding="utf-8")), enumerate(VARIANTS)):
                    declared = set(re.findall(r"\b_?[A-Z][A-Z0-9_]+\b", " ".join(re.findall(r"#pragma multi_compile.*", code))))
                    keys = [k for k in wanted if k in declared or (k.startswith("FOG_") and "multi_compile_fog" in code) or (k == "INSTANCING_ON" and "multi_compile_instancing" in code)]
                    if n and not keys:
                        continue
                    body = re.sub(r"#include_with_pragmas", "#include", code)
                    for stage, entry in (("vs", "vertex"), ("ps", "fragment")):
                        main_name = re.search(rf"#pragma {entry} (\w+)", code).group(1)
                        path = Path(tmp, f"{shader.stem}_{name}_{n}_{stage}.hlsl")
                        head = "#define SHADER_API_D3D11 1\n#define SHADER_TARGET 45\n#define UNITY_VERSION 60000300\n#define UNITY_COMPILER_DXC 1\n#define SHADER_STAGE_%s 1\n" % {"vs": "VERTEX", "ps": "FRAGMENT"}[stage]
                        if "INSTANCING_ON" in keys:  # dxc pastes the macro's name, Unity's preprocessor its value
                            head += "#define UNITY_BUILTINS_WITH_WORLDTOOBJECTARRAYArray unity_Builtins0Array\n"
                        path.write_text(head + "".join(f"#define {k} 1\n" for k in keys) + body, encoding="utf-8")
                        jobs.append((f"{shader.stem} {name} {stage} {' '.join(keys) or '-'}", [str(kits[-1]), "-nologo", "-HV", "2018", "-no-warnings", "-T", stage + "_6_0", "-E", main_name, "-I", tmp, "-Fo", str(path.with_suffix(".cso")), str(path)]))
            with ThreadPoolExecutor(4) as pool:
                for (label, _), run in zip(jobs, pool.map(lambda j: subprocess.run(j[1], capture_output=True, text=True, errors="replace", cwd=tmp), jobs)):
                    out = run.stdout + run.stderr
                    errors = [line for line in out.splitlines() if "error" in line]
                    print("ok  " if run.returncode == 0 else "FAIL", label)
                    if run.returncode:
                        failed += 1
                        print("     " + "\n     ".join((errors or out.splitlines())[:4]))
        finally:
            for name in found:
                if (links / name).exists():
                    os.rmdir(links / name)  # removes the link only
    print(f"{len(jobs) - failed} of {len(jobs)} shader variants compiled")
    return 1 if failed or broken else 0


if __name__ == "__main__":
    sys.exit(main())
