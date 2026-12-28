---
name: landmark-design
description: 방향을 알려 주는 랜드마크를 배치할 때 사용. Landmarks, wayfinding, sightlines.
---

# landmark-design

## 목적

플레이어가 자기 위치와 목적지를 알 수 있게 한다.

## 적용 조건

- 길을 잃기 쉬운 넓은 맵
- `landmark.visibility` 경고

## 필요한 입력

- 스타일 프로필의 `landmark_prop`, 지형의 `terrain.landmark_count`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 던전은 보스방과 큰 휴식·탐험방에 랜드마크가 자동 배치된다.
2. 지형은 `landmark_count`를 3~5로 둔다. 능선과 시야를 고려해 위치가 정해진다.
3. `QA/visual_report.md`에서 `landmark.visibility`를 확인한다.
4. 스타일마다 실루엣이 다른 `landmark_prop`을 지정한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Terrain/LandmarkFinder.cs`
- `Packages/com.worldstudio.core/Runtime/Validation/MapValidator.cs` (`landmark.visibility`)

## 품질 기준

- 주 경로의 15% 이상에서 랜드마크가 보인다 (정적 시선 추정)

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 굽은 실내라 보이지 않는다 | 실내에서는 정상일 수 있다. 조명으로 유도한다. |
| 랜드마크가 길을 막는다 | 경로 보호 단계가 제거한다. `history`를 확인한다. |

## 사용 예제

```json
"terrain": { "preset": "mountain_river", "landmark_count": 4 }
```
