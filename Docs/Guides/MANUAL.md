# 사용 설명서

## 1. 스펙 만들기

`Templates/Specs/`에서 비슷한 예시를 복사해 고치는 것이 가장 빠르다. `level_spec`에서 자주 바꾸는 값은 다음과 같다.

| 값 | 뜻 |
|---|---|
| `map_type`, `seed`, `level_name` | 맵 종류, 재현 번호, 산출물 이름 |
| `player_profile_ref` | `Profiles/Player/`의 이동 능력. 방과 점프 크기가 여기서 나온다 |
| `layout.*` | 방 수, 필수 경로 길이, 순환로, 특수방, 잠금 |
| `gameplay.*` | 난이도, 곡선, 적 목록, 목표 시간 |
| `environment.*` | 스타일, 시간대, 날씨, 소품 밀도 |
| `performance.*` | 목표 기기와 예산 |
| `generation.*` | 후보 수, 수리 횟수, 제한 시간 |

`0`이나 빈 값은 대부분 자동 계산을 뜻한다. 전체 목록은 `Schemas/level_spec.schema.json`에 있다.

```bash
worldstudio spec --text "보스 아레나, 고딕 성당, 빠른 대쉬" --out boss.json
worldstudio validate-spec --spec boss.json
```

## 2. 구조를 정하는 세 가지 방식

- `procedural`: 알고리즘이 구조까지 정한다.
- `ai_directed`: `directed.rooms`와 `directed.links`에 적은 방과 연결을 그대로 배치한다.
- `hybrid`: 적은 부분은 지키고 나머지는 알고리즘이 채운다.

## 3. 생성

```bash
worldstudio graybox  --spec boss.json          # 구조만. 먼저 이것을 통과시킨다
worldstudio generate --spec boss.json          # 후보 생성 → 검사 → 선택 → 장식 → 수리 → 플레이테스트
worldstudio generate --spec boss.json --seed 8 # 다른 변형
```

종료 코드가 0이면 필수 검사를 모두 통과한 것이다. 1이면 결과는 저장됐지만 합격하지 못했다.

오래 걸리는 작업은 `--detach`로 분리한다.

```bash
worldstudio generate --spec big.json --detach   # job_id를 출력한다
worldstudio jobs status <id>
worldstudio jobs cancel <id>
worldstudio jobs resume <id>                    # 끝난 후보는 다시 만들지 않는다
```

## 4. 결과 읽기

`Output/<이름>/QA/report.html`을 연다.

- **필수 실패**가 하나라도 있으면 점수와 관계없이 불합격이다.
- 점수는 같은 스펙의 후보를 비교하는 값이다. 재미를 측정하지 않는다.
- 검사마다 근거 종류가 있다: 계산(`computed`), 정적 추정(`static_estimate`), 시뮬레이션(`simulation`), 엔진 측정(`engine_measured`).
- `combat` 봇은 가정한 수치로 싸우는 모델이라 합격 여부에 넣지 않는다. 졌다면 난이도를 살펴본다.

여러 결과를 비교하려면 `worldstudio compare --input Output`을 실행한다.

## 5. 고치기

| 하고 싶은 일 | 명령 |
|---|---|
| 장식만 다시 | `decorate --input <폴더> --style forest_ruins` |
| 스타일라이즈드·카툰으로 | `decorate --input <폴더> --look stylized` ([설명](STYLIZED.md)) |
| 실패한 검사 수리 | `repair --input <폴더>` |
| 손으로 고친 맵 검사 | `evaluate --input <폴더 또는 map_data.json>` |
| 적과 보상만 다시 | MCP 도구 `place_encounters` |

## 6. 엔진으로 내보내기

```bash
worldstudio export --engine unity   --input Output/Boss
worldstudio export --engine blender --input Output/Boss
worldstudio export --engine unreal  --input Output/Boss
```

Unity 출력은 `unity.project`가 가리키는 프로젝트에 씬을 만들고 `.unitypackage`, 스크린샷, `QA/engine_report.json`을 산출물 폴더에 돌려준다. 같은 이름의 씬이 있으면 새 이름을 쓴다. 덮어쓰려면 `--overwrite`를 준다. 그 프로젝트가 에디터에 열려 있으면 실행되지 않는다. 이때는 에디터의 `Window > World Studio`를 쓴다.

## 7. 내 에셋 쓰기

`asset_catalog` JSON을 만들고 `environment.asset_catalog`에 경로를 적는다. `type`이 소품 종류와 같은 항목만 대체되고, 나머지는 기본 도형으로 남는다. 필요한 종류는 `worldstudio requests --input <폴더>`로 본다. 충돌은 항상 그레이박스 상자가 담당하므로 모델을 바꿔도 길이 막히지 않는다.

## 8. 에이전트에게 맡기기

```bash
worldstudio agents run --runner claude --brief "..." --rounds 1 --budget-usd 0.6
worldstudio agents run --runner rules  --brief "..."
worldstudio agents status <run_id>
```

`claude`는 역할마다 Claude Code 세션을 실행하므로 사용량이 든다. `--budget-usd`는 역할 하나의 상한이다. `rules`는 언어 모델 없이 같은 순서를 돈다.
