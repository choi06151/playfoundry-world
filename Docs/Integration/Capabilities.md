# 기능 목록

| 기능 | CLI | MCP | 결과 |
|---|---|---|---|
| 요청 문장 → 스펙 초안 | `spec` | `create_level_spec` | `level_spec` |
| 그레이박스 | `graybox` | `generate_graybox` | 산출물 |
| 전체 생성 | `generate` | `generate_map` 등 | 산출물 |
| 검사, 점수 | `evaluate` | `validate_map`, `evaluate_map` | `qa_report`, `score_card` |
| 봇 플레이 | `playtest` | `run_playtest` | `playtest_report` |
| 장식 다시, 스타일라이즈드·카툰 | `decorate` | `place_assets` | 새 산출물 |
| 적·보상 다시 | 없음 | `place_encounters` | 새 산출물 |
| 수리 | `repair` | `repair_map` | 새 산출물 |
| 후보 비교 | `compare` | `compare_map_candidates` | 순위, HTML |
| 미리보기 | `preview` | `get_map_preview` | PNG |
| Unity 씬 | `export --engine unity` | `export_unity_scene` | `.unitypackage`, 측정 보고서 |
| Unreal 레벨 | `export --engine unreal` | 없음 | `.umap` (그레이박스) |
| Blender GLB | `export --engine blender` | 없음 | `.glb` |
| 필요한 에셋 목록 | `requests` | 없음 | `asset_request` |
| 하위 에이전트 설계 | `agents run` | 없음 | 실행 기록, 산출물 |
| 알고리즘 단독 실행 | `algo` | 없음 | PNG, OBJ |

## 맵 종류별 엔진 지원

| 맵 | Unity | Unreal | Blender |
|---|---|---|---|
| 던전, 동굴, 아레나 | 지원 | 그레이박스 | 지원 |
| 파쿠르 | 지원 | 그레이박스 | 지원 |
| 2D 타일맵, 플랫폼 | Tilemap + RuleTile | 없음 | 확인하지 않음 |
| 복셀 | 지원 | 없음 | 없음 |
| 자연 지형 | Terrain | 없음 | 지원 |
| 큐브 월드 | 지원 | 없음 | 없음 |

## 없는 것

마을, 도시, 오픈 월드(스트리밍), 멀티플레이 아레나, 스트리밍 LOD 자동 생성, 입자 날씨, 실제 게임 전투 시뮬레이션, 재미 측정.
