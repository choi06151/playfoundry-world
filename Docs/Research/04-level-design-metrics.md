# 04. 레벨 디자인 원칙 → 기계 검증 가능한 메트릭

- 작성일: 2026-12-24 / 작성: Research & Tooling Agent
- 목적: 결정론적 생성기·검증기·플레이테스트 봇이 바로 쓸 수 있는 수식, 알고리즘, 기본 임계값 제공
- 범위: 원칙과 알고리즘만 다룬다. 상용 게임의 맵 배치는 복제하지 않는다.

## 0. 읽는 법

**근거 표기**

| 표기 | 의미 |
|---|---|
| [원문] | 논문/슬라이드 텍스트를 추출해 해당 대목을 직접 확인 |
| [열람] | 웹 페이지를 도구로 열람(자동 요약을 거침) |
| [검색] | 검색 결과의 초록·발췌만 확인. 인용 전 원문 재확인 필요 |
| **미확인** | 이번 조사에서 출처를 확인하지 못함 |
| **자체 휴리스틱** | 이 문서가 제안하는 값. 업계 표준이 아니며 플레이테스트로 보정해야 함 |

**가장 중요한 주의:** 조사한 자료 대부분은 *원칙*은 주지만 *숫자 임계값*은 주지 않는다. 특히 아레나 크기, 엄폐물 밀도, 텔레그래프 시간은 권위 있는 표준 수치를 찾지 못했다. 아래 임계값은 따로 표시하지 않는 한 자체 휴리스틱이며, 코드 상수가 아니라 프로젝트별 설정 파일에 두어야 한다.

**판정 등급**

- **Hard-fail**: 위반 시 레벨 폐기 또는 수리. "클리어할 수 있는가 / 갇히지 않는가 / 물리적으로 가능한가"에만 쓴다.
- **Soft score**: 0~1 점수. 취향과 품질. 단독으로 폐기 사유가 되지 않는다.
- **Unknown**: 탐색 예산 초과 등으로 판정하지 못함. **절대 Pass로 취급하지 않는다.**

**공통 플레이어 프로필**(모든 메트릭의 입력, 예시값)

```yaml
player: { radius: 0.4, height: 1.8, speed: 6.0, step: 0.3, slope_deg: 45 }
jump:   { H: 2.0, t_up: 0.40, t_down: 0.40, count: 2, coyote: 0.10, buffer: 0.10 }
dash:   { dist: 4.0, time: 0.20, cooldown: 0.8, iframes: 0.15 }
camera: { type: perspective, pitch_deg: 50, dist: 16, vfov_deg: 40, aspect: 1.778 }
sim:    { hz: 50, integrator: semi_implicit }
```

---

## 1. 크리티컬 패스, 순환 구조, 자물쇠-열쇠 그래프

### 1.1 확인된 사실

- **미션과 공간의 분리.** Dormans(2010)는 레벨을 미션(할 일의 구조)과 공간(기하 배치)으로 나누고, 그래프 문법으로 미션을 먼저 만든 뒤 셰이프 문법으로 공간을 맞춘다. 하나의 미션이 여러 공간에 대응하고 그 반대도 성립한다. 노드 사이 "tight coupling" 표시는 공간에서 바로 뒤에 붙어야 함을 뜻하며, 공간을 연결할 때 미션이 지름길로 무너지는 것(short circuit)을 막아야 한다고 지적한다. [원문] <https://pcgworkshop.com/archive/dormans2010adventures.pdf>
- **순환 생성(Unexplored).** 약 5×5 노드 격자에 큰 루프를 먼저 그리고, 24종의 주요 사이클 유형 중 하나를 골라 입구→목표의 두 호(arc)에 역할을 부여한 다음 작은 사이클을 더한다. 자물쇠·열쇠는 추상 기호로 시작해 나중에 구체화된다(열쇠=아이템·스위치·지식). hard lock(반드시 필요)과 soft lock(있으면 유리)을 구분하고, 열쇠-자물쇠 관계를 엣지로 보존한다. [열람] <https://www.boristhebrave.com/2021/04/10/dungeon-generation-in-unexplored/>, [검색] <https://gamedeveloper.com/design/unexplored-s-secret-cyclic-dungeon-generation->
- **Dead Cells 하이브리드.** 바이옴마다 사람이 정한 그래프가 길이, 특수 방 수, 미로성, 입구-출구 간 타일 수를 규정한다. 생성기는 노드마다 수작업 방 템플릿을 무작위로 뽑아 제약(입출구 수, 유형)에 맞을 때까지 재시도한다. 몬스터 수는 전투 타일 길이에 비례한다(글의 예시: 5타일당 1마리, 250타일이면 50마리. 실제 게임 값이 아니라 설명용). [열람] <https://deepnight.net/tutorial/the-level-design-of-dead-cells-a-hybrid-approach/>
- **Spelunky.** 4×4 방 격자에서 위→아래 무작위 보행으로 해답 경로를 먼저 확정한다. 경로 위 방 유형은 출구 방향을 보장하고, 경로 밖 방(type 0)은 연결을 보장하지 않는다. [열람] <https://tinysubversions.com/spelunkyGen/>
- **Binding of Isaac.** 방 수 = `random(2) + 5 + level × 2.6`. 이미 이웃이 2개 이상인 칸은 거부하므로 트리 구조가 된다. 보스는 마지막 막다른 방에 놓이고, 방 수가 안 맞거나 보스가 시작 방에 인접하면 처음부터 다시 생성한다. [열람] <https://www.boristhebrave.com/2020/09/12/dungeon-generation-in-binding-of-isaac/>
- **Hades.** 바이옴마다 설계 원칙이 있고, 초반에는 작은 방, 후반에는 큰 방을 배치해 전투 상승과 맞춘다. 타르타로스 방은 중간 크기에 거의 항상 닫힌 형태다. [열람] <https://kotaku.com/hades-level-design-is-less-random-than-it-seems-1845254545> 문에 다음 보상을 표시하는 방 흐름은 팬 사이트 정리로만 확인했다. [검색] <https://saschb2b.github.io/game-mechanics/games/hades/chamber-and-paths>
- **미션 그래프의 용도.** 선행 조건 화살표를 그리면 선택지, 선택 경로, 불가능한 조우가 드러난다. 상위 계획과 하위 배치를 분리하라고 권한다. [열람] <https://www.boristhebrave.com/2021/02/27/lock-and-key-dungeons>

