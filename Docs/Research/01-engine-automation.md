# 01. 엔진 자동화 도구 조사

- 조사일: 2026-12-24
- 대상 환경: Windows 11, Unity 6000.3.22f1, Unreal 5.8.4, .NET SDK 10.0.400
- 전제: 레벨 생성 코어는 결정론적 C# 라이브러리(+CLI, MCP 서버)이고, 엔진 쪽은 결과 JSON을 씬으로 옮기는 어댑터다.

**근거 표기**

| 표기 | 의미 |
|---|---|
| [실측] | 이 PC에서 직접 실행하거나 6000.3.22f1 어셈블리로 컴파일해 확인 |
| [소스] | 설치된 엔진·패키지의 소스나 메타데이터를 읽어 확인 |
| [문서] | 공식 문서 또는 저장소에서 확인 (URL은 끝의 출처 참고) |
| 미확인 | 확인하지 못함. 추측하지 않음 |

> **실행하지 않은 것**: Unity `-batchmode`는 이번에 직접 돌리지 않았다. 조사 시점에 여유 RAM이 약 1.5GB였고 다른 Unity 인스턴스가 여러 개 떠 있어, 새 에디터를 띄우면 기존 작업에 영향을 줄 수 있었다. 배치모드 관련 항목은 문서와 소스가 근거이며, 6장의 스파이크로 확인해야 한다.

---

## 1. 결론

| 대상 | 판정 | 핵심 이유 |
|---|---|---|
| Unity Editor API + `-batchmode -executeMethod` | **Adopt** | 추가 의존성이 없고 CI와 재현성에 맞다. 기본 경로로 삼는다 |
| AI Navigation 2.0 (`NavMeshSurface`) | **Adopt** | 동기 베이크 API가 있고, 기존 NavMesh static flag 방식은 deprecated다 |
| Tilemap (내장) | **Adopt** | 2D 출력의 기본 대상 |
| Unity Terrain API | **Adopt** (야외 레벨 한정) | 내장 API로 heightmap·splat을 직접 쓸 수 있다 |
| Rule Tile (2D Tilemap Extras) | **Optional** | 스크립트 생성은 가능하지만 타일 선택 로직이 Unity에 묶인다 |
| Unity CLI + Pipeline 패키지 (`unity mcp`) | **Optional** (MCP 후보 중 1순위) | Unity 공식이고 localhost 전용이다. CLI는 아직 beta |
| CoplayDev/unity-mcp | **Optional** (2순위) | MIT, 활발함. 다만 Python 런타임이 필요하다 |
| IvanMurzak/Unity-MCP | **Optional** (3순위) | Apache-2.0, 활발함. 기본 연결이 클라우드인 점에 주의 |
| Unity AI Assistant 패키지의 MCP 서버 | **Reject** | Unity가 deprecated로 지정하고 CLI로 대체했다 |
| Unreal PCG Framework | **Adopt** (Unreal 단계) | 5.7부터 production-ready |
| Unreal Python API | **Adopt** (Unreal 단계, 에디터 전용) | 헤드리스 commandlet을 지원한다 |
| Epic 공식 Unreal MCP (5.8 내장) | **Optional** | 엔진에 내장돼 있지만 Experimental이고 인증이 없다 |
| ChiR24/Unreal_mcp | **Optional** | MIT, UE 5.0~5.9 지원, 활발함. 공식 플러그인으로 부족할 때만 |
| chongdashu/unreal-mcp | **Reject** | 2025-04-22 이후 커밋이 없고 UE 5.6+ 컴파일 문제가 열려 있다 |

**권장 구조**: 우리 MCP 서버는 순수 .NET으로 레벨 JSON까지만 책임진다. 엔진 반영은 `-executeMethod`(Unity)와 Python commandlet(Unreal)으로 처리한다. 외부 엔진 MCP는 사람이 에디터를 열어 놓고 쓰는 보조 수단으로만 두고, 파이프라인이 의존하지 않게 한다.

---

## 2. Unity MCP

### 2.1 비교

