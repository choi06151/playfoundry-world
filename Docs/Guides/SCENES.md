# 스캔 배경 만들기

실제 돌과 식물을 스캔한 무료(CC0) 재질로 Unreal 배경을 만든다. 장소는 **배치 파일**, 분위기는 **테마 파일**이 정하므로 코드는 고치지 않는다.

```
Templates/Scenes/<배치>.json ─ theme ─▶ Templates/Themes/<테마>.json
   │
   ├ Adapters/Assets/scans.py          스캔 내려받기 (한 번만)
   ├ Adapters/Blender/scan_scene.py    모델 생성 → scene.json + GLB
   └ Adapters/Unreal/import_scene.py   Unreal 레벨 (Nanite, Lumen, 바람, 물, 안개, 빛)
```

개발 스튜디오에서는 한 줄로 끝난다. 첫 줄은 이미 있는 배치로, 둘째 줄은 말 한마디로 새 배경을 만든다. 둘째 줄은 AI가 배치와 테마를 쓰고, 찍은 화면을 채점해 고치기를 되풀이한다.

```powershell
devstudio level integrate --project my_ue --level chapel_shrine --quality scan
devstudio scene make --project my_scene --brief "비 온 뒤의 무너진 수도원"
```

직접 실행할 때:

```bash
python Adapters/Assets/scene_check.py Templates/Scenes/chapel_shrine.json      # 배치 검사
python Adapters/Assets/scans.py --catalogue                                   # 쓸 수 있는 스캔 이름 전부
python Adapters/Assets/scans.py Templates/Scenes/chapel_shrine.json Workspace/Scans
blender -b --factory-startup --python-exit-code 1 -P Adapters/Blender/scan_scene.py -- Templates/Scenes/chapel_shrine.json Workspace/Scans <출력 폴더> [1|2]
```

마지막 숫자는 정밀도다. 1이 최종, 2가 빠른 초안이다. Unreal 쪽 환경 변수는 `Adapters/Unreal/README.md`에 있다.

## 배치 파일

단위는 미터. x는 오른쪽, y는 앞, z는 위다. `chapel_shrine.json`을 복사해 시작한다.

| 항목 | 뜻 |
|---|---|
| `name`, `theme`, `seed` | 이름(영문·숫자·_), 테마 이름, 난수 씨앗 |
| `sun` | `toward` 해가 있는 방향, `lux` 밝기, `color` |
| `start`, `markers` | 플레이어 시작 위치, 적(`enemy`)과 보스(`boss`) 위치 |
| `views` | 확인용 카메라 `at`, `to`, `fov` |
| `age` | 이름을 붙인 낡은 정도. `growth` 이끼, `wet` 젖음, `dirt` 때 (0~1) |
| `parts` | 아래 부품의 목록 |

| 부품 | 필수 값 | 선택 값 |
|---|---|---|
| `wall` | `from` `to` `height` `age` | `break`(무너진 곳), `openings`(창·문, `tracery` 창살), `step`. 걷는 방향의 왼쪽이 앞면이다 |
| `floor` | `x` `y` `age` | `z` `sink` `soil` `water` `role` `depth` `step` |
| `step`, `plinth`, `column` | 위치, 크기, `age` | 기둥은 `broken` 높이 |
| `model` | `name` `at` `scale` | `turn`, `lay`(눕히기), `far`(먼 배경, 충돌 없음) |
| `rubble` | `from` `spread` `height` `count` `age` | `rocks`. 물리 계산으로 쌓인다 |
| `scatter`, `pebbles`, `grass` | `count` `x` `y`, `scatter`는 `names` `scale`도 | `edge`가 작을수록 벽 쪽에 모인다 |
| `ivy` | `at` `face` `stems` `spread` `length` | `dense`, `hang`(늘어뜨리기) |
| `banner`, `candles` | 위치와 크기 | |
| `water` | `x` `y`, 그리고 `z` 또는 `fill` | `fill`은 바닥의 몇 할이 잠기는지 |
| `air` | `what`(`leaves`, `motes`) `count` `x` `y` `z` `scale` | 낙엽은 `cells` 필요 |
| `mist` | `at` `size` `density` | 진하기는 1m당 값. 0.05쯤이 옅은 안개 |

## 테마 파일

| 항목 | 뜻 |
|---|---|
| `materials` | 역할 → [Poly Haven](https://polyhaven.com) 이름, 또는 `ambientcg:<ID>` 잎 시트. `wall` `trim` `core` `moss` `soil`은 항상 필요하다 |
| `models` | 쓸 수 있는 모델 목록 |
| `look` | 재질별 `Tint` `Saturation` `Wet` `Growth` `Dirt`, 움직임 `Sway`(흔들림 cm) `Flutter`(잎 떨림) `Wave`(천 물결 cm) |
| `light` | `sky` `fog` `exposure` `wind` `clouds`(구름 그림자) `ripples` `volumetric_clouds` 등. 기본값은 `import_scene.py`의 `LIGHT` |

한 부품은 점 300만 개, 흩뿌리는 물건은 모두 합쳐 2만 개까지다. 넓은 벽과 바닥은 `step`을 키운다. 높이 지도가 빈 스캔은 거절한다. 다른 이름을 고른다.

## 확인한 것

2026-12-28, RTX 4070 SUPER, Unreal 5.8.4, Blender 5.3.1, `chapel_shrine` 하나.

- 메시 319개, 인스턴스 17,247개, 화면 삼각형 약 9,240만. 1920x1080 에디터 실행에서 고정 카메라 2곳 84~89 FPS
- 같은 카메라를 시간차로 두 번 찍어 화면의 약 58%가 달라짐 (마지막 배치 수정 전)
- 처음 한 번은 Blender 약 5분. 돌 쌓기 결과는 스캔 폴더의 `settled_*.npy`에 저장해 다시 쓴다. Unreal은 파일이 바뀐 메시만 다시 가져온다

## 확인하지 않은 것

- **다른 테마는 아직 없다.** 부품이 폐허 석조 건물 중심이라, 전혀 다른 장소에는 부품이 더 필요할 수 있다.
- 길이 막히지 않는지 검사하지 않는다. 다른 그래픽카드의 성능은 재지 않았다.

## 더 올릴 곳

2026-12-29에 성당 장면을 보고 정한 목록이다. 효과가 큰 순서이며 **아직 하지 않았다.**

| 순위 | 할 일 | 지금 상태 |
|---|---|---|
| 1 | 조각 디테일 | 기둥머리의 잎과 부러진 기둥 윗면이 뭉개져 보인다. 창틀 모서리의 무늬가 늘어난다 |
| 2 | 빛의 연출 | 고르게 밝아 시선이 주인공에 모이지 않는다. 강한 빛줄기와 깊은 그림자가 필요하다 |
| 3 | 이야기가 있는 소품 | 부서진 의자, 쇠촛대, 부조, 바닥 문양, 흘러내린 촛농이 없다 |
| 4 | 벽의 변화 | 같은 돌벽이 반복된다. 물 자국, 균열, 빠진 돌, 장식 띠가 필요하다. 두 번째 테마와 함께 한다 |
| 5 | 반응하는 환경과 소리 | 걸어도 물이 튀거나 풀이 밀리지 않고, 환경음이 없다. 걷는 캐릭터가 생긴 뒤에 한다 |

그다음은 두 번째 테마(눈 덮인 산 요새)로 코드 수정 없이 되는지 확인하고, 캐릭터·애니메이션으로 넘어간다.
