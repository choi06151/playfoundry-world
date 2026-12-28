---
name: vegetation-distribution
description: 나무, 바위, 풀을 자연스럽게 흩뿌릴 때 사용. Vegetation scatter, slope mask, density.
---

# vegetation-distribution

## 목적

경사, 고도, 물, 길을 지키며 겹치지 않는 식생을 배치한다.

## 적용 조건

- 지형 맵
- Blender에서 지면에 식생을 뿌릴 때

## 필요한 입력

- `terrain.vegetation_density`
- 종류별 간격과 최대 경사

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)
- Blender 4.2 이상 (5.2로 시험). 경로는 자동으로 찾거나 `tools.blender`로 지정

## 실행 절차

1. `vegetation_density` 1.0으로 생성한다.
2. 길과 시작점 주변이 비어 있는지 미리보기로 확인한다.
3. 종류별 밀도와 간격은 `VegetationPlacer`의 목록에서 고친다.
4. Blender 장면에서는 `scatter_nodes.py`의 노드 수정자를 쓴다. 저장한 `.blend`에서 값을 계속 바꿀 수 있다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Terrain/VegetationPlacer.cs`
- `Adapters/Blender/scatter_nodes.py`

## 품질 기준

- 같은 종류 사이 최소 간격을 지킨다.
- 경사 한계를 넘는 나무가 없다.
- `budget.objects`가 통과한다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 물체 수 예산 초과 | 밀도를 낮추고 풀은 엔진의 세부 식생(detail)으로 옮긴다. |
| 숲이 균일하다 | 군집 잡음의 대비를 올린다. |

## 사용 예제

```bash
blender --background --factory-startup --python-exit-code 1 --python Adapters/Blender/scatter_nodes.py -- C:/work/forest.blend 1.2 1.0 7
```