| 항목 | Unity CLI + Pipeline | CoplayDev/unity-mcp | IvanMurzak/Unity-MCP | AI Assistant 내장 MCP |
|---|---|---|---|---|
| 존재 확인 | 확인. 로컬 CLI 1.0.0-beta.5 [실측] | 확인 | 확인 | 확인 (`com.unity.ai.assistant`) |
| 최근 릴리스 | Pipeline 1.2.0, 2026-12-18 | v10.3.0, 2026-10-04 | 2.2.0, 2026-12-23 | 2.23.0-pre.2, 2026-12-15 |
| 최근 커밋 | 비공개 저장소라 미확인 | 2026-12-23 | 2026-12-23 | 미확인 |
| Stars / 열린 이슈 | 해당 없음 | 16,935 / 141 | 4,887 / 74 | 해당 없음 |
| Unity 버전 | 6000.0 이상 | 2021.3 ~ 6.x | 2022.3 이상 | 6000.0 이상 |
| 라이선스 | Unity Terms of Service [소스] | MIT | Apache-2.0 | 미확인 |
| 상업적 사용 | Unity 약관을 따름. 개별 조항은 미확인 | 가능 | 가능 | 미확인 |
| MCP | `unity mcp` | 지원 | 지원 | 지원했으나 deprecated |
| CLI/API | `unity command`, `unity run`, `[CliCommand]` | MCP 중심. 별도 CLI는 미확인 | `unity-mcp-cli` (Node.js 22.14+) | 없음 |
| 외부 런타임 | 없음 | Python 3.10+ (uv) | CLI 사용 시 Node.js | 없음 |
| 비용 | 무료. Unity AI 구독 불필요 | 무료 | README상 무료. 클라우드 요금은 미확인 | Unity AI 구독 필요 (베타 시기 블로그 기준) |
| 배치모드 | 디스크립터에 `batchmode` 모드가 있음 [소스] | 기본 자동 시작 안 함. `UNITY_MCP_ALLOW_BATCH` 필요 [소스] | 코드에 분기 있음. 동작은 미확인 | 미확인 |

성능과 확장성은 네 가지 모두 공인 벤치마크를 찾지 못해 **미확인**이다. 다만 Unity 문서는 `unity command` 직접 호출이 MCP보다 빠르고 토큰을 덜 쓴다고 설명한다.

### 2.2 판정

- **Unity CLI + Pipeline — Optional (1순위)**
  - Pipeline 서버는 localhost 연결만 받고 오프라인으로 동작한다.
  - 정적 메서드에 `[CliCommand]`를 붙이면 우리 import 기능을 명령으로 노출할 수 있다.
  - `unity run --command <name>`으로 헤드리스 실행도 가능하다 [실측: 도움말 확인].
  - 필수로 채택하지 않는 이유: CLI가 beta다. Pipeline은 2026-11-11에야 1.0.0이 됐고 그 뒤 약 5주 동안 세 번 더 릴리스됐다.
  - 로컬 CLI(beta.5)는 공식 가이드가 언급하는 버전(beta.14)보다 오래됐다. beta.5와 Pipeline 1.2.0의 호환 여부는 미확인이므로 쓰기 전에 업데이트한다.
  - AI Assistant 패키지를 함께 쓴다면 2.13 이상이어야 CLI와 충돌하지 않는다.
- **CoplayDev/unity-mcp — Optional (2순위)**: 50개 도구 진입점이 있고 커뮤니티가 가장 크다. `com.unity.nuget.newtonsoft-json`에 의존하므로 우리 패키지와 같은 어셈블리를 공유한다. 기본 브랜치가 `beta`이니 릴리스 태그로 고정한다.
- **IvanMurzak/Unity-MCP — Optional (3순위)**: C# 메서드를 도구로 노출하기 쉽다. README 구조도상 기본 서버가 ai-game.dev Cloud이므로, 비공개 프로젝트라면 로컬 서버(`gamedev-mcp-server`)로 바꿔야 한다.
- **AI Assistant 내장 MCP — Reject**: Unity 문서가 deprecated를 명시한다. `unity mcp`는 영향을 받지 않는다.

참고로 CoderGamester/mcp-unity(MIT, 1.5.0, 2026-09-03)도 유지보수 중이지만 위 후보보다 나은 점을 확인하지 못했다.

---

## 3. Unity 내장 기능

공통 비용: Unity Personal은 연 매출·투자금 $200,000 이하까지 무료이고, Pro는 seat당 연 $2,310부터다 [문서]. 아래 기능에 별도 비용은 없다. 유지보수 상태는 모두 6000.3 LTS에 포함되어 배포되는 기준이다.

| 항목 | Editor API + batchmode | Terrain API | Tilemap | Rule Tile | AI Navigation |
|---|---|---|---|---|---|
| 버전 | 6000.3.22f1 | 내장 모듈 (Terrain Tools 5.3.2) | 내장 모듈 | 6.0.2 | 2.0.14 |
| 호환성 | 해당 에디터 | 해당 에디터 | 해당 에디터 | 6000.3 이상 | 6000.0 이상 |
| 라이선스 | Unity 약관 | Unity 약관 | Unity 약관 | Unity Companion License | Unity Companion License |
| 상업적 사용 | 가능 (플랜 조건 준수) | 동일 | 동일 | Unity 의존 프로젝트에 한함 | Unity 의존 프로젝트에 한함 |
| MCP | 없음 (2장 도구로 간접 제어) | 동일 | 동일 | 동일 | 동일 |
| CLI/API | CLI + C# | C# | C# | C# | C# |
| 자동화 적합성 | 높음 | 높음 | 높음 | 중간 | 높음 |
| 성능 | 에디터 기동·임포트 비용이 큼 | 수치 미확인 | 수치 미확인 | 수치 미확인 | 수치 미확인 |
| 확장성 | 프로젝트당 인스턴스 1개 | 타일당 heightmap 4097 상한, 큰 월드는 Terrain 분할 | 청크 분할 권장 | 규칙 수에 비례해 평가 | 표면 분할, `UpdateNavMesh` 비동기 갱신 |
| 판정 | **Adopt** | **Adopt** (야외) | **Adopt** | **Optional** | **Adopt** |

