# 02. 오픈소스 절차적 생성(PCG) 코드 조사

- 조사일: 2026-12-24
- 대상: C# 9 / netstandard2.1 공용 소스를 .NET 10 CLI와 Unity 6.3 UPM 패키지가 함께 쓰는 결정론적 레벨 생성 라이브러리
- 방법: GitHub API(저장소, 릴리스, 라이선스 파일), NuGet nuspec, 고정 커밋의 원본 소스, 공식 문서
- 표기: **미확인** = 이번 조사에서 근거를 찾지 못했거나 직접 시험하지 않은 항목. "판단"은 확인된 사실에서 끌어낸 의견이다.

## 1. 결론

| 판정 | 항목 |
|---|---|
| **Adopt** | FastNoiseLite(소스), DelaunatorSharp(소스), DeBroglie 2.1.0(DLL), MCP C# SDK 2.5.0(CLI/서버 전용), JsonSchema.Net **8.0.5 고정**(CLI 전용) |
| **Optional** | DotRecast(내비메시 검증), LDtk / Tiled(교환 포맷), ML-Agents(후기 플레이테스트), Edgar-Unity, MCP for Unity, Autopilot, NJsonSchema |
| **Reference only** | mxgmn/WaveFunctionCollapse, NetworkX, vazgriz/DungeonGenerator, Edgar-DotNet, GoRogue, RogueSharp, vercidium meshing, Marching Cubes 3종, 침식 2종, Poisson Disc, gym-pcgrl |
| **Reject** | mcp-for-blender의 코드 포함(GPL-3.0). 별도 프로세스 도구로만 사용 가능. JsonSchema.Net 9.x 바이너리(유지보수 요금 EULA) |

직접 구현을 권하는 부분: 방 배치, 격자 A*/BFS 검증, 그리디 메싱, 마칭 큐브, 수력 침식, Poisson disk. 모두 알고리즘이 작고, 후보 코드는 Unity API나 `UnityEngine.Random`, 렌더러에 묶인 경우가 많아 결정론적 공용 코어에 그대로 넣기 어렵다(판단).

### 플랫폼 기준

