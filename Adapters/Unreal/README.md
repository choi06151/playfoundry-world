# Unreal 어댑터

`import_map.py`는 `map_data.json`을 새 레벨로 만든다. Unreal 5.8.4에서 화면 없이 실행해 확인했다.

## 준비

`.uproject`에서 `PythonScriptPlugin`을 켜고 `worldstudio.local.json`에 경로를 적는다.

```json
{ "unreal": { "project": "D:/Work/MyUnreal/MyUnreal.uproject" } }
```

```bash
worldstudio export --engine unreal --input Output/My_Dungeon
```

레벨은 `/Game/WorldStudio/<이름>`에 저장된다. 같은 이름이 있으면 번호를 붙인다.

## 만드는 것

- 그레이박스 상자 (엔진 기본 큐브), PlayerStart, 점 조명, 방향광, 하늘광
- 적, 보상, 소품 자리표시 상자. 태그에 종류와 ID가 들어 있어 PCG나 블루프린트에서 찾을 수 있다.
- 저장한 액터 수를 다시 세어 맵과 비교한 결과

## 고품질 배경: `import_highpoly.py`

`../Blender/highpoly_cathedral.py`가 만든 `scene.json`을 `import_map.py`가 만든 레벨에 입힌다. 프로젝트에서 `PythonScriptPlugin`을 켜야 한다.

| 환경 변수 | 뜻 |
|---|---|
| `WORLDSTUDIO_SCENE` | `scene.json` 경로 |
| `WORLDSTUDIO_LEVEL` | 입힐 레벨. 예: `/Game/Maps/World/AAA_Cathedral` |
| `WORLDSTUDIO_RESULT` | 결과 JSON 경로(선택) |
| `WORLDSTUDIO_REIMPORT=1` | 있는 모델도 다시 가져온다 |

Nanite 모델, 재질, 인스턴스, 태양·안개·횃불, 노출을 만든다. 맵의 박스는 보이지 않는 충돌체로 남는다. 다시 실행하면 전에 놓은 것을 바꾼다. 놓은 인스턴스 수가 `scene.json`과 다르면 실패로 끝난다.

## 스캔 배경: `import_scene.py`

`../Blender/scan_scene.py`의 `scene.json`으로 레벨을 만든다. 바람, 물, 안개, 구름 그림자, 촛불 흔들림이 모두 재질과 조명 안에 있어 게임 코드가 필요 없다. 만드는 방법은 [스캔 배경 만들기](../../Docs/Guides/SCENES.md)에 있다.

| 환경 변수 | 뜻 |
|---|---|
| `WORLDSTUDIO_SCENE` | `scene.json` 경로 |
| `WORLDSTUDIO_LEVEL` | 만들 레벨. 이 스크립트가 만든 레벨이면 다시 채우고, 아니면 거절한다 |
| `WORLDSTUDIO_RESULT` | 결과 JSON 경로(선택) |

## `import_map.py`가 만들지 않는 것

지형, 복셀, 큐브 월드, 타일맵, NavMesh, 재질, 문 동작. 상자가 없는 맵은 오류로 끝난다.
