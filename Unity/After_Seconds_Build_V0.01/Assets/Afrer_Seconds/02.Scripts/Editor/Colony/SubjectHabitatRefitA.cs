using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

#region 의사코드 Ver 1.0
// 1. 수용동 지역 루트에서 H03·H04·H07·H10 방과 담당 통로 5개를 찾는다.
//    각 방·통로 아래 "Refit A" 그룹만 지우고 새로 만든다. (여러 번 호출해도 한 벌만 남고, 기존 물체는 건드리지 않는다)
// 2. 도면 A(V1.34) 생성기에서 뽑은 좌표표(Rows)를 읽는다. 한 줄 = 벽 하나 또는 가구 하나.
// 3. 벽: 두 끝점 사이에 두께 0.2 m 불투명 상자를 세운다. 바닥은 아래로, 천장은 위로 레이를 쏴서 바닥~천장을 꽉 채운다.
//    이름은 "Refit wall "로 시작한다. (총괄 시야 검사가 이 이름을 찾는다)
// 4. 가구: 기존 모델을 도면 치수(폭×높이×깊이) 안에 맞춰 실제 바닥 위에 놓는다. 콜라이더는 ColonyArt.Model이 붙인다.
// 5. 소품: 가구 메시에 임시 충돌체를 붙여 위에서 아래로 레이를 쏴 받침면을 찾고, 칸을 나눠 하나씩 놓는다.
//    받침면이 없으면 가구 앞 바닥에 한 줄로 놓는다. 소품 생성은 총괄 공용 HabitatHandProps.Place를 쓴다.
// 6. 바닥·모델을 못 찾는 등 하나라도 실패하면 이번에 만든 그룹을 모두 지우고 이유를 알린다.
#endregion
/// <summary>
/// 수용동 재배치안 A(숙소·세면·세탁)를 씬에 짓는 에디터 빌더.
/// 흐름: 지역 루트 입력 → 방·통로별 Refit A 그룹 재생성 판단 → 벽·가구·소품을 실제 바닥/받침면에 배치해 씬에 전달.
/// </summary>
public static class SubjectHabitatRefitA
{
    const string Props = "Assets/Afrer_Seconds/05.Model/Props/";
    public const string GroupName = "Refit A";
    public const string WallPrefix = "Refit wall ";
    const float WallThickness = .2f;
    static readonly string[] RoomIds = { "H03", "H04", "H07", "H10" };
    static readonly string[] LinkIds = { "H02-H03", "H02-H04", "H03-H07", "H04-H10", "H07-H10" };

    // 소품 치수(폭, 높이, 깊이 m)와 모델. 모델이 null이면 HabitatHandProps가 기본 형태를 고른다.
    static readonly Dictionary<string, (Vector3 size, string model)> Smalls = new Dictionary<string, (Vector3, string)>
    {
        { "베개", (new Vector3(.5f, .12f, .32f), null) }, { "담요", (new Vector3(.6f, .1f, .4f), null) },
        { "신발", (new Vector3(.12f, .11f, .28f), null) }, { "컵", (new Vector3(.08f, .1f, .08f), Props + "B5/Pickup_MetalCup.fbx") },
        { "물병", (new Vector3(.08f, .25f, .08f), Props + "B5/Pickup_WaterBottle.fbx") }, { "책", (new Vector3(.17f, .03f, .24f), Props + "B1/Pickup_ResearchNotebook.fbx") },
        { "작업복", (new Vector3(.36f, .08f, .3f), null) }, { "옷걸이", (new Vector3(.42f, .03f, .06f), null) },
        { "수건", (new Vector3(.3f, .06f, .2f), null) }, { "스탠드", (new Vector3(.15f, .35f, .15f), null) },
        { "시계", (new Vector3(.1f, .1f, .05f), null) }, { "개인 상자", (new Vector3(.35f, .2f, .25f), Props + "B5/S1_PersonalBox.prefab") },
        { "카드 묶음", (new Vector3(.06f, .02f, .09f), null) }, { "비누", (new Vector3(.09f, .03f, .06f), null) },
        { "칫솔컵", (new Vector3(.07f, .1f, .07f), Props + "B5/Pickup_MetalCup.fbx") }, { "샴푸", (new Vector3(.07f, .2f, .07f), null) },
        { "세제통", (new Vector3(.15f, .25f, .1f), null) }, { "솔", (new Vector3(.25f, .05f, .06f), null) },
        { "양동이", (new Vector3(.3f, .3f, .3f), null) }, { "옷", (new Vector3(.35f, .06f, .3f), null) },
        { "세제컵", (new Vector3(.08f, .08f, .08f), null) }, { "보풀망", (new Vector3(.12f, .02f, .1f), null) },
        { "다리미", (new Vector3(.25f, .15f, .12f), null) }, { "시트", (new Vector3(.4f, .1f, .3f), null) },
        { "양말 묶음", (new Vector3(.1f, .06f, .1f), null) }, { "식판", (new Vector3(.45f, .03f, .33f), Props + "B5/MealTray.fbx") },
        { "걸레", (new Vector3(.3f, .05f, .2f), null) }, { "소화기", (new Vector3(.16f, .5f, .16f), null) },
        { "휴지", (new Vector3(.11f, .1f, .11f), null) }, { "비누 상자", (new Vector3(.2f, .08f, .15f), null) },
        { "세탁물 자루", (new Vector3(.4f, .5f, .4f), null) },
    };

