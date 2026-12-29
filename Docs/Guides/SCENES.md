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

단위는 미터. x는 오른쪽, y는 앞, z는 위다. 가까운 것을 복사해 시작한다: 폐허 성당 `chapel_shrine.json`, 눈 덮인 산 요새 `snow_keep.json`, 같은 요새의 비 오는 밤 `rain_keep.json`.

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
| `wall` | `from` `to` `height` `age` | `break`(무너진 곳), `openings`(창·문, `tracery` 창살), `crenel`(성벽 톱니 `stone` `gap` `deep`, 무너진 벽에는 못 쓴다), `step`. 걷는 방향의 왼쪽이 앞면이다 |
| `floor` | `x` `y` `age` | `z` `sink` `soil` `water` `role` `depth` `step` |
| `step`, `plinth`, `column` | 위치, 크기, `age` | 기둥은 `broken` 높이 |
| `model` | `name` `at` `scale` | `turn`, `lay`(눕히기), `far`(먼 배경, 충돌 없음), `ground: true`(그 자리의 바닥에 세운다. `at`의 z는 바닥에서의 높이), `lamp`(`up` `candela` `flame` `color`: 안에 켜진 불) |
| `rubble` | `from` `spread` `height` `count` `age` | `rocks`. 물리 계산으로 쌓인다 |
| `scatter`, `pebbles`, `grass` | `count` `x` `y`, `scatter`는 `names` `scale`도 | `edge`가 작을수록 벽 쪽에 모인다 |
| `ivy` | `at` `face` `stems` `spread` `length` | `dense`, `hang`(늘어뜨리기) |
| `banner`, `candles` | 위치와 크기 | |
| `light` | `at` `candela` | `color` `radius` `flame`(촛불 몇 배). 창문 안쪽 방의 불빛에 쓴다 |
| `water` | `x` `y`, 그리고 `z` 또는 `fill` | `fill`은 바닥의 몇 할이 잠기는지 |
| `air` | `what`(`leaves`, `motes`, `snow`, `rain`) `count` `x` `y` `z` `scale` | 낙엽은 `cells` 필요. 비는 `splash`(바닥에 튀는 물방울 수)를 함께 준다. 20m 마당에서 3,600이면 가랑비, 9,000이면 폭우다 |
| `mist` | `at` `size` `density` | 진하기는 1m당 값. 0.05쯤이 옅은 안개 |

## 테마 파일

