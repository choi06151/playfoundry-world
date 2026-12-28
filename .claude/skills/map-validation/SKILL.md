---
name: map-validation
description: 맵을 검사하고 실패 원인을 찾아 고칠 때 사용. Map QA, validation, repair loop.
---

# map-validation

## 목적

맵이 끝까지 진행 가능하다는 증거를 남기고, 실패는 자동 수리나 원인 역할에게 넘긴다.

## 적용 조건

- 생성, 수정, 수작업 편집 뒤 항상

## 필요한 입력

- 산출물 폴더 또는 `map_data.json`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio evaluate --input <폴더>`를 실행한다.
2. `hard`가 true인 실패부터 본다. `unknown`은 통과가 아니다.
3. `repair`를 실행한다. 점수가 실제로 나아진 수정만 남는다.
4. 남은 실패는 검사 이름으로 담당을 찾는다: `encounter.*`는 전투, `props.*`는 환경, `budget.*`는 최적화.
5. `worldstudio playtest`로 봇을 돌리고, 엔진 출력 후 `engine_report.json`을 확인한다.
6. 사람이 플레이한다. 재미는 자동으로 측정하지 않는다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Validation/MapValidator.cs`, `Progression.cs`
- `Packages/com.worldstudio.core/Runtime/Pipeline/Repair.cs`
- `Tests/WorldStudio.Tests/PipelineTests.cs` (`ValidatorNegativeTests`)

## 품질 기준

- 필수 검사 실패 0, `unknown` 0
- 각 값에 근거 종류가 있다: computed, static_estimate, simulation, engine_measured

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 수리가 반복해서 실패한다 | `max_repair_iterations`에서 멈춘다. 스펙이 모순인지 확인한다. |
| 검사는 통과했는데 막힌다 | 빠진 규칙이다. 그 맵을 실패 예로 테스트에 추가하고 검사를 만든다. |

## 사용 예제

```bash
worldstudio evaluate --input Output/Ancient_Dungeon
worldstudio repair --input Output/Ancient_Dungeon
worldstudio playtest --input Output/Ancient_Dungeon
```
