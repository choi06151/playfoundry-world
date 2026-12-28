# Unreal 어댑터

`import_map.py`는 `map_data.json`을 새 레벨로 만든다. Unreal 5.8.4에서 화면 없이 실행해 확인했다.

## 준비

`.uproject`에서 `PythonScriptPlugin`을 켜고 `worldstudio.local.json`에 경로를 적는다.

```json
{ "unreal": { "project": "D:/Work/MyUnreal/MyUnreal.uproject" } }
```

```bash
worldstudio export --engine unreal --input Output/My_Dungeon
```

레벨은 `/Game/WorldStudio/<이름>`에 저장된다. 같은 이름이 있으면 번호를 붙인다.

## 만드는 것

- 그레이박스 상자 (엔진 기본 큐브), PlayerStart, 점 조명, 방향광, 하늘광
- 적, 보상, 소품 자리표시 상자. 태그에 종류와 ID가 들어 있어 PCG나 블루프린트에서 찾을 수 있다.
- 저장한 액터 수를 다시 세어 맵과 비교한 결과

## 만들지 않는 것

지형, 복셀, 큐브 월드, 타일맵, NavMesh, 재질, 문 동작. 상자가 없는 맵은 오류로 끝난다.