| 항목 | 뜻 |
|---|---|
| `materials` | 역할 → [Poly Haven](https://polyhaven.com) 이름, 또는 `ambientcg:<ID>` 잎 시트. `wall` `trim` `core` `moss` `soil`은 항상 필요하다 |
| `models` | 쓸 수 있는 모델 목록 |
| `look` | 재질별 `Tint` `Saturation` `Wet` `Growth` `Dirt`, `Settled`(위를 보는 면에 `moss` 스캔이 쌓이는 정도. `moss`를 눈 스캔으로 하면 눈이 된다. 1쯤에서 시작), `Damp`(비에 젖은 정도. 벽은 0.4, 바닥은 0.6쯤. 높으면 벽이 유리처럼 반짝인다), `Stain`(벽의 물 자국과 큰 얼룩. 넓은 벽은 1), 움직임 `Sway`(흔들림 cm) `Flutter`(잎 떨림) `Wave`(천 물결 cm) |
| `light` | `sky` `fog` `exposure` `wind` `clouds`(구름 그림자) `ripples` `volumetric_clouds` 등. 기본값은 `import_scene.py`의 `LIGHT` |
| `light`의 카메라 | `focus`(초점 거리 m, 0이면 흐림 없음) `aperture`(작을수록 많이 흐림) `grain`(필름 입자) `fringe`(색수차) `flare` `bloom` `vignette` `shadows` `highlights`(그늘과 밝은 곳의 색) `local_contrast`(1보다 작으면 그늘과 하늘이 함께 보인다). 약하게 쓴다. `rain_keep`의 값에서 시작한다 |

한 부품은 점 300만 개, 흩뿌리는 물건은 모두 합쳐 2만 개까지다. 넓은 벽과 바닥은 `step`을 키운다. 높이 지도가 빈 스캔은 거절한다. 다른 이름을 고른다.

## 좋은 재질만으로는 부족하다

`snow_keep`의 첫 판은 재질이 사실적인데도 감탄이 나오지 않았다. 고친 순서대로 적는다.

1. **시선이 갈 곳을 하나 정한다.** 문, 석상, 탑이 모두 같은 밝기면 볼 것이 없다. 가장 밝고 따뜻한 빛을 그곳에만 둔다.
2. **전체를 어둡게 하고 그곳을 밝힌다.** 해를 낮추고(`rain_keep`은 1,900 lux) 안개를 옅게 한다. 안개가 짙으면 어두운 곳이 허옇게 떠서 깊이가 사라진다.
3. **큰 벽과 작은 돌 사이의 크기를 채운다.** 버팀벽(좁은 `wall` 3장), 돌 띠와 까치발(가늘고 긴 `plinth`), 문 옆 `column`, 처마 밑 등. 벽 하나가 5m 넘게 비어 있으면 상자로 보인다.
4. **비친 상을 쓴다.** 젖은 바닥과 물은 불빛을 한 번 더 보여 준다.
5. **카메라를 낮추고 비껴 세운다.** 앞쪽 구석에 등불이나 석상을 걸치면 깊이가 생긴다.

사람 크기의 캐릭터가 없으면 건물의 크기가 잘 느껴지지 않는다. 이것은 배경으로 해결되지 않는다.

## 확인한 것

`chapel_shrine`: 2026-12-28, RTX 4070 SUPER, Unreal 5.8.4, Blender 5.3.1.

- 메시 319개, 인스턴스 17,247개, 화면 삼각형 약 9,240만. 1920x1080 에디터 실행에서 고정 카메라 2곳 84~89 FPS
- 같은 카메라를 시간차로 두 번 찍어 화면의 약 58%가 달라짐 (마지막 배치 수정 전)
- 처음 한 번은 Blender 약 5분. 돌 쌓기 결과는 스캔 폴더의 `settled_*.npy`에 저장해 다시 쓴다. Unreal은 파일이 바뀐 메시만 다시 가져온다

`snow_keep`, `rain_keep`: 2026-12-29, RTX 4060 Laptop, Unreal 5.8.4, Blender 5.2.3. 에이전트가 화면을 보며 배치와 테마를 직접 썼다. `scene make`로 만든 것이 아니다.

- 메시 약 210개, 인스턴스 13,766개(눈)와 7,866개(비), 화면 삼각형 약 7,000만
- 만드는 시간은 내려받기를 빼고 하나에 10~15분(새 메시를 모두 가져올 때)
- 1280x720 에디터 실행에서 처음 자리 45 FPS(눈), 54 FPS(비). 비 오는 판을 빌드한 게임(1.9GB)은 약 65 FPS
- **배치와 테마만으로는 되지 않았다.** 쌓인 눈(`Settled`), 젖음(`Damp`), 물 자국(`Stain`), 내리는 눈과 비, 성벽 톱니, 등불(`lamp`, `light`), 카메라 후보정, 여러 조각으로 된 모델의 자리 맞춤, 길쭉한 `plinth`의 윗면을 코드에 더하거나 고쳤다. 같은 요새를 눈에서 비로 바꾸는 것은 거의 배치와 테마로 됐다
- 바꾼 코드로 `chapel_shrine`을 다시 만들어 재질과 빛이 전과 같은 것을 화면으로 확인했다(카메라 2곳). `plinth` 윗면을 고친 영향으로 식물 몇 포기의 자리는 바뀌었다

## 확인하지 않은 것

- 두 장소 모두 돌 건물이다. 부품이 석조 건물과 자연 중심이라, 현대 도시나 가구가 있는 실내에는 부품이 더 필요하다.
- 길이 막히지 않는지 검사하지 않는다. 다른 그래픽카드의 성능은 재지 않았다.

## 더 올릴 곳

2026-12-29에 성당 장면을 보고 정한 목록이다. 효과가 큰 순서이며 **아직 하지 않았다.**

| 순위 | 할 일 | 지금 상태 |
|---|---|---|
| 1 | 조각 디테일 | 기둥머리의 잎과 부러진 기둥 윗면이 뭉개져 보인다. 창틀 모서리의 무늬가 늘어난다 |
| 2 | 빛의 연출 | `chapel_shrine`은 고르게 밝아 시선이 주인공에 모이지 않는다. `rain_keep`에서 쓴 방법을 옮긴다 |
| 3 | 이야기가 있는 소품 | 부서진 의자, 쇠촛대, 부조, 바닥 문양, 흘러내린 촛농이 없다 |
| 4 | 벽의 변화 | 물 자국과 얼룩(`Stain`), 장식 띠는 요새에 넣었다. 균열과 빠진 돌은 없다 |
| 5 | 반응하는 환경과 소리 | 걸어도 물이 튀거나 풀이 밀리지 않고, 환경음이 없다. 걷는 캐릭터가 생긴 뒤에 한다 |

두 번째 테마(눈 덮인 산 요새)는 만들었다. 그다음은 캐릭터·애니메이션이다.
