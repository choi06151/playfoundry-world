---
name: hydraulic-erosion
description: 지형에 물길과 퇴적을 넣을 때 사용. Hydraulic erosion, droplets, thermal.
---

# hydraulic-erosion

## 목적

물방울 시뮬레이션으로 골짜기와 퇴적지를 만든다.

## 적용 조건

- 잡음 지형이 인공적으로 보일 때

## 필요한 입력

- `terrain.erosion_droplets`, 해상도

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo erosion --seed 1`로 전후를 비교한다 (왼쪽 전, 오른쪽 후).
2. 257 해상도에서 6만 방울로 시작한다.
3. 해상도를 두 배로 올리면 방울 수를 네 배로 올린다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Terrain/HydraulicErosion.cs`

## 품질 기준

- `terrain.relief` ≥ 15 m 유지
- 길 경사가 플레이어 한계 이하 (`TerrainTests`)

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 산이 뭉개진다 | 방울 수를 줄인다. |
| 느리다 | 방울 수에 비례한다. 초안은 1만으로 만든다. |

## 사용 예제

```json
"terrain": { "resolution": 257, "erosion_droplets": 60000 }
```
