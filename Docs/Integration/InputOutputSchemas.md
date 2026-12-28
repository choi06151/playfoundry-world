# 입출력 스키마

스키마 파일은 `Schemas/`에 있고 C# 형식에서 자동으로 만든다. 손으로 고치지 않는다. 형식을 바꾸면 `worldstudio schemas --write`를 실행한다. 테스트가 파일과 코드의 일치를 확인한다.

## 입력

| 스키마 | 쓰는 곳 |
|---|---|
| `level_spec` | `generate`, `graybox`, MCP 생성 도구. 필수 값은 없고 `map_type`만 정해도 된다 |
| `player_profile` | `level_spec.player_profile`, `Profiles/Player/*.json` |
| `style_profile` | `Profiles/ArtStyle/*.json` |
| `performance_budget` | `Profiles/Performance/*.json`, `level_spec.performance.budget` |
| `asset_catalog` | `level_spec.environment.asset_catalog` |

모르는 속성은 오류다. 오타가 조용히 무시되지 않는다.

## 출력

| 스키마 | 파일 |
|---|---|
| `artifact_manifest` | `artifact.json` |
| `map_data` | `Source/map_data.json` |
| `qa_report` | `QA/qa_report.json`과 분야별 보고서 |
| `playtest_report` | `QA/playtest_report.json` |
| `score_card` | 보고서와 `evaluate_map`의 점수 |
| `asset_request` | `worldstudio requests` |
| `job` | `Workspace/Jobs/<id>/job.json`, `jobs status` |

## 산출물 기록 (`artifact.json`)

| 값 | 뜻 |
|---|---|
| `artifact_id` | 맵 내용의 해시에서 만든 고유 ID |
| `version` | 같은 산출물을 갱신할 때마다 1씩 오른다 |
| `created_at`, `updated_at` | UTC |
| `generator`, `generator_version`, `seed`, `spec_hash`, `map_hash` | 재현에 필요한 값 |
| `config_file` | 실제로 쓴 생성 설정 |
| `qa_status`, `score`, `hard_failures`, `warnings` | 검사 결과 |
| `files[]` | 경로, 역할, 크기, SHA-256 |

## 근거 종류

`qa_report.checks[].evidence`는 다음 중 하나다.

- `computed`: 맵 데이터에서 정확히 계산
- `static_estimate`: 근사식
- `simulation`: 코어의 봇이나 점프 적분
- `engine_measured`: 엔진 실행 결과. `QA/engine_report.json`에만 나온다

`status`가 `unknown`이면 검사를 끝내지 못한 것이다. 필수 검사라면 통과로 세지 않는다.

## 좌표와 단위

미터, 초, 도. Y가 위, Z가 앞, 왼손 좌표계(Unity와 같다). `yaw`는 위에서 보아 시계 방향이다.
