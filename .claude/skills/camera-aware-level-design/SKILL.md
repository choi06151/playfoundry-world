---
name: camera-aware-level-design
description: 쿼터뷰, 탑다운, 3인칭 등 카메라에 맞춰 벽과 공간을 정할 때 사용. Camera-aware design, occlusion.
---

# camera-aware-level-design

## 목적

벽이 캐릭터를 가리거나 전투가 화면을 벗어나는 일을 줄인다.

## 적용 조건

- 쿼터뷰·탑다운 게임
- `camera.occlusion`, `boss.camera_fit` 경고

## 필요한 입력

- `camera.type`, `pitch_degrees`, `yaw_degrees`, `distance`, `fov_degrees`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. 게임의 실제 카메라 값을 `camera`에 넣는다.
2. 생성 후 `camera.occlusion`을 본다.
3. 높으면 `layout.wall_height`를 낮추거나 pitch를 높인다.
4. 보스방은 `boss.camera_fit`으로 화면 대비 크기를 확인한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Validation/MapValidator.cs` (`camera.occlusion`)
- Unity: `WorldStudioCameraRig`

## 품질 기준

- `camera.occlusion` ≤ 0.25
- `boss.camera_fit` ≤ 2

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 가림이 남는다 | 게임에 벽 투명화나 앞벽 숨김을 넣는다. 이 스튜디오는 셰이더를 만들지 않는다. |
| 값이 실제와 다르다 | 정적 추정이다. Unity 스크린샷으로 확인한다. |

## 사용 예제

```json
"camera": { "type": "quarter_view", "pitch_degrees": 55, "yaw_degrees": 45, "distance": 16, "fov_degrees": 45 }
```
