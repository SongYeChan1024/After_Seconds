// Editor builder: furnishes the holding block (H01-H10) and staff living block (W01-W08)
// with existing project models. Entry point is ColonyLiving.Furnish; placement, fitting and
// body colliders come from ColonyArt. Fixture index follows the fixtures order in
// as_domes_3d9d158e core.json (H rooms) and life.json (W rooms).
using System;
using UnityEditor;
using UnityEngine;

public static class ColonyLiving
{
    // Existing model paths (relative to the project root).
    const string Props = "Assets/Afrer_Seconds/05.Model/Props/";
    const string Env = "Assets/Afrer_Seconds/05.Model/Environment/";

    // Habitat variant carries its own shell collision segments, so ColonyArt does not add a solid box over the pod.
    const string HabitatPod = "Assets/Afrer_Seconds/04.Prefabs/Environment/ObservationPod_Habitat.prefab";
    const string PodFloorPart = "ObservationPod_WhiteBase";
    const string MealPass = Props + "Colony/MealPass/MealPass.fbx";
    const string PickupCup = "Assets/Afrer_Seconds/04.Prefabs/Items/MetalCup.prefab";
    const string FoodHatch = Env + "B5/DualFoodHatch_Visual.fbx";
    // MealPass native size (x width, y height, z depth) and its fold-down ledge top, both in model
    // units measured by the main session; the ledge faces +Z with its tip at z = +0.474.
    static readonly Vector3 MealPassNative = new Vector3(0.708f, 1.0f, 0.9481f);
    static readonly Vector3 MealPassFit = new Vector3(1.1f, 1.1f, 0.82f);
    static readonly Vector3 MealPassLedge = new Vector3(0f, 0.347f, 0.38f);

    const string IsolationBed = Props + "B5/S1_IsolationBed.prefab";
    const string IsolationBunk = Props + "B5/P01_IsolationBunk.prefab";
    const string LivingBedA = Props + "B5/RD_LivingBed.fbx";
    const string LivingBedB = Props + "B5/SF_LivingBed.fbx";
    const string StaffBunk = Props + "B1/BL_StaffBunk.fbx";
    const string MedicalBed = Props + "B5/RD_MedicalBed.fbx";
    const string BedLinen = Props + "B5/BedLinen.prefab";
    const string PrivacyCurtain = Props + "B5/RD_PrivacyCurtain.fbx";

    const string MealTray = Props + "B5/MealTray.fbx";
    const string MealTraySet = Props + "B5/MealTraySet.prefab";
    const string MealCart = Props + "B5/RD_MealTransportCart.fbx";
    const string SealedMealCart = Props + "B5/OD_SealedMealCart.fbx";
    const string MealAssembly = Props + "B5/RD_MealAssemblyIsland.fbx";
    const string MealPrep = Props + "B5/RD_MealPreparation.fbx";
    const string MealRegen = Props + "B5/OD_MealRegenerationCabinet.fbx";
    const string TrayDishwasher = Props + "B5/RD_TrayDishwasher.fbx";
    const string ServingCounter = Props + "B1/BL_ServingCounter.fbx";
    const string DiningSet = Props + "B1/BL_DiningSet.fbx";
    const string Dining0 = Props + "B1/DP_Dining_0.fbx";
    const string Dining1 = Props + "B1/DP_Dining_1.fbx";
    const string KitchenCounter = Props + "1F/F1_KitchenCounter.fbx";

    const string MetalCup = Props + "B5/Pickup_MetalCup.fbx";
    const string Spoon = Props + "B5/Pickup_Spoon.fbx";
    const string WaterBottle = Props + "B5/Pickup_WaterBottle.fbx";
    const string Slippers = Props + "B5/S1_Slippers.prefab";
    const string TabletopKit = Props + "B5/S1_TabletopKit.prefab";
    const string HygieneKit = Props + "B5/S1_HygieneKit.prefab";
    const string PersonalBox = Props + "B5/S1_PersonalBox.prefab";

