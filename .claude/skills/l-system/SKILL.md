---
name: l-system
description: 나무와 가지 구조를 문법으로 만들 때 사용. L-system, trees, branching.
---

# l-system

## 목적

짧은 규칙에서 나무 메시를 만든다.

## 적용 조건

- 스타일에 맞는 나무가 없을 때
- 죽은 나무, 뿌리 같은 분기 형태

## 필요한 입력

- 종류: oak, pine, dead, 또는 직접 만든 규칙

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo lsystem --variant pine --seed 5 --out Workspace/Lab/pine`을 실행한다.
2. `.png`로 실루엣을 보고 `.obj`를 엔진이나 Blender로 가져온다.
3. 새 종은 `LSystem`의 `Axiom`, `Rules`, `Angle`, `LengthDecay`로 정의한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Vegetation/LSystem.cs`

## 품질 기준

- 같은 seed는 같은 메시
- 삼각형 수를 확인하고 LOD를 따로 만든다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 기호가 폭증한다 | `Iterations`를 줄인다. 20만 기호에서 오류로 멈춘다. |
| 잎이 단순하다 | 팔면체 자리표시다. 잎 위치 `Leaves`에 카드 메시를 놓는다. |

## 사용 예제

맵 생성기의 식생은 종류 이름만 배치한다. 이 메시는 에셋으로 등록해야 쓰인다.

```bash
worldstudio algo lsystem --variant oak --seed 1
```