**Rule Tile을 Optional로 둔 이유**
- 규칙 평가가 Unity 런타임 안에서 일어나므로, 코어가 만든 결과와 화면에 보이는 타일이 달라질 수 있다.
- `Random` 출력은 `Mathf.PerlinNoise`로 정해진다 [소스]. 우리 시드와 무관하다.
- 결정론이 필요한 출력은 코어에서 타일 ID까지 확정한 뒤 `Tilemap.SetTilesBlock`으로 쓰고, Rule Tile은 디자이너가 손으로 고치는 용도로 제공하는 편이 낫다.

---

## 4. Unreal

공통 비용: 게임은 제품 누적 총매출 $1M 초과분에 5% 로열티다(2024년 공지 기준). EULA 변경 이력에 따르면 2026-12-10에 seat 구독 매출 기준이 $1M에서 $10M으로 바뀌었다. 현재 seat 가격은 미확인이므로 Unreal 단계에 들어가기 전에 EULA 원문을 다시 확인한다.

### 4.1 MCP

| 항목 | Epic Unreal MCP (공식) | ChiR24/Unreal_mcp | chongdashu/unreal-mcp |
|---|---|---|---|
| 존재 확인 | 5.8 설치본에 포함 [소스] | 확인 | 확인 |
| 유지보수 | 엔진과 함께 배포. 문서는 5.9까지 있음 | v0.6.0, 2026-10-27 / 커밋 2026-12-24 | 커밋 2025-04-22에서 멈춤. 릴리스 없음 |
| 엔진 버전 | 5.8, 5.9 | 5.0 ~ 5.9 | README상 5.5+. 5.6+ 컴파일 수정 PR/이슈가 열려 있음 |
| 라이선스 | Unreal EULA | MIT | README는 MIT, LICENSE 파일은 없음 |
| 상업적 사용 | EULA 조건 | 가능 | LICENSE 파일이 없어 불명확 |
| 전송 방식 | HTTP/SSE, `127.0.0.1:8000/mcp` | HTTP, Node.js 릴레이 | Python 서버 |
| CLI | 엔진 실행 플래그 | 미확인 | 없음 |
| 비용 | 추가 비용 없음 | 무료 | 무료 |
| 성능·확장성 | 도구 호출을 게임 스레드에서 하나씩 처리 | 미확인 | 미확인 |
| 자동화 적합성 | 중간 | 중간 | 낮음 |
| 판정 | **Optional** | **Optional** | **Reject** |

Epic 공식 플러그인의 세부 사항:
- 디스크립터에 `IsExperimentalVersion: true`, `EnabledByDefault: false`로 되어 있다 [소스].
- 실제 도구는 별도 플러그인(AllToolsets 또는 PCGToolset 등)을 켜야 나온다.
- **자동 시작 기본값이 버전에 따라 다르다.** 공개 문서(5.9)는 기본 켜짐이라고 하지만 5.8.4 소스는 `bAutoStartServer = false`다. 5.8에서는 설정을 켜거나 `-ModelContextProtocolStartServer`를 넘긴다.
- commandlet에서는 위 플래그가 없으면 서버가 뜨지 않는다. 포트는 `-ModelContextProtocolPort=N`으로 바꾼다.
- 인증 계층이 없다. bind 주소를 `any`로 바꾸지 않는다.
- 5.8에서 연결이 바로 끊긴다는 포럼 보고가 있다. 해결 여부는 미확인이다.

기타: flopperam/unreal-engine-mcp는 다른 제품(Aura)으로 넘어갔다고 공지했고 라이선스 표기가 없다. kvick-games/UnrealMCP는 2025-06-22 이후 멈췄다. db-lyon/ue-mcp(MIT, 2026-12-16)는 활발하지만 세부 검토는 하지 않았다.

### 4.2 PCG Framework와 Python API

