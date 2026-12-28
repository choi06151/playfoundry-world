---
name: unity-ai-navigation
description: NavMesh를 굽고 경로를 측정하거나 도달 불가를 고칠 때 사용. NavMeshSurface, links, agent settings.
---

# unity-ai-navigation

## 목적

엔진이 실제로 구운 NavMesh에서 목표, 방, 적까지의 경로를 확인한다.

## 적용 조건

- Unity로 출력한 뒤
- 코어는 통과했는데 엔진에서 길이 끊길 때

## 필요한 입력

- 산출물 폴더 또는 `map_data.json`
- 플레이어 반지름, 높이, 경사, 계단 높이

## 필요한 도구

- Unity 6000.3 (URP), `UnityTestProject/` 또는 `unity.project` 설정이 가리키는 프로젝트
- `com.unity.ai.navigation`

## 실행 절차

1. 출력하면 플레이어 프로필로 에이전트를 설정하고 NavMesh를 굽는다.
2. `engine_report.json`의 `navigation`에서 목표와 필수 방의 `complete`를, `warnings`에서 닿지 않는 곳을 본다.
3. 끊긴 곳이 계단이면 `step_height`와 경사를, 문이면 폭을 확인한다.
4. 점프와 대쉬 구간은 NavMesh가 아니라 링크나 플레이 에이전트로 확인한다.
5. 적이 플레이어보다 크면 별도 에이전트 타입으로 한 번 더 굽는다.

## 관련 스크립트

- `Adapters/Unity/com.worldstudio.unity/Runtime/NavBaker.cs`
- `Adapters/Unity/com.worldstudio.unity/Editor/LevelInspector.cs`
- `Adapters/Unity/com.worldstudio.unity/Runtime/WorldStudioTestAgent.cs`

## 품질 기준

- 목표 경로 상태가 complete
- 필수 방 경로가 전부 complete
- 결과는 `engine_measured`로 표시한다. 코어의 격자 탐색 결과와 섞지 않는다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 좁은 문에서 끊긴다 | 복셀 크기가 크다. 반지름의 1/3 이하로 둔다. |
| 섬처럼 갈라진 작은 영역 | `minRegionArea`를 올린다. |

## 사용 예제

```bash
worldstudio export --engine unity --input Output/Test_B_Roguelite_Dungeon --json
```
