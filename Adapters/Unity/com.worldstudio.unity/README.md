# World Studio for Unity

`map_data.json`이나 `level_spec.json`에서 URP 씬을 만드는 UPM 패키지다. Unity 6000.3.22f1과 URP 17.3에서 확인했다.

## 설치

`Packages/manifest.json`에 `com.worldstudio.core`와 이 패키지를 `file:` 경로로 추가한다. URP 설정이 없으면 `World Studio > Set Up URP Project`를 실행한다.

## 에디터

`Window > World Studio`에서 맵이나 스펙을 고르고, seed를 바꾸고, 미리보기를 본 뒤 씬으로 내보낸다. 결과는 `Assets/WorldStudio.Generated/<이름>_<해시>/`에 들어간다. 우리 표식 파일이 없는 폴더는 덮어쓰지 않는다.

| 폴더 | 내용 |
|---|---|
| `Scenes` | 씬 |
| `Prefabs` | 배치물 종류별 프리팹 |
| `Navigation` | NavMesh 데이터 |
| `Gameplay` | 원본 맵 JSON |
| 그 밖 | 메시, 재질, 지형, 타일, 볼륨 프로필 |

## 실행 중 생성

`WorldStudioRuntimeLevel`에 `mapJson`이나 `specJson`을 넣는다. `Regenerate(seed)`를 부르면 이전 레벨을 지우고 새로 만든다. 메시와 재질도 함께 지운다.

## 배치물 찾기

모든 배치물에 `WorldStudioMarker`가 있다. `kind`, `type`, `id`, 추가 값으로 게임의 적이나 상자를 연결한다. 열쇠 문은 `WorldStudioDoor`다.

## 내 프리팹 쓰기

`Create > World Studio > Asset Catalog`에서 종류별 프리팹을 지정한다. 명령줄에서는 `environment.asset_catalog` JSON의 FBX, OBJ, 프로젝트 안 프리팹을 쓴다. 나머지는 기본 도형으로 남는다.

## 화면 없이 실행

```
Unity -batchmode -projectPath <프로젝트> -executeMethod WorldStudio.UnityAdapter.EditorTools.BatchExport.Run
  -worldstudioMap map_data.json -worldstudioResult result.json
  [-worldstudioPackage out.unitypackage] [-worldstudioShots 폴더] [-worldstudioCatalog asset_catalog.json] [-worldstudioOverwrite]
```

보통은 `worldstudio export --engine unity`가 대신 실행한다.

## 테스트

저장소에서 `python Tests/unity_tests.py`를 실행한다. .NET과 Unity의 맵 해시를 비교하고, 캐릭터가 시작점에서 목표까지 실제로 걸어가 본다.

지원하지 않는 것: Built-in 렌더 파이프라인, HDRP, 비와 눈 입자, LOD 자동 생성.
