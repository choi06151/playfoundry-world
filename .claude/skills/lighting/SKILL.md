---
name: lighting
description: 길 안내, 위험, 보상을 빛으로 구분하고 조명 예산을 지킬 때 사용. Level lighting, guidance, light budget.
---

# lighting

## 목적

플레이어가 갈 곳을 빛으로 알게 하고, 필수 경로에 어두운 방이 없게 한다.

## 적용 조건

- `lighting.*` 검사가 실패할 때
- 스타일을 바꿨을 때

## 필요한 입력

- `environment.time_of_day`: dawn, day, dusk, night, interior
- 스타일의 `path_light`, `reward_light`, `danger_light`, `landmark_light`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)
- Unity 6000.3 (URP), `UnityTestProject/` 또는 `unity.project` 설정이 가리키는 프로젝트

## 실행 절차

1. 스타일의 네 가지 빛 색을 서로 구분되게 정한다.
2. 생성하고 `lighting.critical_rooms`, `lighting.present`, `budget.lights`를 본다.
3. Unity로 출력해 `Preview/Unity/`의 스크린샷에서 실제 밝기를 확인한다.
4. 어두우면 스타일의 `exposure`를 0.1씩 올린다. 조명 수를 늘리는 것은 그다음이다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Placement/EnvironmentStage.cs`
- `Adapters/Unity/com.worldstudio.unity/Runtime/MapSceneBuilder.Content.cs`

## 품질 기준

- 필수 방마다 조명 1개 이상
- `budget.lights`가 통과한다.
- 밝기 판단은 엔진 스크린샷으로 한다. 데이터만으로 판단하지 않는다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 엔진에서 검게 보인다 | 주변광과 `exposure`를 확인한다. URP 추가 조명 수 한도도 본다. |
| 모바일에서 조명이 잘린다 | `mobile` 예산은 실시간 조명 8개다. 나머지는 굽거나 발광 재질로 바꾼다. |

## 사용 예제

```json
"environment": { "style_profile": "dark_fantasy", "time_of_day": "interior" }
```
