# 환경 보고서

확인일 2026-12-24. `worldstudio doctor`로 다시 확인할 수 있다.

| 항목 | 값 | 영향 |
|---|---|---|
| OS | Windows 11 Pro | 이 OS에서만 실행 확인 |
| CPU / RAM | i9-14900HX / 32 GB | 후보 8개를 병렬로 만든다 |
| GPU | RTX 4060 Laptop, Intel UHD | 생성에는 쓰지 않는다. CUDA를 요구하지 않으므로 AMD에서도 된다 |
| .NET SDK | 10.0.400 | 호스트와 테스트 |
| Unity | 6000.3.22f1, URP 17.3 | 우선 엔진. 배치 모드 동작 확인 |
| Unreal | 5.8.4 | Python commandlet 동작 확인 |
| Blender | 5.2.3 LTS | 화면 없는 실행 확인 |
| Claude Code CLI | 2.1.356 | `--agent`와 구조화 출력으로 하위 에이전트 실행 확인 |
| Unreal MCP | 연결 안 됨 | 에디터가 꺼져 있었다. 우리 기능은 기대지 않는다 |

구축 중 디스크 여유가 4 GB 안팎이었다. Unity 프로젝트를 여러 개 만들지 않고 `UnityTestProject` 하나만 썼다.

조사 결과: [엔진 자동화](01-engine-automation.md), [오픈소스](02-open-source-pcg.md), [환경 제작 도구](03-environment-tools.md), [레벨 디자인 기준](04-level-design-metrics.md)
