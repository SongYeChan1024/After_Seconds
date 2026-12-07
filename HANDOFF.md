# After Seconds · 작업 이어하기

공통 작업 방식은 [AGENTS.md](AGENTS.md)를 따른다. 이 문서만 작업 시작점으로 유지하고, 날짜별 마감과 층별 옛 기획은 필요한 경우에만 확인한다.

## 2026-12-07 수용동 미술 이어하기

집에서 `main`을 받은 뒤 [수용동 미술 인계](SourceAssets/ColonyLevel/HabitatDetail/Resume/README.md)에서 H02 배식검사대 세 대와 반려된 VARCO 대체안부터 확인한다. 방 12곳과 통로 14개의 현장 기준 자료, 수정·재검 15건과 보존 3건, 새 화물의 임시 배치 실측을 함께 두었다. 새 벽·소품·화물의 최종 씬 저장과 근접 사진 승인이 남았다.

## 현재 캠페인 시작

Unity 6000.4.0f1에서 타이틀의 시작 입력을 받으면 `Intro → Loading → SubjectHabitat` 순서로 H06에 들어간다. Play 모드에서 시작·건너뛰기 입력, 두 번의 단일 씬 로드, 도착 후 플레이어·카메라·입력, H06 착지를 확인했다. 빌드 목록에는 타이틀·로딩과 돔 구역 여섯 곳이 있다. [빌드 설정](Unity/After_Seconds_Build_V0.01/ProjectSettings/EditorBuildSettings.asset) · [메인 기획서](Docs/AfterSeconds_메인기획서.md)

## 돔 레벨 플레이 (2026-12-07)

Unity 메뉴 **After Seconds → Colony → Open subject habitat → Play**. H06 단독 격리실의 포드 앞에서 시작해 실험홀 X01을 지나 직원 전실 R01에서 갈라진다. 수용·실험, 직원 생활, 지원연구·기록, 보안, 물류·설비, 폐공장·바깥이 각각 독립 씬이다. [실제 씬과 사진](Docs/도면/보안동_중심_개념안/Unity_레벨_캡처/README.md) · [도면과 돔별 실제 윤곽](Docs/도면/보안동_중심_개념안/README.md)

구역 경계 9곳을 양방향 18회 통과해 단일 씬 로딩을 확인했다. 금속 컵과 선택 칸, 체력, 이동 조작이 구역 교체 뒤 유지됐다. 연구·보안·물류에서는 경비 세 명을 대상으로 통로와 적재물 뒤의 노출 차이를 확인했다. 지상 공장 문에서 마당에 도달하면 HUD가 반응한다.

## 구역별 업무와 실내 배치

여섯 구역에 전용 소품 두 종류씩을 제작해 실제 작업 자리 21곳에 놓았다. R05와 R09에서는 포드 사진을 비춘 필름을 판독하고, R06·R08 책상에서는 관찰표를 펼쳐 열람·대조한다. 수용동에는 체중계와 국자 받침, 직원동에는 보온통과 청소 수레가 있다. 보안동의 출근 카드·무전 헤드셋, 물류동의 결속 끈·부속 쟁반, 위장 공장의 도시락·하역판은 일하던 사람과 장소를 잇는다. [21개 배치 사진과 읽히는 면](Docs/도면/보안동_중심_개념안/Unity_레벨_캡처/InteriorReview/검수.md)

개인 소지품 세 종류는 짐가방 6개, 세면 바구니 5개, 계측기 휴대함 7개다. 업무 소품 12종은 원본 192,000삼각형을 보존하고 게임용 고유 FBX 합계를 53,400삼각형으로 줄였다. 두 각도의 재질·무채색 렌더와 게임 파일의 해시를 검증했다. [원본과 제작 기록](SourceAssets/ColonyLevel/SectorVarco/) · [승인된 게임용 모델 목록](SourceAssets/ColonyLevel/SectorVarco/accepted.json)

