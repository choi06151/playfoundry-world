---
name: voronoi-generation
description: 구역, 군계 조각, 갈라진 바닥을 나눌 때 사용. Voronoi regions, Lloyd relaxation.
---

# voronoi-generation

## 목적

가장 가까운 중심점 기준으로 영역을 나눈다.

## 적용 조건

- 지구·군계 나누기
- 조각 무늬

## 필요한 입력

- 격자 크기, 영역 수, 완화 횟수

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo voronoi --seed 3`으로 `smallest`, `largest`를 본다.
2. `VoronoiRegions.Build(w, h, count, rng, out sites, relax)`를 호출한다.
3. 크기를 고르게 하려면 `relax`를 2~4로 둔다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Vegetation/LSystem.cs` (`VoronoiRegions`)

## 품질 기준

- 모든 영역이 비어 있지 않다.
- 칸마다 가장 가까운 중심점이 주인이다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 경계가 너무 곧다 | 입력 좌표를 잡음으로 흔든다 (`NoiseStack.Warped`). |
| 느리다 | 칸×중심점에 비례한다. 해상도를 낮추고 확대한다. |

## 사용 예제

현재 맵 생성기는 이 함수를 쓰지 않는다. 독립 라이브러리로 제공한다.

```bash
worldstudio algo voronoi --seed 3
```
