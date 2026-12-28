---
name: post-processing
description: 노출, 블룸, 비네트, 색보정을 스타일에 맞출 때 사용. Post-processing, color grading, URP Volume.
---

# post-processing

## 목적

스타일을 강화하되 적과 위험 신호의 가독성을 지킨다.

## 적용 조건

- 엔진 장면의 색이 스타일과 다를 때

## 필요한 입력

- 스타일의 `exposure`, `bloom`, `vignette`, `saturation`, `contrast`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)
- Unity 6000.3 (URP), `UnityTestProject/` 또는 `unity.project` 설정이 가리키는 프로젝트

## 실행 절차

1. 스타일 프로필을 복사해 값을 바꾼다.
2. `decorate` 후 Unity로 출력한다. URP Volume 프로필이 자동으로 만들어진다.
3. 같은 시점의 스크린샷을 전후로 비교한다.
4. 효과를 끈 상태에서도 적과 바닥이 구분되는지 본다.

## 관련 스크립트

- `Profiles/ArtStyle/*.json`
- `Adapters/Unity/com.worldstudio.unity/Runtime/MapSceneBuilder.Content.cs`

## 품질 기준

- 비네트 ≤ 0.35, 블룸은 발광체에만 보인다.
- 적, 위험, 보상의 색이 서로 구분된다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| Volume이 적용되지 않는다 | 카메라의 후처리가 꺼졌거나 URP가 아니다. `World Studio/Set Up URP Project`를 실행한다. |
| 회색으로 뭉개진다 | `saturation`이 너무 낮다. -15 위로 둔다. |

## 사용 예제

```json
{ "id": "my_dark", "exposure": 0.45, "bloom": 0.6, "vignette": 0.25, "saturation": -8, "contrast": 12 }
```