### 1.2 시사점 (자체 정리)

네 사례의 공통점은 **"해답 구조를 먼저 확정하고 나머지를 채운다"**이다. 권장 파이프라인:

1. 미션 그래프(노드=방/사건, 엣지=연결+필요 능력) 생성
2. 그래프 단계에서 풀이 가능성·소프트락 검증 (기하 없이 수 ms)
3. 공간 배치, 방 템플릿 선택
4. 기하에서 연결 그래프를 **다시 추출**해 미션 그래프와 비교

4단계가 핵심이다. 점프·대시로 생기는 의도치 않은 엣지는 미션 그래프에 존재하지 않으므로, 역추출하지 않으면 short circuit을 발견할 수 없다.

### 1.3 메트릭

| 메트릭 | 수식 |
|---|---|
| 순환 지수 | `μ = E − V + C` (무방향 연결 그래프, C=연결 성분 수) |
| 순환 커버리지 | `크리티컬 패스 중 단절선(bridge)이 아닌 엣지 길이 / 전체 길이` |
| 크리티컬 패스 비율 | `L_critical / L_total_traversable` |
| 백트래킹 비율 | `1 − (고유 엣지 길이 / 실제 이동 길이)` (봇의 최단 풀이 경로 기준) |
| 열쇠-자물쇠 거리 | `d_graph(key, lock)` (방 수) |
| 미션-공간 일치 | `공간에서 추출한 엣지 집합 Δ 미션 엣지 집합 = ∅` (Δ=대칭차) |

순환 구조는 막다른 길에서 되돌아가는 비용을 줄이지만, μ가 클수록 좋은 것은 아니다. 갈림길이 많아지면 길찾기 부담이 커지므로 구간 점수로 다룬다(자체 휴리스틱).

---

## 2. 페이싱과 난이도 곡선

### 2.1 확인된 사실

- **Left 4 Dead AI Director** (Booth, Valve 2009). [원문] <https://cdn.fastly.steamstatic.com/apps/valve/2009/ai_systems_of_l4d_mike_booth.pdf>
  - 생존자별 "감정 강도"를 하나의 값으로 둔다. 피해량에 비례해, 무력화될 때, 가까운 적이 죽을 때(거리에 반비례) 증가한다. 시간이 지나면 0으로 감쇠하지만 **교전 중에는 감쇠하지 않는다.**
  - Build Up → Sustain Peak(정점 후 **3~5초** 유지) → Peak Fade → Relax(**30~45초**, 또는 충분히 전진할 때까지) 순환.
  - 추정치는 조잡하지만 결과 페이싱은 잘 작동한다고 스스로 평가한다.
- **The Level Design Book.** 비트를 탐험·전투·연출·퍼즐로 분류하고 고저를 교차시킨다. 강도 점수는 측정값이 아니라 플레이테스트에 기반한 감각이라고 명시한다. 보스전이 10분을 넘으면 지루해질 수 있다고 본다. [열람] <https://book.leveldesignbook.com/process/preproduction/pacing>
- **경로 제약.** Horswill & Foged(2012)는 플레이어가 택할 수 있는 *모든 경로*에 대해 함수값(예: 체력)의 상·하한을 보장하며 물체를 배치하는 방법을 제시한다. [검색] <https://ojs.aaai.org/index.php/AIIDE/article/view/12511>
- 조우당 적 종류는 2종이 보통, 3종은 복잡, 5종 이상은 혼란으로 본다. [열람] <https://book.leveldesignbook.com/process/combat/encounter>

### 2.2 계산 모델 (자체 휴리스틱)

봇 로그 또는 정적 추정으로 강도 시계열을 만든다.

```
I(t+dt) = clamp(I(t) + w_d·damage/HPmax + w_k·Σ 1/(1+dist_kill) + w_n·nearby_threat − λ·dt·[비교전], 0, 1)
```

정적 추정(봇 없이): 조우 위협도 `θ = Σ(EHP_i · DPS_i)`를 레벨 내 최댓값으로 정규화한다. 위협이 다수일 때 더 가파르게 상승하도록 `Σ EHP · Σ DPS`를 쓰는 변형도 가능하다.

| 메트릭 | 수식 |
|---|---|
| 연속 고강도 시간 | `max run-length{t : I(t) > 0.7}` |
| 휴식 간격 | 연속한 두 정점 사이 `I < 0.3`인 시간 |
| 비트 교차율 | `(인접한 비트 유형이 다른 횟수) / (비트 수 − 1)` |
| 목표 곡선 오차 | `RMSE(I_smoothed, I_target)`, 진행도 0~1로 정규화 |
| 난이도 상승 추세 | 조우 순서와 위협도의 Spearman ρ |
| 급등(spike) | `θ_i / median(θ_{i−3..i−1})` |
| 경로 최악 체력 | 모든 경로에 대해 `min HP_expected` (DAG면 DP로 정확히 계산) |

단조 상승(ρ=1)은 목표가 아니다. "추세는 상승, 국소적으로는 톱니"여야 하므로 ρ와 휴식 간격을 함께 본다.

---

## 3. 조우·보스 아레나 크기

### 3.1 확인된 사실

