# Blender 어댑터

Blender 5.2.3에서 화면 없이 실행해 확인했다. 모든 스크립트는 `blender --background --factory-startup --python-exit-code 1 --python <스크립트> -- <인자>`로 실행한다.

| 스크립트 | 인자 | 결과 |
|---|---|---|
| `map_to_glb.py` | `map_data.json out.glb [preview.png]` | 구조, 지형, 배치물 상자를 담은 GLB. `worldstudio export --engine blender`가 부른다 |
| `modular_kit.py` | `출력폴더 [seed] [벽높이]` | 모듈 조각과 소품의 GLB·FBX, `asset_catalog.json` |
| `scatter_nodes.py` | `out.blend [최소거리] [밀도] [seed]` | 값을 계속 바꿀 수 있는 Geometry Nodes 흩뿌리기 |
| `highpoly_cathedral.py` | `map_data.json 출력폴더 [샘플] [배율] [장면,쉼표]` | 고품질 성당 렌더. 장면 이름이 `unreal`이면 렌더 대신 Unreal용 모델·텍스처·`scene.json`. Blender 5.3.1에서 확인. `boss_arena`이면서 x 2..37, z 2..90인 맵만 받는다 |
| `scan_scene.py` | `배치.json 스캔폴더 출력폴더 [정밀도]` | 스캔 재질 배경의 모델과 `scene.json`. 부품은 `scan_kit.py`. Blender 5.3.1에서 확인. [설명서](../../Docs/Guides/SCENES.md) |

`highpoly_cathedral.py`처럼 한 종류의 건물을 만드는 전용 생성기는 필요할 때 더 만들어 쓴다. 만드는 기준은 [설명서](../../Docs/Guides/SCENES.md)의 "부품으로 안 되면 생성 코드를 만든다"에 있다.

복셀과 큐브 월드는 지원하지 않는다. 인자에는 Windows 절대 경로를 준다.