    // 도면 A 생성기(layout_a2.py → emit_cs.py)에서 그대로 뽑은 표. 손으로 고치지 말고 도면과 함께 다시 뽑는다.
    // 가구: 방|품명|모델|중심X|중심Z|폭|깊이|높이|yaw|앞쪽(국소 Z 부호)|받침 레이 시작 높이|소품:개수,...
    // 벽:   방|WALL id||A.x|A.z|B.x|B.z|재질|0|0|0|설명
    const string Rows = @"H03|2층 침대|B1/BL_StaffBunk.fbx|-219.500|-45.800|2.00|0.90|1.80|-0.0|-1|1.00|베개:2,담요:2
H03|2층 침대|B1/BL_StaffBunk.fbx|-219.500|-49.200|2.00|0.90|1.80|-0.0|1|1.00|베개:2,담요:2
H03|개인 사물함 열(4칸)|B5/RD_PersonalLocker.fbx|-234.000|-35.650|2.40|0.50|1.90|-0.0|-1|0.00|신발:4
H03|공용 식탁|B5/SF_BriefingTable.fbx|-245.500|-52.000|1.60|0.80|0.75|-0.0|1|1.05|컵:4,물병:1,책:3
H03|의자|B5/SC_TaskChair.fbx|-246.000|-51.100|0.45|0.45|0.85|-0.0|0|1.15|
H03|의자|B5/SC_TaskChair.fbx|-245.000|-51.100|0.45|0.45|0.85|-0.0|0|1.15|
H03|의자|B5/SC_TaskChair.fbx|-246.000|-52.900|0.45|0.45|0.85|-0.0|0|1.15|
H03|의자|B5/SC_TaskChair.fbx|-245.000|-52.900|0.45|0.45|0.85|-0.0|0|1.15|
H03|옷걸이 행거|B5/RD_LinenRack.fbx|-246.000|-36.450|1.40|0.50|1.70|-0.0|-1|1.25|작업복:3,옷걸이:3
H03|빨랫감 바구니|Common/CFD_LinenHamper.prefab|-232.000|-44.000|0.60|0.60|0.75|-0.0|-1|1.05|수건:2
H03|빨랫감 바구니|Common/CFD_LinenHamper.prefab|-225.500|-51.200|0.60|0.60|0.75|-0.0|1|1.05|수건:2
H03|소화기|Common/CFD_EmergencyCabinet.prefab|-241.000|-53.300|0.40|0.30|0.90|-0.0|0|1.20|
H03|협탁|B5/S1_PersonalBox.prefab|-221.900|-46.000|0.50|0.50|0.55|-0.0|1|0.85|스탠드:1,시계:1
H03|협탁|B5/S1_PersonalBox.prefab|-221.900|-49.400|0.50|0.50|0.55|-0.0|1|0.85|스탠드:1,시계:1
H04|2층 침대|B1/BL_StaffBunk.fbx|-308.000|-124.500|2.00|0.90|1.80|-0.0|-1|1.00|베개:2,담요:2
H04|2층 침대|B1/BL_StaffBunk.fbx|-308.000|-128.000|2.00|0.90|1.80|-0.0|1|1.00|베개:2,담요:2
H04|신발장|B5/RD_BootDryingRack.fbx|-277.000|-125.500|1.60|0.40|1.00|-90.0|1|1.10|신발:6
H04|개인 사물함 열(4칸)|B5/RD_PersonalLocker.fbx|-297.500|-135.300|2.40|0.50|1.90|-0.0|1|0.00|개인 상자:4
H04|공용 탁자|B5/SF_BriefingTable.fbx|-283.500|-134.600|1.40|0.70|0.75|-0.0|1|1.05|컵:2,카드 묶음:1
H04|의자|B5/SC_TaskChair.fbx|-284.000|-133.850|0.45|0.45|0.85|-0.0|0|1.15|
H04|의자|B5/SC_TaskChair.fbx|-283.000|-133.850|0.45|0.45|0.85|-0.0|0|1.15|
H04|옷걸이 행거|B5/RD_LinenRack.fbx|-301.500|-133.200|1.40|0.50|1.70|-0.0|1|1.25|작업복:4
H04|빨랫감 바구니|Common/CFD_LinenHamper.prefab|-301.000|-115.700|0.60|0.60|0.75|-0.0|-1|1.05|수건:2
H04|소화기|Common/CFD_EmergencyCabinet.prefab|-280.350|-121.500|0.40|0.30|0.90|-90.0|0|1.20|
H07|세면대 2구|B5/RD_DoubleWashSink.fbx|-296.000|-34.200|2.00|0.50|0.90|-0.0|-1|1.20|비누:2,칫솔컵:4
H07|샤워 부스|B1/BL_ShowerCubicle.fbx|-291.600|-49.750|1.00|1.00|2.10|-0.0|1|2.40|샴푸:1,수건:1
H07|샤워 부스|B1/BL_ShowerCubicle.fbx|-290.500|-49.750|1.00|1.00|2.10|-0.0|1|2.40|샴푸:1,수건:1
H07|청소용품 선반|B5/RD_SupplyRack.fbx|-299.950|-39.500|1.40|0.40|1.80|-90.0|-1|1.10|세제통:4,솔:2,양동이:1
H07|수건 회수 카트|B5/RD_LinenReturnCart.fbx|-284.800|-40.000|1.00|0.60|1.00|-0.0|-1|1.30|수건:8
H07|탈의 벤치|B5/RD_DeconChangeBench.fbx|-291.500|-44.000|1.40|0.40|0.45|-0.0|1|0.75|옷:2,수건:2
H10|세탁기|B1/BL_LaundryMachine.fbx|-336.800|-92.000|0.90|0.80|0.90|-0.0|1|1.20|세제컵:1
H10|세탁기|B1/BL_LaundryMachine.fbx|-335.700|-92.000|0.90|0.80|0.90|-0.0|1|1.20|세제컵:1
H10|건조기|B1/BL_LaundryMachine.fbx|-334.200|-92.000|0.90|0.80|0.90|-0.0|1|1.20|보풀망:1
H10|건조기|B1/BL_LaundryMachine.fbx|-333.100|-92.000|0.90|0.80|0.90|-0.0|1|1.20|보풀망:1
H10|세제 선반|B5/RD_SupplyRack.fbx|-333.000|-77.600|1.60|0.40|1.80|-0.0|-1|1.10|세제통:6
H10|다리미대|B5/SF_BriefingTable.fbx|-329.000|-78.200|1.20|0.40|0.85|-0.0|-1|1.15|다리미:1
H10|시트 운반 카트|B5/RD_LinenReturnCart.fbx|-338.600|-89.000|1.00|0.60|1.00|-90.0|-1|1.30|시트:4
H10|분류 바구니|Common/CFD_LinenHamper.prefab|-327.300|-90.600|0.50|0.50|0.75|-0.0|1|1.05|양말 묶음:3
H02-H03|식판 회수 카트|B5/RD_MealTransportCart.fbx|-231.371|-84.417|1.00|0.60|1.00|-90.0|1|1.30|식판:8
H02-H03|대기 벤치|B5/RD_WaitingBench.fbx|-237.077|-75.447|1.40|0.40|0.45|-90.6|0|0.75|
H02-H03|소화기함|Common/CFD_EmergencyCabinet.prefab|-231.420|-61.890|0.60|0.30|0.90|-90.6|1|1.20|소화기:1
H02-H04|청소 카트|Common/P09_LaboratoryTrolley.prefab|-263.326|-110.825|1.00|0.60|1.00|155.3|1|1.30|걸레:1,양동이:1
H02-H04|소화기함|Common/CFD_EmergencyCabinet.prefab|-267.943|-119.531|0.60|0.30|0.90|152.2|-1|1.20|소화기:1
H03-H07|비품 선반|B5/RD_SupplyRack.fbx|-259.974|-43.940|1.20|0.40|1.80|-171.9|-1|1.10|휴지:4,비누 상자:2
H03-H07|수건 카트|B5/RD_LinenReturnCart.fbx|-268.511|-39.440|1.00|0.60|1.00|-174.9|1|1.30|수건:6
H04-H10|린넨 카트|B5/RD_LinenReturnCart.fbx|-310.473|-109.896|1.00|0.60|1.00|-119.5|-1|1.30|시트:4
H04-H10|소화기함|Common/CFD_EmergencyCabinet.prefab|-312.319|-99.425|0.60|0.30|0.90|-120.2|1|1.20|소화기:1
H07-H10|린넨 케이지|B5/RD_LinenRack.fbx|-303.107|-57.089|1.40|0.70|1.70|129.8|-1|1.20|세탁물 자루:3
H07-H10|대기 벤치|B5/RD_WaitingBench.fbx|-311.356|-62.029|1.40|0.40|0.45|127.2|0|0.75|
H07-H10|빨랫감 바구니|Common/CFD_LinenHamper.prefab|-313.430|-70.499|0.60|0.60|0.75|127.2|-1|1.05|수건:2
H07-H10|빨랫감 바구니|Common/CFD_LinenHamper.prefab|-313.924|-71.146|0.60|0.60|0.75|127.7|-1|1.05|수건:2
H03|WALL W1||-244.000|-53.600|-231.000|-53.600|paint|0|0|0|H02 입구 앞 가림벽: 들어서면 동쪽으로만 꺾어 나감
H03|WALL W2||-244.000|-57.450|-244.000|-53.600|paint|0|0|0|W1 서쪽 끝을 외벽까지 막아 ㄱ자 전실
H03|WALL W3||-249.800|-47.200|-249.800|-37.250|paint|0|0|0|H07 입구 앞 가림벽: 북쪽은 외벽에 붙여 남쪽으로만 돌아 들어감
H03|WALL W4||-234.000|-50.600|-234.000|-43.600|paint|0|0|0|침상 구역 가운데 엇갈림 벽: 서·동 두 갈래 선택
H04|WALL W1||-280.000|-115.300|-280.000|-123.000|paint|0|0|0|H02 입구 앞 가림벽: 북측 통행 띠를 끊어 남쪽으로 돌아 들어감
H04|WALL W2||-309.500|-119.800|-296.000|-119.800|paint|0|0|0|H10 입구 앞 가림벽: 남쪽 취침 구역을 가림, 서쪽 끝으로 돌아 나감
H04|WALL W4||-296.000|-114.650|-296.000|-117.600|paint|0|0|0|H10 전실 동쪽 벽: W2와 2.2 m 틈만 남겨 동쪽 통행 띠로 가는 두 번째 갈래
H04|WALL W3||-295.000|-126.000|-295.000|-133.000|paint|0|0|0|침상 구역 칸막이: 남측 취침열을 두 칸으로 엇갈리게 나눔
H07|WALL W1||-281.900|-43.900|-281.900|-35.400|tile|0|0|0|H03 입구 앞 가림벽: 북쪽 끝 또는 샤워칸 뒤 동벽 쪽으로 돌아 들어감
H07|WALL W2||-298.600|-45.100|-293.800|-49.900|tile|0|0|0|H10 입구 앞 사선 가림벽: 서쪽 벽을 따라 북쪽으로 돌아 들어감
H07|WALL W3||-295.150|-41.600|-289.500|-41.600|tile|0|0|0|세면 구역(북)과 샤워 구역(남) 경계벽
H10|WALL W1||-325.000|-84.400|-317.450|-84.400|paint|0|0|0|두 입구 사이 가로벽: 서쪽 끝으로만 돌아 넘어감
H10|WALL W2||-326.000|-92.650|-326.000|-88.500|paint|0|0|0|H04 입구 서쪽 가림벽: 세탁 구역을 가림
H10|WALL W3||-325.300|-78.600|-321.500|-81.800|paint|0|0|0|H07 입구 앞 사선 가림벽";