- 아레나는 **플레이어 메트릭 기준**으로 잡고, 보스의 최소 요구 크기를 기준으로 삼지 말라는 개발자 설계 기록이 있다. [검색] <https://docs.google.com/document/d/1sEHwEGXMFCFUacE2ymww3lPHQu8A14isLR-fZeEJAqQ/>
- 보스가 크면 회피 공간을 위해 아레나도 커야 한다는 분석(검은 신화: 오공). [검색] <https://uxdesign.cc/how-to-design-an-early-boss-fight-wandering-wight-boss-in-black-myth-wukong-6ec8408d06e0>
- 갓 오브 워 발키리의 독립 공격 예비 동작은 약 2~3초이고, 비슷한 시작 자세는 VFX 색으로 구분한다. [열람] <https://book.leveldesignbook.com/process/combat/encounter>
- 반응 시간: 온라인 벤치마크 중앙값 약 270ms(입력 지연 포함), 상위권 약 150ms. [검색] <https://www.blurbusters.com/human-reflex-input-lag-and-the-limits-of-human-reaction-time/2/>
- 선택지가 늘면 반응 시간이 로그로 증가한다(Hick의 법칙, `RT = a + b·log2(n+1)`). [검색] <https://en.wikipedia.org/wiki/Hick%27s_law>
- 도로 위험 반응 실험에서는 단서가 없을 때 평균 542ms, 올바른 단서 479ms, 잘못된 단서 600ms였다. 즉 오해를 부르는 텔레그래프는 없는 것보다 나쁠 수 있다(게임에 적용한 것은 유추). [검색] <https://cognitiveresearchjournal.springeropen.com/articles/10.1186/s41235-021-00348-4/figures/3>
- 아레나 치수·엄폐물 비율의 권위 있는 수치: **미확인**(The Level Design Book의 해당 절도 수치가 없었다).

### 3.2 회피 가능성 모델 (자체 휴리스틱)

텔레그래프 시간 `T_tel`, 판단 포함 반응 시간 `RT`(기본 0.35s), 가용 시간 `T_av = T_tel − RT`.

```
d_escape = v·T_av                               (대시 미보유/쿨다운)
d_escape = d_dash + v·max(0, T_av − t_dash)     (T_av ≥ t_dash)
d_need   = 현재 위치 → 가장 가까운 안전 지점의 내비 경로 거리 (플레이어 반경만큼 팽창)
DodgeRatio = d_escape / d_need
```

원형 장판(반경 R) 중심에 섰을 때 `d_need = R + r_player`.
예: `T_tel=0.8, RT=0.35, v=6, dash 4m/0.2s, R=4` → `T_av=0.45`, `d_escape=5.5`, `d_need=4.4`, **비율 1.25**. 대시가 쿨다운이면 `2.7/4.4=0.61`로 회피 불가다. 따라서 **대시 가능 / 쿨다운 두 조건을 모두 계산**해야 한다.

실제 판정은 중심점 하나가 아니라 플레이어가 있을 수 있는 셀 전체에서 수행한다.

```
SafeReach(a) = |{셀 c : d_need(c,a) ≤ d_escape}| / |보행 가능 셀|     (공격 a마다)
```

- 무적 프레임으로 "통과"하는 공격은 위치 회피가 아니라 타이밍 회피다. `counter: position | iframe | parry | cover` 태그로 구분하고, iframe은 `공격 판정 지속 ≤ iframes`를 검사한다.
- 동시에 활성화될 수 있는 공격은 위험 영역의 **합집합**으로 검사한다.

### 3.3 아레나 크기 (자체 휴리스틱)

```
R_min   = r_boss + reach_boss + d_dash + r_player        (보스가 중앙일 때 벽을 등지지 않고 사거리 밖으로)
OpenRatio = (보행 가능 면적 − 엄폐물 − 상시 위험) / 아레나 면적
Lanes   = 엄폐물 주위를 돌 수 있는 독립 루프 수 (= 보행 영역의 구멍 수)
```

- **상한은 카메라가 정한다.** 원근 쿼터뷰, 높이 `h`, 피치 `θ`, 수직 FOV `φ`일 때 지면 가시 깊이 = `h/tan(θ−φ/2) − h/tan(θ+φ/2)` (θ > φ/2). 직교 카메라(반높이 s)는 깊이 `2s/sinθ`, 폭 `2s·aspect`. 아레나가 이보다 크면 화면 밖 공격 규칙(인디케이터)이 필수다.
- **기둥:** 지름이 보스 몸통보다 너무 작으면 시야 차단 역할을 못 하고, 기둥-벽 간격이 보스 지름보다 좁으면 보스가 끼거나 플레이어가 안전지대를 악용한다. 두 경우 모두 검사한다.
- **대형 적의 길찾기는 별도 내비메시**(보스 반경)로 검증한다.

---

## 4. 점프 도달성

### 4.1 확인된 사실

- 높이 h와 정점 시간으로 물리를 역산한다: `v0 = 2h/t_up`, `g_up = 2h/t_up²`, `g_down = 2h/t_down²`, `v_x = 거리/(t_up+t_down)`. [열람] <https://www.gdquest.com/library/kinematic_jump_formulas> 같은 주제의 GDC 2016 강연 "Building a Better Jump"(Pittman)는 존재만 확인했다(내용 **미확인**).
- Celeste의 관용 장치: 코요테 타임, 점프 버퍼링, 정점에서 중력 절반, 모서리 보정, 대시 모서리 보정, 넓은 벽점프 판정(2px, 타일의 1/4) 등. 원문은 코요테 시간의 수치를 밝히지 않는다. [열람] <https://maddymakesgames.com/articles/celeste_and_forgiveness/index.html> 5프레임이라는 수치는 2차 보도. [검색] <https://gamerant.com/celeste-coyote-time-mechanic-platforming-impact-hidden-mechanics/>
- 명시적 오일러는 등가속도 운동에서도 위치 오차가 생기며, 반암시적 오일러도 같은 1차 정확도다. [열람] <https://www.gafferongames.com/post/integration_basics/>
- Unity CharacterController: Skin Width는 0.01보다 크고 반경의 10% 이상, Step Offset은 2m 캐릭터 기준 0.1~0.4 권장. 힘에 스스로 반응하지 않으므로 점프 궤적은 스크립트가 결정한다. [검색] <https://docs.unity3d.com/Manual/class-CharacterController.html>
- 플랫포머 자동 플레이에서 A*, MCTS, RRT를 비교한 연구: A*가 빠르게 수렴했고, RRT는 시간 의존 플랫폼에서 성공률이 낮았다. [원문] <https://www.cs.mcgill.ca/~jtremb59/Papers/ICanJump.pdf> RRT로 도달 가능 그래프를 만드는 선행 연구. [검색] <https://ojs.aaai.org/index.php/AIIDE/article/view/12512>

### 4.2 해석적 모델

