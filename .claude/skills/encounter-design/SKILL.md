---
name: encounter-design
description: 적 종류, 위협 예산, 배치 거리를 설계할 때 사용. Encounter design, enemy placement, threat budget.
---

# encounter-design

## 목적

방 크기와 난이도에 맞는 적 조합을 배치하고, 입장 즉시 공격받는 상황을 막는다.

## 적용 조건

- 전투방을 채울 때
- 게임의 실제 적 목록이 있을 때

## 필요한 입력

- 적 목록 `gameplay.enemies`: id, role, threat, health, damage_per_second, speed, radius, attack_range, min_progress

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 게임의 적을 `EnemyArchetype` 형식으로 옮긴다. role은 melee, ranged, charger, tank, swarm, flyer 중 하나다.
2. 가장 약한 적을 `threat` 1로 두고 나머지를 비례로 매긴다.
3. 뒤에 나와야 하는 적은 `min_progress`를 준다.
4. 생성 후 `encounter.*` 검사와 `playtest`의 combat 봇 결과를 본다. combat 봇은 수치 모델이며 합격을 정하지 않는다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Gameplay/GameplayStage.cs` (`Fight`)
- `Packages/com.worldstudio.core/Runtime/Playtest/PlaytestRunner.cs` (`Combat`)

## 품질 기준

- `encounter.entry_distance` ≥ 4 m, `encounter.spawn_distance` ≥ 6 m
- 한 전투에 적 종류 3개 이하
- `encounter.budget_fill` ≥ 0.55

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 큰 적이 방에 끼인다 | `enemy.mobility`가 알려 준다. 반지름을 확인하거나 방을 키운다. |
| 적이 너무 적다 | `threat` 값이 예산보다 크다. 약한 적을 하나 추가한다. |

## 사용 예제

```json
"gameplay": { "enemies": [
  { "id": "skeleton", "role": "melee", "threat": 1, "health": 40, "damage_per_second": 6 },
  { "id": "archer", "role": "ranged", "threat": 1.5, "health": 30, "attack_range": 9, "min_progress": 0.2 },
  { "id": "knight", "role": "tank", "threat": 3, "health": 150, "radius": 0.6, "min_progress": 0.5 }
] }
```