| 항목 | PCG Framework | Python API |
|---|---|---|
| 존재 확인 | `Engine/Plugins/PCG`, 기본 활성 [소스] | `PythonScriptPlugin`, 기본 비활성 [소스] |
| 상태 | 5.7부터 production-ready. 5.8에서 beta 아님 | 5.8 디스크립터는 beta, 공식 문서는 Experimental로 표기 |
| 런타임 | 에디터와 런타임 | 에디터 전용 (PIE, 쿠킹 빌드 불가) |
| 라이선스·비용 | Unreal EULA, 추가 비용 없음 | 동일 |
| MCP | PCGToolset (Experimental) | 직접 지원은 미확인 |
| CLI/API | C++, Blueprint, Python 연동 (`PCGPythonInterop`, beta) | `-run=pythonscript -script=...`, `-ExecutePythonScript=...` |
| 성능 | 5.7에서 GPU compute 개선. "5.5 대비 약 2배"는 프리뷰 보도 수치 | 수치 미확인. 실행 중 에디터 UI가 멈춤 |
| 확장성 | 대규모 배치에 맞게 설계됨. 자체 측정은 없음 | 대량 액터 생성에는 인스턴싱이나 PCG가 유리할 것으로 보이나 미확인 |
| 자동화 적합성 | 높음 | 높음 |
| 판정 | **Adopt** (Unreal 단계) | **Adopt** (Unreal 단계) |

- 내장 Python은 3.11.8이다 [실측].
- commandlet 방식은 레벨을 자동으로 열지 않으므로 스크립트에서 직접 연다.
- `-ExecutePythonScript`는 Editor Scripting Utilities 플러그인이 필요하다.
- **PCG를 레벨 생성기로 쓰지 않는다.** PCG 그래프가 레이아웃을 정하면 Unity와 결과가 달라진다. 코어 JSON을 받아 장식물을 배치하는 소비자로만 쓴다.

---

## 5. Unity 6.3 배치모드 자동화 주의사항

### 5.1 렌더링과 `-nographics`

| 실행 방식 | 그래픽 장치 | 카메라 → RenderTexture → PNG |
|---|---|---|
| `-batchmode` | 초기화됨 (GPU 필요) | 가능하다고 판단 [소스] |
| `-batchmode -nographics` | 초기화 안 됨 | **불가** [문서][소스] |

- 근거: Unity Pipeline 1.2.0 문서는 "`-nographics`로 시작한 에디터는 PNG 프리뷰를 만들지 못한다"고 쓴다. 같은 패키지의 캡처 코드는 `GraphicsDeviceType.Null`이면 예외를 던지고, 배치모드에서는 `source="camera"`를 쓰라고 안내한다. 그 경로의 구현이 `cam.Render()`다.
- 반대되는 옛 자료: 5.3.1 이슈 트래커에는 "배치모드는 렌더링하지 않는다"는 Won't Fix 답변이 있다. 매우 오래된 버전이라 위 최신 소스를 우선했지만, **6000.3.22f1에서 실측이 필요하다.**
- 렌더링 전에 `SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null`을 검사해 명확한 오류로 끝낸다. 그러지 않으면 빈 이미지가 정상 결과처럼 저장될 수 있다.
- URP의 공식 단발 렌더 API는 `RenderPipeline.SubmitRenderRequest`와 `UniversalRenderPipeline.SingleCameraRequest`다. 배치모드 동작은 문서에 없어 미확인이다.
- `WaitForEndOfFrame`은 에디터 배치모드에서 완료되지 않는다. 문서 예제가 이를 쓰므로 그대로 복사하지 말고 동기 호출로 바꾼다.
- `-nographics`에서는 Enlighten GI도 베이크할 수 없고, 로그가 꺼지므로 `-logFile`을 꼭 지정한다.
- 스크린샷이 필요한 작업과 생성·검증 작업을 별도 실행으로 나누고, 후자만 `-nographics`로 돌린다.

### 5.2 `-executeMethod`와 종료 코드

- 예외가 밖으로 나가면 종료 코드 1이다. 다른 코드는 `EditorApplication.Exit(n)`으로 낸다 [문서].
- 진입점 전체를 `try/catch`로 감싸고 성공·실패 모두 `EditorApplication.Exit`을 명시적으로 호출하는 것을 권장한다.
- `-quit`은 비동기 코드가 있으면 멈출 수 있고, `-runTests`와 함께 쓰면 테스트가 끝나기 전에 종료한다. 테스트 실행에는 `-quit`을 빼고, 비동기 작업에는 `Exit`을 직접 호출한다.
- 같은 프로젝트를 에디터에서 열어 둔 상태로는 배치모드로 열 수 없다. 자동화용 프로젝트 사본을 따로 둔다.
- API Updater는 `-accept-apiupdate`가 있어야 배치모드에서 동작한다.
- 메서드는 `static`이고 Editor 폴더(또는 Editor 전용 asmdef)에 있어야 한다. 인자는 `Environment.GetCommandLineArgs()`로 읽는다.
- 종료 코드만 믿지 말고 결과 파일(JSON)을 함께 쓰고 존재 여부를 검사한다.

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.22f1\Editor\Unity.exe" `
  -batchmode -nographics -projectPath $proj -logFile $log `
  -executeMethod LevelGen.Editor.BatchEntry.Import -levelJson $json | Out-Null
$LASTEXITCODE
```

