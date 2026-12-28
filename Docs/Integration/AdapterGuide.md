# 어댑터 작성

원칙: 어댑터는 파일 계약만 안다. 다른 스튜디오의 코드를 불러오지 않고, 상대 폴더에 쓰지 않으며, 설정이 없으면 조용히 꺼진다.

| 접점 | 인터페이스 | 위치 | 기본 구현 |
|---|---|---|---|
| 에셋 공급 | `IAssetSource` | `src/WorldStudio.Cli/Assets.cs` | `ArtStudioSource` |
| 플레이어 수치 | `IResearchSource` | 같은 파일 | `ResearchFolder` |
| 이벤트 수신 | `IStudioCoreSink` | 같은 파일 | `JsonLinesSink` |
| 맵 생성기 | `IMapGenerator` | `Packages/com.worldstudio.core/Runtime/Generators` | 11종 |
| 에이전트 실행기 | `IAgentRunner` | `src/WorldStudio.Cli/Agents.cs` | `ClaudeRunner`, `RulesRunner` |
| Unity 프리팹 선택 | `IAssetResolver` | `Adapters/Unity/.../BuildContracts.cs` | `ModelCatalog`, `WorldStudioAssetCatalog` |

## 에셋 공급자 추가

1. `IAssetSource`를 구현한다. `Probe`는 상태를, `Catalog`는 `asset_catalog` 형식의 목록을 돌려준다.
2. `Adapters.AssetSource`에 설정 키와 함께 추가한다.
3. 실패해도 생성은 계속돼야 한다. 카탈로그를 읽지 못하면 기본 도형을 쓴다.

## 맵 생성기 추가

1. `IMapGenerator`를 구현하고 `Generators` 목록에 등록한다. 난수는 받은 `Rng`만 쓴다.
2. `MapData`에 구조와 `graph`를 채운다. 이동 방식이 새로우면 `INavGraph`도 구현한다.
3. 여러 seed를 도는 테스트와 템플릿 스펙을 추가한다.

## 새 엔진 추가

`map_data.json`을 읽는 스크립트 하나면 된다. `Adapters/Unreal/import_map.py`가 가장 짧은 예다. 지켜야 할 것은 세 가지다. 기존 파일을 덮어쓰지 않기, 저장한 결과를 다시 읽어 확인하기, 결과를 JSON으로 남기기.

## 공통 Studio Core

지금은 없다. `adapters.event_log`에 파일 경로를 주면 산출물과 작업 이벤트가 JSON 한 줄씩 쌓인다. 나중에 공통 Core가 생기면 `IStudioCoreSink` 구현 하나를 추가하면 되고, 생성 코드는 바뀌지 않는다. 다른 스튜디오에 이 인터페이스를 요구하지 않는다.

```json
{ "schema_note": "한 줄 예시", "studio": "ai-world-level-design-studio", "time": "2026-12-24T06:00:00Z" }
```
