# 03. 환경 생성 / DCC 도구 조사

- 조사일: 2026-12-24
- 대상 PC: RTX 4060 Laptop + Intel iGPU, 디스크 여유 12GB, RAM 여유 약 5GB. 설계는 CUDA를 전제하지 않고 AMD에서도 돌아가야 함
- 표기: **[로컬]** 이 PC에서 직접 실행해 확인 / **[1차]** 공식 페이지·저장소 확인 / **[2차]** 제3자 글 또는 검색 요약만 확인 / **미확인** 근거를 찾지 못함
- 유료 도구는 구매하지 않았고, 아무것도 설치하거나 에셋을 내려받지 않음

## 1. 결론

| 도구 | 판정 | 이유 |
|---|---|---|
| Blender 5.2 LTS + Python 헤드리스 | **Adopt** | 메시 생성, GLB/FBX 익스포트, 렌더를 로컬에서 모두 확인. 무료, CUDA 불필요 |
| Blender Geometry Nodes (스크립트) | **Adopt** (보조) | 헤드리스에서 노드 그룹 생성·평가 확인. 5.2에서 입력값 API가 바뀌어 버전 고정 필요 |
| Blender MCP, 공식 (Blender Lab) | **Optional** | 대화형 탐색·디버깅용. 생성 코드를 보호 장치 없이 실행하므로 빌드 경로에는 넣지 않음 |
| MCP for Blender (ahujasid) | **Optional** (공식판 다음 순위) | 활발히 유지되나 외부 생성 서비스 연동, 임의 코드 실행, CVE 이력이 있음 |
| Houdini Engine | **Reference only** | 플러그인 라이선스는 무료지만 HDA 제작에는 Houdini가 필요. Unity/Unreal용 무료 상용판은 배치 불가 |
| Gaea | **Reference only** | 지형 도구라 실내 던전과 맞지 않음. 무료판은 비상업용이고 1K 제한 |
| MapMagic 2 | **Reference only** | 본체는 무료지만 지형용이고, 스토어 표기 지원 버전은 Unity 2022.3뿐 |
| Dungeon Architect | **Reject** (구매 금지) / 설계는 참고 | 기능은 가장 가깝지만 유료($300, 약 40만 원). CLI·MCP 근거 없음 |
| KayKit Dungeon Remastered | **Adopt** (1순위 키트) | CC0, 무료 약 200종, FBX/GLTF/OBJ, 단일 아틀라스 |
| Quaternius 던전·유적·소품 | **Adopt** (보완) | CC0. 유적 90종과 판타지 소품이 다크 판타지에 유용 |
| Kenney 던전 키트 | **Optional** | CC0. 형태가 단순해 그레이박스·폴백에 적합 |

**권장 구성:** 레벨 데이터(JSON) → Blender 헤드리스 스크립트 → GLB/FBX → 엔진 임포트. 부품은 CC0 키트와 자체 생성 메시를 섞고, MCP는 사람이 지켜보는 탐색 작업에만 사용.

## 2. 로컬 검증

실행 파일: `C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`

### 2.1 결과

| 항목 | 결과 |
|---|---|
| 버전 | 5.2.3 LTS (hash e13b728c6880, 2026-10-22 빌드), Python 3.13.13, NumPy 2.3.4 내장 |
| `from_pydata` | Python 리스트와 NumPy 배열 모두 성공. `validate()` 수정 사항 없음 |
| GLB 익스포트 | `bpy.ops.export_scene.gltf` 성공 |
| FBX 익스포트 | `bpy.ops.export_scene.fbx` 성공. **`bpy.ops.wm.fbx_export`는 없음** |
| 임포트 | `import_scene.gltf`, `import_scene.fbx`, `wm.fbx_import` 존재 |
| 기타 익스포트 연산자 | `wm.obj_export`, `wm.usd_export`, `wm.stl_export`, `wm.ply_export`, `wm.alembic_export` 존재(실행은 안 함) |
| 렌더 엔진 ID | `BLENDER_EEVEE`(기본), `BLENDER_WORKBENCH`, `CYCLES`. **`BLENDER_EEVEE_NEXT`는 없음** |
| 왕복 확인 | GLB·FBX 재임포트 시 크기와 정점·면 수가 예상과 일치. FBX는 월드 좌표 경계까지 확인 |
| Geometry Nodes | 헤드리스 평가 성공(큐브 5개, 정점 40개) |
| `--factory-startup` | glTF·FBX 애드온이 기본 활성. `read_factory_settings(use_empty=True)` 뒤에도 유지 |

