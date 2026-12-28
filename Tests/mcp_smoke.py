"""Talks to `worldstudio mcp` over stdio like a real client: python Tests/mcp_smoke.py [path to worldstudio executable]"""
import base64, json, pathlib, subprocess, sys, time

ROOT = pathlib.Path(__file__).resolve().parent.parent
EXE = sys.argv[1] if len(sys.argv) > 1 else next(str(p) for p in (ROOT / "src/WorldStudio.Cli/bin").rglob("worldstudio*") if p.suffix in (".exe", "") and p.is_file())
REQUIRED = """create_level_spec generate_graybox generate_map generate_dungeon generate_tilemap generate_voxel_world generate_terrain place_assets place_encounters
validate_map evaluate_map run_playtest compare_map_candidates repair_map export_unity_scene get_map_preview get_qa_report get_generation_job_status""".split()


class Client:
    def __init__(self, mode):
        self.p = subprocess.Popen([EXE, "mcp", "--mode", mode, "--root", str(ROOT)], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, encoding="utf-8")
        self.n = 0
        self.rpc("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "smoke", "version": "1"}})
        self.send({"jsonrpc": "2.0", "method": "notifications/initialized"})

    def send(self, m):
        self.p.stdin.write(json.dumps(m) + "\n"); self.p.stdin.flush()

    def rpc(self, method, params):
        self.n += 1
        self.send({"jsonrpc": "2.0", "id": self.n, "method": method, "params": params})
        while True:
            m = json.loads(self.p.stdout.readline())
            if m.get("id") == self.n:
                return m

    def tool(self, name, ok=True, **args):
        r = self.rpc("tools/call", {"name": name, "arguments": args})
        res = r.get("result"); bad = res is None or res.get("isError")
        assert bad != ok, f"{name}: {json.dumps(r)[:400]}"
        if not ok:
            return json.dumps(r, ensure_ascii=False)
        c = res["content"][0]
        return c if c["type"] == "image" else json.loads(c["text"])

    def close(self):
        self.p.stdin.close(); assert self.p.wait(10) == 0, "server did not exit cleanly"


tools = {}
for mode in ("readonly", "generate", "full"):
    c = Client(mode); tools[mode] = {t["name"]: t for t in c.rpc("tools/list", {})["result"]["tools"]}; c.close()
assert not set(REQUIRED) - set(tools["full"]), set(REQUIRED) - set(tools["full"])
assert "export_unity_scene" not in tools["generate"] and "generate_map" not in tools["readonly"]
assert all(t["annotations"]["readOnlyHint"] for t in tools["readonly"].values())
print("tools per mode:", {k: len(v) for k, v in tools.items()})

c = Client("generate")
spec = c.tool("create_level_spec", brief="다크 판타지 던전, 방은 8개, 보스룸과 보상방, 빠른 대쉬")["spec"]
spec["level_name"] = "Mcp_Smoke"; spec["generation"]["candidate_count"] = 3
job = c.tool("generate_dungeon", specJson=json.dumps(spec))["job_id"]
for _ in range(120):
    s = c.tool("get_generation_job_status", jobId=job)
    if s["status"] not in ("queued", "running"):
        break
    time.sleep(0.5)
assert s["status"] == "succeeded", s
path = s["result"]["path"]; print("generated", path, "score", s["result"]["score"])
assert c.tool("validate_map", input=path)["passed"]
assert c.tool("evaluate_map", input=path)["accepted"]
assert c.tool("run_playtest", input=path)["passed"]
assert c.tool("get_qa_report", input=path, category="navigation")["checks"]
assert base64.b64decode(c.tool("get_map_preview", input=path, playtest=True)["data"])[:4] == b"\x89PNG"
assert c.tool("place_assets", input=path, style="forest_ruins")["placements"] > 0
assert c.tool("place_encounters", input=path, difficulty=0.8)["artifact_id"]
assert c.tool("repair_map", input=path)["artifact_id"]
assert c.tool("compare_map_candidates", folder="Output")["ranking"]
assert "map_type" in c.tool("generate_voxel_world", ok=False, specJson=json.dumps(spec)), "wrong tool for the map type must be explained"
assert "unknown property" in c.tool("create_level_spec", ok=False, specJson='{"nope":1}')
assert "nowhere" in c.tool("validate_map", ok=False, input="nowhere")
c.close()
print("ok")
