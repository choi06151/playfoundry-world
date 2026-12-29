# 이 저장소에서 일하는 에이전트를 위한 안내

## 지킬 것

1. 사용자 파일, 다른 스튜디오 폴더, 사용자가 연 에디터를 건드리지 않는다. 엔진 작업은 `UnityTestProject/`나 설정으로 지정된 프로젝트에서만 한다.
2. 유료 도구와 API는 승인 없이 쓰지 않는다.
3. 실행해 보지 않은 것을 완료라고 쓰지 않는다. 추정(`static_estimate`), 시뮬레이션(`simulation`), 엔진 측정(`engine_measured`)을 섞지 않는다. 필수 검사의 `unknown`은 통과가 아니다.
4. 코어(`Packages/com.worldstudio.core`)에서 `System.Random`, `UnityEngine`, 현재 시각, 절대 경로를 쓰지 않는다. 난수는 `Rng`를 `Fork("이름")`해서 쓴다.
5. 새 생성기에는 여러 seed를 도는 테스트를, 새 검사에는 통과 예와 실패 예를 함께 추가한다.
6. 공개 계약(스펙, 산출물)을 바꾸면 `worldstudio schemas --write`를 실행한다.

## 명령

```bash
dotnet build src/WorldStudio.Cli          # 빌드
bash Tests/run.sh                         # 전체 테스트 (묶음별 병렬)
bash Tests/run.sh AgentTests              # 묶음 하나
python Tests/mcp_smoke.py                 # MCP 서버 확인
python Tests/scene_tests.py               # 스캔 배경 배치 파일 검사
python Tests/unity_offline.py             # Unity를 켜지 않고 어댑터 C#과 셰이더 컴파일
python Tests/unity_tests.py               # Unity 안에서 재현성, 플레이 확인 (에디터 필요)
worldstudio doctor                        # 환경 확인
```

## 폴더

| 폴더 | 내용 |
|---|---|
| `Packages/com.worldstudio.core` | 생성기, 검사, 점수, 수리, 플레이테스트. C# 9, 엔진 의존 없음 |
| `src/WorldStudio.Core` | 위 소스를 .NET용으로 컴파일 |
| `src/WorldStudio.Cli` | CLI, MCP, 작업 관리, 산출물, 에이전트 지휘 |
| `Adapters/{Unity,Unreal,Blender}` | 엔진별 출력 |
| `Adapters/Assets` | CC0 스캔 내려받기, 배치 파일 검사 |
| `Adapters/{ArtStudio,ResearchLab}` | 선택 연동 설명 |
| `Schemas`, `Profiles`, `Templates` | 계약, 플레이어·스타일·성능 프로필, 스펙 예시 |
| `Tests` | .NET 테스트, MCP 확인 스크립트 |
| `Output`, `Workspace`, `Logs` | 실행 결과. 저장소에 넣지 않는다 |

## 역할과 순서

`worldstudio agents run --runner claude --brief "..."`은 역할마다 별도의 Claude Code 세션을 띄운다. 에이전트는 스펙 변경과 판정만 제안하고, 생성과 파일 쓰기는 코드가 한다. 역할별로 바꿀 수 있는 값은 `worldstudio agents roles`로 본다. 자세한 내용은 `Docs/Architecture/AGENTS.md`에 있다.

사실적인 Unreal 배경을 만들 때는 먼저 `.claude/skills/scan-scene/SKILL.md`를 따른다. 특정 장소의 배치와 테마는 게임 프로젝트에 두고 `Templates`에는 넣지 않는다.

스타일라이즈드나 카툰 맵은 `.claude/skills/stylized-look/SKILL.md`를 따른다.

직접 작업할 때의 순서: 스펙 → `graybox` → 검사 통과 → `generate` 또는 `decorate` → `export` → 스크린샷 확인.

## 코드 규칙

- 이름과 주석은 영어, 문서는 한국어로 쓴다.
- CLI와 테스트 파일은 네임스페이스 안에 `using Json = WorldStudio.Core.Json;`을 둔다. 스키마 패키지에 같은 이름의 네임스페이스가 있다.
- 좌표는 미터, Y가 위, 왼손 좌표계다. JSON은 snake_case다.