(`Unity.exe`는 GUI 프로그램이라 PowerShell이 기다리지 않을 수 있어 파이프로 종료를 기다리게 했다. 이 명령 자체는 실행해 보지 않았다.)

### 5.3 NavMesh 베이크와 저장

- `NavMeshSurface.BuildNavMesh()`는 동기 호출이지만 **결과를 메모리에만 둔다** [소스]. 에셋으로 저장하지 않으면 결과가 별도 에셋으로 남지 않는다.
- 인스펙터의 Bake 버튼이 쓰는 `NavMeshAssetManager.StartBakingSurfaces`는 `EditorApplication.update`에 걸린 비동기 방식이다 [소스]. 동기 `-executeMethod`에서는 쓰지 않는다.
- 데이터 생성에 실패하면 `BuildNavMesh()`는 예외 없이 이전 데이터를 그대로 둔다 [소스]. 호출 전에 `navMeshData`를 비우고, 끝난 뒤 null 검사와 `NavMesh.CalculateTriangulation()` 결과 검사를 한다.

```csharp
// 6000.3.22f1 + AI Navigation 2.0.14 API로 컴파일 확인한 호출들로 구성
var old = surface.navMeshData;
surface.RemoveData();
surface.navMeshData = null;
if (old != null && AssetDatabase.Contains(old))
    AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(old));

surface.BuildNavMesh();
if (surface.navMeshData == null) throw new Exception("NavMesh bake failed");

AssetDatabase.CreateAsset(surface.navMeshData, "Assets/Levels/L01/NavMesh.asset");
EditorUtility.SetDirty(surface);
EditorSceneManager.MarkSceneDirty(surface.gameObject.scene);
EditorSceneManager.SaveScene(surface.gameObject.scene);
AssetDatabase.SaveAssets();
```

- `NavMeshAgent`와 `NavMeshObstacle`이 붙은 오브젝트는 기본으로 베이크에서 빠진다.
- 그레이박스처럼 콜라이더가 확실한 레벨은 `useGeometry = NavMeshCollectGeometry.PhysicsColliders`를 권장한다.
- NavMesh 결과가 실행마다 비트 단위로 같은지는 미확인이다. 경로 검증의 기준은 코어의 자체 그래프로 두고 NavMesh는 보조 검증으로 쓴다.

### 5.4 Unity 6 API 변경 (6000.3.22f1 컴파일 결과) [실측]

| 쓰지 말 것 | 결과 | 대체 |
|---|---|---|
| `Object.FindObjectsOfType<T>()` | 경고 CS0618 | `FindObjectsByType<T>(FindObjectsSortMode.None)` |
| `Object.FindObjectOfType<T>()` | 경고 CS0618 | `FindFirstObjectByType` / `FindAnyObjectByType` |
| `StaticEditorFlags.NavigationStatic` | 경고 CS0618 | `NavMeshSurface` 수집 설정 |
| `StaticEditorFlags.OffMeshLinkGeneration` | 경고 CS0618 | `NavMeshBuildMarkup` |
| `GameObjectUtility.SetNavMeshArea` | 경고 CS0618 | `NavMeshBuildMarkup` 또는 `NavMeshModifier` |
| `UnityEditor.AI.NavMeshBuilder` | 경고 CS0618 | `UnityEngine.AI.NavMeshBuilder` |
| `EditorUtility.InstanceIDToObject(int)` | 경고 CS0618 | `EditorUtility.EntityIdToObject` |
| `GraphicsSettings.renderPipelineAsset` | 경고 CS0618 | `GraphicsSettings.defaultRenderPipeline` |
| `PhysicMaterial`, `PhysicMaterialCombine` | **오류 CS0619** | `PhysicsMaterial`, `PhysicsMaterialCombine` |

- `StaticEditorFlags` 자체는 계속 쓸 수 있다. `BatchingStatic`, `ContributeGI`는 경고가 없었다.
- `FindObjectsByType`, `GetInstanceID`, `Rigidbody.linearVelocity`도 경고가 없었다.
- `FindObjectsSortMode.None`은 순서를 보장하지 않는다. 결과를 직렬화한다면 이름이나 안정 ID로 직접 정렬한다.
- `.csproj` 수준에서 경고를 오류로 처리하면 위 CS0618도 빌드 실패가 된다.

