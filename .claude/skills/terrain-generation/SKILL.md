---
name: terrain-generation
description: 산, 강, 섬, 평원 지형을 생성하거나 조정할 때 사용. Heightmap terrain, rivers, trails.
---

# terrain-generation

## 목적

걸어서 완주할 수 있는 지형을 만든다. 높이, 침식, 강, 등산로, 랜드마크를 한 번에 만든다.

## 적용 조건

- `map_type: natural_terrain`
- 야외 레벨이 필요할 때

## 필요한 입력

- `terrain.preset`: mountain_river, island, plains, forest_hills
- `resolution` (2의 거듭제곱+1), `size_meters`, `max_height`, `river_count`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 템플릿 `natural_terrain`에서 시작해 `resolution` 129로 초안을 만든다.
2. `Preview/`의 지도에서 강과 길, 봉우리를 확인한다.
3. `terrain.relief`와 길 경사 검사를 통과하면 257 이상으로 올린다.
4. 엔진 출력은 `unity-terrain`을 따른다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Terrain/TerrainGenerator.cs`, `HeightmapGenerator.cs`, `RiverCarver.cs`, `TrailBuilder.cs`
- `Tests/WorldStudio.Tests/TerrainTests.cs`

## 품질 기준

- 시작점에서 목표까지 길이 이어진다.
- `terrain.relief`가 기준 이상
- 강 수면은 하류로 갈수록 낮아진다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 강이 만들어지지 않는다 | 근원지로 쓸 만한 곳이 없을 때다. `history`에 기록된다. `river_count`를 줄이거나 seed를 바꾼다. |
| 길이 너무 가파르다 | `max_height`를 낮추거나 `size_meters`를 키운다. |

## 사용 예제

```json
"map_type": "natural_terrain",
"terrain": { "preset": "mountain_river", "resolution": 257, "size_meters": 256, "max_height": 60, "river_count": 1 }
```
