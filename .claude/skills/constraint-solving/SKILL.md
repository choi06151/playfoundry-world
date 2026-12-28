---
name: constraint-solving
description: 규칙을 만족하는 배치를 찾거나 불가능함을 확인할 때 사용. Constraint solving, exhaustive verification.
---

# constraint-solving

## 목적

생성 결과가 제약을 어기지 않게 하고, 어긴 후보를 버리거나 고친다.

## 적용 조건

- 여러 조건을 동시에 만족해야 할 때
- 진행 가능성을 증명할 때

## 필요한 입력

- 제약 목록: hard(위반 불가)와 soft(점수)

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 타일 인접 규칙은 WFC에 맡긴다 (`wave-function-collapse`).
2. 진행 순서는 `Progression.Analyse`가 상태를 전부 탐색한다.
3. 새 제약은 `MapValidator`에 검사로 추가하고 `hard` 여부를 정한다.
4. 고칠 수 있으면 `MapRepair.One`에 수리 동작을 추가하고 `repair` 이름으로 연결한다.
5. 일부러 어긴 맵으로 실패를 확인하는 테스트를 추가한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Validation/Progression.cs`
- `Packages/com.worldstudio.core/Runtime/Pipeline/Repair.cs`
- `Tests/WorldStudio.Tests/PipelineTests.cs` (`ValidatorNegativeTests`)

## 품질 기준

- 새 검사마다 통과 예와 실패 예가 하나씩 있다.
- 상태 예산을 넘으면 `unknown`으로 보고한다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 해가 없다 | 조건을 줄이라고 오류로 알린다. 조용히 어기지 않는다. |

## 사용 예제

```bash
worldstudio evaluate --input Output/Ancient_Dungeon
worldstudio repair --input Output/Ancient_Dungeon
```
