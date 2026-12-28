---
name: bsp-dungeon-generation
description: BSP 분할로 방이 고르게 퍼진 던전을 만들 때 사용. BSP, binary space partition.
---

# bsp-dungeon-generation

## 목적

고정 크기 영역을 나눠 방을 배치한다. 타일맵처럼 맵 크기가 먼저 정해질 때 알맞다.

## 적용 조건

- `tilemap_dungeon`의 기본 방식
- 맵 크기가 32×32, 64×64처럼 고정일 때

## 필요한 입력

- `layout.width/height`, `room_count`, `algorithm: "bsp"`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo bsp --seed 5`로 분할을 본다.
2. `layout.algorithm`을 `bsp`로 두고 생성한다.
3. 방 그래프가 Delaunay와 MST로 연결되고 `loop_count`만큼 순환로가 더해진다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/GraphAlgorithms.cs` (`BspTree`)
- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/DungeonGenerators.cs` (`SpaceFirstDungeonGenerator`)

## 품질 기준

- 분할 영역이 겹치지 않고 전체를 덮는다 (`AlgorithmTests`)
- `spec.room_counts` 통과

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 방 수가 모자란다 | 영역이 좁다. `room_count`를 줄이거나 맵을 키운다. |
| 격자처럼 보인다 | 3D 던전에는 `mission_graph`를 쓴다. |

## 사용 예제

```json
"map_type": "tilemap_dungeon", "layout": { "algorithm": "bsp", "width": 32, "height": 32, "room_count": 6 }
```
