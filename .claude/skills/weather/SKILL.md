---
name: weather
description: 안개, 비, 눈, 재를 분위기와 시야에 맞게 정할 때 사용. Weather, fog, visibility.
---

# weather

## 목적

분위기를 바꾸면서 전투와 이동에 필요한 시야를 지킨다.

## 적용 조건

- 야외 맵
- 분위기를 바꾸고 싶을 때

## 필요한 입력

- `environment.weather`: clear, rain, snow, ash, mist

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)
- Unity 6000.3 (URP), `UnityTestProject/` 또는 `unity.project` 설정이 가리키는 프로젝트

## 실행 절차

1. 날씨를 지정하고 `decorate`를 다시 실행한다.
2. `map_data.json`의 `lighting.fog_density`를 본다.
3. 시야를 계산한다. 지수제곱 안개에서 가시도 5%가 되는 거리는 약 1.73/밀도 m다. 원거리 적의 사거리보다 길어야 한다.
4. 엔진 스크린샷으로 확인한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Placement/EnvironmentStage.cs` (`LightingSetup`)

## 품질 기준

- 랜드마크가 안개에 완전히 묻히지 않는다.
- 낙하 위험이 있는 파쿠르에서는 `clear`를 기본으로 한다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 비나 눈 입자가 보이지 않는다 | 스튜디오는 안개와 색만 바꾼다. 입자 효과는 엔진에서 추가한다. |
| 원거리 적이 안 보이는데 맞는다 | 안개 밀도를 낮추거나 `attack_range`를 줄인다. |

## 사용 예제

```json
"environment": { "time_of_day": "dusk", "weather": "mist" }
```
