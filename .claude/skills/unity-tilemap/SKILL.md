---
name: unity-tilemap
description: 2D 맵을 Unity Tilemap과 RuleTile로 만들 때 사용. Tilemap, RuleTile, CompositeCollider2D.
---

# unity-tilemap

## 목적

격자 데이터를 편집 가능한 타일맵으로 바꾸고 자동 타일 규칙이 코어와 같은지 확인한다.

## 적용 조건

- `dimension: "2D"` 맵

## 필요한 입력

- 산출물 폴더 또는 `map_data.json`
- 타일셋 이미지 (없으면 자리표시 타일 생성)

## 필요한 도구

- Unity 6000.3 (URP), `UnityTestProject/` 또는 `unity.project` 설정이 가리키는 프로젝트
- `com.unity.2d.tilemap.extras`

## 실행 절차

1. 2D 맵을 생성하고 Unity로 출력한다.
2. `engine_report.json`의 `problems`에 RuleTile 불일치가 없는지 본다.
3. 타일 그림은 생성된 RuleTile 에셋의 스프라이트만 바꾼다. 규칙은 그대로 둔다.
4. 충돌은 Composite Collider로 합쳐져 있다.

## 관련 스크립트

- `Adapters/Unity/com.worldstudio.unity/Runtime/MapSceneBuilder.Tilemap.cs`, `TileArt.cs`
- `Adapters/Unity/com.worldstudio.unity/Editor/RuleTileFactory.cs`
- `Packages/com.worldstudio.core/Runtime/Generators/Tilemap/AutoTiler.cs`

## 품질 기준

- RuleTile 결과가 코어의 자동 타일 결과와 모든 칸에서 같다.
- 시작점에서 목표까지 길이 있다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 모서리 타일이 틀린다 | 8방향 이웃 비트 순서가 다르다. `AutoTiler`의 순서를 따른다. |
| 타일 사이에 선이 보인다 | 스프라이트 여백을 주거나 Pixel Perfect 카메라를 쓴다. |

## 사용 예제

```bash
worldstudio generate --type tilemap_dungeon --name Tiles_01
worldstudio export --engine unity --input Output/Tiles_01
```
