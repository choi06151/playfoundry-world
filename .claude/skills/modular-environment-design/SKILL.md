---
name: modular-environment-design
description: 벽, 바닥, 기둥 같은 모듈 조각을 만들거나 고를 때 사용. Modular kit, grid metrics, pivots, snapping.
---

# modular-environment-design

## 목적

격자에 정확히 맞는 조각 세트로 어떤 그레이박스에도 입힐 수 있는 환경을 만든다.

## 적용 조건

- 그레이박스가 QA를 통과한 뒤
- 기존 에셋이 격자에 맞지 않을 때

## 필요한 입력

- `layout.cell_size` (기본 1 m), `wall_height`
- 사용할 스타일

## 필요한 도구

- Blender 4.2 이상 (5.2로 시험). 경로는 자동으로 찾거나 `tools.blender`로 지정
- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `modular_kit.py`로 10종 조각과 `asset_catalog.json`을 만든다.
2. `kit.png`에서 이음새와 비율을 본다.
3. 스펙의 `environment.asset_catalog`에 카탈로그 경로를 넣는다. `type`이 배치 종류 이름과 같은 항목만 대체된다.
4. 외부 에셋을 쓸 때는 카탈로그에 `license`와 `source`를 적는다.

## 관련 스크립트

- `Adapters/Blender/modular_kit.py`, `ws_common.py`
- `Schemas/asset_catalog.schema.json`
- `src/WorldStudio.Cli/Assets.cs`

## 품질 기준

- 조각 폭은 1 m의 배수, 피벗은 바닥 중앙
- 충돌체는 시각 메시가 아니라 그레이박스 상자를 쓴다.
- 모든 항목에 라이선스가 적혀 있다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 이음새가 보인다 | 베벨 폭을 줄이거나 조각을 0.5 m 어긋나게 겹친다. |
| 조각이 적용되지 않는다 | `type` 이름이 스타일 프로필의 소품 이름과 다르다. `worldstudio requests --input <폴더>`로 필요한 이름을 본다. |

## 사용 예제

```bash
blender --background --factory-startup --python-exit-code 1 --python Adapters/Blender/modular_kit.py -- C:/work/kit 1 3.0
```
