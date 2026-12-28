# 멀티 에이전트

## 실제로 무엇이 실행되는가

`worldstudio agents run --runner claude`는 역할마다 별도의 Claude Code 프로세스를 실행한다. 각 세션은 `.claude/agents/<역할>.md`를 정의로 쓰고, 읽기 도구와 스킬만 허용되며, JSON 스키마에 맞는 답만 받는다. 프롬프트 하나가 여러 역할을 연기하는 방식이 아니다.

```
요청 → world-orchestrator
     → 설계 역할들 (병렬, 서로의 답을 보지 않음)
     → 병합 (소유권 검사 + 스키마 검사)
     → 그레이박스 생성 → qa-agent ─ rework → 문제를 가진 역할 → 다시 생성
     → 전체 생성     → qa-agent ─ rework → ...
     → 산출물
```

## 규칙

- **에이전트는 제안만 한다.** 스펙 값 변경, 판정, 의견을 낸다. 파일을 쓰거나 생성기를 돌리지 못한다.
- **값마다 주인이 하나다.** `AgentRole.Owns`에 없는 값을 바꾸려 하면 병합에서 거부되고 기록된다.
- **QA는 독립이다.** 측정된 검사와 이미지만 받는다. 필수 검사가 실패했으면 QA가 통과시켜도 합격하지 못한다.
- **끝이 있다.** 재작업은 `--rounds`, 역할당 비용은 `--budget-usd`, 시간은 `agents.timeout_minutes`로 제한한다.
- **실패해도 멈추지 않는다.** 세션이 두 번 실패하면 그 역할만 규칙 기반으로 넘어가고, 기록에 남는다.

상태는 단계마다 `Workspace/Runs/<id>/`에 저장된다: `run.json`, `orders/`, `replies/`.

## 역할

| 단계 | 역할 |
|---|---|
| 방향 | world-orchestrator |
| 설계 | level-designer, gameplay-designer, encounter-designer, puzzle-designer, dungeon-generator, terrain-generator, voxel-world-generator, tilemap-generator, environment-artist, lighting-artist, optimization-engineer (맵 종류에 필요한 역할만) |
| 검토 | qa-agent |
| 직접 호출 | navigation-engineer, asset-placement, engine-integration, research-tooling |

마지막 네 역할은 자동 순서에 없다. Claude Code 세션에서 직접 부르는 정의다.

## 확인한 실행

2026-12-24, §30의 던전 요청, 모델 sonnet, `--rounds 1`:

- 역할 8개, 작업 지시 11건, 2분 45초, 사용량 환산 1.42달러
- QA가 첫 그레이박스를 반려했다. 필수 엘리트 방에서 전투 모델이 죽는다는 이유였다. encounter-designer가 적 피해량을 조정했고 다음 검토를 통과했다.
- QA의 두 번째 지적(보스방이 빈 상자, 자동 수리 방향이 반대)은 생성기 결함이었다. 생성기와 검사를 고쳤다.

다른 언어 모델을 쓰려면 `IAgentRunner`를 구현한다.
