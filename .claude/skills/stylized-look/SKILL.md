---
name: stylized-look
description: 생성한 맵을 스타일라이즈드나 카툰 느낌으로 보이게 하거나 그 모습을 고칠 때 사용. Stylized or cartoon look, toon shading, outlines, chunky shapes.
---

# stylized-look

## 목적

검사를 통과한 맵의 겉모습을 스타일라이즈드로 바꾸고, 그림을 보며 품질을 올린다.

## 적용 조건

- "카툰", "스타일라이즈드", "만화 느낌", "손그림 느낌"의 맵을 만들 때
- 스타일라이즈드 맵이 밋밋하거나 탁하거나 어수선할 때

사실적인 배경이면 `scan-scene`을 쓴다.

## 필요한 입력

- 산출물 폴더나 스펙, 원하는 느낌 한 문장
- `Docs/Guides/STYLIZED.md`: 품질 기준 7가지와 조절값

## 필요한 도구

- `worldstudio`. 엔진은 마지막 확인에만 필요하다. 엔진을 켜기 전에 사용자에게 묻는다.

## 실행 절차

1. STYLIZED.md를 읽는다.
2. 구조가 먼저다. 맵이 이동 검사를 통과했는지 본다.
3. `worldstudio decorate --input <폴더> --look stylized` 또는 `cartoon`.
4. `worldstudio preview --input <새 폴더> --view look`으로 그림(최대 3장)을 만들어 직접 본다. 기준 7가지 중 가장 크게 어기는 것 하나를 적는다.
5. 원인에 맞는 값을 고친다: 색과 빛은 스타일 프로필의 `look`, 돌의 모양과 규칙은 `Dresser.cs`. 여러 개를 한 번에 바꾸지 않는다. 4번으로 돌아간다.
6. 화면의 주인공과 자주 보이는 소품은 `requests` 목록을 보고 모델로 바꾼다.
7. Unity로 내보내 실제 화면을 본다. 엔진 없이 그린 그림만 보고 완성이라고 하지 않는다.

## 관련 스크립트

- 코어: `Look.cs`(설정, 색), `Dresser.cs`(돌), `SoftMesh.cs`(둥근 형태), `LookPreview.cs`(엔진 없는 그림)
- Unity: `WorldStudioStylized.shader`. `LookPreview.cs`와 같은 규칙이므로 함께 고친다.

## 품질 기준

- `look.colors`, `look.dressing_clear` 통과
- `bash Tests/run.sh LookTests`, `python Tests/unity_offline.py` 통과
- 줄인 그림에서 벽, 문, 주인공이 구별된다.
- 미세한 무늬, 필름 입자, 사실적인 모델이 섞이지 않았다.

## 실패 사례와 해결 방법

- 탁하다: `colors`의 바닥과 벽 밝기를 더 벌리고 강조색 쓰는 곳을 줄인다.
- 밋밋하다: 무늬를 늘리지 말고 `exaggeration`을 올리거나 큰 형태를 더한다.
- 어수선하다: `prop_density`를 0.7까지 낮추고 `pattern`을 줄인다.
- 외곽선 때문에 먼 곳이 까맣다: `outline`을 줄인다.

## 사용 예제

"이 던전을 카툰 느낌으로" → `decorate --look cartoon` → 그림 확인 → 벽과 바닥이 비슷해 보임 → 프로필 `look.colors`에서 벽을 어둡게 → 다시 확인 → Unity 내보내기.
