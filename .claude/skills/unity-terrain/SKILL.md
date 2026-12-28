---
name: unity-terrain
description: 높이맵을 Unity Terrain으로 옮길 때 사용. TerrainData, splatmap, trees, water.
---

# unity-terrain

## 목적

코어 높이와 엔진 지형의 높이가 같은 Terrain을 만든다.

## 적용 조건

- `map_type: natural_terrain` 맵을 출력할 때

## 필요한 입력

- 산출물 폴더 또는 `map_data.json`

## 필요한 도구

- Unity 6000.3 (URP), `UnityTestProject/` 또는 `unity.project` 설정이 가리키는 프로젝트

## 실행 절차

1. `terrain.resolution`이 2의 거듭제곱+1인지 확인한다.
2. Unity로 출력한다. 구역은 Terrain Layer로, 강은 별도 수면 메시로 만들어진다.
3. `engine_report.json`에서 NavMesh 경로와 시작점 바닥을 확인한다.
4. 레이어 텍스처를 프로젝트의 것으로 바꾼다.

## 관련 스크립트

- `Adapters/Unity/com.worldstudio.unity/Runtime/MapSceneBuilder.cs`
- `Packages/com.worldstudio.core/Runtime/Generators/Terrain/TerrainUtil.cs` (`TerrainWater.RiverSurface`)

## 품질 기준

- 시작점이 지면 위에 있다.
- 강 수면은 `TerrainWater.RiverSurface`를 쓴다. 직접 계산하지 않는다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 좌우가 뒤집힌다 | `heights[z*n+x]` 순서다. Unity의 `SetHeights`는 [z,x] 순서를 받는다. |
| 나무가 너무 많아 느리다 | `vegetation_density`를 낮추거나 LOD가 있는 나무 프리팹을 쓴다. |

## 사용 예제

```bash
worldstudio export --engine unity --input Output/Test_E_Mountain_River
```