    sealed class Row
    {
        public string room, name, model, items, note;
        public float x, z, w, d, h, yaw, front, start, bx, bz;
        public bool wall;
    }

    public static void Apply(Transform region)
    {
        if (!region || region.name != "Subject Habitat")
            throw new ArgumentException("Expected the Subject Habitat region.", nameof(region));
        var plan = ColonyBuilder.ReadPlan();
        var roomsRoot = region.Find("Rooms");
        var passages = region.Find("Passages");
        if (!roomsRoot || !passages) throw new InvalidOperationException("Subject Habitat has no Rooms or Passages.");

        var parents = new Dictionary<string, Transform>();
        var floorGuess = new Dictionary<string, Func<Vector2, float>>();
        foreach (var id in RoomIds)
        {
            parents[id] = roomsRoot.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(id + " "))
                ?? throw new InvalidOperationException("Missing room " + id);
            float y = plan.rooms.Single(r => r.id == id).pos.y;
            floorGuess[id] = _ => y;
        }
        foreach (var id in LinkIds)
        {
            parents[id] = passages.Find(id) ?? throw new InvalidOperationException("Missing passage " + id);
            var points = plan.links.Single(l => l.a + "-" + l.b == id).points;
            floorGuess[id] = xz => AlongY(points, xz);
        }