착지점 높이차 `Δy`(위가 +), `Δy ≤ H`:

```
t_air = t_up + t_down·sqrt((H − Δy)/H)
X_max = v_x · t_air
```

추가 능력:

- **더블 점프**: 2차 점프를 어느 시점에 쓰느냐에 따라 최적이 달라진다. 최대 높이는 정점에서, 최대 거리는 더 늦게(단 `y+H2 ≥ Δy`를 유지하는 동안) 사용할 때 얻는다. 단순히 `2·X_max`로 계산하면 안 된다.
- **대시**: 중력 정지형이면 `X += d_dash`, 중력 유지형이면 궤적에 합성한다. 대시 후 수평 속도 보존 여부도 규칙에 넣는다.
- 능력 조합은 순서(점프→대시→점프 등)와 시점을 격자로 탐색하는 **전진 시뮬레이션**이 닫힌 식보다 안전하다.

### 4.3 수식과 실제 컨트롤러의 차이

직접 유도: 등가속 상승을 스텝 `dt`로 적분하면 정점 높이는

```
반암시적 오일러: H' = H·(1 − dt/t_up)      명시적 오일러: H' = H·(1 + dt/t_up)      속도 Verlet: 오차 0
```

H=2.0m, t_up=0.4s로 직접 시뮬레이션해 확인한 결과(v_x=6):

| Hz | 반암시적 정점 | 오차 | 명시적 정점 | 반암시적 수평 거리(이론 4.80m) |
|---|---|---|---|---|
| 30 | 1.833 m | −8.3% | 2.167 m | 4.60 m |
| 50 | 1.900 m | −5.0% | 2.100 m | 4.68 m |
| 60 | 1.917 m | −4.2% | 2.083 m | 4.70 m |
| 120 | 1.958 m | −2.1% | 2.042 m | 4.75 m |

그 밖의 차이 요인(자체 정리): 캡슐 가장자리로 걸쳐 서기(실질 간격 감소), 스텝 오프셋·스냅, 스킨 폭, 천장 충돌, 경사면 이륙, 가속 거리 부족(도움닫기), 공중 제어 한계, 가변 점프 높이, 이동 발판의 관성.

### 4.4 양방향 마진 원칙 (자체 휴리스틱)

도달성 판정에는 **서로 반대 방향의 보수성**이 필요하다.

- **"갈 수 있어야 한다"(필수 경로)**: 코요테·모서리 보정 등 관용 장치를 **제외하고** 계산. `gap ≤ 0.85·X_max`.
- **"갈 수 없어야 한다"(능력 게이트, 맵 경계)**: 모든 관용 장치와 능력 조합을 **포함하고** 계산. `gap ≥ 1.15·X_max_all`.
- 그 사이는 **회색 지대**: 필수도 차단도 아닌 곳(선택적 기술 점프)에만 허용.

검증 3단계: (1) 해석적 필터로 후보 엣지 생성 → (2) 엔진 외부의 결정론적 스텝 시뮬레이터 → (3) 회색 지대와 필수 점프는 **실제 엔진 컨트롤러**로 입력 재생, 이륙 위치·타이밍을 ±로 흔들어 성공률 측정.

---

## 5. 표현 범위 분석과 에이전트 플레이테스트

### 5.1 확인된 사실

- Smith & Whitehead(2010) [원문] <https://www.pcgworkshop.com/archive/smith2010analyzing.pdf>
  - **Linearity**: 플랫폼 중심점에 선형 회귀 → 각 점의 절대 오차 합 / 점 개수 → [0,1] 정규화. **0이 매우 선형, 1이 매우 비선형**이다.
  - **Leniency**: 요소별 점수. 틈·적·낙하 +1.0, 스프링·스톰퍼 +0.5, 이동 플랫폼 −0.5, 틈 없는 점프 −1.0. **값이 클수록 덜 관대하다.** 난이도 측정이 아니라 직관에 기반한 값이라고 명시한다.
  - 레벨을 대량 생성해 2D 히스토그램으로 그리고 파라미터별 편향을 비교한다.
  - 두 지표 모두 이름과 방향이 반대로 읽히기 쉽다. 내부 필드명은 `nonlinearity`, `harshness`로 두길 권한다.
- 메트릭의 한계: 한 실험에서는 두 생성기의 계산 메트릭이 매우 비슷했지만, 사용자들은 한쪽을 유의하게 더 재미있다고 평가했다. [검색] <https://webdocs.cs.ualberta.ca/~santanad/papers/2015/marinoRL15.pdf> 한편 일부 메트릭은 인간 평가와 높은 상관을 보였다는 후속 연구도 있다. [검색] <https://webdocs.cs.ualberta.ca/~santanad/papers/2017/summervilleMSOL17.pdf>
- **절차적 페르소나**: 효용 가중치만 다른 MCTS 에이전트로 서로 다른 플레이 성향을 흉내 내 레벨을 시험한다. [검색] <https://arxiv.org/pdf/1802.06881>, <https://ojs.aaai.org/index.php/AIIDE/article/view/12849>

### 5.2 3D 액션용 확장 (자체 휴리스틱)

| 축 | 정의 |
|---|---|
| nonlinearity | 크리티컬 패스를 PCA 1축에 투영했을 때 잔차 평균 / 경로 길이 |
| harshness | `Σ 위험 요소 가중치 / 경로 길이` |
| 순환성 | `μ / V` |
| 개방성 | 경로 셀의 평균 클리어런스 |
| 수직성 | `Σ|Δy| / 수평 길이` |

- **커버리지**: `점유된 bin 수 / 도달 가능 bin 수`. 표본 크기와 bin 크기에 민감하므로 고정한다(N=1000, 20×20).
- **다양성**: 레벨 쌍의 최소 거리(메트릭 벡터 + 그래프 편집 거리 근사). 한 배치에서 거의 같은 레벨을 걸러낸다.
- **회귀 감지**: 생성기 커밋마다 고정 시드 집합의 히스토그램을 저장하고 이전 버전과 Jensen-Shannon 거리를 비교한다.

