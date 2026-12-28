---
name: unity-scene-automation
description: 맵 데이터를 Unity 씬, 프리팹, 패키지로 출력할 때 사용. Unity batchmode, scene export, unitypackage.
---

# unity-scene-automation

## 목적

에디터 조작 없이 씬을 만들고, 저장된 씬을 다시 열어 검사한다.

## 적용 조건

- `accepted` 상태의 맵을 엔진에 넣을 때

## 필요한 입력

- 산출물 폴더 또는 `map_data.json`

## 필요한 도구

- Unity 6000.3 (URP), `UnityTestProject/` 또는 `unity.project` 설정이 가리키는 프로젝트
- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 맵이 QA를 통과했는지 확인한다.
2. `worldstudio export --engine unity --input <폴더>`를 실행한다.
3. `QA/engine_report.json`에서 다시 연 씬의 검사, NavMesh 경로, 시작점 충돌을 본다.
4. `Preview/Unity/`의 스크린샷을 직접 본다.
5. 다른 프로젝트에는 `Scenes/<이름>.unitypackage`를 가져온다. 두 UPM 패키지가 먼저 필요하다.

## 관련 스크립트

- `src/WorldStudio.Cli/UnityExport.cs`
- `Adapters/Unity/com.worldstudio.unity/Editor/BatchExport.cs`, `MapSceneExporter.cs`, `BatchEntry.cs`

## 품질 기준

- 저장 후 사라진 메시와 재질 0
- 시작점에 캡슐이 들어가고 바닥이 있다.
- 같은 이름의 씬이 있으면 새 이름으로 저장한다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| "is open in a Unity editor" | 그 프로젝트를 연 에디터를 닫거나 에디터 창에서 출력한다. |
| 분홍색 재질 | URP가 설정되지 않았다. `World Studio/Set Up URP Project`를 실행한다. |
| 라이선스 오류 | Unity Hub에서 로그인한 뒤 다시 실행한다. |

## 사용 예제

```bash
worldstudio export --engine unity --input Output/Ancient_Dungeon --json
```
