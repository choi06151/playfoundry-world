---
name: critical-path
description: 시작에서 목표까지의 필수 경로와 잠금·열쇠 순서를 설계하고 진행 불가가 없는지 증명할 때 사용. Critical path, lock and key, softlock.
---

# critical-path

## 목적

필수 경로의 길이와 순서를 정하고, 어떤 순서로 플레이해도 진행이 막히지 않음을 확인한다.

## 적용 조건

- 던전과 선형 레벨의 뼈대를 잡을 때
- 열쇠, 퍼즐 문, 일방통행이 있을 때

## 필요한 입력

- `level_spec` JSON (스키마 `Schemas/level_spec.schema.json`, 예시 `Templates/Specs/`)
- `layout.critical_path_length`, `lock_count`, `boss_room_count`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 필수 방 수를 전체의 50~60%로 잡는다. 0이면 자동이다.
2. 잠금 하나마다 곁방 하나가 필요하다: 곁방 수 ≥ 잠금 + 상점 + 보상방.
3. 생성 후 `Source/layout_graph.json`의 `critical_path`와 `Source/generation_config.json`의 `history`를 읽는다.
4. `QA/navigation_report.json`의 `goal.reachable`(아이템 획득 순서)과 `softlock.free`를 확인한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/MissionGrammar.cs`
- `Packages/com.worldstudio.core/Runtime/Validation/Progression.cs` (위치×보유 아이템 전수 탐색)

## 품질 기준

- `goal.reachable`, `softlock.free` 모두 `pass`. `unknown`은 통과가 아니다.
- 열쇠가 자기 문 뒤에 있지 않다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 열쇠가 닿지 않는 곳에 있다 | `map_data.json`을 손으로 고친 경우다. `evaluate`로 위치를 찾아 되돌린다. |
| 낙하 구간에서 softlock | 되돌아오는 계단이나 순환로를 추가한다. |

## 사용 예제

```json
"layout": { "room_count": 15, "critical_path_length": 8, "lock_count": 1, "shop_count": 1, "treasure_room_count": 1, "secret_room_count": 1 }
```
