---
name: exploration-design
description: 곁길, 비밀방, 보상으로 탐험 동기를 만들 때 사용. Exploration, optional rooms, secrets, rewards.
---

# exploration-design

## 목적

선택 경로가 항상 무언가로 보답하게 한다.

## 적용 조건

- 필수 경로만 있어 단조로울 때
- `reward.side_rooms`가 0.8 미만일 때

## 필요한 입력

- `level_spec` JSON (스키마 `Schemas/level_spec.schema.json`, 예시 `Templates/Specs/`)
- `layout.branch_count`, `secret_room_count`, `treasure_room_count`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 곁길 수를 필수 방의 1/3~1/2로 잡는다.
2. 비밀방은 1개로 시작한다. 비밀문은 `doors[].kind = "secret"`으로 표시된다.
3. 생성 후 README의 방 표에서 곁방마다 보상이 있는지 본다.
4. 목적 있는 탐험은 `directed` 레이아웃의 `notes`에 이유를 적는다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Gameplay/GameplayStage.cs` (보상 등급, 자원)

## 품질 기준

- `reward.side_rooms` ≥ 0.8
- 비밀방 없이도 목표에 도달할 수 있다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 비밀방을 아무도 못 찾는다 | 엔진에서 비밀문에 균열이나 빛 단서를 추가한다. 단서 연출은 자동 생성되지 않는다. |
| 곁길이 모두 전투방이다 | `gameplay.difficulty_curve`를 `wave`로 바꾸고 `treasure_room_count`를 늘린다. |

## 사용 예제

```json
"layout": { "branch_count": 4, "secret_room_count": 1, "treasure_room_count": 2 }
```
