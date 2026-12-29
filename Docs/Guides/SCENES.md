# 스캔 배경 만들기

실제 돌과 식물을 스캔한 무료(CC0) 재질로 Unreal 배경을 만든다. 이 저장소에는 **만드는 방법만 있고 완성된 장소는 없다.** 장소는 게임 프로젝트에 새로 쓴다. 장소는 **배치 파일**, 분위기는 **테마 파일**이 정하므로 코드는 고치지 않는다.

```
<게임 프로젝트>/Specs/Scenes/<배치>.json ─ theme ─▶ Specs/Themes/<테마>.json
   │
   ├ Adapters/Assets/scans.py          스캔 내려받기 (한 번만)
   ├ Adapters/Blender/scan_scene.py    모델 생성 → scene.json + GLB
   └ Adapters/Unreal/import_scene.py   Unreal 레벨 (Nanite, Lumen, 바람, 물, 안개, 빛)
```

개발 스튜디오에서는 한 줄로 끝난다. 첫 줄은 프로젝트에 직접 쓴 배치로, 둘째 줄은 말 한마디로 새 배경을 만든다. 둘째 줄은 AI가 배치와 테마를 쓰고, 찍은 화면을 채점해 고치기를 되풀이한다.

```powershell
devstudio level integrate --project my_ue --level my_place --quality scan
devstudio scene make --project my_scene --brief "비 온 뒤의 무너진 수도원"
```

직접 실행할 때:

```bash
python Adapters/Assets/scene_check.py <배치.json>                              # 배치 검사
python Adapters/Assets/scans.py --catalogue                                   # 쓸 수 있는 스캔 이름 전부
python Adapters/Assets/scans.py <배치.json> Workspace/Scans
blender -b --factory-startup --python-exit-code 1 -P Adapters/Blender/scan_scene.py -- <배치.json> Workspace/Scans <출력 폴더> [1|2]
```

마지막 숫자는 정밀도다. 1이 최종, 2가 빠른 초안이다. Unreal 쪽 환경 변수는 `Adapters/Unreal/README.md`에 있다.

## 배치 파일

단위는 미터. x는 오른쪽, y는 앞, z는 위다. 쓰는 법은 `Templates/SceneFormat`의 부품 견본에서 본다. 부품을 한 번씩 늘어놓은 것이지 장소가 아니다. 테마는 배치 옆의 `Themes` 폴더에 둔다.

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
| `wall` | `from` `to` `height` `age` | `break`(무너진 곳), `openings`(창·문, `tracery` 창살), `crenel`(성벽 톱니 `stone` `gap` `deep`, 무너진 벽에는 못 쓴다), `dress`(버팀벽과 돌 띠를 한 번에. 아래 설명), `step`. 걷는 방향의 왼쪽이 앞면이다 |
| `floor` | `x` `y` `age` | `z` `sink` `soil` `water` `role` `depth` `step` |
| `step`, `plinth`, `column` | 위치, 크기, `age` | 기둥은 `broken` 높이, `plinth`는 `turn`(도) |
| `buttress` 버팀벽 | `at`(벽 앞면의 한 점) `face`(튀어나오는 방향) `height` `age` | `width` `out` `upper`(그 위 가는 단의 높이) |
| `band` 돌 띠 | `from` `to`(벽과 같은 방향) `z` `age` | `size` `[내민 길이, 높이]`, `corbels`(까치발 간격 m) |
| `model` | `name` `at` `scale` | `turn`, `lay`(눕히기), `far`(먼 배경, 충돌 없음), `ground: true`(그 자리의 바닥에 세운다. `at`의 z는 바닥에서의 높이), `lamp`(`up` `candela` `flame` `color`: 안에 켜진 불) |
| `rubble` | `from` `spread` `height` `count` `age` | `rocks`. 물리 계산으로 쌓인다 |
| `scatter`, `pebbles`, `grass` | `count` `x` `y`, `scatter`는 `names` `scale`도 | `edge`가 작을수록 벽 쪽에 모인다 |
| `ivy` | `at` `face` `stems` `spread` `length` | `dense`, `hang`(늘어뜨리기) |
| `banner`, `candles` | 위치와 크기 | |
| `light` | `at` `candela` | `color` `radius` `flame`(촛불 몇 배). 창문 안쪽 방의 불빛에 쓴다 |
| `water` | `x` `y`, 그리고 `z` 또는 `fill` | `fill`은 바닥의 몇 할이 잠기는지 |
| `air` | `what`(`leaves`, `motes`, `snow`, `rain`) `count` `x` `y` `z` `scale` | 낙엽은 `cells` 필요. 비는 `splash`(바닥에 튀는 물방울 수)를 함께 준다. 20m 마당에서 3,600이면 가랑비, 9,000이면 폭우다 |
| `mist` | `at` `size` `density` | 진하기는 1m당 값. 0.05쯤이 옅은 안개 |

