# 알려진 문제와 한계

## 자주 만나는 오류

| 증상 | 원인과 해결 |
|---|---|
| `Studio root not found` | 저장소 밖에서 실행했다. `--root`나 `WORLDSTUDIO_HOME`을 준다 |
| `layout needs N side rooms` | 특수방과 잠금에 비해 방이 적다. `room_count`를 올리거나 `critical_path_length`를 낮춘다 |
| `no valid layout in 40 attempts` | 맵에 방이 들어가지 않는다. `room_max`나 `room_count`를 줄이거나 `width`/`height`를 키운다 |
| `... is open in a Unity editor` | 그 프로젝트를 닫거나 에디터의 `Window > World Studio`를 쓴다 |
| `No render pipeline asset is assigned` | `World Studio > Set Up URP Project`를 실행한다 |
| Unity 라이선스 오류 | Unity Hub에 로그인한 뒤 다시 실행한다 |
| 에셋이 적용되지 않음 | `engine_report.json`의 `warnings`를 본다. glTF는 Unity 기본 설치에서 읽지 못하므로 FBX를 쓴다 |
| 작업 상태가 `interrupted` | 작업 프로세스가 종료됐다. `jobs resume <id>` |
| 디스크 부족 | `UnityTestProject/Library`가 1.5 GB 이상을 쓴다. 지우면 다음 실행 때 다시 만들어진다 |

## 생성기의 한계

- **요청 문장 해석**은 키워드 규칙이다. 부정문과 복잡한 조건을 놓친다. 가정 목록을 확인하거나 스펙을 직접 쓴다.
- **강**: 두 번째 강은 조건에 맞는 근원지가 없으면 만들어지지 않는다. `history`에 기록된다.
- **WFC**: 80×60칸을 넘으면 매우 느려진다. 문과 잠금은 만들지 않는다.
- **탐욕 메싱**은 큰 면 사이에 T 접점이 생긴다. 먼 거리에서 이음새가 보일 수 있다.
- **소품 종류**가 적은 스타일에서는 `props.repetition` 경고가 남는다. 수리로 없어지지 않는 경우가 있다.
- **아레나의 랜드마크, 카메라 가림 경고**는 필수 검사가 아니다. 벽 투명 처리는 게임 쪽에서 해야 한다.
- **모듈 조각**: 벽과 바닥을 `modular_kit` 조각으로 자동 교체하지 않는다. 카탈로그는 소품, 식생, 랜드마크, 적 같은 배치물에만 적용된다.
- **날씨**는 안개, 색, 하늘만 바꾼다. 비와 눈 입자는 없다.

## 검사의 한계

- 점수는 후보 비교용이다. 재미와 미적 완성도를 뜻하지 않는다.
- `combat` 봇은 가정한 적과 플레이어 수치로 계산한다. 합격 판정에 쓰지 않는다.
- 옆면 격자 이동은 벽 점프와 대쉬 재사용 시간을 모델링하지 않는다.
- 드로우 콜과 메모리 예산 검사는 정적 추정이다. 실제 값은 Unity 측정 보고서를 본다.
- 엔진 프레임 시간은 개발용 PC의 배치 모드에서 잰 값이다. 목표 기기의 성능을 보장하지 않는다.

## 엔진 어댑터의 한계

- **Unity**: 6000.3.22f1과 URP 17.3에서만 확인했다. Built-in과 HDRP는 지원하지 않는다. 빌드한 플레이어(실행 파일)에서는 확인하지 않았다.
- **Unity 네비게이션**: 플레이어 크기의 에이전트만 굽는다. 더 큰 적은 별도로 구워야 한다. 파쿠르의 점프 구간은 NavMesh로 이어지지 않으며 플레이 에이전트가 확인한다.
- **큐브 월드**: 면마다 위 방향이 달라 Unity `CharacterController`로 걸어 볼 수 없다. 면 전환과 회전은 코어의 풀이기로만 확인했고, 게임에서 쓰려면 중력 방향을 바꾸는 캐릭터가 필요하다.
- **보스 연출**: 전실과 정면 랜드마크까지만 만든다. 카메라 컷신은 없다. 전투 중 문 잠금은 `encounters[].locks_doors` 값으로만 내보내므로 게임에서 구현해야 한다. 열쇠 문은 게임이 `WorldStudioDoor.TryOpen`을 부르면 열린다.
- **좁은 틈**: 폭 1칸(1 m) 틈은 코어 격자 검사는 통과하지만 Unity NavMesh에서는 끊길 수 있다. 동굴 테스트 맵에서 적 1명이 그런 위치에 놓였다. `engine_report.json`의 `navigation`에서 `complete: false`인 대상을 확인한다.
- **Unreal**: 상자 기반 맵만 되고 NavMesh, 재질, 문 동작이 없다.
- **Blender**: 복셀과 큐브 월드를 지원하지 않는다.

## 운영

- Windows 11에서만 실행했다. macOS와 Linux 경로 처리는 코드에 있지만 확인하지 않았다.
- `agents run --runner claude`의 결과는 언어 모델이므로 실행마다 다르다. 스펙이 정해진 뒤의 생성은 항상 같다.