    const string WaitingBench = Props + "B5/RD_WaitingBench.fbx";
    const string WallBench = Props + "1F/F1_Bench.fbx";
    const string VideoWall = Props + "B5/SC_VideoWall.fbx";
    const string SupplyRack = Props + "B5/RD_SupplyRack.fbx";
    const string HygieneShelf = Props + "B5/S1_HygieneShelf.prefab";
    const string LivingDesk = Props + "B5/S1_LivingDesk.prefab";
    const string SmallDesk = Props + "B5/LivingDesk.prefab";
    const string BriefingTable = Props + "B5/SF_BriefingTable.fbx";
    const string TaskChair = Props + "B5/SC_TaskChair.fbx";
    const string PersonalLocker = Props + "B5/S1_PersonalLocker.prefab";
    const string StaffLocker = Props + "B5/RD_PersonalLocker.fbx";
    const string GearLocker = Props + "1F/F1_Locker.fbx";
    const string WallCabinet = Props + "Common/P02_WallStorageCabinet.prefab";
    const string LoungeSofa = Props + "B1/BL_LoungeSofa.fbx";

    const string DoubleSink = Props + "B5/RD_DoubleWashSink.fbx";
    const string SanitaryBasin = Props + "B5/RD_SanitaryBasin.fbx";
    const string LaundryMachine = Props + "B1/BL_LaundryMachine.fbx";
    const string LinenRack = Props + "B5/RD_LinenRack.fbx";
    const string LinenCart = Props + "B5/RD_LinenReturnCart.fbx";
    const string LinenHamper = Props + "Common/CFD_LinenHamper.prefab";

    const string MedicationCabinet = Props + "B5/RD_MedicationCabinet.fbx";
    const string ExaminationLight = Props + "B5/RD_ExaminationLight.fbx";
    const string VitalMonitor = Props + "B5/S1_VitalMonitor.prefab";

    static readonly Vector3 TraySize = new Vector3(0.42f, 0f, 0.32f);
    static readonly Vector3 CupSize = new Vector3(0.09f, 0.11f, 0f);
    static readonly Vector3 SpoonSize = new Vector3(0.2f, 0f, 0f);

    public static void Furnish(string room, string kind, string label, int index, Transform anchor)
    {
        if (anchor == null) throw new ArgumentNullException(nameof(anchor));
        switch (room)
        {
            case "H01": H01(index, label, anchor); return;
            case "H02": H02(index, label, anchor); return;
            case "H03": H03(index, label, anchor); return;
            case "H04": H04(index, label, anchor); return;
            case "H05": H05(index, label, anchor); return;
            case "H06": H06(index, label, anchor); return;
            case "H07": H07(index, label, anchor); return;
            case "H08": H08(index, label, anchor); return;
            case "H09": H09(index, label, anchor); return;
            case "H10": H10(index, label, anchor); return;
            case "W01": W01(index, label, anchor); return;
            case "W02": W02(index, label, anchor); return;
            case "W03": W03(index, label, anchor); return;
            case "W04": W04(index, label, anchor); return;
            case "W05": W05(index, label, anchor); return;
            case "W06": W06(index, label, anchor); return;
            case "W07": W07(index, label, anchor); return;
            case "W08": W08(index, label, anchor); return;
        }
        Fallback(kind, label, anchor);
    }

