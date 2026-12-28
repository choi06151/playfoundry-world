---
name: level-design-fundamentals
description: 레벨을 새로 설계하거나 요청 문장을 level_spec으로 바꿀 때 사용. 의도, 플레이어 능력, 공간 크기, 검증 순서를 정한다. Level design fundamentals, spec writing.
---

# level-design-fundamentals

## 목적

요청을 측정 가능한 레벨 스펙으로 바꾼다. 의도는 사람과 AI가 정하고, 배치는 결정적 알고리즘이 하며, 통과 여부는 검사가 정한다.

## 적용 조건

- 새 레벨 요청을 받았을 때
- 기존 스펙의 숫자에 근거가 없을 때

## 필요한 입력

- 레벨의 목적 한 문장, 맵 타입, 예상 플레이 시간
- 플레이어 프로필: `player_profile_ref` 또는 `player_profile`. 실제 게임 코드에서 잰 값이 가장 좋다
- 카메라 종류

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 목적을 한 문장으로 쓰고 `design_intent`에 넣는다.
2. `worldstudio spec --text "<요청>"`으로 초안을 만들고, 출력된 `assumptions`를 하나씩 확인해 고친다.
3. 플레이어 수치를 먼저 확정한다. 방 크기, 복도 폭, 점프 간격이 모두 여기서 나온다.
4. `worldstudio validate-spec --spec my.json`으로 스키마와 모순을 확인한다.
5. `worldstudio graybox --spec my.json`으로 구조만 만들어 QA를 통과시킨 뒤 장식한다.

## 관련 스크립트

- `src/WorldStudio.Cli/SpecLoader.cs` (초안, 프로필 해석)
- `Packages/com.worldstudio.core/Runtime/Pipeline/StudioPipeline.cs` (`CheckSpec`)

## 품질 기준

- `validate-spec`가 통과한다.
- `player_profile.source`가 `assumed`이면 보고서에 가정이라고 쓴다.
- graybox의 `hard_failures`가 0이다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 키워드 초안이 의도와 다르다 | 초안은 LLM 없는 대체 수단이다. 스펙을 직접 쓴다. |
| "side rooms remain" 오류 | `room_count`를 늘리거나 `critical_path_length`를 줄인다. |
| 점수는 높은데 재미가 없다 | 점수는 같은 스펙의 후보 비교용이다. 사람이 플레이해서 판단한다. |

## 사용 예제

```bash
worldstudio spec --text "다크 판타지 던전, 방 12개, 보스룸, 빠른 대쉬" --out my.json
worldstudio validate-spec --spec my.json
worldstudio graybox --spec my.json
```
