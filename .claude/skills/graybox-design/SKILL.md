---
name: graybox-design
description: 아트 없이 구조와 플레이를 먼저 검증할 때 사용. Graybox, blockout.
---

# graybox-design

## 목적

장식 전에 이동, 전투, 진행을 확정한다.

## 적용 조건

- 새 레벨의 첫 단계
- 구조를 바꾼 뒤

## 필요한 입력

- `level_spec` JSON (스키마 `Schemas/level_spec.schema.json`, 예시 `Templates/Specs/`)

## 필요한 도구

- `worldstudio` CLI (빌드: `dotnet build src/WorldStudio.Cli`)

## 실행 절차

1. `worldstudio graybox --spec my.json`을 실행한다. 결과는 `<이름>_Graybox` 폴더다.
2. `accepted`가 false면 `problems`의 첫 항목부터 고친다.
3. `Preview/playtest.png`를 눈으로 본다.
4. 통과하면 같은 스펙으로 `generate`를 실행한다.

## 관련 스크립트

- `src/WorldStudio.Cli/StudioApi.cs` (`Graybox`)
- `Packages/com.worldstudio.core/Runtime/Generators/GrayboxBuilder.cs`

## 품질 기준

- hard failure 0, 플레이테스트 봇 전부 완주

## 실패 사례와 해결 방법

| 증상 | 해결 |
|---|---|
| graybox는 통과했는데 완성본이 실패 | 장식이 원인이다. `props.*`와 `path.*`를 비교한다. |
| 손으로 고친 뒤 재생성하면 사라진다 | 재생성은 새 폴더를 만든다. 고친 폴더에는 `evaluate`와 `decorate`만 쓴다. |

## 사용 예제

```bash
worldstudio graybox --spec Templates/Specs/dungeon.json --seed 7
```
