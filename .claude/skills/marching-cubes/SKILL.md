---
name: marching-cubes
description: 복셀이나 밀도장을 매끈한 메시로 바꿀 때 사용. Marching cubes, isosurface.
---

# marching-cubes

## 목적

닫힌 표면 메시를 청크 단위로 만든다.

## 적용 조건

- 매끈한 동굴과 지형
- `voxel.mesher: "marching_cubes"`

## 필요한 입력

- `VoxelVolume`, 청크 좌표

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo marching_cubes --seed 2`로 `.obj`를 만든다.
2. 스펙의 `voxel.mesher`를 바꾸고 생성한다.
3. 이동 검증은 복셀 격자 기준이다. 매끈한 면의 충돌은 엔진에서 다시 확인한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Voxel/VoxelMeshers.cs` (`MarchingCubes`)

## 품질 기준

- 열린 모서리 0 (`VoxelTests`)
- 청크 경계가 이어진다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 블록보다 삼각형이 많다 | 평지 위주 맵은 `greedy`를 쓴다. |
| 면이 뒤집힌다 | 왼손 좌표계 기준이다. OBJ 내보내기처럼 Z와 감는 방향을 뒤집는다. |

## 사용 예제

```json
"voxel": { "mesher": "marching_cubes", "chunk_size": 16 }
```