기본 실내 구획 104곳에 작업용 구획 27곳을 더했다. 개구와 접근 공간을 측정하고 44개 돔의 동일 카메라 전후를 보관했다. 여섯 씬에서 배치 횟수를 포함한 렌더 메시 삼각형 합계는 14,789,795개에서 10,778,436개로 27.12% 줄었다. 지하 44개 방은 8,745,286개에서 6,964,381개로 20.36% 줄었고, 44곳 모두 개별 집계도 감소했다. [44개 돔 갤러리](Docs/도면/보안동_중심_개념안/Unity_레벨_캡처/index.html) · [구역별 실측 도면과 비교 사진](Docs/도면/보안동_중심_개념안/Unity_레벨_캡처/InteriorReview/README.md)

## 권한 카드를 들고 마당까지

H06 선반의 서비스 카드(L1)를 바라보고 **F**를 누른다. R06–R08 연구 경비를 제압하면 기술 카드(L2)를 떨어뜨린다. 카드에 다가가 **F**로 집으면 R01–C01과 C01–W08, 물류 경비가 있는 P02–P04를 지날 수 있다. 물류 경비가 떨어뜨린 보안 카드(L3)를 주우면 C02–F가 열린다. 공장의 바깥 문을 지나 마당에 도달한다. [실제 플레이에서 본 문 거절·카드 습득](Docs/도면/보안동_중심_개념안/Unity_레벨_캡처/InteriorReview/Daily/keycard-route.jpg)

구간별 Play 검수에서 같은 플레이어가 마당에 도달했고, 낮은 카드를 다시 주워도 보유한 L3를 유지했다. 타이틀에서 새 캠페인을 시작하면 L0과 H06 선반의 실물이 복구됐다. H06에서 출발해 양쪽 문을 지나 도달 가능한 장소는 L0부터 차례로 1·20·39·45곳이다. 45곳에는 폐공장을 포함한다.

문·경비·카드 배치를 바꾼 뒤 프로젝트 루트에서 Python 3.9 이상으로 `python SourceAssets/ColonyLevel/Checks/check_clearance.py`를 실행한다. Windows의 python이 Store 실행 별칭인 PC에서는 Blender 설치 폴더의 `5.1/python/bin/python.exe`로 같은 파일을 실행할 수 있다. [저장 씬 권한 검사](SourceAssets/ColonyLevel/Checks/check_clearance.py)

## 자산 보존과 다음 검수

미사용 씬 11개와 Unity 의존 파일을 비공개 Drive에 보관했다. 복원과 원본 대조 후 이 씬 11개와 각각의 .meta를 프로젝트에서 정리했다. 복구할 때는 안내에 따라 12개 조각을 합치고 SHA-256을 대조한 뒤 별도 프로젝트로 연다. [백업 폴더](https://drive.google.com/drive/folders/1mCwALF87XfljQ3O-hkk3zIAgpik86Ex9) · [복구 안내](https://drive.google.com/file/d/1q8op-h9grhOV6DMSSCB_S-QkVwBUnYfo/view?usp=drivesdk)

층별 캠페인의 B5~B1, 1F, GameRoot, Player 씬 8개와 이전 가시성 계산 결과 10개도 프로젝트에서 삭제했다. 아래 ZIP은 기준 커밋 `04df6f07945b11cdf326e1664d6222a6531b3fdf`과 함께 복원할 수 있다. [층별 캠페인 복구 ZIP](https://drive.google.com/file/d/1q1ncb9FmeKGnV8V4EZK3BCvtrVQkCqw_/view?usp=drivesdk)

다음 플레이 검수 대상은 실험 중 예약된 3초 위치교환과 구역 경계를 함께 넘을 때의 상태 인계다. 기존 층별 튜토리얼은 새 공간의 H06 → H01 → X01 동선에 맞춘 연출 이식이 남아 있다. 구버전 GameRoot에 있던 체력 소진·붙잡힘 후 재시도와 경고 HUD도 돔 캠페인에 이식되지 않았다.

## 참고 자료

[Unity 열기·에셋 분류](Unity/README.md) · [개발 일지](Docs/개발_일지/README.md) · [과거 작업 마감](https://github.com/SongYeChan1024/After_Seconds/blob/04df6f07945b11cdf326e1664d6222a6531b3fdf/Docs/WorkClose_2026-11-17.md). 확인한 결과와 다음 작업만 이 파일에 갱신하고 상세 기록은 증거 링크로 남긴다.