### 2.2 렌더 시간 (960×540, 단순 장면)

| 엔진 | OpenGL (이 실행의 기본값) 첫 장 / 둘째 장 | Vulkan (`--gpu-backend vulkan`) 첫 장 / 둘째 장 |
|---|---|---|
| Workbench | 1.60초 / 0.05초 | 3.39초 / 0.09초 |
| EEVEE (64샘플) | 0.59초 / 0.28초 | 5.63초 / 0.29초 |
| Cycles CPU (16샘플, 다른 단순 장면) | 1.71초 | 해당 없음 |

- 측정은 각 1회. Workbench를 먼저 돌렸으므로 그 첫 장에는 GPU 초기화 시간이 포함됐을 수 있음. Vulkan 첫 장이 느린 것은 셰이더 컴파일 때문으로 추정
- 사용된 GPU는 RTX 4060 Laptop. **AMD GPU와 Intel iGPU에서의 동작·속도는 미확인**
- EEVEE와 Workbench는 OpenGL/Vulkan으로 동작했고 CUDA 설정은 하지 않음. Cycles CPU도 성공했으므로 GPU가 문제일 때 폴백으로 쓸 수 있음
- Blender 프로세스 하나의 전체 실행(메시, 익스포트, 렌더 2장)은 6.3초. 최대 메모리 사용량은 측정하지 않음

### 2.3 검증된 코드 (아래 내용 그대로 실행, 종료 코드 0)

```bash
"C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup \
  --python-exit-code 1 --python build_kit.py -- "<출력폴더>"
```