봇 구성: ① 완전 탐색/A* 봇(가능성 증명) ② 페르소나 봇(속공·탐험·전투·신중) ③ 노이즈 봇(반응 지연, 조준·입력 오차). **①의 성공은 "가능"을, ③의 분포는 "난이도"를 말한다. 섞어 쓰지 않는다.**

봇 n회 실행에서 막힘이 0회면 실제 막힘 확률의 95% 상한은 약 `3/n`이다(rule of three). n=300이면 약 1%다. 즉 봇만으로는 소프트락이 없음을 증명할 수 없다.

---

## 6. 소프트락과 퍼즐 풀이 가능성

### 6.1 확인된 사실

- Cooper & Bazzaz(FDG 2025): 시작점에서 **전방 도달 가능**한 모든 위치는, 확실히 패배하는 **sink**가 아니라면 목표에서 **후방 도달 가능**해야 한다. 클리어 경로가 존재해도 소프트락은 있을 수 있다. 이 제약을 더하면 생성 시간이 평균 최대 5배로 늘었다. 이동 기반 소프트락만 다루고 파워업 등은 제외한다. [원문] <https://pcgworkshop.com/archive/cooper2025softlocks.pdf>
- Mawhorter & Smith(FDG 2021): Super Metroid의 타일 추상화에 CTL 모델 검사를 적용해 소프트락을 찾고, 반례를 시각화한다. [검색] <https://doi.org/10.1145/3472538.3472542>
- 상태 공간 시각화는 해답·막다른 상태를 보는 데 유용하지만 상태 폭발 시 효용이 떨어진다. [검색] <https://www.gamedeveloper.com/design/working-with-puzzle-design-through-state-space-visualization>
- 랜더마이저 배치 알고리즘 비교(Johnson 외, IEEE Access 2021) [원문] <https://www.ece.lsu.edu/lpeng/papers/IEEE-Acc-21.pdf>
  - Random / Forward / Assumed Fill을 정의하고 Sphere Search로 클리어 가능성을 확인한다. Sphere Search는 O(n(V+E)).
  - 빠르고 쉬운 진행은 Forward Fill, 길고 탐험·백트래킹이 많은 진행은 Random/Assumed Fill을 권한다. 세계가 크면 Assumed Fill이 Random Fill 품질에 근접하면서 실행 시간이 현실적이다.
- 실제 구현체 예: Archipelago의 `fill_restrictive`(교환 로직 포함). [검색] <https://github.com/ArchipelagoMW/Archipelago/blob/main/Fill.py>

### 6.2 단조(monotone) 논리의 경계

**단조 조건**: 아이템이 늘어도 도달 가능 영역이 절대 줄지 않는다. 이때는 고정점 반복(sphere search)만으로 충분하고, 수집 순서는 결과에 영향을 주지 않는다.

**단조가 깨지는 경우**(전체 상태 탐색 필요):

- **소모형 열쇠**: 열쇠 1개로 문 A 또는 B를 여는 경우, 먼저 연 문이 결과를 바꾼다
- **일방통행**(낙하, 닫히는 문): 인벤토리는 단조라도 *위치*가 단조가 아니다
- 토글 스위치, 밀기 블록, 되돌릴 수 없는 파괴, 한정 자원, 시간 제한

Assumed Fill은 단조 논리를 전제로 하며, 배치 중 후보가 없어 실패할 수 있으므로 재시도 상한과 최종 sphere 검증이 필요하다.

### 6.3 알고리즘 (실행 가능한 참조 코드)

```python
from collections import deque

def explore(start, succ, limit=1_000_000):
    """전방 도달 그래프. 한도를 넘으면 complete=False (Pass로 취급 금지)."""
    seen, edges, q = {start}, {}, deque([start])
    while q:
        s = q.popleft()
        edges[s] = list(succ(s))
        for n in edges[s]:
            if n not in seen:
                if len(seen) >= limit:
                    return seen, edges, False
                seen.add(n); q.append(n)
    return seen, edges, True

def softlocks(start, succ, is_goal, is_loss=lambda s: False, limit=1_000_000):
    """전방 도달 가능하지만 목표로도, 패배(재시작)로도 갈 수 없는 상태."""
    fwd, edges, complete = explore(start, succ, limit)
    if not complete:   # 일부만 탐색한 그래프로는 stuck을 판정할 수 없다 → Unknown
        return {"complete": False, "solvable": None, "stuck": None}
    rev = {s: [] for s in fwd}
    for s, ns in edges.items():
        for n in ns: rev[n].append(s)
    ok = {s for s in fwd if is_goal(s)}
    solvable = bool(ok)
    ok |= {s for s in fwd if is_loss(s)}
    q = deque(ok)
    while q:
        for p in rev[q.popleft()]:
            if p not in ok: ok.add(p); q.append(p)
    return {"complete": complete, "solvable": solvable, "stuck": fwd - ok}

def spheres(start, edges, items):
    """단조 논리 전용. edges: {node: [(dst, frozenset(필요 아이템))]}, items: {node: item}"""
    have, out = frozenset(), []
    while True:
        seen, q = {start}, deque([start])
        while q:
            for dst, need in edges.get(q.popleft(), []):
                if need <= have and dst not in seen:
                    seen.add(dst); q.append(dst)
        got = have | {items[n] for n in seen if n in items}
        out.append((seen, got - have))
        if got == have: return out
        have = got
```

주의: 위 `softlocks`는 "패배에 *도달할 수 있으면* 갇힌 것이 아니다"로 본다. 논문의 sink(필연적 패배)보다 느슨하므로, 엄격하게 하려면 `is_loss`를 빼고 패배 불가피 상태를 따로 계산한다. 디자인 규칙상 "죽어서 빠져나오기"를 허용하지 않는다면 엄격한 쪽을 쓴다.

**상태 폭발 대응**: 자유 이동 영역을 강연결요소(SCC)로 축약하고, 상태를 `(영역, 인벤토리 비트마스크, 스위치 비트, 소모된 문 비트)`로 둔다. 되돌릴 수 있는 이득 행동(아이템 줍기)은 즉시 수행으로 묶는다. 퍼즐은 방 단위로 분리해 검증하고 방 사이는 계약(입장 조건, 결과)으로 연결한다.

