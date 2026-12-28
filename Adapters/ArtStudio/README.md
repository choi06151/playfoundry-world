# 아트 스튜디오 연결 (선택)

연결하지 않아도 모든 기능이 동작한다. 그때 소품은 기본 도형으로 나온다.

## 켜기

`worldstudio.local.json`:

```json
{ "adapters": { "art_studio": { "root": "<아트 스튜디오 폴더>" } } }
```

`worldstudio doctor`가 연결 상태를 보여 준다.

## 하는 일

- 상대 폴더의 `STUDIO_MANIFEST.json`과 `Output/Assets3D|Assets2D/*/Metadata/asset_record.json`을 **읽기만** 한다.
- 완성된 에셋을 `asset_catalog` 항목으로 바꾼다. 이름에서 `ws_`를 뗀 값이 소품 종류와 같으면 그 소품을 대신한다.
- `worldstudio requests --input <폴더> --submit`은 부족한 에셋을 상대의 `asset_spec` 형식으로 바꿔 우리 `Workspace/` 아래에 쓴다. 상대 스튜디오를 실행하지는 않는다. 파일을 넘기는 것은 사용자가 정한다.

구현은 `src/WorldStudio.Cli/Adapters.cs`의 `ArtStudioSource`다. 상대 코드를 불러오지 않으므로 둘은 따로 갱신할 수 있다.