### 5.5 스크립트로 URP 구성하기 (URP 17.3.0) [소스]

- `UniversalRenderPipelineAsset.Create(rendererData)`는 public이지만 `#if UNITY_EDITOR` 안에 있다. Editor asmdef에서만 호출한다.
- 렌더러 에셋을 만드는 `CreateRendererAsset`은 internal이라 직접 조립해야 한다.
- 렌더러 데이터를 **먼저 별도 에셋으로 저장**한 뒤 `Create`에 넘긴다. 인자를 비우면 메모리에만 있는 렌더러가 들어가 저장 시 참조가 깨질 수 있다.
- `Create`는 파이프라인 에셋의 빈 리소스만 채운다. Unity의 내부 경로는 렌더러에도 `postProcessData`를 넣고 `ResourceReloader.ReloadAllNullIn`을 호출하므로 똑같이 해 준다.
- 적용할 때는 `GraphicsSettings.defaultRenderPipeline`과 `QualitySettings.renderPipeline`을 모두 설정한다. 후자는 현재 품질 레벨에만 적용되므로 레벨이 여럿이면 순회한다.

```csharp
// 소스를 읽고 작성한 예시. 실행 검증은 하지 않음
var rd = ScriptableObject.CreateInstance<UniversalRendererData>();
AssetDatabase.CreateAsset(rd, "Assets/Settings/LevelGen_Renderer.asset");
ResourceReloader.ReloadAllNullIn(rd, UniversalRenderPipelineAsset.packagePath);
// rd.postProcessData 도 할당해야 후처리가 동작한다
var urp = UniversalRenderPipelineAsset.Create(rd);
AssetDatabase.CreateAsset(urp, "Assets/Settings/LevelGen_URP.asset");
GraphicsSettings.defaultRenderPipeline = urp;
QualitySettings.renderPipeline = urp;
AssetDatabase.SaveAssets();
```

**Volume Profile**: `profile.Add<Bloom>()`만 호출하면 컴포넌트가 하위 에셋으로 저장되지 않는다. 에디터 어셈블리의 `VolumeProfileFactory.CreateVolumeProfileAtPath(path)`와 `VolumeProfileFactory.CreateVolumeComponent<T>(profile, overrides, saveAsset)`를 쓰면 `AddObjectToAsset`까지 처리한다. 같은 타입을 두 번 추가하면 예외가 난다.

UPM 패키지가 사용자의 전역 렌더 파이프라인을 말없이 바꾸면 안 된다. 샘플이나 명시적인 메뉴 명령으로 분리한다.

### 5.6 TerrainData

- `heightmapResolution`은 33, 65, 129, 257, 513, 1025, 2049, 4097 중 하나로 맞춰진다 [문서]. 코어 격자는 처음부터 `2^n + 1`로 만든다.
- alphamap, base map, detail 해상도도 범위를 벗어나면 잘리고 경고가 나온다. **6000.3 문서에서 정확한 상한 숫자를 찾지 못했다(미확인).** 값을 넣은 뒤 다시 읽어 요청값과 비교한다.
- 해상도를 바꾸면 `size`가 달라질 수 있어 `heightmapResolution`을 먼저, `size`를 나중에 설정하는 순서를 권장한다. 이번에 실측하지는 않았다.
- `SetHeights` 배열은 `[y, x]` 순서이고 값은 0~1이다. 코어의 `[x, y]`와 헷갈리기 쉬우니 비대칭 지형으로 테스트한다.
- `TerrainData`와 `TerrainLayer`도 에셋으로 저장해야 한다. URP에서는 URP용 Terrain 머티리얼이 필요하다.

### 5.7 RuleTile 스크립트 생성

- `ScriptableObject.CreateInstance<RuleTile>()` 후 `m_TilingRules`에 규칙을 더하는 방식이 컴파일된다 [실측].
- 이웃 조건은 `rule.ApplyNeighbors(Dictionary<Vector3Int,int>)`로 넣는다. 값은 `Neighbor.This = 1`, `NotThis = 2`이고, 상관없는 칸은 넣지 않는다.
- **규칙은 위에서부터 처음 맞는 것이 선택된다** [소스]. 구체적인 규칙을 앞에 둔다.
- 이웃 위치는 캐시된다 [소스]. 규칙을 바꾼 뒤에는 `UpdateNeighborPositions()`를 호출한다.
- `m_Id`는 에디터 UI가 겹치지 않게 관리한다 [소스]. 스크립트로 만들 때는 직접 고유한 값을 준다.
- 회전·반전을 쓰면 `m_RuleTransform`에 따라 검사 위치가 늘어난다.

