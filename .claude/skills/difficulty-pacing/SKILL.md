---
name: difficulty-pacing
description: 난이도 곡선과 전투·휴식 리듬을 조정할 때 사용. Difficulty curve, pacing, checkpoints.
---

# difficulty-pacing

## 목적

긴장과 이완이 번갈아 오고, 난이도가 갑자기 뛰지 않게 한다.

## 적용 조건

- 전투가 연달아 나올 때
- `pacing.*`, `checkpoint.spacing`이 경고일 때

## 필요한 입력

- `gameplay.difficulty` (0~1), `difficulty_curve` (rising, wave, flat), 목표 시간

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 로그라이트에는 `wave`, 튜토리얼에는 `rising`을 쓴다.
2. `difficulty` 0.5에서 시작해 플레이 결과로 조정한다.
3. `QA/gameplay_report.json`에서 `pacing.alternation`, `pacing.spike`를 본다.
4. 같은 구조로 난이도만 바꾸려면 MCP `place_encounters`에 `difficulty`를 준다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Gameplay/GameplayStage.cs` (`FillIntensity`)

## 품질 기준

- `pacing.alternation` ≥ 0.6 (던전)
- `pacing.spike` ≤ 1.8
- `checkpoint.spacing` ≤ 5

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 전투가 너무 쉽다/어렵다 | 적 수치가 게임과 다르다. `gameplay.enemies`에 실제 체력과 DPS를 넣는다. |
| `playtime.ratio`가 낮다 | 방 수를 늘리거나 목표 시간을 낮춘다. 추정식은 실측이 아니다. |

## 사용 예제

```json
"gameplay": { "difficulty": 0.55, "difficulty_curve": "wave", "target_playtime_minutes": 12 }
```