        foreach (var parent in parents.Values)
        {
            var old = parent.Find(GroupName);
            if (old) Object.DestroyImmediate(old.gameObject);
        }
        Physics.SyncTransforms();

        // 그룹은 월드 원점·무회전에 두어 표의 월드 좌표를 그대로 쓴다.
        var groups = new Dictionary<string, Transform>();
        foreach (var kv in parents)
        {
            if ((kv.Value.lossyScale - Vector3.one).sqrMagnitude > 1e-4f)
                throw new InvalidOperationException(kv.Key + " is scaled; Refit A expects unit scale.");
            var g = new GameObject(GroupName).transform;
            g.SetParent(kv.Value, false);
            g.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            groups[kv.Key] = g;
        }

        int walls = 0, furniture = 0, onSurface = 0, onFloor = 0, noCeiling = 0;
        try
        {
            foreach (var row in Parse())
            {
                var group = groups[row.room];
                var guess = floorGuess[row.room];
                if (row.wall) { noCeiling += Wall(group, row, guess, groups.Values); walls++; continue; }

                float y = Floor(new Vector2(row.x, row.z), guess, groups.Values);
                var mount = ColonyArt.Model(group, HabitatAssetKit.Furniture(row.name) ?? Props + row.model, new Vector3(row.x, y, row.z), row.yaw, new Vector3(row.w, row.h, row.d), row.name);
                furniture++;
                Physics.SyncTransforms();
                var (s, f) = Smallware(group, mount.transform, row, y, guess, groups.Values);
                onSurface += s; onFloor += f;
            }
        }
        catch
        {
            foreach (var g in groups.Values) if (g) Object.DestroyImmediate(g.gameObject);
            throw;
        }
        Debug.Log($"Refit A: walls {walls} (ceiling not found {noCeiling}), furniture {furniture}, small items on surfaces {onSurface}, on floor {onFloor}");
        if (region.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(region.gameObject.scene);
    }

