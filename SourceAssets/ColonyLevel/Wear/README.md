# 돔과 통로의 표면 제작

`build_surfaces.py`는 원본 레벨의 방 윤곽·문·작업 위치와 프로젝트 안에 있는 사진 텍스처를 입력으로 쓴다. 프로젝트 루트에서 Python, NumPy, Pillow로 실행하면 `Assets/Afrer_Seconds/05.Model/Environment/Colony/Surfaces/Wear`에 같은 텍스처를 다시 만든다.

```powershell
python SourceAssets/ColonyLevel/Wear/build_surfaces.py
```

## 원본과 가공

기존 `Surfaces/SlabColor.jpg`, `SlabNormal.jpg`, `FormworkColor.jpg`, `FormworkNormal.jpg`, `RoofColor.jpg`, `RoofNormal.jpg`의 사진 명암과 미세 법선을 활용했다. 원본은 Poly Haven의 CC0 자료다. [Concrete Floor Worn 001](https://polyhaven.com/a/concrete_floor_worn_001), [Concrete Wall 006](https://polyhaven.com/a/concrete_wall_006), [Corrugated Iron 02](https://polyhaven.com/a/corrugated_iron_02), [이용 조건](https://polyhaven.com/license)

줄눈, 리벳, 고무 돌기, 판재 이음매, 요철 강판, 흡음판 타공, 누수 얼룩, 바퀴와 보행 흔적의 형상·색상·광택은 이 레시피에서 합성했다. 사진의 원천 크기는 2K다. 새 표면 타일은 각 512×512, 동선 지도는 각 256×256이며 작은 크기로 반복 사용할 수 있게 밉맵을 포함한다.

| 맵 | URP Lit 채널과 좌표 |
| --- | --- |
| `Maps/<계열>_Base.jpg` | sRGB 기본색. 방과 통로의 표면에 미터 단위로 반복 |
| `Maps/<계열>_Normal.png` | 접선 공간 법선. 줄눈·돌기·타공을 빛의 입사 방향에 맞춰 표현 |
| `Maps/<계열>_Mask.png` | 선형 채널. R 금속도, G 주변광 차폐, A 매끈함 |
| `Patterns/<방 ID>_Use.png` | 선형 디테일 색. 바닥 윤곽에 딱 맞춰 한 번 투영하며 문 앞 마모와 작업대 주변 흔적을 담음 |
| `Patterns/<용도>_Lane.png` | 선형 디테일 색. 통로의 가로 폭과 종단 거리를 기준으로 배치하며 같은 노선의 장면 경계를 통과해 이어짐 |

`ColonyWearSurfaces.Apply`는 이미 저장된 씬의 돔과 통로에도 적용할 수 있다. 처음 실행할 때 `Wear/Materials`에 URP Lit 에셋을 생성한다. 같은 경로를 다시 적용할 때는 기존 재질의 GUID를 유지한다. 셸의 첫 세 슬롯은 바닥·벽·천장에 대응하며 다른 슬롯은 장식 구조에 계속 쓰인다. 보안동에서 폐공장으로 이어지는 마지막 통로에도 전용 표면을 입힌다. 공장 지상 홀은 별도 건축 에셋이다.

