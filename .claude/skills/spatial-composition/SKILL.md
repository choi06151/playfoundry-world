---
name: spatial-composition
description: 방 크기, 층 높이, 기둥, 복도 비율을 정할 때 사용. Spatial composition, room metrics, scale.
---

# spatial-composition

## 목적

캐릭터 능력에 비례하는 공간 크기와 대비(좁음과 넓음, 낮음과 높음)를 만든다.

## 적용 조건

- 공간이 너무 넓거나 답답할 때
- 대쉬나 점프 수치를 바꿨을 때

## 필요한 입력

- 플레이어 프로필: `player_profile_ref` 또는 `player_profile`. 실제 게임 코드에서 잰 값이 가장 좋다
- `layout.room_min/max`, `max_elevation_change`, `wall_height`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 전투방 한 변의 기준은 max(2×대쉬 거리+4, 1.5×이동 속도+4) m, 9~22 m로 제한된다. `room_min/max`가 0이면 이 값을 쓴다.
2. 층 차이는 1~2 m로 시작한다. 경사로가 자동으로 생긴다.
3. `Graybox/graybox.png`에서 연속된 방의 크기가 서로 다른지 본다.
4. 값을 덮어쓸 때는 `room_min/max`를 셀 단위로 준다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/MissionGrammar.cs` (`RoomSizing`)
- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/DungeonAssembler.cs`

## 품질 기준

- `encounter.room_area`: 기준 면적 미만의 전투방 0
- `camera.occlusion` ≤ 0.25

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 방이 겹치거나 생성 실패 | `room_max`를 줄이거나 `loop_count`를 낮춘다. |
| 계단이 너무 가파르다 | `max_elevation_change`를 낮추거나 `player_profile.step_height`를 확인한다. |

## 사용 예제

```json
"layout": { "cell_size": 1, "max_elevation_change": 1.5, "wall_height": 3.5 }
```
