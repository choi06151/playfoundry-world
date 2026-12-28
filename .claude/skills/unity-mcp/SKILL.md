---
name: unity-mcp
description: AI 도구에서 스튜디오나 열린 Unity 에디터를 MCP로 다룰 때 사용. MCP server, Unity MCP, tool safety.
---

# unity-mcp

## 목적

레벨 생성은 스튜디오 MCP로, 열린 에디터의 즉석 편집은 Unity MCP로 나누어 처리한다.

## 적용 조건

- MCP 클라이언트에서 레벨을 만들 때
- 사람이 열어 둔 에디터를 확인할 때

## 필요한 입력

- MCP 클라이언트 설정
- 허용할 모드: readonly, generate, full

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)
- 선택: Unity MCP 서버 (별도 설치)

## 실행 절차

1. `worldstudio mcp --mode readonly`로 시작해 도구 목록을 확인한다.
2. 생성이 필요하면 `generate`, 엔진 출력이 필요하면 `full`로 올린다.
3. 오래 걸리는 작업은 `job_id`를 돌려준다. 상태는 작업 도구로 확인한다.
4. 에디터가 테스트 프로젝트를 열고 있으면 일괄 출력이 거부된다. 그때는 `Window/World Studio` 창을 쓴다.

## 관련 스크립트

- `src/WorldStudio.Cli/Mcp.cs`
- `Tests/mcp_smoke.py`
- `Docs/Integration/API.md`

## 품질 기준

- 기존 씬을 덮어쓰지 않는다.
- 읽기 전용 모드에서 파일이 바뀌지 않는다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 도구가 보이지 않는다 | 모드가 낮다. `--mode`를 확인한다. |
| Unity MCP 연결 실패 | 스튜디오 기능은 Unity MCP 없이 모두 동작한다. |

## 사용 예제

```bash
worldstudio mcp --mode generate
python Tests/mcp_smoke.py
```