**퍼즐 품질 지표(자체 휴리스틱)**: 최소 해 길이, 해의 수, 막다른 상태 비율 `|stuck|/|fwd|`(리셋 허용 퍼즐), 필수 메커닉 제거 시에도 풀리는지(풀리면 그 메커닉은 불필요).

---

## 7. 랜드마크, 가독성, 반복, 카메라 가림

### 7.1 확인된 사실

- **가시성 그래프 분석**(Turner 외 2001): 지점 간 상호 가시성 그래프로 공간을 측정하고, 길찾기·이동·공간 사용과 관련 있다고 본다. [검색] <https://discovery.ucl.ac.uk/160/> 게임 공간 적용 사례. [검색] <https://nottingham-repository.worktribe.com/output/722027>
- Lynch의 5요소(랜드마크·경로·경계·결절점·구역)를 게임에 적용한 GDC 2007 강연(Upton). 혼란의 원인으로 "오도하는 weenie", 부적절한 경로 가중치, 시야 밖 경계를 든다. [검색] <https://gamedeveloper.com/game-platforms/post-gdc-i-rainbow-six-i-s-upton-talks-landscaping-game-worlds>
- **Art fatigue**(Burgess & Purkeypile, GDC 2013 Skyrim): 재사용 에셋과 복붙 배치를 플레이어가 알아차리는 현상. 키트를 섞어 쓰고 적·게임플레이를 특정 배경에 고정하지 말 것을 권한다. [검색] <https://www.slideshare.net/JoelBurgess/gdc2013-kit-buildingfinal>, <https://gamedeveloper.com/design/skyrim-s-modular-approach-to-level-design>
- 쿼터뷰 가림 해법: 가려질 위치 자체를 막기, 실루엣 표시, 벽 디더링/컷어웨이. [검색] <https://gamemaker.io/en/blog/silhouettes>, <https://sstyles93.github.io/blogs/unitytips_wallcutter>

### 7.2 계산 (자체 휴리스틱)

- **랜드마크 가시율**: 크리티컬 패스를 1m 간격으로 샘플링. *실제 게임 카메라의 절두체* 안에 있고 가림이 없으며, 화면 투영 높이가 화면의 5% 이상일 때만 "보임"으로 친다. 쿼터뷰는 수평선이 보이지 않으므로 원거리 weenie가 거의 작동하지 않는다. 바닥 패턴, 조명, 색, 구역 테마 같은 **지면 랜드마크**로 대체하고 같은 방식으로 측정한다.
- **랜드마크 공백 시간**: 랜드마크가 보이지 않는 연속 구간 길이 / v.
- **갈림길 판독성**: 각 갈림길 화면에서 (a) 모든 출구가 보이는가 (b) 주 경로 출구의 현저성(밝기·크기·개방도)이 최상위인가.
- **가림**: 높이 `H_w` 벽 뒤로 숨는 지면 길이 = `H_w / tan(θ)`. 피치 50°, 벽 3m면 약 2.5m. 카메라 쪽(남쪽) 벽을 낮추거나 페이드 대상으로 표시하는 규칙을 생성기에 직접 넣을 수 있다. 측정은 카메라→캐릭터 발·몸통·머리 3점 레이캐스트로 한다.
- **전투 가림은 별도 임계값**: 적과 텔레그래프 장판이 가려지는 것은 탐험 중 가림보다 심각하다.
- **소품 반복**: ① 같은 메시의 최근접 거리 ② 화면(카메라 발자국) 안 같은 메시 최대 개수 ③ 메시 ID 분포의 정규화 엔트로피 ④ 배치 묶음(소품 n개의 상대 위치) 해시의 중복률. art fatigue는 단품보다 **묶음 반복**에서 잘 드러나므로 ④가 중요하다. 벽·바닥 같은 구조 모듈은 제외한다.

---

## 8. 내비게이션, 클리어런스, 초크 포인트

### 8.1 확인된 사실

- Recast: `walkableRadius = ceil(r/cs)`로 장애물에서 보행 영역을 침식하고, `walkableHeight = ceil(h/ch)`, `walkableClimb = ceil(maxClimb/ch)`, `cs`는 r/2 또는 r/3에서 시작, `ch`는 cs/2. `minRegionArea`는 작은 고립 영역을 제거한다. [열람] <https://recastnav.com/structrcConfig.html>
- Unity `CalculatePath`는 **부분 경로에도 true**를 반환한다. 반드시 `path.status == PathComplete`를 검사해야 한다. [검색] <https://docs.unity3d.com/ScriptReference/AI.NavMesh.CalculatePath.html>
- Unity에서 1.0m 폭 플레이어 기준 최소 복도 폭 2.0m(폭의 2배)를 제안하며 그래도 좁게 느껴진다고 한다. 충돌 박스는 모델보다 큰 것이 보통이다. [열람] <https://book.leveldesignbook.com/process/blockout/metrics>
- 메트로배니아 3종의 네트워크 분석(PLOS ONE 2026): 보스 지점은 대체로 구조적으로 고립되고 중심성과의 연관이 약하다. 저장 지점 전략은 게임마다 다르다(분산형 안전망 대 허브형). [열람] <https://econpapers.repec.org/RePEc:plo:pone00:0354705>
- 경쟁 FPS에서는 초크 포인트가 지나치게 많으면 선택의 의미가 약해진다는 분석. [열람] <https://gamedeveloper.com/design/analyzing-level-layouts-to-improve-level-design-in-competitive-fps>
- 매개 중심성(betweenness)은 노드를 지나는 최단 경로의 비중이다. [검색] <https://en.wikipedia.org/wiki/Betweenness_centrality> 표준 계산은 Brandes, 단절점/단절선은 Tarjan(표준 알고리즘, 원문 미열람).

### 8.2 구현 (자체 정리)

1. 보행 격자(또는 내비메시 래스터화)에서 유클리드 거리 변환 → 클리어런스 맵 `c(x)`.
2. `c`의 국소 최소 능선 = 문/초크. 이를 경계로 영역 분할 → 영역 그래프.
3. 영역 그래프에서 단절점·단절선·betweenness 계산. **격자 셀 그래프에서 직접 계산하면 노이즈가 많고 느리다.**
4. 병목 폭 = 시작→목표의 *최대 병목 경로*(widest path) 위 최소 `2c`. 최단 경로의 폭이 아니라 widest path를 써야 "더 넓은 우회로"를 놓치지 않는다.
5. 에이전트 클래스별(플레이어·일반 적·대형 적·보스)로 반복한다.