### 5.8 `file:` 로컬 UPM 패키지와 Newtonsoft

- `Packages/manifest.json`의 `file:` 경로는 절대 경로이거나 **`Packages` 폴더 기준** 상대 경로다. 구분자는 `/`를 쓴다 [문서].
- 로컬 Git 저장소를 Git 의존성으로 참조할 때는 `file:`이 아니라 `file://` 형식이다.
- 우리 패키지의 `package.json`에는 `"com.unity.nuget.newtonsoft-json": "3.2.2"`를 의존성으로 적는다. DLL을 직접 넣으면 어셈블리가 충돌한다.
- 이 패키지는 Json.NET 13.0.2 기준이다 [소스]. .NET 쪽 NuGet도 13.0.2에 맞춘다.
- DLL이 자동 참조로 설정돼 있어(`isExplicitlyReferenced: 0`) [소스] asmdef에서 보통 따로 적을 필요가 없다. asmdef에서 `overrideReferences: true`를 켰다면 `precompiledReferences`에 `Newtonsoft.Json.dll`을 추가한다.
- 에디터용과 AOT(플레이어)용 DLL이 따로 있다. IL2CPP에서는 리플렉션 대상 타입이 스트리핑될 수 있으니 DTO에 `[Preserve]`나 `link.xml`을 준비한다.
- 패키지의 `package.json` 안에서 `file:` 의존성을 쓸 수 있는지는 확인한 문서에 없었다(미확인). 쓰지 않는 구조로 설계한다.
- 프로젝트 경로에 한글과 공백이 있다. 명령줄 인자는 항상 따옴표로 감싼다.

### 5.9 Mono와 CoreCLR의 수치 결정론 [실측]

Unity 6.3의 에디터는 Mono다. CoreCLR 데스크톱 플레이어는 6.7에서 실험적으로 나왔고, 에디터 전환은 6.8 예정이다 [문서]. 즉 **CLI(.NET 10)와 Unity 에디터(Mono)는 지금도 서로 다른 런타임**이다.

방법: 같은 C# 소스를 Unity 번들 `mono.exe`(6.13.0)와 .NET 10.0.13(x64)에서 실행해 결과 비트의 해시를 비교했다. 연산당 표본은 `Random`·정렬을 뺀 수치 연산이 20만 개, JSON이 10만 개다.

| 항목 | 결과 |
|---|---|
| `double` 사칙연산, `Math.Sqrt`, `Floor`, `Round` | **일치** |
| `float` 식 (`f * 0.999f + a / b`) | **불일치** |
| 같은 `float` 식에서 중간값마다 `(float)` 캐스트 | **일치** |
| `Sin`, `Cos`, `Tan`, `Atan`, `Atan2`, `Exp`, `Log`, `Pow` | **모두 불일치** |
| `new System.Random(seed)`의 `NextDouble`, `Next(min,max)` | 일치. 다만 이후 버전까지 보장되는 알고리즘은 아님 |
| `string.GetHashCode()` | **불일치** |
| 동점이 있는 `Array.Sort` / LINQ `OrderBy` | 일치 (이 표본 한정. `Array.Sort`는 불안정 정렬) |
| 범위를 넘는 형변환: `(int)1e20`, `(int)NaN`, 음수→`uint` | **불일치** |
| `double.ToString()` 기본 형식, `-0.0` 출력 | **불일치** |
| Json.NET으로 쓴 원본 `double` | **43,295 / 100,000개가 다른 문자열** |
| Json.NET으로 쓴 `Math.Round(x, 4)` | **95 / 100,000개가 다른 문자열** (`11.451599999999999` 대 `11.4516`) |
| ×10000 후 `long`으로 저장 | **차이 0** |

추가로 Mono에서는 `double`을 JSON으로 썼다가 읽을 때 10만 개 중 2개가 원래 값으로 돌아오지 않았다. .NET 10은 0개였다.

**코어 설계 규칙**
1. 레이아웃, 연결, 배치 판정은 정수 또는 고정소수점(`long`)으로 한다.
2. JSON 좌표는 밀리미터 같은 **정수 단위**로 저장한다. 소수 반올림만으로는 바이트 동일성이 보장되지 않는다.
3. 난수는 자체 구현(PCG32, xoshiro 등)을 쓴다. `System.Random`, `UnityEngine.Random`, `Mathf.PerlinNoise`에 기대지 않는다.
4. 각도가 필요하면 90° 단위나 정수 룩업 테이블을 쓴다. 코어에서 삼각·지수 함수를 부르지 않는다.
5. `float`는 어댑터에서 마지막에만 쓴다. 꼭 필요하면 모든 중간값을 `(float)`로 캐스트한다.
6. `GetHashCode()`를 시드나 정렬에 쓰지 않는다. FNV-1a나 xxHash를 직접 구현한다.
7. 정렬에는 항상 고유한 2차 키를 둔다. `Dictionary`/`HashSet` 순회 순서를 출력에 쓰지 않는다.
8. 가장 안전한 방법은 **CLI가 만든 JSON을 정본으로 삼고 Unity는 읽기만 하는 것**이다. Unity 안에서도 생성해야 한다면 같은 시드의 골든 해시를 두 런타임에서 비교하는 테스트를 둔다.

