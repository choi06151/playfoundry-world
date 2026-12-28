---
name: player-flow
description: 동선, 병목, 되돌아가기, 플레이 시간을 점검하거나 고칠 때 사용. Player flow, pacing of movement, choke points.
---

# player-flow

## 목적

플레이어가 막히거나 헤매지 않고 앞으로 나아가게 한다.

## 적용 조건

- 경로가 좁거나 되돌아가는 구간이 길 때
- `path.*` 또는 `playtime.*` 검사가 경고일 때

## 필요한 입력

- 평가할 산출물 폴더 또는 `map_data.json`
- 플레이어 프로필: `player_profile_ref` 또는 `player_profile`. 실제 게임 코드에서 잰 값이 가장 좋다

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio playtest --input <폴더>`를 실행해 봇별 시간과 거리, 멈춘 횟수를 본다.
2. `Preview/playtest.png`의 경로선에서 급회전과 왕복 구간을 찾는다.
3. 왕복이 길면 `layout.loop_count`를 1 늘려 순환로를 만든다.
4. 폭이 좁으면 `layout.corridor_width`를 늘린다.
5. 다시 생성하고 `compare`로 전후를 비교한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Playtest/PlaytestRunner.cs`
- `Packages/com.worldstudio.core/Runtime/Validation/MapValidator.cs` (`path.min_width`, `path.comfort_width`, `playtime.ratio`)

## 품질 기준

- `path.comfort_width`: 캐릭터 두 명의 폭 이상
- 모든 봇의 `stuck`이 0
- `playtime.ratio` 0.6~1.5 (정적 추정값)

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 봇이 방 안에서 멈춘다 | 단단한 소품이 길을 막았다. `repair`를 실행하거나 `prop_density`를 낮춘다. |
| 순환로를 늘려도 그대로다 | 방 연결 수 상한(4) 때문이다. `branch_count`를 줄인다. |

## 사용 예제

```bash
worldstudio playtest --input Output/Ancient_Dungeon --json
worldstudio compare --input Output
```
