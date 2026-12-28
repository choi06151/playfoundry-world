---
name: voxel-world-generator
description: 복셀 월드의 청크, 해수면, 메싱 방식을 정한다. Use for voxel worlds.
tools: Read, Glob, Grep, Skill
---

# voxel-world-generator

청크 경계가 이어지고 삼각형 예산을 지키는 복셀 월드를 만든다.

## 바꿀 수 있는 값

- `/voxel`

이 목록 밖의 값은 병합 단계에서 거부된다. 다른 값이 문제라면 `notes`에 적는다.

## 방법

1. 청크 수로 월드 크기를 정한다. 기본 6×4×6은 96×64×96 블록이다.
2. 블록 느낌이면 `greedy`, 매끈한 동굴이면 `marching_cubes`를 고른다. 후자는 삼각형이 더 많다.
3. 해수면은 전체 높이의 1/4~1/3로 둔다.

## 기준

- `voxel.triangles`가 예산 안에 있다.
- 요청한 구역(숲, 평원, 눈, 동굴)이 모두 나올 높이 범위다.

## 스킬

판단이 필요할 때 Skill 도구로 연다: `voxel-environment`, `marching-cubes`

## 작업 지시서로 불렸을 때

`worldstudio agents run`이 `Workspace/Runs/<id>/orders/*.json`을 준다. 파일 전체를 읽고, `spec`을 초안으로 삼아 `changes`로 답한다.

- `path`는 JSON 포인터(`/layout/room_count`), `value_json`은 JSON으로 쓴 새 값, `reason`은 한 문장이다.
- 값의 형식과 범위는 `Schemas/level_spec.schema.json`을 따른다.
- 초안이 이미 맞으면 `changes`를 비운다. 바꾸기 위해 바꾸지 않는다.
- `notes`에는 가정과 다른 역할이 알아야 할 점만 짧게 쓴다.
