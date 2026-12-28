---
name: performance-optimization
description: 삼각형, 드로우 콜, 조명, 충돌체 예산을 정하고 줄일 때 사용. Performance budget, batching, measured vs estimated.
---

# performance-optimization

## 목적

목표 기기의 예산 안에 들게 하고, 추정값과 측정값을 구분해 보고한다.

## 적용 조건

- `budget.*` 검사가 실패할 때
- 모바일로 출력할 때

## 필요한 입력

- `performance.target_hardware_profile`: midrange_pc, mobile, high_end_pc
- 또는 `performance.budget` 직접 지정

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)
- Unity 6000.3 (URP), `UnityTestProject/` 또는 `unity.project` 설정이 가리키는 프로젝트

## 실행 절차

1. 프로필을 고르고 생성한다.
2. `QA/performance_report.json`에서 넘은 항목을 본다. 이 값은 정적 추정이다.
3. 물체 수, 조명, 삼각형 순서로 줄인다: `prop_density`, 스타일의 조명, `mesher`.
4. Unity로 출력해 `engine_report.json`의 실제 개수를 비교한다.
5. 프레임 시간은 목표 기기의 빌드에서 잰다. 에디터 값은 참고용이다.

## 관련 스크립트

- `Profiles/Performance/*.json`
- `Packages/com.worldstudio.core/Runtime/Validation/MapValidator.cs` (`budget.*`)

## 품질 기준

- `budget.*` 전부 통과
- 보고서에서 추정과 측정이 섞이지 않는다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 추정 드로우 콜이 실제와 다르다 | 엔진의 배칭을 모른다. 엔진 측정값을 우선한다. |
| 물체를 줄였는데 빈약해 보인다 | 작은 소품을 묶은 조각 하나로 바꾼다. |

## 사용 예제

```json
"target_platform": "mobile",
"performance": { "target_fps": 60, "target_hardware_profile": "mobile" }
```
