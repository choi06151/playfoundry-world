---
name: unreal-pcg
description: 맵 데이터를 Unreal 레벨로 가져오거나 PCG로 장식할 때 사용. Unreal Python, PCG, commandlet.
---

# unreal-pcg

## 목적

코어가 만든 구조를 Unreal에 그대로 옮기고, PCG는 장식에만 쓴다.

## 적용 조건

- `target_engine: "unreal"`
- Unreal 프로젝트가 있을 때

## 필요한 입력

- 산출물 폴더 또는 `map_data.json`
- `unreal.project`: .uproject 경로

## 필요한 도구

- Unreal Engine 5.x, PythonScriptPlugin
- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio.local.json`에 `unreal.project`를 지정하고 Python 플러그인을 켠다.
2. `worldstudio export --engine unreal --input <폴더>`를 실행한다.
3. 결과 JSON의 `actors_expected`와 `actors_found`가 같은지 본다.
4. PCG 그래프는 액터 태그(`worldstudio`, 종류 이름)로 입력을 고른다. 방 구조를 PCG로 바꾸지 않는다.

## 관련 스크립트

- `Adapters/Unreal/import_map.py`
- `src/WorldStudio.Cli/Program.cs` (`ScriptExport.Unreal`)

## 품질 기준

- 기존 레벨을 덮어쓰지 않는다.
- 좌표 변환: 맵 (x, y, z) m → Unreal (z, x, y) cm

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 지형, 복셀, 타일맵이 없다 | 상자 기반 맵만 지원한다. 결과의 `warnings`에 적힌다. |
| NavMesh가 없다 | 레벨에 Nav Mesh Bounds Volume을 추가하고 에디터에서 굽는다. 자동화하지 않았다. |

## 사용 예제

```bash
worldstudio export --engine unreal --input Output/Test_B_Roguelite_Dungeon
```
