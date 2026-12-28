# 오픈소스와 라이선스

확인일 2026-12-24. NuGet 항목은 실제로 복원된 패키지의 `.nuspec` 표기를, 소스 항목은 저장소의 LICENSE 전문을 확인했다. 유료 플러그인과 API는 쓰지 않았다.

## 저장소에 포함한 코드

| 이름 | 버전 | 라이선스 | 위치 |
|---|---|---|---|
| DeBroglie | 2.1.0 (DLL) | MIT | `ThirdParty/DeBroglie`, 코어 `Runtime/Plugins` |
| delaunator-sharp | 1.0.11 (소스) | MIT | `ThirdParty/DelaunatorSharp`, 코어 `Runtime/ThirdParty` |
| FastNoiseLite | 1.1.1 (소스, double판으로 고쳐 사용) | MIT | `ThirdParty/FastNoiseLite`, 코어 `Runtime/ThirdParty/FastNoiseLiteD.cs` |

출처 커밋과 해시는 각 폴더의 `SOURCE.md`에 있다. 배포할 때 세 LICENSE 파일을 함께 넣어야 한다.

## 빌드 때 내려받는 패키지

| 이름 | 버전 | 라이선스 |
|---|---|---|
| Newtonsoft.Json | 13.0.3 | MIT |
| ModelContextProtocol, ModelContextProtocol.Core | 2.5.0 | Apache-2.0 |
| JsonSchema.Net | 8.0.5 (고정) | MIT |
| JsonPointer.Net, Json.More.Net, Humanizer.Core | 6.0.1, 2.2.0, 3.0.1 | MIT |
| Microsoft.Extensions.*, System.* | 11.x | MIT |
| xunit, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk | 2.9.3, 3.1.4, 17.14.1 | 테스트 전용 (Apache-2.0, MIT) |

**JsonSchema.Net은 8.0.5에 고정한다.** 9.x 배포 파일에는 유지보수 요금 조건이 있다. 자동 업데이트로 올리지 않는다.

## 함께 배포하지 않는 도구

| 이름 | 조건 |
|---|---|
| Unity, URP, AI Navigation, 2D Tilemap Extras | Unity 약관과 Unity Companion License. 사용자의 설치본을 쓴다 |
| Unreal Engine | Epic EULA. 사용자의 설치본을 쓴다 |
| Blender | GPL. 별도 프로세스로 실행하며 결과물에는 GPL이 적용되지 않는다. `Adapters/Blender`의 스크립트는 `bpy`를 쓰므로 스크립트를 배포한다면 GPL 호환으로 다뤄야 한다 |

## 이 저장소의 라이선스

아직 정하지 않았다. 두 UPM 패키지에 `UNLICENSED`로 표시했다. 공개하기 전에 저장소 주인이 정해야 한다.

## 생성된 에셋

기본 도형, 재질, 타일, 모듈 조각은 모두 이 저장소의 코드가 만든다. 외부 에셋은 포함하지 않았다.

스캔 배경(`Adapters/Assets/scans.py`)은 실행할 때 Poly Haven과 ambientCG에서 CC0 재질과 모델을 내려받는다. 저장소에는 넣지 않는다. Poly Haven API는 출처를 알리도록 요청하므로 함께 만들어지는 `CREDITS.md`를 게임과 함께 둔다.