`dress`는 벽 하나를 꾸민다. `{"every": 4.5}`만 써도 창과 문, 무너진 곳을 피해 4.5m마다 버팀벽이 서고 벽 위쪽에 까치발 달린 돌 띠가 둘린다. `every: 0`이면 띠만 두른다. `bands`(띠의 높이 목록), `corbels`, `width`, `out`, `height`로 바꾼다.

## 테마 파일

| 항목 | 뜻 |
|---|---|
| `materials` | 역할 → [Poly Haven](https://polyhaven.com) 이름, 또는 `ambientcg:<ID>` 잎 시트. `wall` `trim` `core` `moss` `soil`은 항상 필요하다 |
| `models` | 쓸 수 있는 모델 목록 |
| `look` | 재질별 `Tint` `Saturation` `Wet` `Growth` `Dirt`, `Settled`(위를 보는 면에 `moss` 스캔이 쌓이는 정도. `moss`를 눈 스캔으로 하면 눈이 된다. 1쯤에서 시작), `Damp`(비에 젖은 정도. 벽은 0.4, 바닥은 0.6쯤. 높으면 벽이 유리처럼 반짝인다), `Stain`(벽의 물 자국과 큰 얼룩. 넓은 벽은 1), 움직임 `Sway`(흔들림 cm) `Flutter`(잎 떨림) `Wave`(천 물결 cm) |
| `light` | `sky` `fog` `exposure` `wind` `clouds`(구름 그림자) `ripples` `volumetric_clouds` 등. 기본값은 `import_scene.py`의 `LIGHT` |
| `light`의 카메라 | `focus`(초점 거리 m, 0이면 흐림 없음) `aperture`(작을수록 많이 흐림) `grain`(필름 입자) `fringe`(색수차) `flare` `bloom` `vignette` `shadows` `highlights`(그늘과 밝은 곳의 색) `local_contrast`(1보다 작으면 그늘과 하늘이 함께 보인다). 약하게 쓴다. 시작할 값은 아래 "빛의 출발점"에 있다 |

한 부품은 점 300만 개, 흩뿌리는 물건은 모두 합쳐 2만 개까지다. 넓은 벽과 바닥은 `step`을 키운다. 높이 지도가 빈 스캔은 거절한다. 다른 이름을 고른다.

## 품질 기준

장소가 바뀌어도 지키는 기준이다. 배경을 베끼는 것이 아니라 **이 기준을 새 장소에 적용한다.** `scene_check.py`가 배치에서, `scene make`가 찍은 화면에서 이 기준을 다시 확인한다.

1. **시선이 갈 곳을 하나 정한다.** 가장 밝고 따뜻한 빛을 그곳에만 둔다. 모두 같은 밝기면 볼 것이 없다.
2. **전체를 어둡게 하고 그곳을 밝힌다.** 안개를 옅게 한다. 짙으면 어두운 곳이 허옇게 떠서 깊이가 사라진다. 특정한 곳만 뿌옇게 할 때는 `mist`를 쓴다.
3. **큰 것과 작은 것 사이의 크기를 채운다.** 5m 넘게 빈 벽은 상자로 보인다. 벽에는 `dress`, `buttress`, `band`, `column`, 창과 문, `ivy`, `banner`를 쓴다. 자연에는 절벽과 자갈 사이에 바위, 뿌리, 쓰러진 나무를 둔다.
4. **표면이 날씨에 답하게 한다.** 넓은 벽에는 `Stain`, 비에는 `Damp`와 `splash`, 눈·모래·먼지에는 `Settled`. 젖은 바닥과 물은 불빛을 한 번 더 보여 준다.
5. **카메라를 1~1.7m로 낮추고 비껴 세운다.** 한쪽 앞에 등불, 석상, 돌무더기를 걸치면 깊이가 생긴다.
6. **사방을 닫는다.** 시작 위치에서 어느 쪽을 봐도 벽이나 먼 배경(`far`)이 있어야 한다.
7. **움직이게 한다.** 떠다니는 것(`air`)과 함께 물, 안개, 흔들리는 풀이나 천을 둔다.

### 빛의 출발점

화면으로 확인한 값이다. 가까운 줄에서 시작해 조금씩 바꾼다. 해를 낮추면 `exposure`도 함께 올린다.

| 때 | `sun.lux` | `exposure` | `sky` | `fog` / `fog_falloff` | `contrast` | `temperature` | 해의 색 |
|---|---|---|---|---|---|---|---|
| 맑게 갠 낮, 햇살 | 9,000 | -8.35 | 2.3 | 0.035 / 0.25 | 1.1 | 6100 | 1.0, 0.88, 0.72 |
| 눈밭, 낮은 해 | 9,500 | -8.8 | 2.5 | 0.02 / 0.12 | 1.1 | 5500 | 1.0, 0.86, 0.7 |
| 비 오는 저녁, 등불이 주인공 | 1,900 | -6.8 | 2.2 | 0.022 / 0.12 | 1.16 | 6000 | 0.8, 0.9, 1.0 |

어두운 장면의 등불은 작은 것이 1,500 candela, 주인공 옆의 큰 것이 4,500, 불 켜진 방이 700~2,600, 멀리 있는 창이 6,500쯤이다. 색은 `[1.0, 0.56, 0.24]`.

카메라: `focus` 주인공까지의 거리, `aperture` 2.8~3.5, `grain` 0.15~0.22, `fringe` 0.25~0.35, `flare` 0.35, `bloom` 0.65~0.75, `vignette` 0.5~0.6, `shadows` `[0.93, 1.0, 1.1]`, `highlights` `[1.05, 1.0, 0.94]`, `local_contrast` 0.85.

### 조언

`scene_check.py`는 잘못된 배치는 `MISFIT`으로 거절하고, 잘못은 아니지만 약해 보일 곳은 `ADVICE`로 알려 준다. 빈 벽, 따뜻한 빛이 없는 주 화면, 높은 카메라, 뚫린 지평선, 짙은 안개, 해와 맞지 않는 노출, 빠진 카메라 값 등이다. 이유가 있으면 따르지 않아도 된다.

사람 크기의 캐릭터가 없으면 건물의 크기가 잘 느껴지지 않는다. 이것은 배경으로 해결되지 않는다.

## 부품으로 안 되면 생성 코드를 만든다

장소의 인상을 정하는 모양이 있다. 성당의 둥근 천장, 돔, 다리, 나선 계단, 배, 거대한 뿌리 같은 것이다. 이런 모양을 상자나 벽 조각으로 흉내 내면 결과가 약하다. **필요하면 그 모양을 만드는 전용 코드를 새로 써서 쓴다.** 그렇게 해야 결과물이 좋아진다. 완성된 장소와 달리 생성 코드는 다음 배경에서도 쓰므로 이 저장소에 남긴다.

언제 만드는가:

1. 있는 부품과 스캔 모델(`--catalogue`)로 먼저 찾는다. 비슷한 것이 있으면 그것을 쓴다.
2. 주인공이거나 화면에서 크게 보이는데 부품으로는 모양이 나오지 않으면 만든다. 멀리 있거나 작은 것은 만들지 않는다.
3. 다른 장소에도 쓸 모양이면 **부품**으로, 건물 전체의 구조가 서로 맞물려야 하면 **전용 생성기**로 만든다.

| | 부품 | 전용 생성기 |
|---|---|---|
| 예 | `column`, `ivy`, `banner` | `Adapters/Blender/highpoly_cathedral.py`(천장, 기둥, 창, 무너진 곳이 맞물린 고딕 성당) |
| 모양 | `scan_kit.py`에 함수를 더한다. `build`, `worn`, `sheet`, `sweep`으로 스캔 재질과 낡은 정도를 그대로 입힌다 | 별도 파일. `wall`, `lancet`, `pier`, `vaults`처럼 요소마다 함수를 나누고 구조 규칙으로 잇는다 |
| 연결 | `scan_scene.py`의 `compose`에서 부르고 `scene_check.py`의 `NEEDS`(필수 값), `ROLES`(재질), `AGED`(낡음)에 적는다 | `import_scene.py`가 읽는 `worldstudio.scene` 형식으로 모델과 `scene.json`을 낸다(`scan_scene.py`의 `export` 참고). 개발 스튜디오의 `level integrate`가 새 생성기를 부르도록 연결도 더한다 |
| 설명 | 위 부품 표에 한 줄, `Templates/SceneFormat` 견본에 한 번 | `Adapters/Blender/README.md`에 한 줄 |

지킬 것:

- 크기, 개수, 낡은 정도, 씨앗은 값으로 받는다. 한 장소의 좌표를 코드에 박지 않는다. `highpoly_cathedral.py`는 정해진 크기의 맵 하나에만 맞는다. 요소를 나눈 방식은 참고하되 이 점은 따라 하지 않는다.
- 받을 수 없는 값은 만들기 전에 이유를 말하고 거절한다.
- 시험에 통과 예와 실패 예를 넣고, 모양 하나만 작게 만들어 화면으로 확인한 뒤 배경에 넣는다.

`scene make`의 AI는 코드를 쓰지 않는다. 부품이 없어 못 만든 모양은 결과의 `unmet`에 적는다. 그 목록을 보고 생성 코드를 만든 다음 다시 돌리면 AI가 새 부품까지 쓴다.

## 확인한 것

아래 장면들은 방법을 확인하려고 만든 것이라 이 저장소에는 넣지 않았다.

폐허 성당: 2026-12-28, RTX 4070 SUPER, Unreal 5.8.4, Blender 5.3.1.

- 메시 319개, 인스턴스 17,247개, 화면 삼각형 약 9,240만. 1920x1080 에디터 실행에서 고정 카메라 2곳 84~89 FPS
- 같은 카메라를 시간차로 두 번 찍어 화면의 약 58%가 달라짐 (마지막 배치 수정 전)
- 처음 한 번은 Blender 약 5분. 돌 쌓기 결과는 스캔 폴더의 `settled_*.npy`에 저장해 다시 쓴다. Unreal은 파일이 바뀐 메시만 다시 가져온다

눈과 비가 오는 요새 두 장면: 2026-12-29, RTX 4060 Laptop, Unreal 5.8.4, Blender 5.2.3. 에이전트가 화면을 보며 배치와 테마를 직접 썼다. `scene make`로 만든 것이 아니다.

- 메시 약 210개, 인스턴스 13,766개(눈)와 7,866개(비), 화면 삼각형 약 7,000만
- 만드는 시간은 내려받기를 빼고 하나에 10~15분(새 메시를 모두 가져올 때)
- 1280x720 에디터 실행에서 처음 자리 45 FPS(눈), 54 FPS(비). 비 오는 판을 빌드한 게임(1.9GB)은 약 65 FPS
- **배치와 테마만으로는 되지 않았다.** 쌓인 눈(`Settled`), 젖음(`Damp`), 물 자국(`Stain`), 내리는 눈과 비, 성벽 톱니, 등불(`lamp`, `light`), 카메라 후보정, 여러 조각으로 된 모델의 자리 맞춤, 길쭉한 `plinth`의 윗면을 코드에 더하거나 고쳤다. 같은 요새를 눈에서 비로 바꾸는 것은 거의 배치와 테마로 됐다
- 바꾼 코드로 성당을 다시 만들어 재질과 빛이 전과 같은 것을 화면으로 확인했다(카메라 2곳). `plinth` 윗면을 고친 영향으로 식물 몇 포기의 자리는 바뀌었다

## 확인하지 않은 것

- `dress`, `buttress`, `band`, 비스듬한 `plinth`는 Blender로 모델을 만드는 데까지 확인했다. Unreal 화면은 아직 보지 않았다. 같은 모양을 낱개 부품으로 쓴 요새는 화면으로 확인했다.
- 부품 견본(`SceneFormat`)은 배치 검사만 했다. 만들어 보지는 않았다.
- 이 기준으로 진짜 AI가 `scene make`를 끝까지 돌린 기록이 없다.
- 부품이 석조 건물과 자연 중심이라, 현대 도시나 가구가 있는 실내에는 부품이 더 필요하다.
- 길이 막히지 않는지 검사하지 않는다. 다른 그래픽카드의 성능은 재지 않았다.

## 더 올릴 곳

2026-12-29에 성당 장면을 보고 정한 목록이다. 효과가 큰 순서이며 **아직 하지 않았다.**

| 순위 | 할 일 | 지금 상태 |
|---|---|---|
| 1 | 조각 디테일 | 기둥머리의 잎과 부러진 기둥 윗면이 뭉개져 보인다. 창틀 모서리의 무늬가 늘어난다 |
| 2 | 이야기가 있는 소품 | 부서진 의자, 쇠촛대, 부조, 바닥 문양, 흘러내린 촛농이 없다 |
| 3 | 벽의 변화 | 물 자국과 얼룩(`Stain`), 장식 띠는 부품으로 있다. 균열과 빠진 돌은 없다 |
| 4 | 반응하는 환경과 소리 | 걸어도 물이 튀거나 풀이 밀리지 않고, 환경음이 없다. 걷는 캐릭터가 생긴 뒤에 한다 |

그다음은 캐릭터·애니메이션이다.
