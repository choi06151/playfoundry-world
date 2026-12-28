---
name: boss-arena-design
description: 보스전 공간과 공격 패턴의 회피 가능성을 설계할 때 사용. Boss arena, telegraph, dodge analysis.
---

# boss-arena-design

## 목적

모든 공격을 예고를 보고 피할 수 있으면서도 빈 상자가 아닌 아레나를 만든다.

## 적용 조건

- `boss_arena` 맵
- 던전의 보스방 공격을 정할 때

## 필요한 입력

- 플레이어 프로필: `player_profile_ref` 또는 `player_profile`. 실제 게임 코드에서 잰 값이 가장 좋다 (대쉬 거리, 시간, 무적 시간)
- `arena.shape`, `pillar_count`, `attacks[]`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 공격마다 shape(circle, cone, line, ring), range, size, telegraph_seconds, active_seconds를 적는다.
2. 예고 시간은 반응 0.35초를 뺀 뒤에도 공격 범위를 벗어날 만큼 준다.
3. `worldstudio generate --spec boss_arena`를 실행하고 `boss.dodge_dash.*`, `boss.dodge_run.*`를 본다.
4. 실패한 공격은 수리 단계가 예고 시간을 최대 1.8초까지 늘린다. 게임 쪽 수치에도 같은 값을 반영한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Arena/ArenaGenerator.cs` (`DodgeAnalysis`)

## 품질 기준

- 대쉬 가능 시 회피율 ≥ 0.9, 대쉬 대기 중 ≥ 0.35 (정적 추정)
- `boss.open_ratio` 0.6~0.97
- `boss.camera_fit` ≤ 2 화면

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 회피율이 낮다 | range를 줄이거나 예고를 늘린다. 기둥 근처만 낮으면 `pillar_count`를 줄인다. |
| 화면 밖에서 공격이 온다 | 카메라 거리를 늘리거나 화면 밖 표시를 게임에 추가한다. |

## 사용 예제

```bash
worldstudio generate --spec boss_arena --seed 33
```

```json
"arena": { "shape": "cathedral", "pillar_count": 8, "attacks": [ { "id": "slam", "shape": "circle", "range": 5, "telegraph_seconds": 0.9, "damage": 30 } ] }
```
