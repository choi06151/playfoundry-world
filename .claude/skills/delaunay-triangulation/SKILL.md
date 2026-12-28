---
name: delaunay-triangulation
description: 방이나 거점 사이의 연결 후보를 만들 때 사용. Delaunay triangulation.
---

# delaunay-triangulation

## 목적

가까운 점끼리만 잇는 후보 그래프를 만든다.

## 적용 조건

- 공간 우선 던전의 복도 후보
- 거점 사이 길 후보

## 필요한 입력

- 점 목록 (x, z)

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)
- delaunator-sharp (MIT, 동봉)

## 실행 절차

1. `worldstudio algo delaunay --seed 3`으로 본다.
2. `GraphAlgorithms.Delaunay(xs, ys)`로 정렬된 간선을 얻는다.
3. `minimum-spanning-tree`로 필수 연결을 고르고 남은 간선에서 순환로를 고른다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/GraphAlgorithms.cs`

## 품질 기준

- 간선 수 ≤ 3n−6
- Gabriel 간선을 모두 포함 (`AlgorithmTests`)

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 점이 일직선이다 | 자동으로 완전 그래프로 대체된다. |

## 사용 예제

```bash
worldstudio algo delaunay --seed 3
```