    static IEnumerable<Row> Parse()
    {
        var inv = CultureInfo.InvariantCulture;
        foreach (var line in Rows.Split('\n'))
        {
            var c = line.Trim('\r').Split('|');
            if (c.Length < 12) continue;
            float F(int i) => float.Parse(c[i], inv);
            if (c[1].StartsWith("WALL "))
                yield return new Row { wall = true, room = c[0], name = c[1].Substring(5), x = F(3), z = F(4), bx = F(5), bz = F(6), model = c[7], note = c[11] };
            else
                yield return new Row { room = c[0], name = c[1], model = c[2], x = F(3), z = F(4), w = F(5), d = F(6), h = F(7), yaw = F(8), front = F(9), start = F(10), items = c[11] };
        }
    }

    static int Wall(Transform group, Row row, Func<Vector2, float> guess, IEnumerable<Transform> ours)
    {
        var vault = group.parent.Find("Vault and slab").GetComponent<MeshCollider>();
        var a = new Vector2(row.x, row.z);
        var end = new Vector2(row.bx, row.bz);
        float length = Vector2.Distance(a, end);
        int pieces = Mathf.CeilToInt(length / .7f);
        var wall = ColonyArt.Group(group, WallPrefix + row.room + " " + row.name);
        var direction = new Vector3(end.x-a.x, 0, end.y-a.y);
        for (int i=0; i<pieces; i++)
        {
            Vector2 mid = Vector2.Lerp(a, end, (i+.5f)/pieces);
            float bottom = Floor(mid, guess, ours) - .02f;
            float top = float.NegativeInfinity;
            foreach (float offset in new[] { .04f,.5f,.96f })
            {
                Vector2 point = Vector2.Lerp(a, end, (i+offset)/pieces);
                var ray = new Ray(new Vector3(point.x, bottom+.4f, point.y), Vector3.up);
                if (vault.Raycast(ray, out var hit, 35f)) top = Mathf.Max(top, hit.point.y);
            }
            if (float.IsNegativeInfinity(top)) throw new InvalidOperationException("No vault above " + wall.name + " at " + mid);
            top += .08f;
            var panel = ColonyArt.Box(wall, "벽체 " + (i+1), Vector3.zero,
                new Vector3(WallThickness,top-bottom,length/pieces+.008f),ColonyArt.Surface(row.model));
            panel.transform.SetPositionAndRotation(new Vector3(mid.x,(bottom+top)/2,mid.y),Quaternion.LookRotation(direction));
            panel.isStatic = true;
        }
        return 0;
    }

