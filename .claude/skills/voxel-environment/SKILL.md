---
name: voxel-environment
description: 청크 기반 복셀 월드를 만들 때 사용. Voxel world, chunks, caves, greedy meshing.
---

# voxel-environment

## 목적

청크 경계가 이어지고 갇히는 곳이 없는 복셀 월드를 만든다.

## 적용 조건

- `map_type: voxel_world`

## 필요한 입력

- `voxel.chunks_x/y/z`, `chunk_size`, `sea_level`, `mesher`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 템플릿 `voxel_world`를 복사한다.
2. 청크 수를 정한다. 기본 6×4×6은 96×64×96 블록이다.
3. 생성 후 `voxel.chunks_complete`, `softlock.free`를 확인한다.
4. 삼각형 수가 예산을 넘으면 `mesher`를 `greedy`로 둔다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Voxel/VoxelGenerator.cs`, `VoxelMeshers.cs`
- `Packages/com.worldstudio.core/Runtime/Navigation/VoxelNav.cs`
- `Tests/WorldStudio.Tests/VoxelTests.cs`

## 품질 기준

- 이웃 청크를 따로 만들어도 경계 면이 일치한다.
- `softlock.free`: 떨어져도 빠져나올 수 있다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 구덩이에 갇힌다 | 생성기가 바닥을 올린다(`FillTraps`). 손으로 고친 맵은 다시 `evaluate`한다. |
| 멀리서 이음새가 반짝인다 | 탐욕 메싱의 T 접점이다. 문제가 되면 `marching_cubes`나 면 단위 메싱을 쓴다. |

## 사용 예제

```json
"map_type": "voxel_world",
"voxel": { "chunks_x": 6, "chunks_y": 4, "chunks_z": 6, "chunk_size": 16, "mesher": "greedy" }
```
