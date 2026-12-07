# After Seconds · Unity 프로젝트 안내

현재 작업과 검수 대상은 [HANDOFF.md](../HANDOFF.md)에서 확인한다. 이 문서는 설치·열기·에셋 배치 규칙만 다룬다.

## 프로젝트 열기

- Unity Hub에서 기존 프로젝트 `Unity/After_Seconds_Build_V0.01`을 등록한다. 이 폴더 안에 `Assets`, `Packages`, `ProjectSettings`가 있다.
- Unity **6000.4.0f1** · URP **17.4.0** · Input System **1.19.0** · Cinemachine **2.10.7** · Pipeline **0.9.1-exp.1**. 버전과 의존성은 [ProjectVersion.txt](After_Seconds_Build_V0.01/ProjectSettings/ProjectVersion.txt) 및 [manifest.json](After_Seconds_Build_V0.01/Packages/manifest.json)을 기준으로 확인한다.
- 실제 작업 루트 `Assets/Afrer_Seconds/`의 철자와 기존 경로를 유지한다. 활성 씬은 [EditorBuildSettings.asset](After_Seconds_Build_V0.01/ProjectSettings/EditorBuildSettings.asset)에 등록된 것을 확인한다. CLI 설치·읽기 전용 조회는 [집에서 Unity CLI로 이어하기](../README.md#집에서-unity-cli로-이어하기)를 참고한다.

### Hub에서 빈 프로젝트처럼 보일 때

옛 `Unity_Project_After_Seconds` 경로에는 소스가 없을 수 있다. 저장소 아래 정식 폴더를 다시 등록한다. 빈 경로에서 새 프로젝트를 생성하거나 기존 프로젝트에 덮어쓰지 않는다.

## 폴더별 사용 기준

| 폴더 | 보관 대상 |
| --- | --- |
| `01.Scenes` | 실제 씬, 현재 빌드 목록과 구 제작 씬을 구분 |
| `02.Scripts` | Define / Simulator / System / Ui / Manager / Presenter 책임별 코드 |
| `03.Art` | 2D 이미지 전용. UI·컷씬은 필요할 때 종류별 하위 폴더로 분리 |
| `04.Prefabs` | 스크립트와 설정을 조립·검증한 기능 에셋 |
| `05.Model` | 리깅 기준 모델·외형·준비 단계 프리팹. Player/Enemy/Props/Environment 분류. Props·Environment는 B5~B1/1F/Common, 그 아래는 Materials·Textures만 필요한 경우 분리 |
| `06.Data/AssetSources` | 에셋 출처·라이선스·반입/검수 기록. 공용 소품은 Common을 참조하고 복제하지 않음 |
| `07.Animator` | Player/Enemy 등 대상별 Clips·Controllers·Masks. 기준 리그는 Model에 유지 |

`Assets`와 `.meta`, `Packages`, `ProjectSettings`는 함께 보존한다. PC별 `Library`, `Temp`, `Logs`, `Obj`, `UserSettings`는 버전 관리하지 않는다. 기존 모델을 옮길 때는 Unity AssetDatabase에서 GUID와 참조를 보존한다. VARCO 브릿지는 새 웹 반입이 필요할 때만 선택 설치하고 PC별 `file:` 경로는 커밋하지 않는다.

계층 학습은 [설계와 학습 순서](../Docs/Unity_계층_설계와_학습_순서.md)를 참고한다. 과거 모듈 제작·구 씬 기록은 [개발 일지](../Docs/개발_일지/README.md)와 해당 검수 묶음에서 확인한다.
