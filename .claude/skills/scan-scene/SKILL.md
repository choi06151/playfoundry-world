---
name: scan-scene
description: 스캔 재질로 사실적인 Unreal 배경을 새로 만들거나 고칠 때 사용. Photoreal scanned scenes, scene layout and theme, AAA look.
---

# scan-scene

## 목적

어떤 장소를 주문받아도 같은 품질의 배경을 만든다. 같은 배경을 다시 쓰는 것이 아니라, 같은 기준을 새 장소에 적용한다.

## 적용 조건

- "사실적인 배경", "AAA급 배경", 폐허·요새·신전·협곡 같은 장소를 Unreal로 만들 때
- 만든 배경이 사실적인데도 감탄이 나오지 않을 때

## 필요한 입력

- 어떤 장소이고, 언제이고, 무엇이 주인공인지. 없으면 정하고 알린다.
- `Docs/Guides/SCENES.md`: 부품, 품질 기준, 빛의 출발점, 카메라 값

## 필요한 도구

- Blender 5.x, Unreal 5.8, Development Studio의 `devstudio`

## 실행 절차

1. SCENES.md 전체를 읽는다. 쓰는 법은 `Templates/SceneFormat`의 부품 견본에서 본다. 견본은 장소가 아니다. 장소, 주인공, 배치는 새로 정한다.
2. 부품을 놓기 전에 다섯 가지를 적는다: 주인공, 어두운 곳과 밝은 곳, 앞·중간·뒤, 중간 크기의 것, 여기서 일어난 일.
3. 쓸 스캔을 `python Adapters/Assets/scans.py --catalogue`에서 고르고, 받은 모델의 실제 크기를 확인한다.
4. 장소의 인상을 정하는 모양인데 부품에도 스캔에도 없으면, 흉내 내지 말고 전용 생성 코드를 만든다. 방법은 SCENES.md의 "부품으로 안 되면 생성 코드를 만든다"에 있다. 만든 코드는 다음 배경에서도 쓴다.
5. 배치와 테마를 게임 프로젝트의 `Specs/Scenes`, `Specs/Themes`에 쓴다. `Templates`에는 넣지 않는다.
6. `python Adapters/Assets/scene_check.py <배치>`로 `MISFIT`을 없앤다. `ADVICE`는 따르거나 따르지 않는 이유를 남긴다.
7. `devstudio level integrate --project <이름> --level <배치 경로> --quality scan`으로 만든다.
8. 실행한 화면을 `views`마다 직접 보고 품질 기준 7가지와 비교한다. 가장 크게 해치는 것부터 고치고 6번으로 돌아간다.

말 한마디로 맡기려면 `devstudio scene make --brief "..."`를 쓴다. 이 명령은 코드를 쓰지 않으므로 4번은 먼저 해 두거나, 결과의 `unmet`을 보고 만든 뒤 다시 돌린다. Claude 사용량이 드니 먼저 사용자에게 묻는다.

## 관련 스크립트

- `Adapters/Assets/scene_check.py`, `scans.py`
- `Adapters/Blender/scan_scene.py`, `scan_kit.py`
- `Adapters/Blender/highpoly_cathedral.py`: 전용 생성기의 예
- `Adapters/Unreal/import_scene.py`

## 품질 기준

- `scene_check.py`가 `ok`이고, 남은 `ADVICE`마다 이유가 있다.
- 주 화면에서 시선이 가는 곳이 하나다. 어두운 곳이 허옇게 뜨지 않는다.
- 뜨거나 묻힌 물건, 구멍, 잘린 땅끝이 없다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 재질은 좋은데 평범하다 | 주인공에만 따뜻하고 밝은 빛을 두고 나머지를 어둡게 한다. 안개를 줄인다. |
| 주인공의 모양이 어설프다 | 부품을 억지로 쌓지 말고 그 모양의 생성 코드를 만든다. |
| 벽이 상자 같다 | `dress`를 넣는다. 창과 문, `column`, `ivy`, `banner`로 5m 안쪽마다 끊는다. |
| 벽이 유리처럼 번쩍인다 | `Damp`를 0.4 안팎으로 낮춘다. |
| 비가 너무 많다 | 20m 마당에서 `count` 3,600쯤으로 낮추고 `splash`로 비 느낌을 낸다. |
| 카메라 앞이 비었다 | 한쪽 구석에 등불, 항아리, 돌무더기를 걸친다. |

## 사용 예제

```bash
python Adapters/Assets/scene_check.py ../my_game/Specs/Scenes/salt_mine.json
```
