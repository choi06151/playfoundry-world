---
name: biome-design
description: 온도, 습도, 높이로 생태 구역을 나눌 때 사용. Biomes, climate, blending.
---

# biome-design

## 목적

구역마다 다른 지면, 식생, 색을 가지되 경계가 자연스럽게 이어지게 한다.

## 적용 조건

- 지형 또는 복셀 맵에 구역이 필요할 때

## 필요한 입력

- 지형 스펙
- 구역별 식생 규칙

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 맵을 생성하고 `map_data.json`의 `terrain.biome_names`와 미리보기 색을 본다.
2. 구역 하나가 지나치게 크면 `sea_level`과 `max_height`를 바꾼다. 구역은 높이와 습도에서 나온다.
3. 새 구역은 `BiomeGenerator`에 규칙을, `VegetationPlacer`에 식생 목록을 추가한다.
4. 테스트에 새 구역이 실제로 나타나는지 확인하는 항목을 추가한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Terrain/BiomeGenerator.cs`, `VegetationPlacer.cs`
- `Packages/com.worldstudio.core/Runtime/Generators/Voxel/VoxelBiome.cs`

## 품질 기준

- 필요한 구역이 모두 나타난다.
- 물속이나 절벽에 나무가 없다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 눈이 없다 | `max_height`가 낮다. 설선보다 높은 봉우리가 필요하다. |
| 경계가 직선이다 | 습도 잡음의 주파수를 올린다. |

## 사용 예제

```json
"terrain": { "preset": "mountain_river", "max_height": 80, "sea_level": 8, "vegetation_density": 1.2 }
```
