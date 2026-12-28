---
name: minimum-spanning-tree
description: 모든 방을 최소 길이로 연결할 때 사용. MST, Kruskal.
---

# minimum-spanning-tree

## 목적

최소 비용으로 전체 연결을 보장하고, 일부 간선을 되돌려 순환로를 만든다.

## 적용 조건

- 방 연결
- 길, 강, 전선 네트워크

## 필요한 입력

- 정렬된 간선 목록

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo mst --seed 3`으로 본다 (금색이 트리).
2. `GraphAlgorithms.MinimumSpanningTree(n, sorted, unused)`를 호출한다.
3. `unused`에서 짧고 우회 효과가 큰 간선을 `loop_count`개 추가한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/GraphAlgorithms.cs`

## 품질 기준

- 길이가 Prim 알고리즘 결과와 같다 (`AlgorithmTests`)
- 간선 수 = n−1

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 막다른 길이 많다 | `loop_count`를 늘린다. |
| 간선이 n−1보다 적다 | 입력 그래프가 끊겼다. Delaunay 후보를 다시 만든다. |

## 사용 예제

```bash
worldstudio algo mst --seed 3
```