    // 소품을 받침면 위(없으면 가구 앞 바닥)에 칸을 나눠 하나씩 놓는다. 반환 (받침면 개수, 바닥 개수).
    static (int, int) Smallware(Transform group, Transform mount, Row row, float floorY, Func<Vector2, float> guess, IEnumerable<Transform> ours)
    {
        var names = new List<string>();
        foreach (var pair in row.items.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split(':');
            if (!Smalls.ContainsKey(kv[0])) throw new InvalidOperationException("No size for small item " + kv[0]);
            names.AddRange(Enumerable.Repeat(kv[0], int.Parse(kv[1], CultureInfo.InvariantCulture)));
        }
        if (names.Count == 0) return (0, 0);

        var rotation = Quaternion.Euler(0, row.yaw, 0);
        Vector3 right = rotation * Vector3.right, forward = rotation * Vector3.forward, centre = new Vector3(row.x, floorY, row.z);
        float fx = names.Max(n => Smalls[n].size.x) + .03f, fz = names.Max(n => Smalls[n].size.z) + .03f, fy = names.Max(n => Smalls[n].size.y);
        int cols = Mathf.Max(1, Mathf.FloorToInt(row.w * .85f / fx)), rows = Mathf.Max(1, Mathf.FloorToInt(row.d * .8f / fz));

        // 받침면 찾기용 임시 충돌체: 가구 메시 그대로.
        var probes = new List<MeshCollider>();
        if (row.start > 0)
            foreach (var mf in mount.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; probes.Add(mc); }
        Physics.SyncTransforms();
        int surface = 0, floor = 0;
        bool inside = false;   // 받침면이 가구 전체 상자 충돌체 안쪽(침대 아래층·선반 단)인가
        var box = mount.GetComponent<BoxCollider>();
        float boxTop = box ? mount.TransformPoint(box.center + Vector3.up * box.size.y * .5f).y : float.MaxValue;
        var spots = new List<(Vector3 bottom, string name)>();
        var deferred = new List<int>();
        try
        {
            for (int k = 0; k < names.Count; k++)
            {
                int slot = k % (cols * rows), layer = k / (cols * rows);
                float u = ((slot % cols) + .5f) / cols - .5f, v = ((slot / cols) + .5f) / rows - .5f;
                var p = centre + right * (u * row.w * .85f) + forward * (v * row.d * .8f);
                if (probes.Count > 0)
                {
                    var hit = Physics.RaycastAll(p + Vector3.up * row.start, Vector3.down, row.start + .1f, ~0, QueryTriggerInteraction.Ignore)
                        .Where(h => h.normal.y > .7f && h.collider is MeshCollider m && probes.Contains(m))
                        .OrderBy(h => h.distance).FirstOrDefault();
                    if (hit.collider && hit.point.y > floorY + .05f)
                    {
                        spots.Add((new Vector3(p.x, hit.point.y + layer * fy, p.z), names[k]));
                        if (hit.point.y < boxTop - .05f) inside = true;
                        surface++;
                        continue;
                    }
                }
                deferred.Add(spots.Count); spots.Add((Vector3.zero, names[k]));   // 바닥 줄로 미룸
            }
        }
        finally
        {
            // 소품은 처음부터 물리로 놓이므로, 상자 충돌체 안에 놓이면 시작하자마자 튕겨 나간다.
            // 그런 가구는 상자 대신 실제 메시 충돌체를 남겨 받침면 그대로 받친다.
            if (inside && box) Object.DestroyImmediate(box);
            else foreach (var mc in probes) Object.DestroyImmediate(mc);
            Physics.SyncTransforms();
        }

        // 받침면이 없는 소품: 가구 앞(국소 Z 부호 front) 바닥에 폭 방향 한 줄, 넘치면 바깥으로 한 줄 더.
        int perRow = Mathf.Max(1, Mathf.FloorToInt(row.w / fx));
        float side = row.front == 0 ? 1f : Mathf.Sign(row.front);
        for (int k = 0; k < deferred.Count; k++)
        {
            int col = k % perRow, line = k / perRow, count = Mathf.Min(perRow, deferred.Count - line * perRow);
            var p = centre + right * ((col - (count - 1) * .5f) * fx) + forward * side * (row.d * .5f + .12f + fz * (line + .5f));
            float y = Floor(new Vector2(p.x, p.z), guess, ours);
            spots[deferred[k]] = (new Vector3(p.x, y, p.z), spots[deferred[k]].name);
            floor++;
        }

        foreach (var (bottom, name) in spots)
        {
            var (size, model) = Smalls[name];
            HabitatHandProps.Place(group, name, bottom, row.yaw, size, model);
        }
        return (surface, floor);
    }

