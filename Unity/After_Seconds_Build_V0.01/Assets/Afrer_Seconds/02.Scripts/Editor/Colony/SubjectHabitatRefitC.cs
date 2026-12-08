#region 의사코드 Ver 1.0
// 1. 받은 지역 루트가 Subject Habitat인지 확인하고, 작은 물건 배치 함수(HabitatHandProps.Place)가 있는지 먼저 확인한다.
// 2. 담당 방(H06·H08·X01·R01)과 통로 5개마다 "Refit C" 묶음을 지우고 새로 만든다. (다시 실행해도 결과는 하나)
// 3. 도면 C의 벽 선분을 세운다.
//    3-1. 전고 실벽은 0.6m 이하 조각으로 나누고, 조각마다 천장(Vault and slab)까지 위로 쏴 높이를 정한다.
//    3-2. 관찰창은 허리 벽 + 유리 + 윗벽, 인계구는 아래 벽 + 윗벽(식판이 지나는 높이는 비움), 직원문·게이트는 윗벽만 둔다.
//    3-3. 허리벽은 1.1m 높이로 둔다.
// 4. 도면에 철거로 적힌 현황 물건만 끄고, 이동으로 적힌 빈 병상만 새 자리로 옮긴다.
// 5. 가구를 실제 모델로 세운다. 개수가 여러 개면 가구 폭 방향으로 나란히 놓는다.
// 6. 가구(또는 현황 가구) 윗면을 아래로 쏴 찾고, 그 위에 작은 물건을 겹치지 않게 하나씩 올린다.
//    열린 수납칸과 층별 선반 안에 소품을 놓는다.
// 7. H06 식판 경로·교환 자리·카드·권총 자리와 문턱 1.5m에 새 물건이 걸리면 예외로 알린다.
// 8. 결과(벽·가구·작은 물건 개수, 놓지 못한 물건)를 로그로 남긴다. 씬 저장은 총괄이 한다.
#endregion

using System;
using System.Collections.Generic;
using System.Linq;

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// 수용동 재배치안 C(간이 실험실·회복·실험홀·직원 전실 + 통로 5) 시공. 도면: Docs/도면/.../수용동_재배치안/C_실험_회복_직원.svg
public static class SubjectHabitatRefitC
{
    const string GroupName = "Refit C";
    const float Thick = .20f;          // 실벽 두께
    const float PieceLen = .60f;       // 실벽 조각 최대 길이 (돔 천장 곡면을 따라가도록)
    const float CeilingEmbed = .15f;   // 천장 안으로 묻는 깊이 (틈 방지)
    const float LowWall = 1.10f;
    const float WindowSill = .90f, WindowHead = 2.30f;
    const float HatchSill = .75f, HatchHead = 1.35f; // 식판은 바닥 위 약 1.0~1.1m로 지나간다
    const float DoorHead = 2.25f, GateHead = 2.60f;

    enum Kind { Full, Window, Hatch, Door, Gate, Low }
    public enum Mode { Model, Inside, Onex, Move, Drain, Ivpole }

    readonly struct Seg
    {
        public readonly string room; public readonly Kind kind; public readonly Vector2 a, b;
        public Seg(string room, Kind kind, float ax, float az, float bx, float bz) { this.room = room; this.kind = kind; a = new Vector2(ax, az); b = new Vector2(bx, bz); }
    }

    readonly struct Piece
    {
        public readonly string area, label, path, smalls; public readonly Mode mode;
        public readonly float x, z, y, w, d, h, yaw; public readonly int count;
        public Piece(string area, string label, Mode mode, string path, float x, float z, float y, float w, float d, float h, float yaw, int count, string smalls)
        { this.area = area; this.label = label; this.mode = mode; this.path = path; this.x = x; this.z = z; this.y = y; this.w = w; this.d = d; this.h = h; this.yaw = yaw; this.count = count; this.smalls = smalls; }
    }

    // 도면 데이터 (생성: scratchpad gen_cs.py ← 도면 생성기와 같은 좌표)
    static readonly Seg[] Segs =
    {
        new Seg("H06", Kind.Full, -156.600f, -199.100f, -152.000f, -199.100f),
        new Seg("H06", Kind.Full, -147.000f, -199.100f, -145.000f, -199.100f),
        new Seg("H06", Kind.Full, -144.200f, -199.100f, -138.615f, -199.100f),
        new Seg("H06", Kind.Full, -152.600f, -195.700f, -146.000f, -195.700f),
        new Seg("H06", Kind.Full, -152.600f, -195.700f, -152.600f, -194.697f),
        new Seg("H06", Kind.Window, -152.000f, -199.100f, -147.000f, -199.100f),
        new Seg("H06", Kind.Hatch, -145.000f, -199.100f, -144.200f, -199.100f),
        new Seg("H08", Kind.Full, -157.686f, -164.664f, -152.605f, -162.835f),
        new Seg("H08", Kind.Full, -152.605f, -162.835f, -151.600f, -165.626f),
        new Seg("H08", Kind.Full, -166.600f, -153.000f, -158.400f, -153.000f),
        new Seg("H08", Kind.Full, -158.400f, -153.000f, -158.400f, -149.107f),
        new Seg("H08", Kind.Full, -158.400f, -153.000f, -158.400f, -157.400f),
        new Seg("H08", Kind.Full, -162.400f, -164.000f, -162.400f, -159.800f),
        new Seg("X01", Kind.Full, -100.400f, -101.200f, -92.000f, -101.200f),
        new Seg("X01", Kind.Full, -80.000f, -101.200f, -72.000f, -101.200f),
        new Seg("X01", Kind.Full, -70.800f, -101.200f, -67.600f, -101.200f),
        new Seg("X01", Kind.Full, -100.400f, -101.200f, -100.400f, -99.800f),
        new Seg("X01", Kind.Full, -67.600f, -101.200f, -67.600f, -100.746f),
        new Seg("X01", Kind.Full, -129.600f, -110.200f, -129.600f, -102.600f),
        new Seg("X01", Kind.Full, -129.600f, -102.600f, -132.574f, -102.600f),
        new Seg("X01", Kind.Full, -46.623f, -107.011f, -48.824f, -101.429f),
        new Seg("X01", Kind.Full, -48.824f, -101.429f, -45.235f, -100.014f),
        new Seg("X01", Kind.Full, -121.000f, -113.600f, -121.000f, -107.600f),
        new Seg("X01", Kind.Full, -97.600f, -112.000f, -97.600f, -106.000f),
        new Seg("X01", Kind.Full, -60.000f, -109.600f, -60.000f, -103.200f),
        new Seg("X01", Kind.Window, -92.000f, -101.200f, -80.000f, -101.200f),
        new Seg("X01", Kind.Door, -72.000f, -101.200f, -70.800f, -101.200f),
        new Seg("X01", Kind.Low, -108.000f, -112.200f, -100.500f, -112.200f),
        new Seg("X01", Kind.Low, -88.000f, -112.200f, -72.000f, -112.200f),
        new Seg("R01", Kind.Full, -13.265f, -83.500f, -3.500f, -83.500f),
        new Seg("R01", Kind.Full, -1.000f, -83.500f, -1.000f, -83.200f),
        new Seg("R01", Kind.Full, -1.000f, -83.200f, 13.265f, -83.200f),
        new Seg("R01", Kind.Full, -11.134f, -83.535f, -9.192f, -87.146f),
        new Seg("R01", Kind.Full, -7.000f, -72.900f, 3.200f, -72.900f),
        new Seg("R01", Kind.Full, 3.200f, -72.900f, 3.200f, -70.290f),
        new Seg("R01", Kind.Full, 9.800f, -83.200f, 9.800f, -74.600f),
        new Seg("R01", Kind.Gate, -3.500f, -83.500f, -1.000f, -83.500f),
    };