```python
# blender --background --factory-startup --python-exit-code 1 --python final.py -- <출력폴더>
import bpy, sys, os, time, math
import numpy as np

OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

def make_mesh(name, verts, faces, mat=None):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)      # list 또는 numpy (N,3)/(M,4) 모두 가능
    if me.validate(verbose=True):         # True = 잘못된 지오메트리가 수정됨
        raise ValueError(f"invalid mesh: {name}")
    me.update()
    if mat:
        me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    return ob

mat = bpy.data.materials.new("M_Stone")   # 5.2: node_tree가 처음부터 존재 (use_nodes는 폐기 예정)
mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (.35, .33, .4, 1)

V = np.array([(-1,-1,0),(1,-1,0),(1,1,0),(-1,1,0),(-1,-1,2),(1,-1,2),(1,1,2),(-1,1,2)], np.float32)
F = np.array([(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)], np.int32)
make_mesh("SM_Floor", [(-20,-20,0),(20,-20,0),(20,20,0),(-20,20,0)], [(0,1,2,3)], mat)
wall = make_mesh("SM_Wall", V, F, mat)

# Geometry Nodes: 인스턴스를 Count개 늘어놓기
ng = bpy.data.node_groups.new("GN_Row", "GeometryNodeTree")
ng.interface.new_socket("Geometry", in_out='INPUT', socket_type='NodeSocketGeometry')
count = ng.interface.new_socket("Count", in_out='INPUT', socket_type='NodeSocketInt')
ng.interface.new_socket("Geometry", in_out='OUTPUT', socket_type='NodeSocketGeometry')
gi, go, line, inst, real = (ng.nodes.new(t) for t in (
    "NodeGroupInput", "NodeGroupOutput", "GeometryNodeMeshLine",
    "GeometryNodeInstanceOnPoints", "GeometryNodeRealizeInstances"))
line.inputs["Offset"].default_value = (3, 0, 0)
ng.links.new(gi.outputs["Count"], line.inputs["Count"])
ng.links.new(line.outputs["Mesh"], inst.inputs["Points"])
ng.links.new(gi.outputs["Geometry"], inst.inputs["Instance"])
ng.links.new(inst.outputs["Instances"], real.inputs["Geometry"])
ng.links.new(real.outputs["Geometry"], go.inputs["Geometry"])
mod = wall.modifiers.new("GN", "NODES")
mod.node_group = ng
getattr(mod.properties.inputs, count.identifier).value = 5   # 5.2 방식. mod["Socket_1"]=5 는 TypeError
wall.update_tag()
dg = bpy.context.evaluated_depsgraph_get()
assert len(wall.evaluated_get(dg).data.vertices) == 40

# 익스포트: 둘 다 모디파이어 적용
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, "kit.glb"), export_format='GLB',
                          export_yup=True, export_apply=True)
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "kit.fbx"), object_types={'MESH'},
                         use_mesh_modifiers=True, apply_scale_options='FBX_SCALE_ALL',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True)

# 렌더
ld = bpy.data.lights.new("Torch", 'POINT'); ld.energy = 1500; ld.color = (1, .6, .3)
lo = bpy.data.objects.new("Torch", ld); lo.location = (4, -4, 6); scene.collection.objects.link(lo)
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
cam.location = (6, -18, 10); cam.rotation_euler = (math.radians(63), 0, 0)
scene.collection.objects.link(cam); scene.camera = cam
r = scene.render
r.resolution_x, r.resolution_y, r.resolution_percentage = 960, 540, 100
r.image_settings.file_format = 'PNG'
for engine in ("BLENDER_WORKBENCH", "BLENDER_EEVEE"):
    r.engine = engine
    r.filepath = os.path.join(OUT, engine + ".png")
    t = time.perf_counter()
    bpy.ops.render.render(write_still=True)
    print("RENDER", engine, round(time.perf_counter() - t, 2), "s")

for f in ("kit.glb", "kit.fbx", "BLENDER_WORKBENCH.png", "BLENDER_EEVEE.png"):
    print("FILE", f, os.path.getsize(os.path.join(OUT, f)))
print("OK", bpy.app.version_string)
```

실행 결과: Workbench 1.81초, EEVEE 0.64초, `kit.glb` 4,860바이트, `kit.fbx` 16,412바이트.

### 2.4 자동화할 때 주의할 점

1. **`--python-exit-code 1`은 필수.** 이 옵션이 없으면 스크립트가 예외로 죽어도 종료 코드가 0임. 있을 때는 지정한 값이 반환됨(둘 다 확인).
2. **Geometry Nodes 입력값**: `mod["Socket_1"] = 5`는 5.2.3에서 `TypeError: id properties not supported for this type`. `mod.properties.inputs.<identifier>.value`를 써야 함. 인터넷 예제와 LLM 생성 코드는 옛 방식일 가능성이 큼.
3. **`Material.use_nodes`는 폐기 예정**(6.0에서 제거 예정이라는 경고 출력). 새 머티리얼에는 처음부터 `node_tree`가 있음.
4. **FBX 축**: 위 설정으로 내보내면 메시 데이터가 Y-up으로 베이크됨. Blender로 다시 읽으면 X축 90° 회전이 붙고 로컬 치수의 Y/Z가 바뀌어 보이지만 월드 크기와 방향은 맞음. Unity와 Unreal에서의 스케일·축은 **미확인**이라 엔진 쪽 임포트 테스트가 필요함.
5. **GLB 정점 수**: 평면 셰이딩 때문에 정점이 분리됨(큐브 8개 → 24개). 검증 기준은 정점 수가 아니라 면 수와 경계 상자로 잡는 편이 나음.
6. RAM 여유가 적으므로 Blender 작업은 한 번에 하나씩 큐로 실행.

