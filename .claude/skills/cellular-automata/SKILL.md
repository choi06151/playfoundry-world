---
name: cellular-automata
description: 세포 자동자로 자연 동굴을 만들 때 사용. Cellular automata, caves.
---

# cellular-automata

## 목적

잡음에서 유기적인 동굴을 만들고, 끊긴 공간을 이어 플레이 가능하게 한다.

## 적용 조건

- `map_type: cave`

## 필요한 입력

- `layout.width/height`, seed

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo cellular_automata --seed 3`으로 `regions`와 `open_share`를 본다.
2. `worldstudio generate --spec cave`를 실행한다. 작은 틈은 메우고 떨어진 방은 터널로 잇는다.
3. `grid.isolated_cells`가 0인지 확인한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/GraphAlgorithms.cs` (`CellularAutomata`)
- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/DungeonGenerators.cs` (`CaveGenerator`)

## 품질 기준

- 열린 비율 0.25 이상
- `path.min_width` 통과

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 통로가 한 칸으로 좁다 | `Widen` 단계가 넓힌다. 그래도 좁으면 맵을 키운다. |
| 소품이 통로를 막는다 | `KeepOpen` 단계가 제거한다. |

## 사용 예제

```bash
worldstudio generate --spec cave --seed 11
```
