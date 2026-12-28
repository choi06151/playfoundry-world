---
name: poisson-disk-sampling
description: 겹치지 않고 자연스럽게 흩뿌릴 때 사용. Poisson disk sampling, blue noise.
---

# poisson-disk-sampling

## 목적

최소 거리를 지키는 고른 분포를 만든다.

## 적용 조건

- 나무, 바위, 소품, 스폰 후보

## 필요한 입력

- 영역 크기, 최소 거리, 선택적으로 밀도 함수

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo poisson --seed 1`로 `closest_pair`가 최소 거리 이상인지 본다.
2. `PoissonDisk.Sample(w, h, minDist, rng, density)`를 호출한다. 결과의 X는 x, **Z는 y**다.
3. 크기가 다른 물체는 `SampleVariable`을 쓴다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Placement/PoissonDisk.cs`

## 품질 기준

- 가장 가까운 쌍 ≥ 최소 거리

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 밀도가 낮은 곳이 텅 빈다 | 밀도 함수의 최솟값을 0.05로 둔다. |
| 점이 너무 많다 | `maxPoints`를 준다. |

## 사용 예제

```csharp
var trees = PoissonDisk.Sample(256, 256, 4, rng, (x, z) => forest.At01(x, z));
```
