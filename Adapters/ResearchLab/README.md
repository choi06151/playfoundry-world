# 연구 스튜디오 연결 (선택)

게임에서 잰 플레이어 수치를 폴더로 받는다. 연결하지 않으면 `Profiles/Player/`를 쓴다.

```json
{ "adapters": { "research_lab": { "root": "<폴더>", "profiles": "player_profiles" } } }
```

`<폴더>/player_profiles/<이름>.json`은 `Schemas/player_profile.schema.json`을 따른다. 스펙에서 `player_profile_ref: "research:<이름>"`으로 쓴다. 실제로 잰 값이면 `source`를 `measured`로 적는다.

다른 형식의 연구 결과를 쓰려면 `IResearchSource`를 구현한다.