## 3. 도구별 상세

### 3.1 Blender 5.2 Python API (헤드리스): Adopt

| 항목 | 내용 |
|---|---|
| 존재·유지 | 5.2.3 LTS 설치 확인 **[로컬]** |
| 엔진 호환 | GLB, FBX, USD, OBJ 경유. 특정 엔진 버전에 묶이지 않음 |
| 라이선스·상업 이용 | GPL. 만든 결과물은 제작자 소유이며 상업 이용 가능: <https://www.blender.org/about/license/> (이번에 페이지를 다시 열어 보지는 않음) |
| MCP / CLI / API | MCP는 3.3, 3.4 참고. CLI와 Python API 완비 **[로컬]** |
| 자동화 적합성 | 매우 높음. 입력 JSON과 시드가 같으면 재현하기 쉬운 구조 |
| 비용 | 무료 |
| 성능·확장성 | 소규모 작업은 프로세스당 5~6초. 대형 레벨은 미측정. 모듈별로 나눠 처리 권장 |
| GPU | CUDA 불필요. 메시 생성과 익스포트는 GPU 연산을 쓰지 않음 |

API 문서: <https://docs.blender.org/api/5.2/>, 변경 기록: <https://docs.blender.org/api/5.2/change_log.html>

### 3.2 Blender Geometry Nodes 스크립팅: Adopt (보조)

| 항목 | 내용 |
|---|---|
| 존재·유지 | Blender 내장. 노드 그룹 생성, 연결, 파라미터 지정, 평가를 헤드리스로 확인 **[로컬]** |
| 엔진 호환 | 노드 자체는 엔진으로 넘어가지 않음. 메시로 실체화한 뒤 내보내야 함 |
| 라이선스·비용 | Blender와 동일, 무료 |
| MCP / CLI / API | 전용 MCP 없음(Blender MCP로 조작 가능). Python API로 제어 |
| 자동화 적합성 | 반복 배치, 잔해 산포, 변형 생성에 적합. 방 연결 같은 로직은 Python 쪽이 테스트하기 쉬움 |
| 성능·확장성 | 인스턴스는 가볍지만 Realize 후에는 메시가 커짐. 대량 성능은 미측정 |
| GPU | CUDA 불필요 |
| 위험 | 5.2에서 모디파이어 속성 API가 변경됨. 릴리스 노트 <https://developer.blender.org/docs/release_notes/5.2/python_api/> 는 접근이 막혀(403) 본문을 읽지 못했고, 동작은 로컬에서 확인 |

### 3.3 Blender MCP 공식판 (Blender Lab): Optional

| 항목 | 내용 |
|---|---|
| 존재 | 확인 **[1차]**: <https://projects.blender.org/lab/blender_mcp> |
| 유지 상태 | 최신 v1.0.3(2026-09-11), 마지막 커밋 2026-09-29. 열린 이슈 38건 **[1차]** |
| 호환 | Blender 5.1 이상 **[2차]**. 5.2.3에서의 동작은 설치하지 않아 미확인 |
| 라이선스·상업 이용 | GPL-3.0 이상(커밋 "Include GPL3+ license") **[1차]**. 상업 이용 가능 |
| CLI / API | `_for_cli` 도구 6개가 백그라운드 Blender로 .blend를 연다고 함 **[2차]** |
| 자동화 적합성 | 중간. 장면 조회, 문서 검색, 디버깅에 유용. 재현이 필요한 빌드에는 부적합 |
| 비용·GPU | 무료, CUDA 요구 근거 없음 |
| 위험 | LLM이 만든 코드를 보호 장치 없이 실행. 가상머신 사용을 권한다고 함 **[2차]** |

