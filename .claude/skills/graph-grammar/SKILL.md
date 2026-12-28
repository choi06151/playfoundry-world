---
name: graph-grammar
description: 미션 구조(필수 방, 잠금, 곁길, 비밀방)를 규칙으로 만들 때 사용. Graph grammar, mission graph.
---

# graph-grammar

## 목적

공간보다 먼저 플레이 순서를 만들고, 그 그래프를 공간으로 옮긴다.

## 적용 조건

- `dungeon`의 기본 방식 `mission_graph`
- 진행 순서가 중요한 레벨

## 필요한 입력

- `layout`의 방·잠금·곁길 수, 또는 `directed`

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio algo graph_grammar --seed 4`로 적용된 규칙(`derivation`)을 읽는다.
2. `.dot` 파일을 Graphviz 뷰어로 본다.
3. 구조를 직접 정하려면 `directed.rooms`와 `links`를 쓰고 `generation_mode`를 `ai_directed`로 둔다.
4. 생성 후 `grid.matches_mission`으로 공간이 미션과 같은지 확인한다.

## 관련 스크립트

- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/MissionGrammar.cs`
- `Packages/com.worldstudio.core/Runtime/Generators/Dungeon/DungeonAssembler.cs`

## 품질 기준

- `grid.matches_mission` = 0
- `spec.room_counts` = 0

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| 숫자가 모순된다 | 오류 문장이 필요한 곁방 수를 알려 준다. |
| 배치에 실패한다 | `directed`의 연결을 방당 4개 이하로 줄인다. |

## 사용 예제

```json
"generation_mode": "ai_directed",
"directed": {
  "rooms": [ { "id": "gate", "role": "start", "critical": true }, { "id": "hall", "role": "combat", "critical": true }, { "id": "crypt", "role": "key" }, { "id": "throne", "role": "boss", "critical": true } ],
  "links": [ { "from": "gate", "to": "hall" }, { "from": "hall", "to": "crypt" }, { "from": "hall", "to": "throne", "kind": "locked", "key_room": "crypt" } ]
}
```
