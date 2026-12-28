---
name: environmental-storytelling
description: 소품 묶음으로 방의 사건을 보여 줄 때 사용. Environmental storytelling, vignettes.
---

# environmental-storytelling

## 목적

방마다 읽을 수 있는 작은 장면을 하나 두고, 배경 이야기와 역할을 연결한다.

## 적용 조건

- 장식이 무작위로 보일 때
- 새 아트 스타일을 만들 때

## 필요한 입력

- `Profiles/ArtStyle/<style>.json`의 `vignettes`
- `directed.rooms[].notes`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 세계관에서 사건 3~5개를 한 문장으로 쓴다.
2. 사건마다 vignette를 만든다: `focus`(중심 소품), `satellites`(주변 소품), `roles`(어울리는 방), `story`.
3. `worldstudio decorate --input <폴더> --style <style>`로 다시 배치한다.
4. `QA/visual_report.md`의 Environmental storytelling 목록을 읽고 이미지와 비교한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Placement/EnvironmentStage.cs`
- `Packages/com.worldstudio.core/Runtime/Generators/Placement/StyleProfile.cs`

## 품질 기준

- `props.repetition` ≤ 0.5
- 장면이 이동 경로를 막지 않는다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 장면이 배치되지 않는다 | 방이 좁다. `focus_radius`와 위성 수를 줄인다. |
| 글이 있어야만 이해된다 | 소품 배치로 원인과 결과가 보이게 바꾼다. |

## 사용 예제

```json
{ "id": "last_stand", "roles": ["combat"], "focus": "statue_broken", "focus_radius": 0.8, "focus_height": 1.6, "satellites": ["bone_pile", "urn"], "story": "문을 등지고 마지막까지 버틴 흔적" }
```