2차 출처: <https://www.strayspark.studio/blog/official-blender-mcp-server-comparison-2026> (경쟁 제품 판매사의 글). 공식 안내 <https://www.blender.org/lab/mcp-server/> 는 403으로 읽지 못함. Claude 커넥터 목록에도 Blender Lab 제작으로 등록됨: <https://claude.com/connectors/blender>

### 3.4 MCP for Blender (ahujasid, 옛 blender-mcp): Optional

| 항목 | 내용 |
|---|---|
| 존재 | 확인 **[1차]**: <https://github.com/ahujasid/mcp-for-blender>. `blender-mcp`에서 이름 변경. Blender 재단과 무관 |
| 유지 상태 | 매우 활발. PyPI 2.7.0(2026-12-21), 스타 약 41,000개 |
| 호환 | Blender 3.0 이상, Python 3.10 이상, `uv` 필요 |
| 라이선스·상업 이용 | GPL-3.0 **[1차]** (일부 비교 글의 MIT 표기는 현재 저장소와 다름). 상업 이용 가능. 연동 서비스에서 받은 에셋은 각각 별도 약관 |
| CLI / API | 실행 중인 Blender 애드온과 소켓으로 통신. 도구 14종 |
| 자동화 적합성 | 중간 이하. 대화형 전제이며 결과 재현성이 낮음 |
| 비용 | 본체 무료. 3D·이미지·영상 생성은 자체 API 키 또는 유료 Premium |
| GPU | 로컬 CUDA 요구 근거 없음. 생성 기능은 외부 서비스가 처리 |
| 위험 | 임의 Python 실행. 원격 접속에는 인증·암호화 없음(README 명시). CVE-2026-66004: Poly Haven 다운로드 경로 조작으로 임의 파일 쓰기, 중간 등급(<https://github.com/advisories/GHSA-4h8q-hh2j-755w>). "CVE 4건"이라는 2차 주장은 1건만 확인 |

쓰게 되면 `DISABLE_TELEMETRY=true`, localhost 전용, 외부 생성 기능 끄기를 권장. 콘텐츠 수집은 기본 꺼짐(opt-in)이지만 최소 사용 기록은 이 변수로 꺼야 함.

### 3.5 Houdini Engine (Unity / Unreal): Reference only

| 항목 | Unity | Unreal |
|---|---|---|
| 저장소 | <https://github.com/sideeffects/HoudiniEngineForUnity> | <https://github.com/sideeffects/HoudiniEngineForUnreal> |
| 유지 상태 | 2026-11 갱신, Houdini 22.0.501 연동 | v4.0.4(2026-11-20), Houdini 22.0.508 연동 |
| 버전 호환 | README 표기는 "2018.1 이상". Unity 6 공식 지원 문구는 **미확인** | UE 5.8·5.7 바이너리 제공, 소스는 5.0~5.8 |

| 항목 | 내용 |
|---|---|
| 라이선스 | Engine for Unity/Unreal은 상용 스튜디오에 무료(온라인 발급 10개까지), 배치 처리 불가. Engine Indie도 무료이며 3대까지, 배치 가능 **[1차]** |
| Indie 조건 | 연 매출 10만 달러 미만, 최근 24개월 투자 유치 100만 달러 미만. 상용판과 같은 파이프라인에서 혼용 불가 |
| 비용 | 상용 Houdini Engine은 연 525달러부터. **HDA를 만들 Houdini Indie는 유료이고 현재 가격은 미확인**. Apprentice는 무료지만 비상업용 |
| MCP | 커뮤니티판만 확인: <https://github.com/capoomgit/houdini-mcp> (MIT, 2026-06 갱신). 공식 MCP는 미확인 |
| CLI / API | 유료 Engine은 배치와 Hython 지원, Engine Indie는 배치 지원 |
| 자동화 적합성 | 기술적으로 높지만 라이선스 조건 때문에 이 프로젝트에서는 낮음 |
| 성능·확장성 | 대규모 절차 생성에 강점이 있으나 로컬 측정은 하지 않음 |
| GPU | CUDA 필수라는 근거는 못 찾음. AMD 지원 범위는 미확인 |
| 이유 | 제작 도구가 유료이고, Houdini 빌드와 플러그인 버전을 맞춰야 하며, 설치 공간도 부담(설치 용량은 미확인) |

출처: <https://www.sidefx.com/products/houdini-engine/>, <https://www.sidefx.com/products/houdini-engine/plug-ins/unity-plug-in/>, <https://www.sidefx.com/faq/houdini-engine-faq/>, <https://www.sidefx.com/faq/indie-new>, <https://www.sidefx.com/buy/>

### 3.6 Gaea (QuadSpinner): Reference only

| 항목 | 내용 |
|---|---|
| 존재·버전 | Gaea 2.3이 2026-06 출시(<https://www.cgchannel.com/2026/06/quadspinner-releases-gaea-2-3/>). 공식 페이지는 "Gaea 3 Is Here!"와 3.0 다운로드를 안내(<https://quadspinner.com/Gaea3>). 다른 공식 페이지에는 얼리 액세스·베타 표현이 있어 **3.0의 안정판 여부와 정확한 빌드 번호는 미확인** |
| 엔진 호환 | Gaea2Unreal(Indie 이상), Gaea2Houdini(Professional 이상). Unity 전용 플러그인은 가격표에서 확인되지 않음 |

| 에디션 | 가격(1회) | 해상도 | 상업 이용 | 자동화 |
|---|---|---|---|---|
| Community | 무료 | 1K까지 | **불가** | 표기 없음 |
| Indie | 99달러 | 8K까지 | 연 매출 10만 달러 미만 | 기존 매크로 사용만 |
| Professional | 199달러 | 16K(실험적), 타일 256K | 연 매출 100만 달러 미만 | 제한적 자동화 |
| Enterprise | 299달러 | 별도 표기 없음 | 연 매출 100만 달러 초과 | 기업용 자동화 |

| 항목 | 내용 |
|---|---|
| CLI | 현행 문서는 `Gaea.Swarm.exe`(`-filename`, `-seed`, `-ignorecache`, `-v key=value`, `-vars <파일>`). 구버전 문서는 `Gaea.Build.exe`이며 자동화에 Professional 이상 요구. 현행 CLI의 에디션별 실제 제한은 미확인 |
| MCP | 공식 지원 근거 없음. 소규모 커뮤니티 프로젝트만 있음: <https://github.com/yushimatenjin/gaea-mcp> (스타 12개) |
| GPU | CUDA 전용 아님. HIP(AMD)와 OpenCL 지원, CPU 전용 실행도 가능. 최소 사양이 GTX 1080 / RX Vega 64, RAM 16GB, 저장 공간 10GB |
| 성능·확장성 | 타일 빌드로 대형 지형 처리. 로컬 측정은 하지 않음 |
| 이유 | 야외 지형용이라 던전과 맞지 않고, 무료판은 상업 이용 불가. 최소 저장 공간 10GB도 현재 여유 12GB에 빠듯함 |

출처: <https://quadspinner.com/Compare>, <https://quadspinner.com/Order/>, <https://quadspinner.com/FAQ/>, <https://docs.gaea.app/developers/automation/cli/command-line-automation.html>, <https://docs.quadspinner.com/Guide/Developers/Automation.html>

### 3.7 MapMagic 2 (Unity): Reference only

| 항목 | 내용 |
|---|---|
| 존재·유지 | 스토어 판매 중. 2.1.20(2026-07-27), 제작자 Denis Pahunov **[1차]** |
| 버전 호환 | 스토어 호환표는 Unity 2022.3.62f1(Built-in, URP, HDRP)만 표기. **Unity 6 공식 표기 없음** |
| Unity 6 실제 상황 | 사용자 후기에 DLL 오류와 URP 미리보기 문제가 있음. 제작자는 전자를 빌드 대상·플랫폼 문제일 수 있다고 답변. 설정에서 네이티브 C++을 끄는 우회책을 안내한 답변이 있음(Apple Silicon 문의 건) |
| 라이선스·상업 이용 | Unity Asset Store 표준 EULA. 상업용 게임에 포함 가능, 에셋 자체의 재배포는 불가 |
| 비용 | 본체 무료, 번들 157.50달러 |
| MCP / CLI | 근거를 찾지 못함(미확인) |
| 자동화 적합성 | Unity 안에서 C#으로 제어할 여지는 있으나 헤드리스 사용은 미확인 |
| 성능·GPU | CUDA 요구 근거 없음. 성능은 측정하지 않음 |
| 이유 | 무한 지형용이라 모듈식 던전과 목적이 다르고 Unity 6 지원이 불확실 |

출처: <https://assetstore.unity.com/packages/tools/terrain/mapmagic-2-165180>, <https://assetstore.unity.com/packages/tools/terrain/mapmagic-2-165180/reviews>, <https://assetstore.unity.com/packages/tools/terrain/mapmagic-2-bundle-178682>

### 3.8 Dungeon Architect: Reject (구매 금지), 설계는 참고

| 항목 | Unity | Unreal |
|---|---|---|
| 버전 | 1.23.0(2026-07-10) | 3.7(2026-10) |
| 호환 | 6000.5, 6000.3, 6000.0, 2022.3, 2021.3 | UE 5.8 지원은 3.6에서 추가 |
| 가격 | 300달러/시트 | 401,201원(페이지 구조화 데이터 기준, 세금 별도) |
| 라이선스 | Asset Store 표준 EULA | Fab 라이선스. 등급별 조건은 미확인 |

| 항목 | 내용 |
|---|---|
| 유지 상태 | 두 엔진 모두 2026년에 갱신 **[1차]** |
| API | Unreal은 Blueprint/C++ 확장, 런타임 생성, PCG 연동. Unity는 스크립트 확장 문서가 검색 결과에 있으나 원문 링크는 404라 확인하지 못함 **[2차]** |
| MCP / CLI | 근거를 찾지 못함(미확인) |
| 성능·GPU | Unreal판에 GPU 복셀 엔진 기능이 있음. CUDA 요구 근거 없음. 성능 미측정 |
| 참고할 설계 | 흐름 그래프(열쇠·잠금·보스 순서)로 구조를 먼저 만들고, 스냅 방 모듈을 배치한 뒤, 마커 위치에 테마 에셋을 놓는 단계 분리 |
| 이유 | 유료라 채택 불가. 핵심 단계는 JSON과 Python으로 직접 구현할 수 있음 |

UE 5.7용 "Dungeon Architect Basic"이 별도로 있다는 검색 결과가 있으나 가격과 조건은 미확인: <https://www.fab.com/listings/c634b39e-49f7-4976-a477-29a9db47019d>

출처: <https://assetstore.unity.com/packages/tools/utilities/dungeon-architect-53895>, <https://www.fab.com/listings/0ad73dc2-3daa-4c29-a70a-61fb9cea0c7c>

### 3.9 CC0 모듈식 환경 키트

모두 상업 이용이 가능하고 출처 표시 의무가 없음. 정적 에셋이라 MCP·CLI·GPU 요구는 해당 없음.

| 키트 | 수량 | 포맷 | 텍스처 | 비용 | 판정 |
|---|---|---|---|---|---|
| [KayKit Dungeon Remastered](https://kaylousberg.itch.io/kaykit-dungeon-remastered) | 무료 약 200종, Extra 275종 이상 | FBX, GLTF, OBJ (Unity용 FBX 별도) | 1024 그라데이션 아틀라스 1장 | 무료판 있음. Extra·Source는 유료 | **Adopt** |
| [Quaternius Ultimate Modular Ruins](https://quaternius.com/packs/ultimatemodularruins.html) | 90종 | FBX, OBJ, Blend | 있음 | 확인한 범위에서 유료 표기 없음 | **Adopt** |
| [Quaternius Fantasy Props MegaKit](https://quaternius.com/packs/fantasypropsmegakit.html) | 전체 약 200종, 무료 Standard는 일부 | FBX, OBJ, glTF (.blend는 Source판) | 텍스처 세트 4개 | Standard 무료, Pro·Source 유료 | **Adopt** (무료분) |
| [Quaternius Modular Dungeons](https://quaternius.com/packs/modulardungeon.html) | 48종 | FBX, OBJ, Blend | 없음 | 확인한 범위에서 유료 표기 없음 | Optional |
| [Kenney Modular Dungeon Kit](https://kenney.nl/assets/modular-dungeon-kit) | 35~40종(출처마다 다름) | FBX, OBJ, glTF **[2차]** | 미확인 | 무료 | Optional |
| [Kenney Mini Dungeon](https://kenney-assets.itch.io/mini-dungeon) | 20종, 840kB | OBJ, FBX, glTF | 미확인 | 무료 | Optional |

- KayKit 무료판은 GitHub에도 있음: <https://github.com/KayKit-Game-Assets/KayKit-Dungeon-Remastered-1.0>. 다만 마지막 푸시가 2023-09라 itch.io판(변경 기록 2026-07-16)이 더 최신
- KayKit은 수정하지 않은 사본을 되팔거나 자기 것이라 주장하지 말 것을 요청함
- kenney.nl은 자동 접근이 막혀(403) 검색 결과로만 확인. Kenney "Graveyard Kit"의 존재와 조건은 미확인
- **다크 판타지 적합성(추정):** 세 제작자 모두 밝고 단순한 로우폴리 성향. 팔레트를 어둡게 바꾸고 횃불 조명, 안개, 잔해·유적 부품을 더해 분위기를 맞춰야 함. 실제 에셋을 열어 비교하지는 않음
- **섞어 쓸 때:** 키트마다 그리드 크기, 피벗, 벽 두께가 다를 수 있음. 키트 하나를 구조물 기준으로 정하고 나머지는 소품으로 쓰는 편이 안전. 실제 그리드 치수는 미확인
- 도입할 때 원본 URL, 버전, 라이선스 파일을 함께 보관

## 4. 파이프라인 적용 방안

1. Blender 5.2.x LTS로 고정하고, 시작 시 `bpy.app.version`을 확인해 다르면 중단
2. 레벨 JSON(방, 연결, 시드)을 입력받아 모듈별 GLB/FBX를 만드는 헤드리스 스크립트가 중심
3. Workbench로 빠른 배치 확인용 이미지를, EEVEE로 분위기 확인용 이미지를 만들어 에이전트가 검수
4. GPU 문제가 있으면 Cycles CPU로 폴백. AMD 환경에서는 같은 스크립트로 별도 검증
5. MCP는 선택 사항. 만든 결과는 반드시 스크립트로 옮겨야 빌드에 포함

## 5. 남은 미확인 사항

- AMD GPU와 Intel iGPU에서의 EEVEE/Workbench 동작
- 내보낸 FBX·GLB의 Unity/Unreal 임포트 결과(축, 스케일, 충돌)
- 대형 레벨 생성 시간과 최대 메모리
- 공식 Blender MCP의 5.2.3 실제 동작
- Houdini Engine for Unity와 MapMagic 2의 Unity 6 공식 지원, Houdini Indie 현재 가격
- Gaea 3.0의 안정판 여부와 에디션별 CLI 제한
- CC0 키트들의 그리드 크기와 화풍 궁합
