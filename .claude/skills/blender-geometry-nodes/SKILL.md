---
name: blender-geometry-nodes
description: Geometry Nodes 네트워크를 스크립트로 만들거나 고칠 때 사용. Geometry nodes, procedural scatter.
---

# blender-geometry-nodes

## 목적

손으로 다시 조정할 수 있는 절차적 수정자를 만든다.

## 적용 조건

- 맵 생성기 밖에서 식생이나 장식을 만들 때

## 필요한 입력

- 지면 메시, 흩뿌릴 물체
- 최소 간격, 밀도, 최대 경사, seed

## 필요한 도구

- Blender 4.2 이상 (5.2로 시험). 경로는 자동으로 찾거나 `tools.blender`로 지정

## 실행 절차

1. `scatter_nodes.py`로 예제 `.blend`를 만든다.
2. Blender에서 열어 수정자 입력값(Min Distance, Density, Seed)을 바꿔 본다.
3. 새 노드 그룹은 `interface.new_socket`으로 입력을 공개한다.
4. 인스턴스 수와 실제 최소 간격을 스크립트에서 재서 출력한다.

## 관련 스크립트

- `Adapters/Blender/scatter_nodes.py`

## 품질 기준

- 측정한 최소 간격이 설정값 이상
- 같은 seed에서 인스턴스 수가 같다.
- 레벨 구조는 코어가 정한다. Geometry Nodes는 장식에만 쓴다.

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 노드 이름 오류 | Blender 버전마다 소켓 이름이 다르다. 이름 대신 `type`과 `enabled`로 찾는다. |
| GLB에 인스턴스가 없다 | 내보내기 전에 수정자를 적용한다 (`export_apply`). |

## 사용 예제

```bash
blender --background --factory-startup --python-exit-code 1 --python Adapters/Blender/scatter_nodes.py -- C:/work/scatter.blend 1.5 0.8 3
```
