---
name: blender-python
description: 맵을 GLB로 바꾸거나 조각을 일괄 생성할 때 사용. bpy, headless Blender, GLB export.
---

# blender-python

## 목적

화면 없이 Blender를 실행해 재현 가능한 메시를 만든다.

## 적용 조건

- 다른 도구에 넘길 GLB가 필요할 때
- 모듈 조각을 만들 때

## 필요한 입력

- 산출물 폴더 또는 `map_data.json`

## 필요한 도구

- Blender 4.2 이상 (5.2로 시험). 경로는 자동으로 찾거나 `tools.blender`로 지정
- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio export --engine blender --input <폴더>`를 실행한다.
2. `Environment/<이름>.glb`를 확인한다.
3. 직접 실행할 때는 `--factory-startup`과 `--python-exit-code 1`을 항상 붙인다.
4. 새 스크립트는 `ws_common.py`의 도우미를 쓰고, 끝에 `WORLDSTUDIO_OK`를 출력한다.

## 관련 스크립트

- `Adapters/Blender/map_to_glb.py`, `modular_kit.py`, `ws_common.py`

## 품질 기준

- 오류가 나면 종료 코드가 0이 아니다.
- 좌표 변환: 맵 (x, y, z) → Blender (x, z, y)

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 복셀/큐브 맵이 거부된다 | 지원하지 않는다. Unity 어댑터를 쓴다. |
| 경로에 `/tmp`를 넣었더니 파일이 없다 | Windows 절대 경로를 넘긴다. |

## 사용 예제

```bash
worldstudio export --engine blender --input Output/Test_B_Roguelite_Dungeon
```