한계: 실제 에디터에 내장된 Mono가 아니라 함께 설치된 독립 실행형 `mono.exe`로 측정했다. IL2CPP, ARM64, Burst는 측정하지 않았다(미확인).

---

## 6. 구현 전에 확인할 스파이크

메모리에 여유가 있을 때 빈 프로젝트 하나로 확인한다.

1. `-batchmode`에서 URP 카메라를 RenderTexture로 렌더링해 PNG 픽셀이 단색이 아닌지 검사 (`Camera.Render`와 `SubmitRenderRequest` 둘 다)
2. 같은 코드를 `-nographics`로 실행해 의도한 오류 코드로 끝나는지 확인
3. `BuildNavMesh` → 에셋 저장 → 씬을 다시 열어 참조가 유지되는지 확인
4. URP 에셋과 Volume Profile을 스크립트로 만들고 에디터 재시작 후 참조 확인
5. alphamap·detail 해상도 상한을 값 설정 후 재확인하는 방식으로 기록
6. 5.9의 비교 코드를 실제 에디터 Mono에서 실행

---

## 7. 출처

**Unity MCP / CLI**
- https://docs.unity.com/en-us/unity-cli/replace-mcp-server-unity-cli
- https://unity.com/resources/a-beginners-guide-to-unity-cli-and-the-pipeline-package
- https://docs.unity.com/en-us/unity-cli/command-name-conventions/run-command-cli
- https://unity.com/blog/unity-ai-mcp-how-to-get-started
- https://packages.unity.com/com.unity.pipeline (1.2.0 메타데이터·패키지 문서·소스)
- https://packages.unity.com/com.unity.ai.assistant
- https://github.com/CoplayDev/unity-mcp
- https://github.com/IvanMurzak/Unity-MCP
- https://github.com/CoderGamester/mcp-unity

**Unity 엔진**
- https://docs.unity.com/en-us/engine/6000.3/manual/unity-editor/command-line-arguments/editor
- https://docs.unity.com/en-us/engine/6000.3/manual/cameras/urp/multiple/user-render-requests
- https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/terraindata/heightmapresolution
- https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/terraindata
- https://docs.unity.com/en-us/engine/6000.3/manual/packages-list/dependencies-lp/upm-localpath
- https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/NavMeshSurface.html
- https://docs.unity3d.com/ja/2022.3/Manual/CLIBatchmodeCoroutines.html (배치모드 `WaitForEndOfFrame` 제한)
- https://issuetracker.unity3d.com/issues/batchmode-if-project-is-run-in-batchmode-unity-doesnt-render-to-texture2d-dot-readpixels (5.3.1, 참고용)
- https://discussions.unity.com/t/coreclr-scripting-and-serialization-update-june-2026/1723299
- https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/scripting-backends/coreclr
- https://unity.com/products/pricing-updates
- https://unity.com/products

**Unreal**
- https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-mcp-in-unreal-editor
- https://dev.epicgames.com/documentation/en-us/unreal-engine/scripting-the-unreal-editor-using-python
- https://www.unrealengine.com/news/unreal-engine-5-7-is-now-available (검색 결과 발췌로 확인. 본문 직접 열람은 403)
- https://forums.unrealengine.com/t/unreal-engine-5-7-released/2673913
- https://www.tweaktown.com/news/107858/unreal-engine-5-7-preview-now-out-with-production-ready-procedural-content-generation-framework/index.html (프리뷰 성능 수치)
- https://forums.unrealengine.com/t/5-8-experimental-modelcontextprotocol-mcp-server-instantly-drops-connections/2729488
- https://www.unrealengine.com/en-US/eula-change-log/unreal (검색 결과 발췌로 확인)
- https://www.unrealengine.com/blog/we-are-updating-unreal-engine-twinmotion-and-realitycapture-pricing-in-late-april
- https://github.com/ChiR24/Unreal_mcp
- https://github.com/chongdashu/unreal-mcp
- https://github.com/flopperam/unreal-engine-mcp
- https://github.com/kvick-games/UnrealMCP
- https://github.com/db-lyon/ue-mcp

저장소의 stars, 이슈, 커밋, 릴리스 날짜는 2026-12-24에 GitHub API로 조회했다.
