---
name: wave-function-collapse
description: WFC로 규칙에 맞는 타일맵을 생성하거나 타일셋을 만들 때 사용. Wave function collapse, DeBroglie.
---

# wave-function-collapse

## 목적

소켓 규칙을 만족하는 타일 배열을 만든다. 연결 제약으로 모든 열린 칸이 이어진다.

## 적용 조건

- `map_type: tilemap_wfc`
- 사람이 만든 타일 규칙을 넓은 맵에 적용할 때

## 필요한 입력

- 타일셋 JSON (`Templates/Tilemaps/`): 타일의 패턴, 소켓, 가중치
- 가로·세로 타일 수

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)
- DeBroglie 2.1.0 (MIT, 동봉)

## 실행 절차

1. `worldstudio algo wfc --variant dungeon_paths --seed 3`으로 타일셋을 단독 실행한다.
2. `backtracks`와 `attempts`가 크면 규칙이 너무 빡빡하다.
3. 스펙의 `tilemap.tile_set`에 id를 지정하고 `generate`한다.
4. 경고가 있으면 가중치를 조정한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Tilemap/WfcSolver.cs`
- `Packages/com.worldstudio.core/Runtime/Generators/Tilemap/WfcTilemapGenerator.cs`

## 품질 기준

- 이웃 소켓이 모두 일치한다 (`TilemapTests`)
- 모든 열린 칸이 연결된다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 모순으로 실패한다 | 막다른 끝 타일과 빈 타일을 추가하고 가중치를 낮게 준다. |
| 큰 맵이 느리다 | 연결 제약의 비용은 면적에 대해 급히 늘어난다. 80×60을 넘기지 않는다. |

## 사용 예제

```bash
worldstudio generate --spec tilemap_wfc --seed 7
```
