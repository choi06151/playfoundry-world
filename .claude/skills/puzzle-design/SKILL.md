---
name: puzzle-design
description: 레버, 순서, 열쇠 연쇄 퍼즐을 만들고 풀 수 있음을 증명할 때 사용. Puzzle design, state space search.
---

# puzzle-design

## 목적

항상 풀리고, 어떤 조작을 해도 막다른 상태가 없는 퍼즐을 만든다.

## 적용 조건

- `gameplay.puzzle_enabled`가 true일 때
- 손으로 만든 퍼즐을 검증할 때

## 필요한 입력

- 퍼즐 종류: lever_toggle, sequence, key_chain
- 난이도 0~1

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo puzzle --variant sequence --seed 4`로 퍼즐 하나를 본다.
2. `dead_states`가 0인지 확인한다.
3. 스펙에서 `gameplay.puzzle_enabled`를 켜고 생성한다.
4. `QA/gameplay_report.json`의 `puzzle.solvable.*`, `puzzle.accessible.*`를 확인한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Gameplay/PuzzleGenerator.cs` (`PuzzleSolver.Analyse`)

## 품질 기준

- `reachable_states`가 전부 해답에 도달한다.
- 조작 장치가 모두 문 앞쪽에 있다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 풀리지만 막다른 상태가 있다 | 되돌리는 동작(리셋 레버)을 추가한다. |
| 변수가 많아 느리다 | 변수는 16개까지다. 퍼즐을 둘로 나눈다. |

## 사용 예제

```bash
worldstudio algo puzzle --variant key_chain --seed 2 --json
```