해석: betweenness가 높은 노드 = 실제로 많이 지나는 곳 → 거점·상점·랜드마크 후보. 단절점 = 반드시 지나는 곳 → 튜토리얼·보스·열쇠문 후보이자, 막히면 치명적이므로 **동적 장애물 금지 구역**. 전투가 단절점에서 벌어지면 적이 길을 완전히 막지 않도록 폭을 별도 검사한다.

내비메시 연결은 필요조건일 뿐이다. 점프·대시 엣지는 4장의 결과를 off-mesh link로 합친 **통합 이동 그래프**에서 판정한다. 6장의 소프트락 검사도 이 그래프를 입력으로 사용한다.

---

## 9. 플레이 시간 추정

### 9.1 확인된 사실

- 크리티컬 패스를 훑으며 조우별 예상 시간을 더해 최소 플레이 시간과 구간별 불균형을 본다. [검색] <https://gamedevacademy.org/how-to-create-a-critical-path-walkthrough-on-games/>
- 이동 시간은 거리/속도(예: 60m ÷ 6m/s = 10초). [검색] LinkedIn 게시물(레벨 디자이너)
- 보편적인 초/조우 표준값: **미확인.**

### 9.2 모델 (자체 휴리스틱)

```
T_move   = L_path / (v · η)                       η: 이동 효율 (숙련 0.9, 보통 0.6, 탐험 0.4)
T_combat = Σ_waves [ΣEHP / (DPS · u) + t_spawn]    u: 공격 가동률 (0.3~0.6), 광역 무기는 ΣEHP 보정
T_puzzle = t_read + k · (최소 해 길이) · t_action     k: 1(숙련) ~ 4(첫 플레이)
T_retry  = Σ_i (1/p_i − 1) · (t_fail,i + t_return,i)  p_i: 시도당 성공률(기하분포)
T_total  = T_move + T_combat + T_puzzle + T_retry + T_loot + T_cinematic
```

- 단일 값이 아니라 **P10 / P50 / P90**으로 보고한다. 페르소나 봇의 분포로 대신할 수 있다.
- `p_i=0.5`면 재시도 1회, `p_i=0.2`면 재시도 4회가 더해진다. 플레이 시간은 이동보다 **p와 t_return**에 훨씬 민감하다. 체크포인트 거리(`t_return`)를 독립 메트릭으로 둔다.
- 사람 로그가 쌓이면 `log(T_human/T_model)`을 회귀해 η, u, k를 보정한다. 그전까지는 ±50% 오차를 가정한다.

---

## 10. 검증 파이프라인 권장 순서

| 단계 | 내용 | 비용 | 실패 시 |
|---|---|---|---|
| G0 | 스키마, 시드 재현성(같은 시드 → 같은 해시) | ms | 폐기 |
| G1 | 미션 그래프: sphere 검색 / 상태 탐색 | ms | 그래프 재생성 |
| G2 | 정적 기하: 내비, 클리어런스, 해석적 점프 | 10ms~1s | 국소 수리 → 재시도 |
| G3 | 통합 이동 그래프에서 소프트락·미션 일치 재검증 | 1s | 수리 또는 폐기 |
| G4 | Soft score: 페이싱, 가독성, 반복, 아레나 | 1s | 순위 매김 |
| G5 | 스텝 시뮬레이터 봇(페르소나×시드) | 분 | 반례 리플레이 저장 |
| G6 | 실제 엔진 봇: 필수 점프·보스전·회색 지대 | 분~시간 | 반례 저장, 모델 보정 |
| G7 | 사람 플레이테스트 | - | 임계값 보정 |

비용은 자체 추정치다. 운영 규칙:

- 모든 실패는 **위치 + 반례 경로 + 측정값 + 임계값**을 출력해야 AI 에이전트가 국소 수리할 수 있다.
- Soft score는 가중합 하나로 뭉개지 않는다. 벡터로 보존하고 Pareto 또는 최솟값 기준으로 고른다. 하나의 점수만 최적화하면 생성기가 그 점수의 허점을 이용한다.
- 봇이 G2 판정과 다르면 봇을 고치기 전에 **모델 오차**로 기록한다.

---

## 11. 최종 메트릭 표

HF=Hard-fail, S=Soft score. 임계값은 0장의 예시 프로필 기준 기본값이다. 출처 열은 **원리의 출처**이며, "값: 자체"는 임계값이 자체 휴리스틱임을 뜻한다.

