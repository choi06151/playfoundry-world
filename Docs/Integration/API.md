# API

공통 규칙: 경로는 저장소 기준 상대 경로나 절대 경로, JSON은 UTF-8 snake_case, 시각은 UTC ISO 8601이다. 계약 버전은 `STUDIO_MANIFEST.json`의 `api_version`이다.

## CLI

모든 명령에 `--json`을 붙이면 표준 출력에 JSON 하나만 나온다. 진행 상황과 가정은 표준 오류로 나간다.

| 종료 코드 | 뜻 |
|---|---|
| 0 | 성공 |
| 1 | 끝났지만 합격하지 못했거나 내보내기에 실패함 |
| 2 | 입력이나 설정 오류 |
| 3 | 취소됨 |

| 명령 | 주요 인자 |
|---|---|
| `generate`, `graybox` | `--spec` \| `--type` \| `--text`, `--seed`, `--candidates`, `--name`, `--out`, `--detach` |
| `evaluate`, `playtest` | `--input`, `--spec` |
| `decorate` | `--input`, `--style`, `--look plain\|stylized\|cartoon` |
| `preview` | `--input`, `--out`, `--view overview\|look` |
| `repair` | `--input` |
| `compare` | `--input <폴더>`, `--spec`, `--out` |
| `export` | `--engine unity\|unreal\|blender`, `--input`, `--overwrite` |
| `requests` | `--input`, `--submit` |
| `jobs` | `list`, `status\|cancel\|retry\|resume <id>` |
| `agents` | `run --brief\|--spec --runner --rounds --budget-usd`, `status <id>`, `roles` |
| `spec`, `validate-spec`, `schemas`, `list`, `algo`, `doctor`, `manifest`, `mcp` | `worldstudio help` 참고 |

`--input`은 산출물 폴더, `map_data.json`, 산출물 ID 중 하나다.

## MCP

`worldstudio mcp --mode <모드>`는 표준 입출력으로 통신한다.

| 모드 | 도구 |
|---|---|
| `readonly` | `create_level_spec`, `get_schema`, `list_studio`, `validate_map`, `evaluate_map`, `run_playtest`, `compare_map_candidates`, `get_map_preview`, `get_qa_report`, `get_generation_job_status` |
| `generate` | 위 + `generate_graybox`, `generate_map`, `generate_dungeon`, `generate_tilemap`, `generate_voxel_world`, `generate_terrain`, `place_assets`, `place_encounters`, `repair_map`, `control_job` |
| `full` | 위 + `export_unity_scene` |

생성 도구는 바로 `job_id`를 돌려준다. `get_generation_job_status`로 확인하고 `control_job`으로 취소, 재시도, 재개한다.

## 작업 상태

`queued → running → succeeded | failed | cancelled | interrupted`

- `interrupted`: 작업 프로세스가 사라졌다. `resume`할 수 있다.
- `retry`: 처음부터 다시 한다. `resume`: 끝난 후보를 다시 쓴다.
- 시도 횟수는 `jobs.max_attempts`를 넘지 않는다.

## .NET

```csharp
var st = Studio.Open(null);                       // 저장소 찾기
var spec = SpecLoader.FromFile(st, "my.json");
var outcome = new StudioApi(st).Generate(spec);   // 산출물까지 저장
var result = StudioPipeline.Run(spec);            // 코어만. 파일을 쓰지 않는다
```

## Unity 실행 중

`WorldStudioRuntimeLevel` 컴포넌트에 `specJson`(또는 완성된 `mapJson`)을 넣는다. `Regenerate(seed)`가 이전 레벨을 지우고 다시 만든다. 두 UPM 패키지만 있으면 되고 CLI는 필요하지 않다.
