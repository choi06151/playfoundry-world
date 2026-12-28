---
name: asset-placement
description: 소품을 방에 배치하거나 겹침, 통로 막힘을 고칠 때 사용. Prop placement, clearance, repetition.
---

# asset-placement

## 목적

소품이 이야기와 리듬을 만들면서 길을 막지 않게 한다.

## 적용 조건

- 그레이박스가 통과한 뒤
- `props.*` 검사가 실패할 때

## 필요한 입력

- 스타일 프로필 `Profiles/ArtStyle/*.json`
- `environment.prop_density`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 스타일 프로필을 고르거나 복사해 고친다. 소품마다 `anchor`, `radius`, `blocks`, `min_spacing`이 있다.
2. `worldstudio decorate --input <그레이박스 폴더>`로 장식만 다시 만든다. 구조는 바뀌지 않는다.
3. `props.inside_walls`, `props.overlap`, `props.repetition`을 확인한다.
4. 막힌 통로는 `KeepOpen`이 소품을 치워 연다. 그래도 남으면 `prop_density`를 낮춘다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Placement/EnvironmentStage.cs`
- `Packages/com.worldstudio.core/Runtime/Generators/Placement/StyleProfile.cs`

## 품질 기준

- `props.inside_walls` 0, `props.overlap` 0
- 장식 전후로 도달 가능한 방이 같다.
- `reward`와 `door` 앞은 비어 있다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 같은 소품이 반복된다 | 프로필에 종류를 추가하거나 `weight`를 고르게 한다. |
| 소품이 벽에 박힌다 | `radius`가 실제 모델보다 작다. |

## 사용 예제

```bash
worldstudio graybox --spec my.json
worldstudio decorate --input Output/My_Level_Graybox --json
```
