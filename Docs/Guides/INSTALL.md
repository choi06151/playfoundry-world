# 설치

## 필수

1. .NET SDK 10을 설치한다. `dotnet --version`이 `10.`으로 시작해야 한다.
2. 저장소 폴더에서 `dotnet build src/WorldStudio.Cli`를 실행한다. 처음에는 NuGet 패키지를 내려받는다.
3. `worldstudio doctor`로 확인한다. 실행 파일은 `src/WorldStudio.Cli/bin/Debug/net10.0/`에 있다.

폴더는 어디에 두어도 된다. 실행 위치의 상위 폴더에서 `STUDIO_MANIFEST.json`을 찾는다. 밖에서 실행하려면 `--root <폴더>`나 환경 변수 `WORLDSTUDIO_HOME`을 준다.

## 선택

| 도구 | 쓰임 | 설정 |
|---|---|---|
| Unity 6000.3 (URP) | 씬 출력, NavMesh, 실행 중 생성 | `unity.editor`, `unity.project` |
| Blender 4.2 이상 | GLB, 모듈 조각 | `tools.blender` |
| Unreal Engine 5.x | 그레이박스 레벨 | `tools.unreal`, `unreal.project` |
| Claude Code CLI | 하위 에이전트 실행 | `tools.claude`, `agents.*` |

보통은 설치 위치를 자동으로 찾는다. 다르면 `worldstudio.json`을 고치지 말고 `worldstudio.local.json`을 만든다. 이 파일은 저장소에 들어가지 않는다.

```json
{
  "unity": { "project": "D:/Work/MyGame" },
  "unreal": { "project": "D:/Work/MyUnreal/MyUnreal.uproject" }
}
```

같은 값을 환경 변수로도 줄 수 있다: `WORLDSTUDIO_UNITY_PROJECT`.

## 내 Unity 프로젝트에 넣기

`Packages/manifest.json`에 두 패키지를 추가한다. 경로는 프로젝트의 `Packages` 폴더 기준이다.

```json
"com.worldstudio.core": "file:<저장소>/Packages/com.worldstudio.core",
"com.worldstudio.unity": "file:<저장소>/Adapters/Unity/com.worldstudio.unity"
```

URP가 없는 프로젝트라면 메뉴 `World Studio > Set Up URP Project`를 실행한다. 이 메뉴는 그래픽 설정을 바꾸므로 기존 프로젝트에서는 백업 후 실행한다.

## MCP 등록

`.mcp.json` 예시:

```json
{
  "mcpServers": {
    "worldstudio": { "command": "<저장소>/src/WorldStudio.Cli/bin/Debug/net10.0/worldstudio", "args": ["mcp", "--mode", "generate"] }
  }
}
```

- `readonly`: 조회와 검사만
- `generate`: 새 산출물 만들기까지
- `full`: Unity 프로젝트에 씬 쓰기까지

## 설치 확인

```bash
bash Tests/run.sh               # .NET 테스트 전체
python Tests/mcp_smoke.py       # MCP 서버
python Tests/unity_tests.py     # Unity 안에서 재현성, 플레이 (에디터 필요, 프로젝트는 닫아 둔다)
```
