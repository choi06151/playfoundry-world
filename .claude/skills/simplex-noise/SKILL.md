---
name: simplex-noise
description: 방향성 무늬가 적은 2D·3D 잡음이 필요할 때 사용. OpenSimplex2, 3D density.
---

# simplex-noise

## 목적

지형, 동굴 밀도, 도메인 워프에 쓰는 기본 잡음.

## 적용 조건

- 3D 밀도장(동굴, 오버행)
- 능선처럼 방향성이 드러나면 안 되는 지형

## 필요한 입력

- 파장, 옥타브, 필요하면 워프 진폭

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo simplex --seed 2`와 `perlin` 결과를 비교한다.
2. 능선은 `NoiseStack.Ridged`, 휜 형태는 `.Warped(...)`를 쓴다.
3. 3D는 `At(x, y, z)`를 쓴다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Terrain/NoiseStack.cs`
- `Packages/com.worldstudio.core/Runtime/Generators/Voxel/VoxelWorldGenerator.cs` (3D 사용 예)

## 품질 기준

- 청크 하나만 생성해도 전체 생성과 같은 값 (`VoxelTests`)

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| Unity와 .NET 결과가 다르다 | float나 삼각함수를 비교에 쓰지 않는다. double 이식본만 쓴다. |

## 사용 예제

```bash
worldstudio algo simplex --seed 2
```