    // 예상 바닥 높이 근처에서 위를 향한 면 중 예상값에 가장 가까운 것을 바닥으로 본다. (가구 상판을 바닥으로 착각하지 않게)
    static float Floor(Vector2 xz, Func<Vector2, float> guess, IEnumerable<Transform> ours)
    {
        float g = guess(xz);
        var hit = Physics.RaycastAll(new Vector3(xz.x, g + 1.2f, xz.y), Vector3.down, 2.6f, ~0, QueryTriggerInteraction.Ignore)
            .Where(h => h.normal.y > .75f && !ours.Any(o => h.transform.IsChildOf(o)))
            .OrderBy(h => Mathf.Abs(h.point.y - g)).FirstOrDefault();
        if (!hit.collider || Mathf.Abs(hit.point.y - g) > .6f)
            throw new InvalidOperationException($"No floor near ({xz.x:F2}, {xz.y:F2}), expected y {g:F2}");
        return hit.point.y;
    }

    // 통로 중심선에서 가장 가까운 점의 높이.
    static float AlongY(Vector3[] points, Vector2 xz)
    {
        float best = float.MaxValue, y = points[0].y;
        for (int i = 0; i < points.Length - 1; i++)
        {
            Vector2 a = new Vector2(points[i].x, points[i].z), b = new Vector2(points[i + 1].x, points[i + 1].z), ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(xz - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            float d = (a + ab * t - xz).sqrMagnitude;
            if (d < best) { best = d; y = Mathf.Lerp(points[i].y, points[i + 1].y, t); }
        }
        return y;
    }
}