    // 방(또는 통로), 이름, 방식, 모델, 월드 X/Z, 통로 바닥 Y(방은 NaN), 폭, 깊이, 높이, 도면 각도(반시계 +), 개수, 위·옆 작은 물건
    static readonly Piece[] Pieces =
    {
        new Piece("H06", "관찰 기록대", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/CP_ObservationConsole.fbx", -150.000f, -198.500f, float.NaN, 3.000f, 0.700f, 1.100f, 0.000f, 1, "모니터:2|기록판:1|무전기:1"),
        new Piece("H06", "관찰 의자", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/SC_TaskChair.fbx", -151.000f, -197.750f, float.NaN, 0.500f, 0.500f, 0.950f, 0.000f, 2, ""),
        new Piece("H06", "관찰 의자", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/SC_TaskChair.fbx", -149.000f, -197.750f, float.NaN, 0.500f, 0.500f, 0.950f, 0.000f, 1, ""),
        new Piece("H06", "배식 카트", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_MealTransportCart.fbx", -141.900f, -198.100f, float.NaN, 1.000f, 0.600f, 1.100f, 0.000f, 1, "식판:4|보온 용기:2|수저통:1"),
        new Piece("H06", "서류 선반", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BF_RecordRack.fbx", -140.900f, -197.600f, float.NaN, 0.450f, 1.600f, 1.800f, 0.000f, 1, "기록철:6|검체 라벨 상자:2"),
        new Piece("H06", "장비 사물함", Mode.Inside, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_PersonalLocker.fbx", -154.600f, -197.600f, float.NaN, 0.600f, 1.200f, 1.900f, 0.000f, 1, "방호복:2|진압봉:1"),
        new Piece("H06", "소화기함", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/CFD_EmergencyCabinet.fbx", -153.300f, -196.300f, float.NaN, 0.300f, 0.300f, 0.700f, 0.000f, 1, ""),
        new Piece("H06", "실험 의자", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BF_DiagnosticChair.fbx", -147.600f, -207.400f, float.NaN, 1.000f, 1.200f, 1.200f, 0.000f, 1, "손목 고정대:2"),
        new Piece("H06", "계측 암", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BX_SensorFittingStand.fbx", -146.300f, -207.600f, float.NaN, 0.500f, 0.500f, 1.600f, 0.000f, 1, "센서 헤드:1"),
        new Piece("H06", "모니터 카트", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B1/DP_VitalCart.fbx", -149.300f, -208.200f, float.NaN, 0.800f, 0.600f, 1.300f, 0.000f, 1, "심전도 모니터:1|전극 케이블:2"),
        new Piece("H06", "식판 회수 용기", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/P13_LogisticsTote.fbx", -142.800f, -199.900f, float.NaN, 0.800f, 0.500f, 0.400f, 0.000f, 2, ""),
        new Piece("H06", "장비 캐비닛", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/CP_ReagentShelf.fbx", -153.800f, -208.300f, float.NaN, 1.600f, 0.700f, 1.800f, 0.000f, 1, "시약병:6|장갑 상자:2"),
        new Piece("H06", "세면대", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_SanitaryBasin.fbx", -156.000f, -205.600f, float.NaN, 0.500f, 0.800f, 1.000f, 0.000f, 1, "소독제:1"),
        new Piece("H06", "바닥 배수구", Mode.Drain, "", -147.600f, -205.300f, float.NaN, 0.300f, 0.300f, 0.010f, 0.000f, 1, ""),
        new Piece("H06", "검사대 소품", Mode.Onex, "Activity islands/Observer note station 01", -143.900f, -206.100f, float.NaN, 1.500f, 2.550f, 0.000f, 0.000f, 1, "측정 도구:3|기록판:2|시료병:4"),
        new Piece("H08", "회복 병상", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_MedicalBed.fbx", -170.000f, -159.600f, float.NaN, 2.100f, 1.000f, 0.900f, 0.000f, 1, "베개:1|담요:1"),
        new Piece("H08", "수액 거치대", Mode.Ivpole, "", -170.300f, -158.600f, float.NaN, 0.400f, 0.400f, 1.900f, 0.000f, 1, "수액 팩:2"),
        new Piece("H08", "침상 협탁", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/S1_PersonalBox.fbx", -165.900f, -155.600f, float.NaN, 0.500f, 0.500f, 0.600f, 0.000f, 1, "물컵:2|약 트레이:1"),
        new Piece("H08", "린넨 카트", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_LinenReturnCart.fbx", -171.000f, -157.500f, float.NaN, 1.000f, 0.600f, 1.000f, 0.000f, 1, "시트:6"),
        new Piece("H08", "이동식 스크린", Mode.Model, "Assets/Afrer_Seconds/05.Model/Environment/B5/S1_PrivacyScreen.fbx", -162.500f, -156.600f, float.NaN, 1.800f, 0.350f, 1.800f, 90.000f, 1, ""),
        new Piece("H08", "처치 카트", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/P09_LaboratoryTrolley.fbx", -155.600f, -158.200f, float.NaN, 0.900f, 0.600f, 0.950f, 0.000f, 1, "거즈 상자:2|주사기 트레이:1|소독병:2"),
        new Piece("H08", "강철 약품 캐비닛", Mode.Inside, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_MedicationCabinet.fbx", -149.200f, -156.600f, float.NaN, 1.000f, 0.500f, 1.900f, 90.000f, 1, "약병:12"),
        new Piece("H08", "간호 기록대", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_TransferNurseDesk.fbx", -150.600f, -162.200f, float.NaN, 1.600f, 0.700f, 1.100f, 0.000f, 1, "단말기:1|차트:3|전화:1"),
        new Piece("H08", "간호 의자", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/SC_TaskChair.fbx", -150.600f, -161.400f, float.NaN, 0.500f, 0.500f, 0.950f, 0.000f, 1, ""),
        new Piece("H08", "의료 폐기물 통", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/P07_SealedWasteBin.fbx", -149.000f, -160.400f, float.NaN, 0.500f, 0.500f, 0.800f, 0.000f, 2, ""),
        new Piece("H08", "빈 병상", Mode.Move, "Furnishings/02 Vacant bed", -152.600f, -159.600f, float.NaN, 2.200f, 1.100f, 0.000f, 0.000f, 1, ""),
        new Piece("H08", "컵 선반 소품", Mode.Onex, "Furnishings/04 Cup shelf", -163.120f, -162.140f, float.NaN, 0.540f, 0.500f, 0.000f, 0.000f, 1, "컵:6"),
        new Piece("H08", "침상 곁 처치대 소품", Mode.Onex, "Activity islands/Recovery bedside care 01", -160.570f, -161.950f, float.NaN, 2.100f, 2.300f, 0.000f, 0.000f, 1, "체온계:1|혈압계:1|붕대:3"),
        new Piece("X01", "대기 의자 열", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_WaitingBench.fbx", -124.500f, -99.800f, float.NaN, 3.000f, 0.500f, 0.900f, 0.000f, 5, ""),
        new Piece("X01", "환자복 선반", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_LinenRack.fbx", -126.500f, -95.000f, float.NaN, 1.600f, 0.500f, 1.800f, 0.000f, 1, "환자복:6|수건:4"),
        new Piece("X01", "정수기", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_ColdStorage.fbx", -129.000f, -99.600f, float.NaN, 0.500f, 0.500f, 1.300f, 0.000f, 1, "종이컵 꽂이:1"),
        new Piece("X01", "장비 케이스 랙", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BX_EquipmentCaseRack.fbx", -123.500f, -116.000f, float.NaN, 1.400f, 1.000f, 1.700f, 0.000f, 1, "장비 케이스:6"),
        new Piece("X01", "결과 기록대", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BF_ResearchDesk.fbx", -95.800f, -121.000f, float.NaN, 2.000f, 0.800f, 0.900f, 0.000f, 1, "단말기:2|차트:4"),
        new Piece("X01", "기록대 의자", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/SC_TaskChair.fbx", -95.800f, -120.100f, float.NaN, 1.400f, 0.500f, 0.950f, 0.000f, 2, ""),
        new Piece("X01", "흡음 칸막이", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BX_AcousticPartition.fbx", -74.000f, -115.500f, float.NaN, 2.000f, 0.500f, 1.800f, 0.000f, 1, ""),
        new Piece("X01", "차폐 전원팩", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BX_ShieldPowerPack.fbx", -56.500f, -114.200f, float.NaN, 1.400f, 1.000f, 1.300f, 0.000f, 1, ""),
        new Piece("X01", "응급 카트", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BX_EmergencyCart.fbx", -52.000f, -116.500f, float.NaN, 1.000f, 0.600f, 1.100f, 0.000f, 1, "산소통:1|제세동기:1|약품 트레이:1"),
        new Piece("X01", "시료 냉장고", Mode.Inside, "Assets/Afrer_Seconds/05.Model/Props/Common/LP_SampleColdCabinet.fbx", -50.500f, -122.000f, float.NaN, 0.800f, 0.800f, 1.800f, 0.000f, 1, "시료 랙:3"),
        new Piece("X01", "관찰 데크 소품", Mode.Onex, "Furnishings/04 Staff observation deck", -86.860f, -98.500f, float.NaN, 5.600f, 4.900f, 0.000f, 0.000f, 1, "모니터:3|녹화 장치:1|기록판:2"),
        new Piece("X01", "직원 사물함", Mode.Inside, "Assets/Afrer_Seconds/05.Model/Props/B5/SC_GearLockers.fbx", -73.000f, -92.000f, float.NaN, 0.600f, 2.000f, 2.000f, 0.000f, 1, "방호복:4"),
        new Piece("X01", "회의 탁자", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/SF_BriefingTable.fbx", -77.000f, -94.000f, float.NaN, 2.000f, 1.000f, 0.760f, 0.000f, 1, "서류철:3|컵:2"),
        new Piece("X01", "회의 의자", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/SC_TaskChair.fbx", -77.000f, -95.200f, float.NaN, 1.800f, 0.500f, 0.950f, 0.000f, 4, ""),
        new Piece("X01", "소화기함", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/CFD_EmergencyCabinet.fbx", -121.400f, -110.600f, float.NaN, 0.300f, 0.300f, 0.700f, 0.000f, 1, ""),
        new Piece("X01", "소화기함", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/CFD_EmergencyCabinet.fbx", -60.400f, -106.000f, float.NaN, 0.300f, 0.300f, 0.700f, 0.000f, 1, ""),
        new Piece("X01", "안내 표지 스탠드", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/1F/F1_BarrierPedestal.fbx", -98.000f, -105.400f, float.NaN, 0.500f, 0.300f, 1.000f, 0.000f, 1, ""),
        new Piece("X01", "대기 의자 열", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_WaitingBench.fbx", -124.500f, -97.600f, float.NaN, 3.000f, 0.500f, 0.900f, 0.000f, 5, ""),
        new Piece("X01", "쓰레기통", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/1F/F1_ScrapBin.fbx", -127.600f, -102.400f, float.NaN, 0.400f, 0.400f, 0.700f, 0.000f, 1, ""),
        new Piece("X01", "기록 보관함", Mode.Inside, "Assets/Afrer_Seconds/05.Model/Props/Common/P04_RecordsCabinet.fbx", -93.000f, -96.000f, float.NaN, 0.600f, 1.200f, 1.300f, 0.000f, 1, "기록 상자:4"),
        new Piece("X01", "커피 카트", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BX_SmallSupplyCart.fbx", -76.000f, -89.600f, float.NaN, 0.800f, 0.500f, 1.000f, 0.000f, 1, "보온병:1|컵:4"),
        new Piece("X01", "표적 회수 상자", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/AS01_Crate.fbx", -112.000f, -131.000f, float.NaN, 1.000f, 0.600f, 0.500f, 0.000f, 1, "표적:6"),
        new Piece("X01", "소모품 선반", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_SupplyRack.fbx", -60.000f, -130.000f, float.NaN, 1.600f, 0.500f, 1.800f, 0.000f, 1, "배터리 팩:4|케이블 릴:2"),
        new Piece("X01", "이동식 조명", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BX_TaskLightPole.fbx", -78.000f, -136.000f, float.NaN, 0.600f, 0.600f, 2.000f, 0.000f, 1, ""),
        new Piece("X01", "결과 모니터 스탠드", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/TestMonitorStand.fbx", -99.500f, -122.000f, float.NaN, 0.600f, 0.400f, 1.500f, 0.000f, 1, ""),
        new Piece("X01", "복도 벤치", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/1F/F1_Bench.fbx", -110.000f, -108.700f, float.NaN, 1.600f, 0.450f, 0.450f, 0.000f, 1, ""),
        new Piece("X01", "구급함", Mode.Inside, "Assets/Afrer_Seconds/05.Model/Props/Common/CFD_EmergencyCabinet.fbx", -97.950f, -108.000f, float.NaN, 0.250f, 0.400f, 0.700f, 0.000f, 1, "붕대:2|소독약:1"),
        new Piece("R01", "보호구 선반", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/CP_PPEStation.fbx", -7.000f, -84.000f, float.NaN, 1.800f, 0.500f, 1.800f, 0.000f, 1, "마스크 상자:3|장갑 상자:3|덧신 상자:2"),
        new Piece("R01", "신분 확인 단말", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/SR_CredentialStation.fbx", -4.400f, -84.100f, float.NaN, 0.500f, 0.500f, 1.300f, 0.000f, 1, "카드 판독기:1|스캐너:1"),
        new Piece("R01", "손 소독 스탠드", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/HygieneStation.fbx", 0.000f, -84.000f, float.NaN, 0.400f, 0.400f, 1.300f, 0.000f, 1, "소독제:1"),
        new Piece("R01", "사용 보호구 폐기함", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/OD_ClosedPPEReturn.fbx", 5.800f, -88.800f, float.NaN, 0.600f, 0.600f, 1.000f, 0.000f, 1, ""),
        new Piece("R01", "갈아신는 벤치", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_DeconChangeBench.fbx", 9.000f, -86.800f, float.NaN, 1.600f, 0.500f, 0.500f, 0.000f, 1, "실내화:2"),
        new Piece("R01", "인계 데스크 소품", Mode.Onex, "Furnishings/01 Handoff desk", -5.436f, -77.149f, float.NaN, 3.000f, 2.560f, 0.000f, 0.000f, 1, "단말기:1|인계 서류함:2|도장:1"),
        new Piece("R01", "직원 사물함 2열", Mode.Inside, "Assets/Afrer_Seconds/05.Model/Props/B5/SC_GearLockers.fbx", 6.500f, -73.600f, float.NaN, 2.400f, 0.800f, 2.100f, 0.000f, 1, "개인 칸:8"),
        new Piece("R01", "철제 서류 캐비닛", Mode.Inside, "Assets/Afrer_Seconds/05.Model/Props/1F/F1_FileCabinet.fbx", -9.600f, -78.600f, float.NaN, 1.200f, 0.600f, 1.300f, 0.000f, 1, "기록철:20"),
        new Piece("R01", "근무 게시판", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/1F/F1_NoticeBoard.fbx", -1.000f, -73.100f, float.NaN, 2.000f, 0.100f, 1.600f, 0.000f, 1, ""),
        new Piece("R01", "정수기", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_ColdStorage.fbx", 9.000f, -79.000f, float.NaN, 0.500f, 0.500f, 1.300f, 0.000f, 1, "컵 디스펜서:1"),
        new Piece("R01", "대기 소파", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B1/BL_LoungeSofa.fbx", 3.000f, -80.000f, float.NaN, 2.000f, 0.800f, 0.850f, 0.000f, 1, "쿠션:2"),
        new Piece("R01", "낮은 탁자", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/SF_BriefingTable.fbx", 3.000f, -78.600f, float.NaN, 1.000f, 0.600f, 0.450f, 0.000f, 1, "잡지:3|컵:2"),
        new Piece("H08-H06", "손 소독기", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/HygieneStation.fbx", -151.455f, -170.986f, -21.846f, 0.300f, 0.150f, 1.300f, -71.934f, 2, ""),
        new Piece("H08-H06", "들것 거치대", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_SupplyRack.fbx", -154.164f, -174.974f, -21.998f, 2.000f, 0.500f, 1.600f, -73.486f, 1, "접이식 들것:1"),
        new Piece("H08-H06", "산소통 랙", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B3/Props_GasCylinderRack.fbx", -149.821f, -176.864f, -22.182f, 1.000f, 0.400f, 1.400f, -74.949f, 1, "산소통:3"),
        new Piece("H01-X01", "소화기함", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/CFD_EmergencyCabinet.fbx", -151.292f, -107.757f, -19.571f, 0.500f, 0.250f, 0.700f, -1.077f, 1, ""),
        new Piece("H01-X01", "배관 밸브 박스", Mode.Model, "Assets/Afrer_Seconds/05.Model/Environment/Common/CFD_InspectionBox.fbx", -146.723f, -104.810f, -19.338f, 0.600f, 0.250f, 0.600f, -1.558f, 1, ""),
        new Piece("H01-X01", "안내판", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/1F/F1_NoticeBoard.fbx", -142.820f, -108.053f, -19.111f, 1.000f, 0.100f, 1.200f, -1.909f, 1, ""),
        new Piece("X01-R01", "보호구 카트", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/P09_LaboratoryTrolley.fbx", -39.366f, -98.243f, -18.577f, 1.000f, 0.600f, 0.950f, 22.419f, 1, "보호구 상자:4"),
        new Piece("X01-R01", "세탁물 수거함", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/CFD_LinenHamper.fbx", -34.097f, -100.457f, -18.400f, 0.800f, 0.600f, 0.900f, 23.167f, 2, ""),
        new Piece("X01-R01", "벽 전화함", Mode.Model, "Assets/Afrer_Seconds/05.Model/Environment/Common/CFD_InspectionBox.fbx", -32.186f, -94.888f, -18.184f, 0.300f, 0.150f, 0.500f, 24.468f, 1, ""),
        new Piece("R01-R02", "벤치", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/1F/F1_Bench.fbx", 19.107f, -78.962f, -17.064f, 1.600f, 0.500f, 0.450f, 18.903f, 1, ""),
        new Piece("R01-R02", "음료 자판기", Mode.Inside, "Assets/Afrer_Seconds/05.Model/Props/B5/RD_ColdStorage.fbx", 20.680f, -71.527f, -16.823f, 1.000f, 0.800f, 1.800f, 20.750f, 1, "음료:1"),
        new Piece("R01-R02", "게시판", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/1F/F1_NoticeBoard.fbx", 26.830f, -76.239f, -16.517f, 1.600f, 0.100f, 1.600f, 22.102f, 1, ""),
        new Piece("R01-C01", "보안 검색 탁자", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B4/BX_ProtocolTable.fbx", -6.488f, -63.748f, -17.077f, 1.800f, 0.800f, 0.800f, 96.232f, 1, "검색 바구니:3"),
        new Piece("R01-C01", "출입 기록 단말", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B5/SR_CredentialStation.fbx", 0.660f, -60.014f, -16.952f, 0.500f, 0.400f, 1.300f, 95.275f, 1, "카드 판독기:1"),
        new Piece("R01-C01", "수하물 카트", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/B3/BR_B3_LoadedTransferCart.fbx", -0.020f, -54.166f, -16.601f, 1.200f, 0.800f, 1.100f, 93.499f, 1, "상자:2"),
        new Piece("R01-C01", "소화기함", Mode.Model, "Assets/Afrer_Seconds/05.Model/Props/Common/CFD_EmergencyCabinet.fbx", -7.970f, -46.527f, -15.972f, 0.500f, 0.250f, 0.700f, 91.884f, 1, ""),
    };

    // 도면 철거 표시 항목: 방|방 아래 경로 → 비활성화
    static readonly string[] Hidden =
    {
        "H06|Furnishings/01 S-03 pod",
        "H06|Furnishings/03 Observation glass",
        "H06|Interior rooms/Observer standing booth 1",
    };

    static readonly string[] Rooms = { "H06", "H08", "X01", "R01" };
    static readonly string[] Links = { "H08-H06", "H01-X01", "X01-R01", "R01-R02", "R01-C01" };

    // H06 보존 지점 (월드 X/Z): 교환 A·B, 식판 착지, F 카드·권총
    static readonly Vector2 SwapA = new Vector2(-144.6f, -200.6f), SwapB = new Vector2(-144.6f, -197.6f);
    static readonly Vector2 TrayLand = new Vector2(-144.6f, -198.44f);
    static readonly Vector2 Card = new Vector2(-144.60f, -196.82f), Pistol = new Vector2(-145.54f, -197.61f);

    // 작은 물건 치수(m, 가로·높이·세로)와 알려진 모델
    static readonly Dictionary<string, (Vector3 size, string model)> Small = new Dictionary<string, (Vector3, string)>
    {
        ["모니터"] = (new Vector3(.55f, .40f, .20f), null), ["기록판"] = (new Vector3(.23f, .02f, .32f), "Props/B4/Pickup_Clipboard.fbx"),
        ["무전기"] = (new Vector3(.07f, .20f, .05f), "Props/Common/Pickup_Radio.fbx"), ["식판"] = (new Vector3(.45f, .03f, .33f), "Props/B5/MealTray.fbx"),
        ["보온 용기"] = (new Vector3(.25f, .30f, .25f), null), ["수저통"] = (new Vector3(.12f, .15f, .12f), null),
        ["기록철"] = (new Vector3(.32f, .04f, .25f), "Props/Common/Pickup_DocumentFolder.fbx"), ["서류철"] = (new Vector3(.32f, .04f, .25f), "Props/Common/Pickup_DocumentFolder.fbx"),
        ["검체 라벨 상자"] = (new Vector3(.25f, .12f, .18f), null), ["방호복"] = (new Vector3(.40f, .12f, .30f), null), ["진압봉"] = (new Vector3(.55f, .05f, .05f), null),
        ["손목 고정대"] = (new Vector3(.25f, .06f, .10f), null), ["센서 헤드"] = (new Vector3(.15f, .12f, .15f), null),
        ["심전도 모니터"] = (new Vector3(.35f, .30f, .15f), null), ["전극 케이블"] = (new Vector3(.25f, .05f, .25f), null),
        ["측정 도구"] = (new Vector3(.18f, .08f, .10f), "Props/B4/Pickup_HandMeter.fbx"), ["시료병"] = (new Vector3(.06f, .14f, .06f), null),
        ["시약병"] = (new Vector3(.08f, .20f, .08f), null), ["장갑 상자"] = (new Vector3(.24f, .10f, .13f), null), ["소독제"] = (new Vector3(.08f, .22f, .08f), null),
        ["베개"] = (new Vector3(.60f, .12f, .35f), null), ["담요"] = (new Vector3(.90f, .08f, .60f), null), ["물컵"] = (new Vector3(.08f, .10f, .08f), "Props/B5/Pickup_MetalCup.fbx"),
        ["컵"] = (new Vector3(.08f, .10f, .08f), "Props/B5/Pickup_MetalCup.fbx"), ["약 트레이"] = (new Vector3(.30f, .04f, .22f), null), ["시트"] = (new Vector3(.45f, .10f, .35f), null),
        ["거즈 상자"] = (new Vector3(.18f, .08f, .12f), null), ["주사기 트레이"] = (new Vector3(.30f, .04f, .20f), null), ["소독병"] = (new Vector3(.08f, .20f, .08f), null),
        ["약병"] = (new Vector3(.06f, .12f, .06f), null), ["단말기"] = (new Vector3(.40f, .30f, .25f), null), ["차트"] = (new Vector3(.23f, .03f, .32f), "Props/B4/Pickup_Clipboard.fbx"),
        ["전화"] = (new Vector3(.20f, .10f, .20f), null), ["체온계"] = (new Vector3(.15f, .04f, .05f), null), ["혈압계"] = (new Vector3(.20f, .10f, .15f), null),
        ["붕대"] = (new Vector3(.08f, .08f, .08f), null), ["환자복"] = (new Vector3(.35f, .08f, .30f), null), ["수건"] = (new Vector3(.30f, .06f, .25f), null),
        ["종이컵 꽂이"] = (new Vector3(.10f, .30f, .10f), null), ["장비 케이스"] = (new Vector3(.55f, .25f, .40f), null), ["산소통"] = (new Vector3(.15f, .60f, .15f), null),
        ["제세동기"] = (new Vector3(.30f, .25f, .20f), null), ["약품 트레이"] = (new Vector3(.35f, .06f, .25f), null), ["시료 랙"] = (new Vector3(.25f, .10f, .15f), null),
        ["녹화 장치"] = (new Vector3(.40f, .10f, .30f), null), ["기록 상자"] = (new Vector3(.35f, .25f, .30f), null), ["보온병"] = (new Vector3(.10f, .30f, .10f), null),
        ["표적"] = (new Vector3(.30f, .05f, .30f), null), ["배터리 팩"] = (new Vector3(.20f, .12f, .15f), null), ["케이블 릴"] = (new Vector3(.30f, .20f, .30f), null),
        ["소독약"] = (new Vector3(.08f, .15f, .08f), null), ["마스크 상자"] = (new Vector3(.20f, .10f, .12f), null), ["덧신 상자"] = (new Vector3(.25f, .12f, .15f), null),
        ["실내화"] = (new Vector3(.28f, .08f, .12f), null), ["인계 서류함"] = (new Vector3(.35f, .15f, .28f), null), ["도장"] = (new Vector3(.05f, .08f, .05f), null),
        ["쿠션"] = (new Vector3(.40f, .12f, .40f), null), ["잡지"] = (new Vector3(.21f, .01f, .28f), null), ["컵 디스펜서"] = (new Vector3(.10f, .35f, .10f), null),
        ["접이식 들것"] = (new Vector3(1.80f, .10f, .50f), null), ["보호구 상자"] = (new Vector3(.35f, .20f, .25f), null), ["검색 바구니"] = (new Vector3(.45f, .12f, .32f), null),
        ["음료"] = (new Vector3(.07f,.12f,.07f), null),
        ["스캐너"] = (new Vector3(.10f,.07f,.15f), null),
        ["상자"] = (new Vector3(.30f,.17f,.23f), null),
        ["카드 판독기"] = (new Vector3(.10f, .15f, .05f), null),
    };


    static int wallCount, furnitureCount, smallCount, smallWanted;
    static readonly List<string> notes = new List<string>();

    public static void Apply(Transform region)
    {
        if (region && region.name == "Rooms") region = region.parent;
        if (!region || region.name != "Subject Habitat")
            throw new ArgumentException("SubjectHabitatRefitC: region must be the Subject Habitat root.", nameof(region));

        wallCount = furnitureCount = smallCount = smallWanted = 0; notes.Clear();

        // 1) 담당 방·통로 찾기, 이전 Refit C 지우기
        var rooms = region.Find("Rooms") ?? throw new InvalidOperationException("Missing Rooms under " + region.name);
        var areas = new Dictionary<string, Transform>();
        foreach (var id in Rooms)
            areas[id] = rooms.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(id + " ")) ?? throw new InvalidOperationException("Missing room " + id);
        foreach (var key in Links)
            areas[key] = region.Find("Passages/" + key) ?? throw new InvalidOperationException("Missing passage " + key);
        var groups = new Dictionary<string, Transform>();
        foreach (var kv in areas)
        {
            var old = kv.Value.Find(GroupName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var g = new GameObject(GroupName).transform;
            g.SetParent(kv.Value, false);
            groups[kv.Key] = g;
        }
        Physics.SyncTransforms();

        // 2) 철거 표시 항목 끄기
        foreach (var entry in Hidden)
        {
            var parts = entry.Split('|');
            var target = areas[parts[0]].Find(parts[1]) ?? throw new InvalidOperationException("Missing removal target " + entry);
            target.gameObject.SetActive(false);
        }
        Physics.SyncTransforms();

        // 3) 벽
        foreach (var seg in Segs) BuildSegment(groups[seg.room], areas[seg.room], seg);
        Physics.SyncTransforms();

        // 4) 가구와 작은 물건
        foreach (var p in Pieces) BuildPiece(groups[p.area], areas[p.area], p);
        Physics.SyncTransforms();

        // 5) 보존 지점 검사
        Verify(region, areas, groups);

        EditorSceneManager.MarkSceneDirty(region.gameObject.scene);
        Debug.Log($"SubjectHabitatRefitC: 벽 조각 {wallCount}, 가구 {furnitureCount}, 작은 물건 {smallCount}/{smallWanted}" +
                  (notes.Count > 0 ? "\n" + string.Join("\n", notes) : ""));
    }

    // ---------------- 벽 ----------------
    static void BuildSegment(Transform group, Transform shell, Seg s)
    {
        float floor = shell.position.y;
        var vault = shell.Find("Vault and slab")?.GetComponent<MeshCollider>()
                    ?? throw new InvalidOperationException("Missing Vault and slab in " + shell.name);
        Vector2 a = s.a, b = s.b, dir = (b - a).normalized;
        // 다른 실벽 끝과 만나는 끝만 두께 절반 늘려 모서리 틈을 막는다. 개구부(창·인계구·문)와 맞닿은 끝은 그대로 둔다.
        if (s.kind == Kind.Full || s.kind == Kind.Low)
        {
            if (JoinsWall(s, s.a)) a -= dir * Thick * .5f;
            if (JoinsWall(s, s.b)) b += dir * Thick * .5f;
        }
        float length = (b - a).magnitude;
        int n = s.kind == Kind.Low ? 1 : Mathf.Max(1, Mathf.CeilToInt(length / PieceLen));
        string baseName = s.kind == Kind.Low ? $"Refit low wall {s.room} {wallCount + 1:00}" : $"Refit wall {s.room} {wallCount + 1:00}";
        var wallMat = ColonyArt.Surface(s.kind == Kind.Low ? "wallsteel" : "paint");
        for (int i = 0; i < n; i++)
        {
            Vector2 p0 = a + (b - a) * (i / (float)n), p1 = a + (b - a) * ((i + 1) / (float)n);
            float top = s.kind == Kind.Low ? LowWall : Ceiling(vault, floor, p0, p1, (p0 + p1) * .5f) - floor + CeilingEmbed;
            switch (s.kind)
            {
                case Kind.Full: case Kind.Low: Slab(group, baseName + (n > 1 ? $" {i + 1:00}" : ""), p0, p1, floor, 0f, top, wallMat, true); break;
                case Kind.Window:
                    Slab(group, baseName + $" sill {i + 1:00}", p0, p1, floor, 0f, WindowSill, wallMat, true);
                    Slab(group, $"Refit window glass {s.room} {wallCount + 1:00} {i + 1:00}", p0, p1, floor, WindowSill, WindowHead, ColonyArt.Surface("glass"), true, .03f);
                    Slab(group, baseName + $" header {i + 1:00}", p0, p1, floor, WindowHead, top, wallMat, true); break;
                case Kind.Hatch:
                    Slab(group, baseName + $" hatch sill {i + 1:00}", p0, p1, floor, 0f, HatchSill, ColonyArt.Surface("wallsteel"), true);
                    Slab(group, baseName + $" hatch header {i + 1:00}", p0, p1, floor, HatchHead, top, wallMat, true); break;
                case Kind.Door: Slab(group, baseName + $" door header {i + 1:00}", p0, p1, floor, DoorHead, top, wallMat, true); break;
                case Kind.Gate: Slab(group, baseName + $" gate header {i + 1:00}", p0, p1, floor, GateHead, top, wallMat, true); break;
            }
        }
        wallCount++;
    }

    static bool JoinsWall(Seg self, Vector2 end) =>
        Segs.Any(o => !o.Equals(self) && o.room == self.room && (o.kind == Kind.Full || o.kind == Kind.Low)
                      && ((o.a - end).sqrMagnitude < 1e-4f || (o.b - end).sqrMagnitude < 1e-4f))
        && !Segs.Any(o => o.room == self.room && o.kind != Kind.Full && o.kind != Kind.Low
                      && ((o.a - end).sqrMagnitude < 1e-4f || (o.b - end).sqrMagnitude < 1e-4f));

    // 바닥 위 0.5m에서 위로 쏴 천장 아랫면 높이를 찾는다. 조각 양끝·중앙 중 가장 높은 값 (틈 없이 천장에 묻힌다)
    static float Ceiling(MeshCollider vault, float floor, params Vector2[] points)
    {
        float best = float.NegativeInfinity;
        foreach (var p in points)
        {
            var origin = new Vector3(p.x, floor + .5f, p.y);
            if (vault.Raycast(new Ray(origin, Vector3.up), out var hit, 30f)) best = Mathf.Max(best, hit.point.y);
        }
        if (float.IsNegativeInfinity(best)) throw new InvalidOperationException($"No ceiling above ({points[0].x:F2}, {points[0].y:F2}) in {vault.transform.parent.name}");
        return best;
    }

    static void Slab(Transform group, string name, Vector2 p0, Vector2 p1, float floor, float y0, float y1, Material mat, bool collider, float thick = Thick)
    {
        if (y1 - y0 < .02f) return;
        Vector2 mid = (p0 + p1) * .5f, d = p1 - p0;
        var box = ColonyArt.Box(group, name, Vector3.zero, new Vector3(thick, y1 - y0, d.magnitude), mat, collider);
        box.transform.SetPositionAndRotation(new Vector3(mid.x, floor + (y0 + y1) * .5f, mid.y),
            Quaternion.LookRotation(new Vector3(d.x, 0f, d.y)));
        box.isStatic = true;
    }

    // ---------------- 가구 ----------------
    static void BuildPiece(Transform group, Transform area, Piece p)
    {
        float floor = float.IsNaN(p.y) ? area.position.y : PassageFloor(area, p);
        float unityYaw = -p.yaw;   // 도면 각도는 반시계 +, Unity Y 회전은 위에서 볼 때 시계 +
        var along = new Vector3(Mathf.Cos(p.yaw * Mathf.Deg2Rad), 0f, Mathf.Sin(p.yaw * Mathf.Deg2Rad));
        var center = new Vector3(p.x, floor, p.z);
        switch (p.mode)
        {
            case Mode.Move:
            {
                var t = area.Find(p.path) ?? throw new InvalidOperationException("Missing move target " + p.path);
                t.position = new Vector3(p.x, t.position.y, p.z);
                return;
            }
            case Mode.Onex:
            {
                var t = area.Find(p.path) ?? throw new InvalidOperationException("Missing existing furniture " + p.path);
                PlaceSmalls(group, t.gameObject, p, unityYaw);
                return;
            }
            case Mode.Drain:
                Slab(group, p.label, new Vector2(p.x - p.w * .5f, p.z), new Vector2(p.x + p.w * .5f, p.z), floor, 0f, .01f, ColonyArt.Surface("dark"), false, p.d);
                furnitureCount++;
                return;
            case Mode.Ivpole:
            {
                var stand = ColonyArt.Group(group, p.label).transform;
                stand.position = center;
                ColonyArt.Box(stand, "받침", new Vector3(0f, .025f, 0f), new Vector3(.5f, .05f, .5f), ColonyArt.Surface("steel"), false);
                ColonyArt.Box(stand, "기둥", new Vector3(0f, p.h * .5f, 0f), new Vector3(.035f, p.h, .035f), ColonyArt.Surface("steel"));
                ColonyArt.Box(stand, "걸이", new Vector3(0f, p.h - .05f, 0f), new Vector3(.40f, .02f, .02f), ColonyArt.Surface("steel"), false);
                foreach (float side in new[] { -.15f, .15f })
                {
                    HabitatHandProps.Place(stand, "수액 팩", stand.TransformPoint(new Vector3(side,p.h-.30f,0)), unityYaw, new Vector3(.12f,.24f,.04f));
                    smallCount++; smallWanted++;
                }
                furnitureCount++;
                return;
            }
        }
        if (p.mode == Mode.Inside)
        {
            Stock(group, p, center, unityYaw, true);
            furnitureCount++;
            return;
        }
        // Model: 개수만큼 폭 방향으로 나란히
        float each = p.w / p.count;
        for (int i = 0; i < p.count; i++)
        {
            var pos = center + along * ((i - (p.count - 1) * .5f) * each);
            var go = Furniture(group, p.path, pos, unityYaw, new Vector3(each, p.h, p.d), p.label);
            furnitureCount++;
            if (p.label == "배관 밸브 박스" || p.label == "안내 표지 스탠드")
            {
                var fitting=ColonyArt.Group(group, p.label+" 부착물");
                fitting.SetPositionAndRotation(pos,Quaternion.Euler(0,unityYaw,0));
                if (p.label == "배관 밸브 박스")
                {
                    for (int v=0; v<2; v++)
                        ColonyArt.Model(fitting,"Assets/Afrer_Seconds/05.Model/Environment/Common/U03_HandwheelValve.fbx",
                            new Vector3((v-.5f)*p.w*.48f,p.h*.44f,-p.d*.40f),0,new Vector3(.15f,.16f,.12f),"밸브 "+(v+1));
                }
                else
                {
                    ColonyArt.Box(fitting,"안내판",new Vector3(0,p.h,0),new Vector3(.46f,.22f,.026f),ColonyArt.Surface("teal"),false);
                    ColonyArt.Box(fitting,"방향 표지",new Vector3(0,p.h,-.02f),new Vector3(.24f,.028f,.012f),ColonyArt.Surface("tile"),false);
                    for (int sign=-1; sign<=1; sign+=2)
                    {
                        var wing=ColonyArt.Box(fitting,"화살촉",new Vector3(.09f,p.h+sign*.03f,-.02f),new Vector3(.085f,.029f,.012f),ColonyArt.Surface("tile"),false);
                        wing.transform.localRotation=Quaternion.Euler(0,0,-sign*40f);
                    }
                }
            }
            if (p.label == "근무 게시판" || (p.area == "R01-R02" && p.label == "게시판"))
            {
                var face = go.GetComponentsInChildren<MeshRenderer>().Select(m => m.bounds).Aggregate((a,b) => { a.Encapsulate(b); return a; });
                var rotation = Quaternion.Euler(0,unityYaw,0);
                var normal = rotation * Vector3.back;
                var across = rotation * Vector3.right;
                float offset = Vector3.Dot(new Vector3(Mathf.Abs(normal.x),0,Mathf.Abs(normal.z)), face.extents);
                for (int j=0; j<4; j++)
                {
                    var bottom = face.center + normal*(offset+.008f) + across*((j-1.5f)*Mathf.Min(.24f,p.w*.20f));
                    bottom.y = Mathf.Lerp(face.min.y,face.max.y,.50f);
                    HabitatHandProps.Place(group,p.label == "근무 게시판" && j == 0 ? "근무표" : "공지",bottom,unityYaw,new Vector3(.16f,.21f,.008f));
                    smallWanted++; smallCount++;
                }
            }
            if (i == 0 && !string.IsNullOrEmpty(p.smalls))
            {
                PlaceSmalls(go.transform, go, p, unityYaw);
            }
        }
    }

    // 모델의 긴 축이 도면 폭과 어긋나면 90도 돌려서 같은 치수에 맞춘다.
    static GameObject Furniture(Transform group, string path, Vector3 world, float yaw, Vector3 size, string label)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new InvalidOperationException("Missing model " + path);
        var native = NativeSize(source);
        bool modelWide = native.x >= native.z, planWide = size.x >= size.z;
        if (modelWide != planWide && Mathf.Abs(native.x - native.z) > .1f * Mathf.Max(native.x, native.z)
            && Mathf.Abs(size.x - size.z) > .1f * Mathf.Max(size.x, size.z))
        {
            yaw += 90f;
            size = new Vector3(size.z, size.y, size.x);
        }
        var local = group.InverseTransformPoint(world);
        var go = ColonyArt.Model(group, HabitatAssetKit.Furniture(label) ?? path, local, yaw - group.eulerAngles.y, size, label);
        go.isStatic = true;
        return go;
    }

    static Vector3 NativeSize(GameObject source)
    {
        var b = new Bounds(); bool any = false;
        var root = source.transform.worldToLocalMatrix;
        foreach (var mf in source.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh) continue;
            var m = root * mf.transform.localToWorldMatrix; var lb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var c = m.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (any) b.Encapsulate(c); else { b = new Bounds(c, Vector3.zero); any = true; }
            }
        }
        return any ? b.size : Vector3.one;
    }

    // 통로 바닥: 도면 높이 근처에서 아래로 쏴 실제 바닥 면을 찾는다. 없으면 도면 높이(통로 중심선 보간값).
    static float PassageFloor(Transform area, Piece p)
    {
        var hits = Physics.RaycastAll(new Vector3(p.x, p.y + 1.2f, p.z), Vector3.down, 2.4f, ~0, QueryTriggerInteraction.Ignore)
            .Where(h => h.normal.y > .75f && h.transform.IsChildOf(area) && !h.transform.name.StartsWith("Refit")).OrderBy(h => h.distance);
        foreach (var h in hits) if (Mathf.Abs(h.point.y - p.y) < .4f) return h.point.y;
        notes.Add($"통로 바닥 충돌체 없음, 도면 높이 사용: {p.area} {p.label}");
        return p.y;
    }

    // ---------------- 작은 물건 ----------------
    // 가구 메시에 잠시 MeshCollider를 붙여 위에서 아래로 쏘고, 가장 많이 나온 높이의 평평한 면을 상판으로 본다.
    static void PlaceSmalls(Transform parent, GameObject furniture, Piece p, float yaw)
    {
        var meshes = furniture.GetComponentsInChildren<MeshRenderer>();
        var bounds = meshes[0].bounds;
        foreach (var m in meshes) bounds.Encapsulate(m.bounds);
        var center = bounds.center;
        center.y = bounds.max.y;
        if (p.mode == Mode.Onex || p.label.Contains("병상") || p.label.Contains("소파"))
        {
            var cells = TopCells(furniture, out float surface, out _, out _);
            if (cells.Count > 0)
            {
                center = cells.Aggregate(Vector3.zero, (sum, v) => sum + v) / cells.Count;
                center.y = surface;
            }
        }
        Stock(parent, p, center, yaw, false);
    }

    // 수납장의 앞은 열어 두고 실제 받침판에 물건을 놓는다. 각 층의 높이는 바로 아래 물건 중 가장 높은 것으로 정한다.
    static void Stock(Transform parent, Piece p, Vector3 baseCenter, float yaw, bool cabinet)
    {
        var shelf = ColonyArt.Group(parent, p.label + " 진열");
        shelf.SetPositionAndRotation(baseCenter, Quaternion.Euler(0, yaw, 0));
        const float rim = .02f;
        float width = p.w, depth = p.d;
        void Panel(string name, Vector3 center, Vector3 size, string material)
        {
            ColonyArt.Box(shelf, name, center, size, ColonyArt.Surface(material));
        }
        if (cabinet)
        {
            Panel("뒤판", new Vector3(0, p.h / 2, depth / 2 - rim / 2), new Vector3(width, p.h, rim), "wallsteel");
            foreach (int side in new[] { -1, 1 })
                Panel("측판", new Vector3(side * (width-rim)/2, p.h/2, 0), new Vector3(rim, p.h, depth), "paint");
            Panel("윗판", Vector3.up * (p.h-rim/2), new Vector3(width, rim, depth), "steel");
        }
        if (p.smalls == "개인 칸:8")
        {
            for (int i=1; i<4; i++)
                Panel("칸막이", new Vector3(width*(i/4f-.5f), p.h/2, 0), new Vector3(rim, p.h, depth), "paint");
            Panel("가운데 선반", Vector3.up * (p.h / 2), new Vector3(width, rim, depth), "steel");
            Panel("하단 선반", Vector3.up * (rim/2), new Vector3(width, rim, depth), "steel");
            return;
        }
        var stock = p.smalls.Split('|').SelectMany(entry =>
        {
            string[] fields = entry.Split(':');
            return Enumerable.Repeat(fields[0], int.Parse(fields[1]));
        }).OrderByDescending(label => Small[label].size.z).ThenByDescending(label => Small[label].size.x).ToArray();
        smallWanted += stock.Length;
        float x = rim, z = rim, rowDepth = 0, levelHeight = 0, y = cabinet ? Mathf.Min(.38f,p.h*.22f) : 0;
        void Deck()
        {
            Panel("진열 선반", Vector3.up * (y + rim/2), new Vector3(width, rim, depth), cabinet ? "steel" : "paint");
            y += rim;
        }
        Deck();
        foreach (string label in stock)
        {
            var spec = Small[label];
            Vector3 size = spec.size;
            bool rotate = size.z > depth - 2*rim || (size.x > width - 2*rim && size.x <= depth-2*rim);
            float w = rotate ? size.z : size.x, d = rotate ? size.x : size.z;
            if (w > width-2*rim || d > depth-2*rim)
            {
                // 작은 받침에 걸치는 물건은 실제 실루엣을 유지해 가운데 놓는다.
                // 접이식 들것과 침구의 치수는 접어 둔 상태를 사용한다.
                float fit = Mathf.Min((width-2*rim)/w,(depth-2*rim)/d);
                if (fit <= 0) throw new InvalidOperationException("잘못된 선반 폭: " + p.label);
                size *= fit; w *= fit; d *= fit;
            }
            if (x+w > width-rim+.0001f) { x=rim; z+=rowDepth+rim; rowDepth=0; }
            if (z+d > depth-rim+.0001f)
            {
                x=z=rim; rowDepth=0;
                float rise=levelHeight+.045f;
                if (!cabinet)
                    foreach (int side in new[] { -1,1 })
                        Panel("선반 지지대", new Vector3(side*(width-rim)/2,y+rise/2,(depth-rim)/2),
                            new Vector3(rim,rise,rim), "steel");
                y+=rise;
                levelHeight=0;
                Deck();
            }
            var bottom=shelf.TransformPoint(new Vector3(x+w/2-width/2,y,z+d/2-depth/2));
            HabitatHandProps.Place(shelf,label,bottom,yaw+(rotate ? 90 : 0),size,spec.model==null ? null : "Assets/Afrer_Seconds/05.Model/"+spec.model);
            x+=w+rim; rowDepth=Mathf.Max(rowDepth,d); levelHeight=Mathf.Max(levelHeight,size.y);
            smallCount++;
        }
    }
    const float CellStep = .06f;
    static long Key(Vector3 q, Vector2 origin) => ((long)Mathf.FloorToInt((q.x - origin.x) / CellStep) << 32) ^ (uint)Mathf.FloorToInt((q.z - origin.y) / CellStep);

    static List<Vector3> TopCells(GameObject furniture, out float top, out HashSet<long> keys, out Vector2 origin)
    {
        keys = new HashSet<long>(); origin = Vector2.zero;
        var temp = new List<MeshCollider>();
        var renderers = furniture.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
        top = 0f;
        if (renderers.Length == 0) return new List<Vector3>();
        var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds);
        origin = new Vector2(b.min.x, b.min.z);
        try
        {
            foreach (var mf in furniture.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh && mf.gameObject.activeInHierarchy) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; temp.Add(mc); }
            Physics.SyncTransforms();
            var hits = new List<Vector3>();
            const float step = CellStep;
            for (float x = b.min.x + step * .5f; x < b.max.x; x += step)
                for (float z = b.min.z + step * .5f; z < b.max.z; z += step)
                {
                    var ray = new Ray(new Vector3(x, b.max.y + .3f, z), Vector3.down);
                    float best = float.PositiveInfinity; RaycastHit first = default;
                    foreach (var mc in temp)
                        if (mc.Raycast(ray, out var h, b.size.y + .6f) && h.distance < best) { best = h.distance; first = h; }
                    if (!float.IsInfinity(best) && first.normal.y > .9f && first.point.y > b.min.y + .25f) hits.Add(first.point);
                }
            if (hits.Count == 0) return hits;
            // 2cm 단위로 묶어 가장 넓은 높이를 상판으로 본다.
            var plate = hits.GroupBy(h => Mathf.Round(h.y / .02f)).OrderByDescending(g => g.Count()).First();
            top = plate.Average(h => h.y);
            float y = top; var o = origin;
            var cells = hits.Where(h => Mathf.Abs(h.y - y) < .025f).OrderBy(h => h.x).ThenBy(h => h.z).ToList();
            foreach (var c in cells) keys.Add(Key(c, o));
            return cells;
        }
        finally
        {
            foreach (var mc in temp) Object.DestroyImmediate(mc);
            Physics.SyncTransforms();
        }
    }

    // ---------------- 검사 ----------------
    static void Verify(Transform region, Dictionary<string, Transform> areas, Dictionary<string, Transform> groups)
    {
        bool Mine(Collider c) => groups.Values.Any(g => c.transform.IsChildOf(g));
        var h06 = areas["H06"]; float f = h06.position.y;
        // H06 교환 A·B: 사람 캡슐(반경 0.35, 1.8m), 카드·권총·식판 착지: 반경 0.3 기둥
        foreach (var (name, xz, r) in new[] { ("교환 A", SwapA, .35f), ("교환 B", SwapB, .35f), ("카드", Card, .3f), ("권총", Pistol, .3f), ("식판 착지", TrayLand, .3f) })
        {
            var p = new Vector3(xz.x, f, xz.y);
            var hit = Physics.OverlapCapsule(p + Vector3.up * (r + .08f), p + Vector3.up * (1.8f - r), r, ~0, QueryTriggerInteraction.Ignore).FirstOrDefault(Mine);
            if (hit) throw new InvalidOperationException($"H06 {name} 자리를 Refit C '{hit.name}'가 막는다.");
        }
        // 식판 경로: SubjectHabitatOpening과 같은 선 (인계구 0.5m 안쪽 → 경비 가슴)
        Vector3 hatch = new Vector3(SwapA.x, f + 1.0f, (SwapA.y + SwapB.y) * .5f), from = hatch + Vector3.back * .5f, to = new Vector3(SwapB.x, f + 1.1f, SwapB.y);
        var opening = h06.Find(SubjectHabitatOpening.GroupName + "/Serving hatch");
        if (opening) { var o = opening.forward; from = opening.position - o * .5f; }
        var block = Physics.RaycastAll(from, (to - from).normalized, (to - from).magnitude, ~0, QueryTriggerInteraction.Ignore).FirstOrDefault(h => Mine(h.collider));
        if (block.collider) throw new InvalidOperationException("H06 식판 경로를 Refit C '" + block.collider.name + "'가 막는다.");
        // 모든 담당 방 문턱 안쪽 1.5m
        var plan = ColonyBuilder.ReadPlan();
        foreach (var id in Rooms)
        {
            var room = plan.rooms.Single(r => r.id == id); var shell = areas[id];
            foreach (var d in room.doors)
            {
                var inward = -new Vector3(d.direction.x, 0f, d.direction.z).normalized;
                var c = shell.TransformPoint(d.at) + inward * .8f + Vector3.up * 1.1f;
                var hit = Physics.OverlapBox(c, new Vector3(d.half, 1.0f, .7f), Quaternion.LookRotation(inward), ~0, QueryTriggerInteraction.Ignore).FirstOrDefault(Mine);
                if (hit) throw new InvalidOperationException($"{id}→{d.to} 문턱 1.5m 안에 Refit C '{hit.name}'가 있다.");
            }
        }
    }
}