| # | 메트릭 | 수식 | 기본 임계값 | 판정 | 출처 |
|---|---|---|---|---|---|
| 1 | 클리어 가능성 | `goal ∈ Fwd(start)` | 참 | HF | Johnson 외 2021 |
| 2 | 소프트락 상태 | `Fwd(start) \ (Bwd(goal) ∪ Sink)` | 공집합 (예산 초과=Unknown) | HF | Cooper & Bazzaz 2025 |
| 3 | 미션-공간 일치 | `E_space Δ E_mission` | 필수 게이트 우회 0 | HF | Dormans 2010, 방법: 자체 |
| 4 | 열쇠-자물쇠 거리 | `d_graph(key, lock)` | 2~6방 | S | 자체 휴리스틱 |
| 5 | 순환 지수 | `μ = E − V + C` | 방 10개당 1~3 | S | Dormans/Unexplored, 값: 자체 |
| 6 | 순환 커버리지 | 비-bridge 길이 / 크리티컬 패스 길이 | ≥ 0.4 | S | 자체 휴리스틱 |
| 7 | 백트래킹 비율 | `1 − 고유 길이/이동 길이` | ≤ 0.35 | S | 자체 휴리스틱 |
| 8 | 시작-보스 거리 | `d_graph(start, boss) / 그래프 이심률(start)` | ≥ 0.7, 인접 금지 | 인접=HF, 비율=S | Isaac 분석, 값: 자체 |
| 9 | 연속 고강도 시간 | `max run{I > 0.7}` | 일반 ≤ 90s, 보스 ≤ 600s | S | Booth 2009, LD Book(10분), 90s: 자체 |
| 10 | 정점 간 휴식 | 정점 사이 `I < 0.3` 시간 | ≥ 30s | S | Booth 2009 (30~45s) |
| 11 | 비트 교차율 | 유형 전환 / (비트−1) | ≥ 0.6 | S | LD Book, 값: 자체 |
| 12 | 난이도 급등 | `θ_i / median(직전 3개)` | ≤ 1.8 (보스 제외) | S | 자체 휴리스틱 |
| 13 | 경로 최악 체력 | `min_path HP_expected / HPmax` | ≥ 0.15 (보통 난이도 봇) | S (≤ 0이면 HF) | Horswill & Foged 2012, 값: 자체 |
| 14 | 조우당 적 종류 | 동시 활성 종류 수 | 1~3 | S | LD Book |
| 15 | 회피 비율 | `d_escape / d_need` | ≥ 1.0 HF, ≥ 1.25 권장 | HF+S | 자체 휴리스틱 |
| 16 | 회피 가능 셀 비율 | `SafeReach(a)` | 대시 가능 ≥ 0.9, 쿨다운 ≥ 0.5 | S | 자체 휴리스틱 |
| 17 | 텔레그래프 최소 시간 | `T_tel − RT − t_dash` | ≥ 0 (RT=0.35s) | HF | 반응시간 자료·Hick, 값: 자체 |
| 18 | 아레나 최소 반경 | `R ≥ r_boss + reach + d_dash + r_player` | 충족 | HF(보스) | 플레이어 기준 원칙, 수식: 자체 |
| 19 | 아레나/카메라 비 | 아레나 지름 / 지면 가시 깊이 | ≤ 1.2 (초과 시 화면 밖 표시기 필수) | S | 자체 휴리스틱 |
| 20 | 개방 면적 비율 | 전투 가능 면적 / 아레나 면적 | 0.70~0.90 | S | 자체 휴리스틱 |
| 21 | 기둥 간격 | `min(기둥-기둥, 기둥-벽)` | ≥ 2·r_boss·1.2 | HF(보스 이동형) | 자체 휴리스틱 |
| 22 | 필수 점프 여유 | `gap / X_max(관용 장치 제외)` | ≤ 0.85 | HF | 탄도식: GDQuest, 값: 자체 |
| 23 | 차단 점프 여유 | `gap / X_max_all(모든 능력+관용)` | ≥ 1.15 | HF | 자체 휴리스틱 |
| 24 | 점프 높이 여유 | `Δy / (H·(1 − dt/t_up))` | ≤ 0.85 | HF | 적분 오차 직접 유도, 값: 자체 |
| 25 | 엔진 점프 성공률 | 이륙점 ±0.15m·타이밍 ±50ms 교란 시 성공률 | 필수 ≥ 0.95 | HF | 자체 휴리스틱 |
| 26 | Linearity | `mean(abs(y_i − 회귀선))` 정규화 (0=선형) | 임계값 없음, 분포 비교 | S(생성기) | Smith & Whitehead 2010 |
| 27 | Leniency | 요소 점수 합/평균 (클수록 가혹) | 임계값 없음, 분포 비교 | S(생성기) | Smith & Whitehead 2010 |
| 28 | 표현 범위 커버리지 | 점유 bin / 도달 가능 bin (N=1000, 20×20) | ≥ 0.3, 버전 간 JS거리 ≤ 0.1 | S(생성기) | Smith & Whitehead 2010, 값: 자체 |
| 29 | 봇 막힘률 | 막힘 / n (0회면 상한 ≈ 3/n) | 0/300 | HF | 페르소나: Holmgård 외, 값: 자체 |
| 30 | 랜드마크 가시율 | 랜드마크 보이는 경로 샘플 / 전체 | ≥ 0.6, 공백 ≤ 20s | S | Turner 2001·Upton 2007, 값: 자체 |
| 31 | 캐릭터 가림률 | 3점 레이 중 2개 이상 차단된 샘플 비율 | 탐험 ≤ 0.10, 전투 ≤ 0.02 (페이드 처리 후) | S | 자체 휴리스틱 |
| 32 | 소품 반복 | 화면 내 동일 메시 최대 수 / 묶음 해시 중복률 | ≤ 4 / ≤ 0.05 | S | Art fatigue(GDC 2013), 값: 자체 |
| 33 | 내비 완전성 | 필수 지점 쌍의 PathComplete 비율 | 1.0 (PathPartial=실패) | HF | Unity 문서 |
| 34 | 병목 폭 | widest path의 `min 2c(x)` | ≥ 2·r·1.25 HF, 주 경로 ≥ 폭의 2배 권장 | HF+S | Recast, LD Book(2배), 1.25: 자체 |
| 35 | 단절점 전투 폭 | 단절점 위 전투 구역의 최소 폭 | ≥ 플레이어 지름 + 최대 적 지름 + 0.5m | S | 자체 휴리스틱 |
| 36 | 매개 중심성 집중도 | `max(BC) / mean(BC)` (영역 그래프) | ≤ 5, 상위 노드에 거점/랜드마크 | S | 네트워크 분석(PLOS ONE 2026), 값: 자체 |
| 37 | 플레이 시간 | `T_total` P50 / 목표 | 0.75~1.25 | S | 구간 합산법, 모델: 자체 |
| 38 | 재도전 복귀 시간 | `t_return` | ≤ 20s (보스 ≤ 10s) | S | 자체 휴리스틱 |

## 12. 한계와 후속 확인 과제

- [검색] 표기 출처는 원문 재확인이 필요하다. 특히 Horswill & Foged(다운로드 실패), Turner 2001, Burgess 슬라이드, Pittman 강연.
- 아레나·엄폐·가독성 임계값은 전부 자체 휴리스틱이다. 첫 플레이테스트 20~30세션 후 재보정을 권장한다.
- #13, #16, #29, #37은 봇의 숙련도 모델에 의존한다. 봇 버전을 메트릭 결과와 함께 기록해야 비교할 수 있다.