    // ---------------- Holding block ----------------
    static void H01(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: M(a, WaitingBench, 0, 0, 0, V(2.2f, 0, 0.7f), label);
                    M(a, Slippers, -0.6f, 0.55f, 10, V(0.3f, 0, 0.3f), label + "_Shoes"); return;
            case 1: M(a, VideoWall, 0, 0, 0, V(1.6f, 1.1f, 0), label); return;
            case 2: var r = M(a, HygieneShelf, 0, 0, 0, V(1.0f, 1.6f, 0.45f), label);
                    On(a, r, PersonalBox, -0.2f, 0, V(0.3f, 0, 0.25f), label + "_TicketBox"); return;
        }
        Fallback(null, label, a);
    }

    static void H02(int i, string label, Transform a)
    {
        if (i >= 0 && i <= 2)
        {
            // Three group tables: same set, different tray count and angle to avoid a copied look.
            var t = M(a, DiningSet, 0, 0, i * 7 - 7, V(2.4f, 0, 1.6f), label);
            int trays = 2 + i;
            for (int k = 0; k < trays; k++)
                On(a, t, MealTray, -0.75f + k * 0.5f, k % 2 == 0 ? -0.22f : 0.22f, TraySize, label + "_Tray" + k, k % 2 == 0 ? 0 : 180);
            On(a, t, MetalCup, 0.85f, 0.1f, CupSize, label + "_Cup");
            On(a, t, Spoon, -0.95f, -0.05f, SpoonSize, label + "_Spoon", 35);
            return;
        }
        if (i == 3)
        {
            var c = M(a, ServingCounter, 0, 0, 0, V(2.6f, 0, 0.8f), label);
            On(a, c, MealTraySet, -0.5f, 0, V(0.6f, 0, 0.4f), label + "_TrayStack");
            On(a, c, MealTraySet, 0.5f, 0, V(0.6f, 0, 0.4f), label + "_TrayStack2");
            return;
        }
        Fallback(null, label, a);
    }

    static void H03(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: Bed(a, IsolationBed, label, 0, true); return;
            case 1: Bed(a, LivingBedA, label, 180, false); return;
            case 2: M(a, LinenRack, 0, 0, 0, V(1.0f, 1.7f, 0.45f), label); return;
            case 3: OpenWindow(a, label, 1.8f, 1.6f, 0.9f); return;
        }
        Fallback(null, label, a);
    }

    static void H04(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: Bed(a, LivingBedB, label, 0, true); return;
            case 1: Bed(a, IsolationBed, label, 180, false); return;
            case 2: var d = M(a, LivingDesk, 0, 0, 0, V(1.4f, 0, 0.6f), label);
                    On(a, d, BedLinen, 0, 0, V(0.7f, 0, 0.5f), label + "_FoldedQuilt"); return;
            case 3: M(a, PersonalLocker, 0, 0, 0, V(0.9f, 1.9f, 0.55f), label); return;
        }
        Fallback(null, label, a);
    }

    static void H05(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: Bed(a, LivingBedA, label, 0, true); return;
            case 1: Bed(a, LivingBedA, label, 0, false); return;
            case 2: M(a, HygieneShelf, 0, 0, 0, V(0.9f, 1.2f, 0.4f), label);
                    M(a, Slippers, 0.15f, 0.45f, -8, V(0.3f, 0, 0.3f), label + "_Shoes"); return;
        }
        Fallback(null, label, a);
    }

    // S-03 single pod: the player's first view, so it carries the most lived-in detail.
    static void H06(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0:
            {
                var pod = M(a, HabitatPod, 0, 0, 0, V(3.4f, 0, 3.4f), label);
                float floor = PartTop(a, pod, PodFloorPart, 0.25f);
                // Bed sits on the pod floor, offset from the hatch side so the tray path stays clear.
                var bed = Mf(a, IsolationBed, 0.35f, floor, -0.1f, 0, V(0.9f, 0, 1.95f), label + "_Bed");
                On(a, bed, BedLinen, 0, 0.25f, V(0.82f, 0, 1.3f), label + "_Bedding", 2);
                On(a, bed, BedLinen, 0.02f, -0.72f, V(0.55f, 0, 0.32f), label + "_Pillow", -4);
                Mf(a, Slippers, -0.35f, floor, 0.55f, 74, V(0.3f, 0, 0.3f), label + "_Slippers");
                Mf(a, PersonalBox, -0.25f, floor, -0.85f, 12, V(0.36f, 0, 0.28f), label + "_PersonalBox");
                Mf(a, WaterBottle, -0.55f, floor, -0.35f, 0, V(0.08f, 0.25f, 0), label + "_WaterBottle");
                Mf(a, MetalCup, -0.62f, floor, -0.2f, 0, CupSize, label + "_Cup");
                return;
            }
            case 1:
            {
                // Meal pass-through: new VARCO cabinet when the main session has imported it, else the B5 hatch.
                bool hasPass = AssetDatabase.LoadAssetAtPath<GameObject>(MealPass) != null;
                var host = hasPass
                    ? M(a, MealPass, 0, 0, 0, MealPassFit, label)
                    : M(a, FoodHatch, 0, 0, 0, V(1.0f, 0, 0.6f), label);
                if (hasPass)
                {
                    // Fold-down front shelf measured on the native model; scale it by the same uniform fit.
                    float s = Mathf.Min(MealPassFit.x / MealPassNative.x, MealPassFit.y / MealPassNative.y, MealPassFit.z / MealPassNative.z);
                    var ledge = MealPassLedge * s;
                    // The automatic full-height bounds would cover the tray, the cup and the opening.
                    var cabinet = host.GetComponent<BoxCollider>();
                    cabinet.center = V(0, .5f, -.15f) * s;
                    cabinet.size = V(MealPassNative.x, 1f, .648f) * s;
                    var support = ColonyArt.Group(host.transform, "FoldDownShelfSupport");
                    var shelf = support.gameObject.AddComponent<BoxCollider>();
                    shelf.center = V(0, MealPassLedge.y - .009f, .321f) * s;
                    shelf.size = V(.53f, .018f, .305f) * s;
                    ColonyArt.Model(a, MealTray, ledge + V(-.067f, 0, 0), 0, V(.29f, 0, .17f), label + "_PodTray");
                    HatchCup(a, ledge + V(.16f, 0, 0));
                    return;
                }
                Ledge(a, host, MealTray, -0.08f, 0, TraySize, label + "_PodTray", 0);
                if (!MainSurface(host, out var fallbackTop))
                    throw new InvalidOperationException("Missing meal hatch surface");
                foreach (var part in host.GetComponentsInChildren<Renderer>())
                    fallbackTop.Encapsulate(part.bounds);
                var fallbackPoint = a.InverseTransformPoint(fallbackTop.center + Vector3.up * fallbackTop.extents.y) + V(.16f, 0, 0);
                var fallbackShelf = ColonyArt.Group(host.transform, "FoldDownShelfSupport", fallbackPoint);
                var fallbackCollider = fallbackShelf.gameObject.AddComponent<BoxCollider>();
                fallbackCollider.center = Vector3.down * .01f;
                fallbackCollider.size = V(.16f, .02f, .13f);
                HatchCup(a, fallbackPoint);
                Ledge(a, host, Spoon, 0.02f, 0.02f, SpoonSize, label + "_Spoon", 28);
                return;
            }
            case 2: OpenWindow(a, label, 2.4f, 2.1f, 0.95f); return;
        }
        Fallback(null, label, a);
    }

    static void H07(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: M(a, DoubleSink, -0.7f, 0, 0, V(1.3f, 0, 0.6f), label);
                    M(a, DoubleSink, 0.7f, 0, 0, V(1.3f, 0, 0.6f), label + "_Second"); return;
            case 1: var s = M(a, HygieneShelf, 0, 0, 0, V(1.0f, 1.6f, 0.45f), label);
                    On(a, s, HygieneKit, 0.15f, 0, V(0.4f, 0, 0.3f), label + "_Towels"); return;
            case 2: M(a, LinenHamper, 0, 0, 0, V(0.7f, 0, 0.55f), label); return;
        }
        Fallback(null, label, a);
    }

    static void H08(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: M(a, HabitatAssetKit.Kit + "MedicalBed_Soft.fbx", 0, 0, 0, V(1.0f, 0, 2.2f), label);
                    M(a, VitalMonitor, 0.85f, -0.7f, -20, V(0.5f, 1.5f, 0), label + "_Monitor"); return;
            case 1: var b = M(a, HabitatAssetKit.Kit + "MedicalBed_Soft.fbx", 0, 0, 0, V(1.0f, 0, 2.2f), label);
                    On(a, b, BedLinen, 0, 0.3f, V(0.8f, 0, 0.6f), label + "_FoldedSheet"); return;
            case 2: M(a, PrivacyCurtain, 0, 0, 0, V(2.0f, 1.9f, 0), label); return;
            case 3: var d = M(a, SmallDesk, 0, 0, 0, V(0.8f, 0, 0.5f), label);
                    On(a, d, MetalCup, -0.15f, 0, CupSize, label + "_Cup");
                    On(a, d, WaterBottle, 0.15f, 0.05f, V(0.08f, 0.25f, 0), label + "_WaterBottle"); return;
        }
        Fallback(null, label, a);
    }

    static void H09(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: var t = M(a, MealAssembly, 0, 0, 0, V(2.2f, 0, 1.0f), label);
                    On(a, t, MealTraySet, -0.5f, 0, V(0.6f, 0, 0.4f), label + "_Trays");
                    On(a, t, MealTray, 0.55f, 0.05f, TraySize, label + "_PodShare"); return;
            case 1: var r = M(a, SupplyRack, 0, 0, 0, V(1.4f, 1.9f, 0.5f), label);
                    On(a, r, MealTraySet, 0, 0, V(0.6f, 0, 0.4f), label + "_EmptyTrays"); return;
            case 2: M(a, SealedMealCart, 0, 0, 0, V(0.8f, 0, 1.2f), label); return;
        }
        Fallback(null, label, a);
    }

    static void H10(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: M(a, LaundryMachine, 0, 0, 0, V(0.8f, 0, 0.8f), label); return;
            case 1: var d = M(a, LivingDesk, 0, 0, 0, V(1.6f, 0, 0.7f), label);
                    On(a, d, BedLinen, -0.3f, 0, V(0.7f, 0, 0.5f), label + "_Quilt");
                    On(a, d, BedLinen, 0.4f, 0.05f, V(0.6f, 0, 0.45f), label + "_Quilt2", 8); return;
            case 2: M(a, LinenCart, 0, 0, 0, V(0.8f, 0, 1.2f), label); return;
            case 3: M(a, LinenRack, 0, 0, 0, V(1.4f, 1.8f, 0.5f), label); return;
        }
        Fallback(null, label, a);
    }

    // ---------------- Staff living block ----------------
    static void W01(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: StaffTable(a, Dining0, label, 3); return;
            case 1: StaffTable(a, Dining1, label, 2); return;
            case 2: var c = M(a, ServingCounter, 0, 0, 0, V(3.0f, 0, 0.8f), label);
                    On(a, c, MealTraySet, -0.8f, 0, V(0.6f, 0, 0.4f), label + "_TrayStack");
                    On(a, c, MealTray, 0.4f, 0, TraySize, label + "_CoveredTray"); return;
            case 3: var b = M(a, SanitaryBasin, 0, 0, 0, V(0.8f, 0, 0.5f), label);
                    On(a, b, MetalCup, 0.25f, 0, CupSize, label + "_Cup"); return;
            case 4: M(a, WallBench, 0, 0, 0, V(2.4f, 0, 0.5f), label); return;
        }
        Fallback(null, label, a);
    }

    static void W02(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: M(a, MealRegen, 0, 0, 0, V(1.2f, 1.9f, 0.8f), label); return;
            case 1: M(a, MealPrep, 0, 0, 0, V(1.6f, 0, 0.9f), label); return;
            case 2: var k = M(a, KitchenCounter, 0, 0, 0, V(2.4f, 0, 0.8f), label);
                    On(a, k, MealTray, -0.5f, 0, TraySize, label + "_Tray");
                    On(a, k, Spoon, 0.4f, 0.1f, SpoonSize, label + "_Ladle", 70); return;
            case 3: var c = M(a, MealCart, 0, 0, 0, V(0.8f, 0, 1.3f), label);
                    On(a, c, MealTraySet, 0, 0, V(0.6f, 0, 0.4f), label + "_CoveredTrays"); return;
        }
        Fallback(null, label, a);
    }

    static void W03(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: M(a, TrayDishwasher, 0, 0, 0, V(2.4f, 0, 0.9f), label); return;
            case 1: M(a, DoubleSink, 0, 0, 0, V(1.4f, 0, 0.6f), label); return;
            case 2: var b = M(a, PersonalBox, 0, 0, 0, V(0.5f, 0, 0.4f), label);
                    On(a, b, Spoon, -0.05f, 0, SpoonSize, label + "_Spoon", 20);
                    On(a, b, Spoon, 0.05f, 0.03f, SpoonSize, label + "_Spoon2", -40); return;
        }
        Fallback(null, label, a);
    }

    static void W04(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: StaffBed(a, label, 0); return;
            case 1: StaffBed(a, label, 180); return;
            case 2: M(a, StaffLocker, 0, 0, 0, V(1.2f, 1.9f, 0.5f), label); return;
            case 3: var t = M(a, SmallDesk, 0, 0, 0, V(1.0f, 0, 0.6f), label);
                    M(a, TaskChair, 0, 0.6f, 180, V(0.55f, 0, 0.55f), label + "_Chair");
                    On(a, t, TabletopKit, 0, 0, V(0.5f, 0, 0.3f), label + "_Belongings"); return;
        }
        Fallback(null, label, a);
    }

    static void W05(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: StaffBed(a, label, 0);
                    M(a, PrivacyCurtain, 0, -0.65f, 0, V(2.1f, 1.9f, 0), label + "_Curtain"); return;
            case 1: Bed(a, LivingBedB, label, 0, false);
                    M(a, PrivacyCurtain, 0.65f, 0, 90, V(2.1f, 1.9f, 0), label + "_Curtain"); return;
            case 2: M(a, GearLocker, 0, 0, 0, V(1.0f, 1.9f, 0.5f), label); return;
            case 3: M(a, LoungeSofa, 0, 0, 0, V(1.8f, 0, 0.8f), label); return;
        }
        Fallback(null, label, a);
    }

    static void W06(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: M(a, DoubleSink, -0.7f, 0, 0, V(1.3f, 0, 0.6f), label);
                    M(a, SanitaryBasin, 0.7f, 0, 0, V(0.8f, 0, 0.5f), label + "_Basin"); return;
            case 1: M(a, LaundryMachine, -0.45f, 0, 0, V(0.8f, 0, 0.8f), label);
                    M(a, LaundryMachine, 0.45f, 0, 0, V(0.8f, 0, 0.8f), label + "_Second"); return;
            case 2: M(a, LinenHamper, 0, 0, 0, V(0.7f, 0, 0.55f), label); return;
        }
        Fallback(null, label, a);
    }

    static void W07(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: M(a, MedicalBed, 0, 0, 0, V(1.0f, 0, 2.2f), label);
                    M(a, ExaminationLight, -0.8f, 0.3f, 0, V(0.6f, 2.0f, 0), label + "_ExamLight"); return;
            case 1: M(a, MedicationCabinet, 0, 0, 0, V(1.2f, 1.9f, 0.5f), label); return;
            case 2: M(a, SanitaryBasin, 0, 0, 0, V(0.8f, 0, 0.5f), label); return;
        }
        Fallback(null, label, a);
    }

    static void W08(int i, string label, Transform a)
    {
        switch (i)
        {
            case 0: M(a, LoungeSofa, 0, 0, 0, V(2.2f, 0, 0.9f), label); return;
            case 1: M(a, VideoWall, 0, 0, 0, V(1.8f, 1.1f, 0), label); return;
            case 2: var t = M(a, BriefingTable, 0, 0, 0, V(1.2f, 0, 0.7f), label);
                    On(a, t, MetalCup, -0.2f, 0.05f, CupSize, label + "_Cup"); return;
            case 3: M(a, WallCabinet, 0, 0, 0, V(1.0f, 1.8f, 0.45f), label); return;
        }
        Fallback(null, label, a);
    }

    // ---------------- Local helpers ----------------
    static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

    static void HatchCup(Transform anchor, Vector3 supportPoint)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PickupCup);
        var cup = (GameObject)PrefabUtility.InstantiatePrefab(asset, anchor);
        var shape = cup.GetComponent<BoxCollider>();
        cup.name = "H06_MealPass_MetalCup";
        cup.transform.localPosition = supportPoint + Vector3.up * (shape.size.y * .5f - shape.center.y + .001f);
        cup.AddComponent<ColonyPickupHatchCup>();
        PrefabUtility.RecordPrefabInstancePropertyModifications(cup);
        PrefabUtility.RecordPrefabInstancePropertyModifications(cup.transform);
    }

    static GameObject M(Transform a, string path, float x, float z, float yaw, Vector3 size, string label)
        => ColonyArt.Model(a, path, new Vector3(x, 0f, z), yaw, size, label);

    // Same as M but with an explicit floor height (used inside the raised pod base).
    static GameObject Mf(Transform a, string path, float x, float y, float z, float yaw, Vector3 size, string label)
        => ColonyArt.Model(a, path, new Vector3(x, y, z), yaw, size, label);

    // Puts a small item on the host's main horizontal surface. The surface is the renderer with
    // the largest footprint (mattress, table top, counter), so headboards and backs are ignored.
    static GameObject On(Transform a, GameObject host, string path, float dx, float dz, Vector3 size, string label, float yaw = 0f)
    {
        if (!MainSurface(host, out var surface)) return M(a, path, dx, dz, yaw, size, label);
        var c = a.InverseTransformPoint(surface.center);
        return ColonyArt.Model(a, path, new Vector3(c.x + dx, surface.max.y - a.position.y, c.z + dz), yaw, size, label);
    }

    // Like On, but prefers a child named like a ledge or shelf (meal pass-through cabinet).
    static GameObject Ledge(Transform a, GameObject host, string path, float dx, float dz, Vector3 size, string label, float yaw)
    {
        foreach (var r in host.GetComponentsInChildren<Renderer>())
        {
            string n = r.gameObject.name.ToLowerInvariant();
            if (!n.Contains("ledge") && !n.Contains("shelf") && !n.Contains("sill")) continue;
            var c = a.InverseTransformPoint(r.bounds.center);
            return ColonyArt.Model(a, path, new Vector3(c.x + dx, r.bounds.max.y - a.position.y, c.z + dz), yaw, size, label);
        }
        return On(a, host, path, dx, dz, size, label, yaw);
    }

    static bool MainSurface(GameObject host, out Bounds surface)
    {
        surface = default;
        float best = -1f;
        foreach (var r in host.GetComponentsInChildren<Renderer>())
        {
            var b = r.bounds;
            float area = b.size.x * b.size.z;
            if (area > best) { best = area; surface = b; }
        }
        return best > 0f;
    }

    // Top height (relative to the anchor) of a named part, e.g. the pod floor plate.
    static float PartTop(Transform a, GameObject host, string partName, float fallback)
    {
        foreach (var r in host.GetComponentsInChildren<Renderer>())
            if (r.gameObject.name == partName) return r.bounds.max.y - a.position.y;
        return fallback;
    }

    static void Bed(Transform a, string path, string label, float yaw, bool slippers)
    {
        M(a, path, 0, 0, yaw, V(1.0f, 0, 2.1f), label);
        if (slippers) M(a, Slippers, 0.7f, yaw == 0 ? 0.9f : -0.9f, yaw + 90, V(0.3f, 0, 0.3f), label + "_Shoes");
    }

    static void StaffBed(Transform a, string label, float yaw)
    {
        var b = M(a, StaffBunk, 0, 0, yaw, V(1.0f, 0, 2.1f), label);
        On(a, b, BedLinen, 0, 0, V(0.8f, 0, 0.6f), label + "_Bedding");
    }

    static void StaffTable(Transform a, string path, string label, int trays)
    {
        var t = M(a, path, 0, 0, 0, V(3.0f, 0, 1.6f), label);
        for (int k = 0; k < trays; k++)
            On(a, t, MealTray, -0.9f + k * 0.8f, k % 2 == 0 ? -0.22f : 0.22f, TraySize, label + "_Tray" + k, k % 2 == 0 ? 0 : 180);
        On(a, t, MetalCup, 1.2f, 0, CupSize, label + "_Cup");
    }

    // Observation or interior window: open centre with a slim steel frame and a thin base molding.
    // No dark glass mesh; an invisible blocker keeps people and thrown objects on their side.
    static void OpenWindow(Transform a, string label, float width, float height, float sill)
    {
        var steel = ColonyArt.Surface("steel");
        const float bar = 0.045f;
        float top = sill + height;
        float yc = sill + height * 0.5f;
        ColonyArt.Box(a, label + "_Head", V(0, top, 0), V(width + bar * 2f, bar, 0.08f), steel, false);
        ColonyArt.Box(a, label + "_PostL", V(-width * 0.5f - bar * 0.5f, yc, 0), V(bar, height, 0.08f), steel, false);
        ColonyArt.Box(a, label + "_PostR", V(width * 0.5f + bar * 0.5f, yc, 0), V(bar, height, 0.08f), steel, false);
        ColonyArt.Box(a, label + "_SillMolding", V(0, sill, 0.01f), V(width + bar * 2f, 0.035f, 0.12f), steel, false);
        ColonyArt.Box(a, label + "_BaseMolding", V(0, 0.05f, 0.015f), V(width + bar * 2f, 0.1f, 0.03f), steel, false);
        var blocker = ColonyArt.Group(a, label + "_Blocker", V(0, top * 0.5f, 0));
        var col = blocker.gameObject.AddComponent<BoxCollider>();
        col.size = V(width, top, 0.05f);
    }

    // Rooms or indices outside the table: place a representative existing model by kind.
    static void Fallback(string kind, string label, Transform a)
    {
        switch (kind)
        {
            case "bed": M(a, IsolationBunk, 0, 0, 0, V(1.0f, 0, 2.1f), label); return;
            case "table": M(a, LivingDesk, 0, 0, 0, V(1.4f, 0, 0.7f), label); return;
            case "shelf": case "rack": M(a, SupplyRack, 0, 0, 0, V(1.2f, 1.8f, 0.5f), label); return;
            case "locker": M(a, PersonalLocker, 0, 0, 0, V(0.9f, 1.9f, 0.55f), label); return;
            case "sink": M(a, SanitaryBasin, 0, 0, 0, V(0.8f, 0, 0.5f), label); return;
            case "cart": M(a, MealCart, 0, 0, 0, V(0.8f, 0, 1.2f), label); return;
            case "crate": M(a, LinenHamper, 0, 0, 0, V(0.7f, 0, 0.55f), label); return;
            case "bench": M(a, WaitingBench, 0, 0, 0, V(2.0f, 0, 0.6f), label); return;
            case "sofa": M(a, LoungeSofa, 0, 0, 0, V(2.0f, 0, 0.9f), label); return;
            case "screen": M(a, VideoWall, 0, 0, 0, V(1.6f, 1.0f, 0), label); return;
            case "window": OpenWindow(a, label, 2.0f, 1.4f, 0.9f); return;
            case "pod": M(a, HabitatPod, 0, 0, 0, V(3.4f, 0, 3.4f), label); return;
            case "vat": M(a, LaundryMachine, 0, 0, 0, V(0.8f, 0, 0.8f), label); return;
            case "oven": M(a, MealRegen, 0, 0, 0, V(1.2f, 1.9f, 0.8f), label); return;
            case "station": M(a, KitchenCounter, 0, 0, 0, V(2.0f, 0, 0.8f), label); return;
            case "conveyor": M(a, TrayDishwasher, 0, 0, 0, V(2.4f, 0, 0.9f), label); return;
        }
        throw new InvalidOperationException("ColonyLiving: no placement rule for fixture " + label + " (" + kind + ")");
    }
}
