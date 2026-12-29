# AI World & Level Design Studio

> [PlayFoundry](https://github.com/choi06151/playfoundry)를 이루는 11개 스튜디오 중 하나입니다. 전체를 한 번에 설치하는 방법과 사용법은 [그곳](https://github.com/choi06151/playfoundry)에서 시작하세요.

짧은 요청이나 JSON 스펙에서 게임 맵을 만들고, 끝까지 플레이할 수 있는지 검사한 뒤, 게임 엔진에서 열 수 있는 씬으로 내보낸다.

- **의도는 사람과 AI가, 배치는 결정적 알고리즘이, 합격은 검사가 정한다.** 같은 스펙과 seed는 같은 맵을 만든다.
- 혼자서 동작한다. 다른 스튜디오, 유료 서비스, GPU가 필요하지 않다.
- 엔진 없이도 생성, 검사, 미리보기, 비교가 된다. 엔진은 출력할 때만 쓴다.

## 빠른 시작

필요한 것: [.NET SDK 10](https://dotnet.microsoft.com/download). Unity 출력에는 Unity 6000.3이 추가로 필요하다.

```bash
dotnet build src/WorldStudio.Cli
alias worldstudio="$PWD/src/WorldStudio.Cli/bin/Debug/net10.0/worldstudio"

worldstudio doctor
worldstudio generate --type dungeon --seed 7 --name My_Dungeon
worldstudio export --engine unity --input Output/My_Dungeon
```

문장으로 시작할 수도 있다. 문장 해석기는 키워드만 읽으므로, 무엇을 가정했는지 함께 출력한다.

```bash
worldstudio generate --text "다크 판타지 던전, 방 15개, 보스룸, 상점, 비밀방, 빠른 대쉬"
```

같은 맵을 `--look stylized`나 `--look cartoon`으로 다시 꾸밀 수 있다. 길과 적은 그대로이고 모양, 색, 빛만 바뀐다.

```bash
worldstudio decorate --input Output/<이름> --look cartoon
```

## 만들 수 있는 맵

| `map_type` | 내용 | 주요 알고리즘 |
|---|---|---|
| `dungeon` | 3D 로그라이트 던전, 잠금과 열쇠, 상점, 비밀방 | 미션 문법, BSP, 랜덤 워크, 들로네+MST |
| `tilemap_dungeon` | 2D 탑다운 던전 | BSP, 47칸 자동 타일 |
| `tilemap_wfc` | 2D 야외 지도 | Wave Function Collapse |
| `platformer_2d` | 옆에서 보는 플랫폼 | 점프 가능 거리 기반 조립 |
| `cave` | 동굴 | 세포 자동자 |
| `boss_arena`, `combat_arena` | 전투 공간 | 회피 분석 |
| `parkour` | 점프, 대쉬, 이단 점프 코스 | 점프 물리 시뮬레이션 |
| `voxel_world` | 청크 복셀 월드 | 잡음, 동굴, 탐욕 메싱, 마칭 큐브 |
| `natural_terrain` | 산, 강, 섬, 숲 | 수력 침식, 강 추적, 등산로 |
| `cube_world` | 6면 × 3×3칸이 회전하는 월드 | 위상 플러그인 |

마을, 도시, 오픈 월드, 멀티플레이 아레나는 아직 없다.

## 결과물

```
Output/<이름>/
  artifact.json          ID, 버전, 생성 시각, 설정, 파일 해시, QA 결과
  Source/                level_spec, generation_config, layout_graph, map_data
  Graybox/  Environment/  Navigation/  Gameplay/  Prefabs/
  Scenes/                Unity 패키지 (export 후)
  Preview/               지도, 플레이 경로, 엔진 스크린샷
  QA/                    구조, 이동, 게임플레이, 시각, 성능, 플레이테스트 보고서, report.html
  README.md
```

기존 파일은 덮어쓰지 않는다. 내용이 다르면 새 폴더에, 같으면 버전만 올린다.

## 부르는 방법

| 방법 | 시작점 |
|---|---|
| CLI | `worldstudio help` |
| MCP | `worldstudio mcp --mode readonly\|generate\|full` |
| .NET | `StudioPipeline.Run(spec)` (코어), `StudioApi` (파일 저장 포함) |
| Unity 에디터 | `Window > World Studio` |
| Unity 실행 중 | `WorldStudioRuntimeLevel` 컴포넌트 |
| Claude Code | `.claude/agents/` 17개 역할, `.claude/skills/` 48개 스킬 |

## 문서

- [설치](Docs/Guides/INSTALL.md), [사용 설명서](Docs/Guides/MANUAL.md)
- [스타일라이즈드·카툰 맵](Docs/Guides/STYLIZED.md) (Unity), [스캔 배경 만들기](Docs/Guides/SCENES.md) (Unreal, 사실적)
- [구조](Docs/Architecture/OVERVIEW.md), [설계 결정](Docs/Architecture/DECISIONS.md), [멀티 에이전트](Docs/Architecture/AGENTS.md)
- [API](Docs/Integration/API.md), [입출력 스키마](Docs/Integration/InputOutputSchemas.md), [기능 목록](Docs/Integration/Capabilities.md), [외부 의존성](Docs/Integration/ExternalDependencies.md), [어댑터 작성](Docs/Integration/AdapterGuide.md)
- [테스트 맵 결과](Docs/TEST_MAPS.md), [알려진 문제](Docs/Troubleshooting/KNOWN_ISSUES.md), [라이선스](Docs/LICENSES.md)
- 조사 기록: `Docs/Research/`

에이전트로 이 저장소에서 작업한다면 [AGENTS.md](AGENTS.md)를 먼저 읽는다.

## 라이선스

[MIT](LICENSE). 자유롭게 쓰고 고치고 팔 수 있습니다. 함께 들어 있는 다른 사람의 폰트, 소리, 코드는 각자의 라이선스를 따릅니다.