- Unity 6.3의 C# 언어 버전은 **C# 9.0**이다. `init`/`record`는 `IsExternalInit` 선언이 필요하고, 직렬화 타입에 record를 쓰면 안 된다. [Unity C# 컴파일러 문서](https://docs.unity3d.com/6000.3/Documentation/Manual/csharp-compiler.html)
- 기본 API 호환 수준은 **.NET Standard 2.1**이다. .NET Standard를 대상으로 한 관리형 플러그인은 지원되고, .NET Core 대상 플러그인은 지원되지 않는다. [Unity .NET 프로필 문서](https://docs.unity3d.com/6000.3/Documentation/Manual/dotnet-profile-support.html)

## 2. 필수 조사 대상

### 2.1 요약

| 저장소 | 유지보수 상태 | 라이선스(원문 확인) | netstandard2.1 / Unity 6.3 | 판정 |
|---|---|---|---|---|
| [mxgmn/WaveFunctionCollapse](https://github.com/mxgmn/WaveFunctionCollapse) | ★25.7k, 마지막 커밋 2026-03-22, 릴리스 v1.00(2022-07-21) | MIT. 단, 예제 이미지와 타일은 소프트웨어에 포함되지 않는다고 명시 | 실행 프로그램 형태(커밋 로그상 net10.0). 라이브러리 패키지 없음 | Reference only |
| [BorisTheBrave/DeBroglie](https://github.com/BorisTheBrave/DeBroglie) | ★540, 2025-12-21 커밋. NuGet 2.1.0(GitHub 릴리스 목록은 v2.0.0까지) | MIT | NuGet DLL이 `netstandard2.0`, 의존성 0. FAQ에 Unity 동작 명시 | **Adopt** |
| [Auburn/FastNoiseLite](https://github.com/Auburn/FastNoiseLite) | ★3.7k, 2026-06-21 커밋, v1.1.1(2024-03-05) | MIT | 단일 C# 파일. C# 9 / netstandard2.1 컴파일 확인 | **Adopt** |
| [deepnight/ldtk](https://github.com/deepnight/ldtk) | ★5.2k, 2026-10-06 커밋, v1.5.3(2024-01-15). 약 3년간 새 릴리스 없음 | MIT | 에디터 앱(Haxe/Electron). JSON으로 연동 | Optional |
| [mapeditor/tiled](https://github.com/mapeditor/tiled) | ★13.2k, 2026-12-20 커밋, v1.12.2(2026-05-27). 활발 | 앱과 플러그인 GPL, libtiled 등 BSD 2-Clause | 에디터 앱(C++/Qt). TMX/JSON으로 연동 | Optional |
| [Unity-Technologies/ml-agents](https://github.com/Unity-Technologies/ml-agents) | ★20k, 2026-12-14 푸시, GitHub 릴리스 release_23(2025-09-02), develop의 패키지 버전 4.1.0 | Apache-2.0 | `unity: 6000.0` 이상. 6.3 실제 시험은 미확인 | Optional |
| [networkx/networkx](https://github.com/networkx/networkx) | ★17.5k, 3.7(2026-09-21). 활발 | BSD 3-Clause | Python 3.12 이상 전용. C#에 포함 불가 | Reference only |
| [ahujasid/mcp-for-blender](https://github.com/ahujasid/mcp-for-blender) | ★41k, 2026-12-21, PyPI 2.7.0. 활발 | **GPL-3.0-or-later** | Python 3.10 이상과 Blender 애드온. Unity와 무관 | 코드 포함 Reject / 외부 도구로 Optional |

### 2.2 상세 평가

| 항목 | 상업적 이용 | MCP 지원 | CLI / API | 자동화 적합성 | 비용 | 성능 / 확장성 |
|---|---|---|---|---|---|---|
| WaveFunctionCollapse | 가능(고지 유지). 샘플 타일은 제외 | 확인된 것 없음 | `samples.xml` 기반 실행 프로그램 | 중간 | 무료 | README가 모순 상태로 중단될 수 있음을 명시하고, 관련 판정 문제는 NP-hard라고 설명. 수치는 미확인 |
| DeBroglie | 가능 | 없음(확인 안 됨) | C# API, 별도 콘솔 프로젝트 | 높음. 난수 주입, 백트래킹, 실패 사유 제공 | 무료 | 크기가 커질수록 전파 비용과 모순 위험 증가(판단). 수치 미확인 |
| FastNoiseLite | 가능 | 없음 | C# API | 높음. 정수 시드 | 무료 | README가 성능 중심 설계라고 설명. 더 빠른 SIMD판으로 FastNoise2를 안내. 이 환경 수치 미확인 |
| LDtk | 가능 | 비공식 [gazure/ldtk-mcp](https://github.com/gazure/ldtk-mcp)(MIT, ★7, Rust, stdio) | 공식 [JSON 스키마](https://ldtk.io/files/JSON_SCHEMA.json). 헤드리스 CLI는 미확인 | 중간. 파일 직접 생성 가능 | 무료 | 해당 없음(에디터). 대형 맵 한계 미확인 |
| Tiled | 도구 사용 가능. GPL 코드를 제품에 링크하지 말 것 | 비공식 [PengLx/TiledMCP](https://github.com/PengLx/TiledMCP)(라이선스 표시 없음), [shpaker/tiled-mcp](https://github.com/shpaker/tiled-mcp)(MIT). 둘 다 ★3 이하 | [`--export-map`, `--export-tileset`](https://doc.mapeditor.org/en/stable/manual/export/) | 높음. 단, Linux 헤드리스에서는 `xvfb-run` 필요 | 무료 | 대형 맵 한계 미확인 |
| ML-Agents | 가능(Apache-2.0 고지) | 확인된 것 없음 | Unity 패키지와 Python 학습 도구 | 중간. 학습 환경과 보상 설계가 필요 | 무료, 학습 연산 비용 별도 | 수치 미확인 |
| NetworkX | 가능 | 확인된 것 없음 | Python API | 오프라인 분석에 적합 | 무료 | [2025년 비교 연구](https://link.springer.com/article/10.1007/s13278-025-01409-y)(검색 요약으로만 확인)에서 대부분의 항목이 graph-tool, igraph보다 느림 |
| mcp-for-blender | 도구 사용 가능. 코드를 배포물에 섞으면 GPL 의무 발생 | **자체가 MCP 서버** | `uvx mcp-for-blender` | 에셋 제작 보조용 | 도구는 무료, 외부 생성 서비스는 별도 | 해당 없음 |

추가로 주의할 점:

- **mcp-for-blender 라이선스 변경**: PyPI의 옛 패키지 `blender-mcp`는 MIT로 표시되고, 현재 `mcp-for-blender` 2.7.0은 GPL-3.0-or-later이다. 저장소 LICENSE는 2026-11-29 커밋에서 바뀌었다. "blender-mcp는 MIT"라는 옛 정보를 쓰면 안 된다.
- **mcp-for-blender 보안**: 기본값에서 AI가 Blender 안에서 임의의 Python 코드를 실행할 수 있다. README는 `BLENDER_MCP_SAFE_MODE=1`로 위험한 스크립트를 차단하도록 안내하며, 원격 측정 제어 항목도 따로 있다.
- **LDtk**: 문서상 JSON 구조는 1.5.3이다. 릴리스가 오래 멈춰 있어 내부 원본 포맷으로 삼지 말고 내보내기 어댑터로만 두는 편이 안전하다(판단).

## 3. 분야별 추가 후보

### 3.1 던전 생성

| 후보 | 상태 / 라이선스 | 호환성과 평가 | 판정 |
|---|---|---|---|
| [vazgriz/DungeonGenerator](https://github.com/vazgriz/DungeonGenerator) | ★844, 2023-07-19, MIT(LICENSE.md) | 방 배치 → Delaunay → 간선 선택 → A* 복도 구조. Unity 프로젝트이며, 우선순위 큐(BlueRaja)와 Delaunay(Simon Zeni)는 별도 라이선스 | Reference only |
| [Edgar-DotNet](https://github.com/OndrejNepozitek/Edgar-DotNet) | ★361, NuGet 2.0.0-alpha.1(2020), MIT | netstandard2.0. 방 그래프를 입력으로 받는 방식이 강점. README가 리팩터링 중이라고 경고. System.Drawing.Common 프리뷰, YamlDotNet 등 의존성이 많음 | Reference only |
| [Edgar-Unity](https://github.com/OndrejNepozitek/Edgar-Unity) | ★920, v2.1.0(2026-07-30), MIT. 유료 PRO판 별도 | `unity: 2019.3`. 6.3 시험 미확인. Unity 밖 CLI에서 사용 불가(판단) | Optional |
| [GoRogue](https://github.com/Chris3606/GoRogue) | ★533, 안정판 2.6.4, 3.0은 beta11, MIT | 2.6.4는 netstandard2.0, 3.0 소스는 netstandard2.1 포함. 맵 생성, 경로 탐색, FOV 제공. 의존성 3개 이상 | Reference only |
| [RogueSharp](https://github.com/FaronBracy/RogueSharp) | ★637, 2024-08-03, 안정판 4.2.0(2019), MIT | netstandard1.0. 5.0은 프리릴리스에 머무름 | Reference only |

### 3.2 복셀 / 그리디 메싱 / 마칭 큐브

| 후보 | 상태 / 라이선스 | 평가 | 판정 |
|---|---|---|---|
| [vercidium-patreon/meshing](https://github.com/vercidium-patreon/meshing) | ★686, 2024-08-14, MIT | C# 그리디 메싱(`ChunkMeshActual.cs`). Silk.NET 렌더러와 결합된 독립 프로그램 | Reference only |
| [roboleary/GreedyMesh](https://github.com/roboleary/GreedyMesh) | ★172, 2016, Java. GitHub API가 라이선스를 감지하지 못함 | 권리 상태가 불분명하므로 코드 복사 금지 | Reject |
| [Scrawk/Marching-Cubes](https://github.com/Scrawk/Marching-Cubes) | ★522, 2023-07-30, MIT | Unity C# 구현. CPU 이식 시 참고하기 좋음 | Reference only |
| [Eldemarkki/Marching-Cubes-Terrain](https://github.com/Eldemarkki/Marching-Cubes-Terrain) | ★601, MIT. README가 **개발 중단** 명시 | Job System과 Burst 사용. Unity 전용 | Reference only |
| [keijiro/ComputeMarchingCubes](https://github.com/keijiro/ComputeMarchingCubes) | ★481, 2024-08-12, Unlicense | GPU 컴퓨트 방식. .NET CLI에서 사용 불가 | Reference only(Unity 미리보기용) |

### 3.3 수력 침식

| 후보 | 상태 / 라이선스 | 평가 | 판정 |
|---|---|---|---|
| [SebLague/Hydraulic-Erosion](https://github.com/SebLague/Hydraulic-Erosion) | ★1.0k, 2024-01-04, MIT | 물방울 방식. `Erosion.cs` 한 파일이 중심이지만 Unity 프로젝트. 시드 난수와 고정 순회 순서로 다시 구현 권장 | Reference only |
| [dandrino/terrain-erosion-3-ways](https://github.com/dandrino/terrain-erosion-3-ways) | ★968, 2022-11-22, MIT | Python으로 세 가지 접근 비교 | Reference only |

### 3.4 Delaunay / Poisson disk

| 후보 | 상태 / 라이선스 | 평가 | 판정 |
|---|---|---|---|
| [nol1fe/delaunator-sharp](https://github.com/nol1fe/delaunator-sharp) | ★507, v1.0.11(2025-02-10), 열린 이슈 0, MIT | netstandard2.0. 핵심 소스 9개 파일, 외부 의존성 없음. 초당 처리량 미확인 | **Adopt(소스 포함)** |
| [BurstTriangulator](https://github.com/andywiecko/BurstTriangulator) | ★410, 2026-11-17, MIT | Burst 기반이라 CLI와 공유 불가(판단). 대량 점의 Unity 전용 경로에서만 검토 | Optional |
| [SebLague/Poisson-Disc-Sampling](https://github.com/SebLague/Poisson-Disc-Sampling) | ★103, 2020-10-05, MIT | Unity용 단일 스크립트. Bridson 방식을 주입된 난수로 직접 구현 권장 | Reference only |

### 3.5 레벨 디자인 자동화 / 맵 검증 / 자동 플레이테스트

GitHub 검색에서 범용 "레벨 디자인 자동화" C# 라이브러리 중 채택할 만한 것은 찾지 못했다. 실용적인 구성은 자체 격자 검증(도달 가능성, 최단 경로, 병목)을 먼저 두고, 필요할 때만 아래 도구를 붙이는 것이다.

| 후보 | 상태 / 라이선스 | 평가 | 판정 |
|---|---|---|---|
| [ikpil/DotRecast](https://github.com/ikpil/DotRecast) | ★980, 2026.3.1(2026-08-02), Zlib | NuGet이 **netstandard2.1**과 net8~10 지원. 3D 메시의 보행 가능성을 Unity 없이 CLI에서 검사할 수 있는 후보. 결정론과 6.3 동작은 미확인 | Optional(3D 단계에서 우선 검토) |
| [recastnavigation](https://github.com/recastnavigation/recastnavigation) | ★8.9k, v1.6.0(2023-05-21), Zlib | C++ 원본. 네이티브 바인딩 부담 | Reference only |
| [ramenvr/autopilot](https://github.com/ramenvr/autopilot) | ★969, 2026-12-22, Apache-2.0 | Unity 6용 LLM 플레이테스트, MCP 제공. 계정 로그인과 LLM 사용량이 필요. 비결정적이므로 합격 판정의 근거로 쓰지 말 것 | Optional |
| [CoplayDev/unity-mcp](https://github.com/CoplayDev/unity-mcp) | ★16.9k, v10.3.0(2026-10-04), MIT | Unity 2021.3~6.x, Python 3.10 이상. 에디터 제어와 테스트 실행 | Optional |
| [amidos2006/gym-pcgrl](https://github.com/amidos2006/gym-pcgrl) | ★135, 2024-12-13, MIT | 강화학습 기반 레벨 생성 연구 코드(Python) | Reference only |

## 4. .NET JSON Schema 검증

| 항목 | [NJsonSchema](https://github.com/RicoSuter/NJsonSchema) | [JsonSchema.Net](https://github.com/json-everything/json-everything) |
|---|---|---|
| 최신 안정판 | 11.6.2(2026-11-11) | 9.7.3 |
| 라이선스 | **MIT**(패키지와 LICENSE.md) | 소스는 MIT. **9.0.0부터 NuGet 바이너리는 OSMF EULA**. 확인한 8.0.5는 MIT |
| 요금 | 없음 | EULA상 소프트웨어를 수익 활동에 사용하고 연 총매출이 US$10,000 이상인 사용자는 바이너리 유지보수 요금 대상. 소스를 직접 빌드하면 EULA 적용 제외. 금액은 미확인 |
| 대상 프레임워크 | netstandard2.0, net8.0, net462 | netstandard2.0, net8.0 이상(8.0.5와 9.7.3 모두) |
| JSON 라이브러리 | Newtonsoft.Json 13.0.3 | JsonPointer.Net 등(8.0.5는 Json.More.Net, Humanizer.Core로 이어짐) |
| 스키마 버전 | README는 "draft v4+". 11.6.2 핵심 직렬화 코드에서 `const`, `if`, `$defs`, `prefixItems` 속성을 찾지 못함 | 현재 문서 기준 draft 6 이상, 2020-12 포함 |
| 판정 | Optional(draft-04 수준의 단순 스키마) | **Adopt: 8.0.5로 버전 고정, CLI 전용** |

권장 사항:

1. CLI에서 `<PackageReference Include="JsonSchema.Net" Version="[8.0.5]" />`로 고정한다. 자동 업데이트로 9.x에 올라가면 라이선스 조건이 달라진다.
2. 8.0.5는 이전 메이저 버전이라 앞으로 수정이 제공될지는 미확인이다. 필요하면 MIT 소스를 직접 빌드하는 선택지가 있다.
3. Unity 패키지에는 스키마 라이브러리를 넣지 않는다. 의존 DLL 충돌을 피하기 위해 공용 코어에서는 직접 작성한 구조 검증만 수행한다(판단).

근거: [9.7.3 라이선스 페이지](https://www.nuget.org/packages/JsonSchema.Net/9.7.3/License)(패키지에 포함된 `OSMFEULA.txt`를 직접 확인), [JsonSchema.Net 문서](https://docs.json-everything.net/schema/basics/)

## 5. 공식 MCP C# SDK

- 저장소: [modelcontextprotocol/csharp-sdk](https://github.com/modelcontextprotocol/csharp-sdk), ★4.7k, 매우 활발
- 현재 안정판: **2.5.0**(2026-12-18). 1.x 최신은 1.4.2(2026-11-03)
- 라이선스: 패키지는 Apache-2.0. LICENSE 파일에는 MIT에서 Apache-2.0으로 전환 중이며 동의받지 못한 기존 기여분은 MIT로 남는다고 적혀 있다. 둘 다 상업적 이용 가능
- 대상: net10.0, net11.0, netstandard2.0. netstandard2.0판은 의존 패키지가 많으므로 Unity에 넣지 말고 .NET 10 프로세스로 분리한다(판단)
- 판정: **Adopt**

```
dotnet add package ModelContextProtocol --version 2.5.0
dotnet add package Microsoft.Extensions.Hosting
```

```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using System.ComponentModel;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();
await builder.Build().RunAsync();

[McpServerToolType]
public static class EchoTool
{
    [McpServerTool, Description("Echoes the message back to the client.")]
    public static string Echo(string message) => $"hello {message}";
}
```

stdout은 프로토콜 전용이므로 로그는 반드시 stderr로 보낸다. 코드는 v2.5.0 태그의 [시작 문서](https://github.com/modelcontextprotocol/csharp-sdk/blob/v2.5.0/docs/concepts/getting-started.md)를 옮긴 것이며, 이번 조사에서 빌드하거나 실행하지는 않았다. SDK 2.5.0은 Microsoft.Extensions 11.0.1에 의존하므로 Hosting도 11.0.1로 맞추는 것이 무난하다(판단).

## 6. 프로젝트에 포함한 파일

| 경로 | 버전 / 커밋 | 형태 |
|---|---|---|
| `ThirdParty/FastNoiseLite/` | 1.1.1, `785f37a9ad76e283586a379675085f2063ae03f7` | 소스 1개, LICENSE, SOURCE.md |
| `ThirdParty/DelaunatorSharp/` | 1.0.11, `d259dae33d35cd7db0c46c20e7c2d3818dae4802` | 소스 9개, LICENSE, SOURCE.md |
| `ThirdParty/DeBroglie/` | NuGet 2.1.0, `c49b7c10d36064f3cce39dfb9f96a920991b09fd` | netstandard2.0 DLL, LICENSE, SOURCE.md |

검증 범위: 세 라이브러리를 `netstandard2.1`, `LangVersion 9.0`으로 함께 **컴파일**했고 경고와 오류는 0개였다. 내려받은 코드는 실행하지 않았으므로 런타임 동작, Unity 6.3 가져오기, IL2CPP 빌드는 **미확인**이다.

## 7. 결정론을 위한 주의점

1. **DeBroglie 난수**: `RandomDouble`을 지정하지 않으면 내부에서 `new Random()`을 사용하므로 매번 결과가 달라진다. 항상 자체 PRNG를 주입한다. `System.Random`은 런타임 사이의 동일 수열을 전제로 삼지 않는다.
2. **DeBroglie 타일 값**: `Tile`의 해시는 값의 `GetHashCode()`를 그대로 쓴다. .NET의 문자열 해시는 프로세스마다 달라질 수 있으므로 타일 값은 `int`로 둔다(예방 조치. 실제 순서 영향은 미확인).
3. **DeBroglie 2D 테두리**: `BorderSides.All`에는 Z면도 들어 있다. 깊이가 1인 2D 격자에서는 모든 칸이 테두리로 처리되므로 X/Y 네 면만 지정한다.
4. **DeBroglie 실패 처리**: 결과가 `Resolution.Decided`인지 확인하고, 실패하면 시드에서 파생한 다음 값으로 정해진 횟수만큼 다시 시도한다.
5. **PathConstraint 이름**: 2.0.0에서 기존 `PathConstraint`가 `ConnectedConstraint` + `PathSpec` / `EdgedPathSpec`으로 대체되었다.
6. **FastNoiseLite 부동소수점**: `float` 연산이므로 CoreCLR, Mono, IL2CPP 사이의 비트 단위 일치는 미확인이다. 노이즈 값을 저장하거나 비교하기 전에 정수 단계로 양자화하고, CLI와 Unity 양쪽에서 같은 골든 테스트를 돌린다. 경계값 근처에서는 양자화만으로 차이를 완전히 없앨 수 없다.
7. **DelaunatorSharp**: 입력 순서를 고정하고 중복점을 미리 제거한다. 점이 3개 미만이거나 삼각분할이 불가능한 입력(예: 모두 일직선)은 예외가 발생하므로 별도 처리한다.

## 8. 남은 미확인 항목

- 포함한 세 라이브러리의 런타임 결과, Unity 6.3 / IL2CPP 동작, 처리 성능
- CLI와 Unity 사이의 부동소수점 결과 일치
- DeBroglie DLL과 표기된 소스 커밋의 재현 빌드 일치
- JsonSchema.Net 유지보수 요금의 실제 금액과 8.x 후속 수정 여부
- LDtk 헤드리스 CLI 유무, Tiled와 LDtk의 대형 맵 한계
- Edgar-Unity, DotRecast, ML-Agents의 Unity 6.3 실제 동작

별 수와 날짜는 2026-12-24 GitHub API 기준이다. 라이선스 해석은 기술 검토이며 법률 자문이 아니다.
