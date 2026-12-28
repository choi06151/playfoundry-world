---
name: perlin-noise
description: 부드러운 높이나 밀도 변화가 필요할 때 사용. Perlin noise, fBm.
---

# perlin-noise

## 목적

seed로 재현되는 연속 잡음을 만든다.

## 적용 조건

- 완만한 언덕, 밀도 지도, 습도 지도

## 필요한 입력

- 파장(가장 큰 형태의 크기, m), 옥타브, 게인

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)
- FastNoiseLite (MIT, double 이식본)

## 실행 절차

1. `worldstudio algo perlin --seed 2`로 모양을 본다.
2. 코드에서 `NoiseStack.Perlin(seed, "이름", 파장, 옥타브)`를 만든다. 용도마다 이름을 다르게 준다.
3. `At01(x, z)`로 0~1 값을 읽는다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Terrain/NoiseStack.cs`

## 품질 기준

- 같은 seed와 이름은 항상 같은 값
- 파장이 캐릭터 폭의 10배 이상

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 격자 방향 무늬가 보인다 | `simplex-noise`나 `Warped`를 쓴다. |
| 층마다 같은 무늬 | 이름을 다르게 준다. |

## 사용 예제

```csharp
var moisture = NoiseStack.Perlin(seed, "moisture", 120, 3);
double m = moisture.At01(x, z);
```
