using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Editor pass for fitted partition rooms. Uses actual scene furniture and existing prefab assets only.
public static class ColonyInteriorRefit
{
    const string Props = "Assets/Afrer_Seconds/05.Model/Props/";
    const string Done = "Interior refit complete";

    sealed class Support
    {
        public readonly string path, label;
        public readonly Vector3 size;
        public Support(string asset, string label, float width, float height, float depth)
        {
            path = Props + asset + ".fbx";
            this.label = label;
            size = new Vector3(width, height, depth);
        }
    }

    static readonly Support Bench = new Support("1F/F1_Bench", "Utility bench", 1.65f, 0.90f, 0.62f);
    static readonly Support Files = new Support("1F/F1_FileCabinet", "Filing drawers", 0.80f, 1.30f, 0.62f);
    static readonly Support Locker = new Support("1F/F1_Locker", "Assigned locker", 0.60f, 1.85f, 0.52f);
    static readonly Support Desk = new Support("B5/LivingDesk", "Writing surface", 1.48f, 0.84f, 0.77f);
    static readonly Support Counter = new Support("1F/F1_InspectionCounter", "Checking counter", 1.72f, 1.02f, 0.80f);
    static readonly Support Prep = new Support("1F/F1_KitchenCounter", "Clean prep counter", 1.64f, 0.94f, 0.74f);
    static readonly Support Shelf = new Support("B5/S1_HygieneShelf", "Supply shelf", 0.86f, 1.26f, 0.48f);
    static readonly Support Boots = new Support("B5/RD_BootDryingRack", "Boot drying stand", 1.04f, 1.10f, 0.56f);
    static readonly Support Linen = new Support("B4/FL_SF_LinenRack_LOD2", "Folded linen rack", 0.90f, 1.36f, 0.62f);
    static readonly Support Bed = new Support("B1/BL_StaffBunk", "Sleeping berth", 2.10f, 1.95f, 1.03f);
    static readonly Support Seat = new Support("B5/SC_TaskChair", "Operator seat", 0.68f, 1.16f, 0.70f);
    static readonly Support Queue = new Support("B5/RD_WaitingBench", "Waiting seat", 1.76f, 0.92f, 0.69f);
    static readonly Support Trolley = new Support("Common/LP_SampleTrolley", "Sample trolley", 0.85f, 1.03f, 0.60f);
    static readonly Support Instruments = new Support("B5/PC_SF_VitalCart", "Vitals trolley", 0.88f, 1.28f, 0.70f);
    static readonly Support Lamp = new Support("B5/RD_ExaminationLight", "Examination lamp", 0.74f, 1.80f, 0.68f);
    static readonly Support Cabinet = new Support("Common/LP_SampleColdCabinet", "Cold cabinet", 1.26f, 1.78f, 0.84f);
    static readonly Support Cage = new Support("1F/FD_ShippingCage", "Secured cage", 1.43f, 1.50f, 0.95f);
    static readonly Support Trial = new Support("B4/LC_TestChamberBench", "Test bench", 1.67f, 1.23f, 0.89f);
    static readonly Support Target = new Support("B4/PC_BO_CalibrationTarget", "Calibration target", 0.81f, 1.65f, 0.65f);
    static readonly Support Inlet = new Support("B4/PC_BX_SensorFittingStand", "Sensor fitting stand", 0.90f, 1.65f, 0.69f);
    static readonly Support Display = new Support("B5/TestMonitorStand", "Display stand", 1.04f, 1.61f, 0.68f);
    static readonly Support Panel = new Support("B4/PC_BF_InterpretationWall", "Status display", 1.16f, 0.76f, 0.20f);
    static readonly Support Cart = new Support("1F/FD_ToolCart", "Service cart", 0.96f, 1.05f, 0.62f);
    static readonly Support Supply = new Support("B4/FL_BX_SmallSupplyCart_LOD2", "Supply cart", 0.88f, 1.04f, 0.61f);
    static readonly Support Wash = new Support("B5/RD_DoubleWashSink", "Wash basin", 1.51f, 1.04f, 0.70f);
    static readonly Support Lab = new Support("B4/LC_SensorPrepBench", "Instrument bench", 1.38f, 1.17f, 0.78f);
    static readonly Support Record = new Support("B4/LC_SignalAnalysisBench", "Readout station", 1.52f, 1.19f, 0.80f);
    static readonly Support Power = new Support("B4/LC_DAQRack", "Instrument rack", 0.82f, 1.80f, 0.68f);
    static readonly Support Switch = new Support("1F/F1_Switchgear", "Local switchgear", 1.10f, 1.73f, 0.64f);
    static readonly Support Tool = new Support("B4/LC_ElectronicsBench", "Electronics bench", 1.52f, 1.20f, 0.76f);
    static readonly Support Parts = new Support("B4/FL_BX_EquipmentCaseRack_LOD2", "Spare parts rack", 1.28f, 1.58f, 0.72f);
    static readonly Support Gas = new Support("B5/PC_SF_MedicalGasStation", "Cylinder station", 0.88f, 1.51f, 0.65f);
    static readonly Support Truck = new Support("1F/F1_HandTruck", "Hand truck", 0.69f, 1.16f, 0.68f);
    static readonly Support Bin = new Support("B3/BS_SealedWasteStation", "Sealed collection point", 0.82f, 1.00f, 0.66f);
    static readonly Support Rack = new Support("B4/LC_AcquisitionCart", "Acquisition cart", 0.88f, 1.22f, 0.66f);
    static readonly Support Board = new Support("B1/BL_PresentationBoard", "Presentation board", 1.49f, 1.70f, 0.61f);
    static readonly Support Ppe = new Support("B3/BL_OD_CleanPPEDispenser_LOD2", "Protective wear dispenser", 0.84f, 1.56f, 0.53f);

    sealed class Station
    {
        public readonly string name;
        public readonly Support alternate;
        public readonly string[] donors;
        public Station(string name, Support alternate, params string[] donors)
        {
            this.name = name;
            this.alternate = alternate;
            this.donors = donors;
        }
    }

    sealed class Layout
    {
        public readonly Station primary, secondary;
        public readonly Support dock;
        // Audited equivalents that are already furnished in the same room.
        public readonly string[] duplicates;
        public Layout(Station primary, Station secondary, Support dock, params string[] duplicates)
        {
            this.primary = primary;
            this.secondary = secondary;
            this.dock = dock;
            this.duplicates = duplicates;
        }
    }

    static readonly Dictionary<string, Layout> Layouts = new Dictionary<string, Layout>
    {
        { "H01", new Layout(new Station("SR_CredentialStation", Counter), new Station("RD_WaitingBench", Queue), Files) },
        { "H02", new Layout(new Station("OD_SealedMealInspection", Prep), new Station("Meal tray", Prep), Prep) },
        { "H03", new Layout(new Station("S1_IsolationBed", Bed), new Station("RD_PersonalLocker", Locker), Locker) },
        { "H04", new Layout(new Station("P01_IsolationBunk", Bed, "RD_LivingBed"), new Station("RD_BootDryingRack", Boots), Locker) },
        { "H05", new Layout(new Station("S1_LivingDesk", Desk), new Station("S1_HygieneShelf", Shelf), Shelf) },
        { "H06", new Layout(new Station("B5_IsolationMonitoringConsole", Record), new Station("S1_VitalMonitor", Instruments), Shelf) },
        { "H07", new Layout(new Station("RD_CompactToilet", Wash), new Station("BL_ShowerCubicle", Wash), Shelf) },
        { "H08", new Layout(new Station("RD_VitalCart", Instruments), new Station("RD_ExaminationLight", Lamp), Instruments) },
        { "H09", new Layout(new Station("RD_MealPreparation", Prep), new Station("OD_MealRegenerationCabinet", Cabinet), Prep) },
        { "H10", new Layout(new Station("RD_LinenReturnCart", Linen), new Station("SF_LinenRack", Shelf, "RD_LinenRack"), Linen, "BL_LaundryMachine") },
        { "X01", new Layout(new Station("BX_SubjectCheckIn", Inlet, "BO_TrialControlConsole", "BX_OperatorIsland"), new Station("BX_TimingReferenceTower", Target), Rack) },
        { "W01", new Layout(new Station("SF_MealTransportCart", Supply), new Station("SF_WaitingBench", Queue), Prep) },
        { "W02", new Layout(new Station("RD_MealAssemblyIsland", Prep, "SF_MealAssemblyIsland"), new Station("SF_ColdStorage", Cabinet), Prep) },
        { "W03", new Layout(new Station("SF_TrayDishwasher", Prep, "RD_TrayDishwasher"), new Station("RD_SanitaryBasin", Supply, "SF_LinenReturnCart"), Bin) },
        { "W04", new Layout(new Station("BL_StaffBunk", Bed), new Station("SF_PersonalLocker", Locker), Shelf) },
        { "W05", new Layout(new Station("BL_StaffBunk", Bed, "SF_LivingBed"), new Station("SF_PrivacyCurtain", Shelf), Locker, "RD_PersonalLocker") },
        { "W06", new Layout(new Station("SF_DoubleWashSink", Wash, "RD_DoubleWashSink"), new Station("BL_SanitaryCubicle", Wash), Linen) },
        { "W07", new Layout(new Station("SF_TransferNurseDesk", Instruments), new Station("SF_MedicalSterilizer", Supply), Instruments, "RD_MedicalBed", "SF_MedicationCabinet") },
        { "W08", new Layout(new Station("SF_BriefingTable", Desk, "RD_LivingDesk"), new Station("SC_TaskChair", Seat), Desk) },
        { "R01", new Layout(new Station("SR_CredentialStation", Counter), new Station("RD_PPEDispenser", Ppe, "OD_CleanPPEDispenser"), Ppe) },
        { "R02", new Layout(new Station("CP_LabBench", Lab, "CP_DrawerBench"), new Station("ID_FlowCytometer", Lab, "ID_PipetteWorkstation"), Trolley) },
        { "R03", new Layout(new Station("BS_PackingBench", Counter, "BS_AccessionBench"), new Station("BR_B3_LoadedTransferCart", Trolley, "BR_B3_SterileTrayRack"), Lab) },
        { "R04", new Layout(new Station("P06_SampleFreezer", Cabinet, "BS_ColdCabinet", "BS_DeepFreezer", "ID_CryoDrawerBank"), new Station("Props_GasCylinderRack", Gas), Trolley) },
        { "R05", new Layout(new Station("ID_SlideScanner", Lab), new Station("BF_InterpretationWall", Display), Files, "BX_DualReviewStation") },
        { "R06", new Layout(new Station("LB_RecordWorkstation", Desk, "BL_ResearchDesk"), new Station("P04_RecordsCabinet", Files, "SC_RecordArchive"), Files) },
        { "R07", new Layout(new Station("SC_UPSRack", Switch, "BS_ArchiveUPS"), new Station("LB_DAQRack", Power, "BS_ServerRack_2", "BS_ServerRack_1"), Rack) },
        { "R08", new Layout(new Station("SF_SR_EvidenceCabinet", Files, "SF_ArchiveCaseRack", "BF_RecordRack"), new Station("BF_CustodyTransferHatch", Counter), Files) },
        { "R09", new Layout(new Station("SF_BriefingTable", Desk), new Station("SC_TaskChair", Seat, "SF_TaskChair"), Board) },
        { "C01", new Layout(new Station("BX_GuardControlPost", Counter, "SC_OperatorDesk_A", "SC_OperatorDesk_B", "SC_IncidentReview"), new Station("B4_ObservationMonitorBank", Display, "SC_VideoWall"), Record) },
        { "C02", new Layout(new Station("F1_Scanner", Counter, "F1_InspectionCounter", "SR_CredentialStation"), new Station("F1_GateBarrier", Queue), Counter) },
        { "C03", new Layout(new Station("SF_SR_ShiftEquipment", Locker, "SC_GearLockers"), new Station("RD_BootDryingRack", Boots), Bench) },
        { "C04", new Layout(new Station("SF_SC_RadioDutyStation", Record, "SC_RadioDutyStation"), new Station("F1_RadioCabinet", Power), Power) },
        { "C05", new Layout(new Station("BX_ProjectileCabinet", Cage, "SR_EvidenceCabinet", "BX_EquipmentCaseRack"), new Station("BX_SafetyEquipment", Ppe), Cage) },
        { "C06", new Layout(new Station("SF_CentralOperatorDesk", Record, "SC_IncidentReview", "SC_OperatorDesk_B"), new Station("SF_CentralVideoWall", Panel), Files, "SC_OperatorDesk_B") },
        { "P01", new Layout(new Station("OD_ReceivingInspection", Counter), new Station("P04_RecordsCabinet", Files), Truck) },
        { "P02", new Layout(new Station("BS_PackingBench", Counter), new Station("P11_CargoHandTruck", Truck), Truck) },
        { "P03", new Layout(new Station("OD_SealedMealInspection", Prep), new Station("OD_NutritionTransferCart", Supply), Supply, "OD_WarehouseRack_0") },
        { "P04", new Layout(new Station("BO_MotorServiceBench", Tool, "BC_MaintenanceBench"), new Station("PR_ToolCart", Cart, "BC_ToolTrolley"), Parts, "BM_MechanicalSparesRack") },
        { "P05", new Layout(new Station("BR_PlantConsole", Record), new Station("SC_TaskChair", Seat), Switch) },
        { "P06", new Layout(new Station("LB_ElectronicsBench", Tool), new Station("BC_ToolTrolley", Cart), Tool) },
        { "P07", new Layout(new Station("CP_WashBench", Wash), new Station("LP_SampleTrolley", Trolley), Trolley) },
        { "P08", new Layout(new Station("BM_MechanicalSparesRack", Parts), new Station("BX_SmallSupplyCart", Cart), Parts) },
        { "P09", new Layout(new Station("BX_CleanReturnCabinet", Shelf), new Station("BP_InstrumentTrolley", Trolley, "SF_LinenReturnCart"), Linen, "RD_SanitaryBasin") },
        { "P10", new Layout(new Station("OD_ContaminatedBagSealer", Bin, "BS_SealedWasteStation"), new Station("OD_ClosedPPEReturn", Ppe), Truck) },
    };

    static Transform[] Children(Transform group) =>
        group ? group.Cast<Transform>().ToArray() : Array.Empty<Transform>();

    static bool SimpleMount(Transform mount)
    {
        return mount && mount.childCount == 1 && PrefabUtility.IsAnyPrefabInstanceRoot(mount.GetChild(0).gameObject)
            && mount.GetComponentInChildren<MonoBehaviour>(true) == null
            && mount.GetComponentInChildren<Rigidbody>(true) == null
            && mount.GetComponentInChildren<Animator>(true) == null
            && mount.GetComponentInChildren<Light>(true) == null;
    }

    // Work in the mount frame. Rotating a Unity world AABB back into the room can double its width.
    static Bounds Envelope(Transform mount)
    {
        var bounds = new Bounds();
        bool any = false;
        void Include(Transform node, Bounds b)
        {
            var m = mount.worldToLocalMatrix * node.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var sign = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                var point = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, sign));
                if (any) bounds.Encapsulate(point);
                else { bounds = new Bounds(point, Vector3.zero); any = true; }
            }
        }
        foreach (var r in mount.GetComponentsInChildren<Renderer>())
            if (r.enabled) Include(r.transform, r.localBounds);
        foreach (var c in mount.GetComponentsInChildren<BoxCollider>())
            if (c.enabled && !c.isTrigger) Include(c.transform, new Bounds(c.center, c.size));
        return bounds;
    }

    static float FitScale(Vector3 space, Vector3 item)
    {
        if (item.x < .001f || item.y < .001f || item.z < .001f) return 0;
        return Mathf.Min(1f, space.x / item.x, space.y / item.y, space.z / item.z);
    }

    static Vector3 Foot(Bounds b) => new Vector3(b.center.x, b.min.y, b.center.z);

    // Both mounts are created by ColonyArt.Model. The model and its collider move as one,
    // with the new floor contact and every dimension inside the old slot.
    static void SeatAt(Transform item, Bounds b, Transform parent, Vector3 position,
        Quaternion orientation, Bounds space, float scale)
    {
        item.SetParent(parent, false);
        item.localRotation = orientation;
        item.localScale = Vector3.one * scale;
        item.localPosition = position + orientation * (Foot(space) - Foot(b) * scale);
    }

    static Transform SupportAt(Support kit, Transform parent, Vector3 pos, Quaternion yaw, Bounds space)
    {
        var obj = ColonyArt.Model(parent, kit.path, pos, 0, kit.size, kit.label).transform;
        var b = Envelope(obj);
        float scale = FitScale(space.size, b.size);
        // A trolley or a desk must remain usable. Decline a thin slot that would make a miniature.
        if (scale < .62f || b.size.y * scale < .40f)
        {
            Object.DestroyImmediate(obj.gameObject);
            return null;
        }
        SeatAt(obj, b, parent, pos, yaw, space, scale);
        return obj;
    }

    static long Triangles(Transform item)
    {
        long count = 0;
        foreach (var mf in item.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh || !mf.TryGetComponent<MeshRenderer>(out var r) || !r.enabled) continue;
            var m = mf.sharedMesh;
            for (int i = 0; i < m.subMeshCount; i++)
                if (m.GetTopology(i) == MeshTopology.Triangles) count += m.GetIndexCount(i) / 3;
        }
        return count;
    }

    sealed class Loose
    {
        public Transform mount;
        public readonly Transform bay;
        public readonly string model;
        public readonly Bounds bounds;
        public Loose(Transform m) { mount = m; bay = m.parent; model = m.name; bounds = Envelope(m); }
    }

    static List<Loose> ReadLoose(Transform room)
    {
        var result = new List<Loose>();
        foreach (string group in new[] { "Perimeter work bays", "Work islands" })
            foreach (var bay in Children(room.Find(group)))
                foreach (var item in Children(bay))
                    if (SimpleMount(item)) result.Add(new Loose(item));
        return result;
    }

    static HashSet<string> FixedAssets(Transform room)
    {
        var models = new HashSet<string>(StringComparer.Ordinal);
        foreach (string groupName in new[] { "Furnishings", "Work clusters" })
        {
            var group = room.Find(groupName);
            if (!group) continue;
            foreach (var t in group.GetComponentsInChildren<Transform>(true))
            {
                if (!PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
                var path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t);
                if (!string.IsNullOrEmpty(path)) models.Add(Path.GetFileNameWithoutExtension(path));
            }
        }
        return models;
    }

    static bool MoveExisting(Loose source, Transform slot, Bounds space, Support dock, bool exact)
    {
        var item = source.mount;
        if (!item || item.localScale != Vector3.one) return false;
        float scale = FitScale(space.size, source.bounds.size);
        Vector3 fitted = source.bounds.size * scale;
        if (scale < .15f || (!exact && (fitted.y < .60f || fitted.x < .38f || fitted.z < .18f))) return false;
        // A lit stand is still a workstation after its original equipment moves into a cubicle.
        if (source.bay.GetComponentInChildren<Light>() &&
            !SupportAt(dock, source.bay, item.localPosition, item.localRotation, source.bounds)) return false;
        SeatAt(item, source.bounds, slot.parent, slot.localPosition, slot.localRotation, space, scale);
        source.mount = null;
        Object.DestroyImmediate(slot.gameObject);
        if (source.bay.childCount == 0) Object.DestroyImmediate(source.bay.gameObject);
        return true;
    }

    static void ReplaceIfLighter(Transform slot, Support kit)
    {
        long original = Triangles(slot);
        if (original <= 900) return;
        var next = SupportAt(kit, slot.parent, slot.localPosition, slot.localRotation, Envelope(slot));
        if (!next) return;
        if (Triangles(next) < original)
            Object.DestroyImmediate(slot.gameObject);
        else
            Object.DestroyImmediate(next.gameObject);
    }

    public static void Apply(Transform room, ColonyRoom plan)
    {
        if (!Layouts.TryGetValue(plan.id, out var layout)) return;
        var interior = room.Find("Interior rooms");
        if (!interior || interior.childCount == 0)
            throw new InvalidOperationException("Build partitions before refitting " + plan.id);
        var markerParent = interior.GetChild(0).Find("Partition");
        if (!markerParent) throw new InvalidOperationException("Missing partition in " + plan.id);
        if (markerParent.Find(Done)) return;

        var loose = ReadLoose(room);
        var fixedModels = FixedAssets(room);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var bay in Children(interior))
        {
            foreach (var slot in Children(bay))
            {
                var station = slot.name == layout.primary.name ? layout.primary :
                              slot.name == layout.secondary.name ? layout.secondary : null;
                // Older saved night-shift cubicles use a single bed in place of the authored bunk.
                if (plan.id == "W05" && slot.name == "SF_LivingBed") station = layout.primary;
                // H02 trays are placed at the measured height of their actual inspection counters.
                if (station == null || plan.id == "H02" || slot.name == "SF_PrivacyCurtain" ||
                    slot.localPosition.y > .25f || !SimpleMount(slot)) continue;
                bool hero = seen.Add(station.name);
                var space = Envelope(slot);
                bool adopted = loose.Any(d => d.mount && d.model == station.name &&
                    MoveExisting(d, slot, space, layout.dock, true));
                // RD and SF versions of these paired fixtures serve the identical working role.
                if (!adopted && (station.name.StartsWith("RD_", StringComparison.Ordinal) ||
                                 station.name.StartsWith("SF_", StringComparison.Ordinal)))
                {
                    string counterpart = (station.name[0] == 'R' ? "SF_" : "RD_") + station.name.Substring(3);
                    if (Array.IndexOf(station.donors, counterpart) >= 0)
                        adopted = loose.Any(d => d.mount && d.model == counterpart &&
                            MoveExisting(d, slot, space, layout.dock, true));
                }
                if (adopted || hero) continue;

                foreach (var compatible in station.donors)
                {
                    adopted = loose.Any(d => d.mount && d.model == compatible &&
                        MoveExisting(d, slot, space, layout.dock, false));
                    if (adopted) break;
                }
                // Sleeping cubicles retain an actual bed at every original bed position.
                if (!adopted && station.alternate != Bed) ReplaceIfLighter(slot, station.alternate);
            }
        }

        // Only loose mounts can be retired. Keep anchored gameplay, floor fixtures, complete clusters
        // and task lights. An unclaimed unique station stays where the room designer placed it.
        var kept = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var d in loose)
        {
            if (!d.mount) continue;
            kept.TryGetValue(d.model, out int n);
            bool anchored = fixedModels.Contains(d.model) || seen.Contains(d.model) ||
                            Array.IndexOf(layout.duplicates, d.model) >= 0;
            int keep = anchored ? 0 : 1;
            if (d.model == "BL_DiningSet") keep = 2;
            if (n < keep) { kept[d.model] = n + 1; continue; }
            ReplaceIfLighter(d.mount, layout.dock);
        }

        ColonyArt.Group(markerParent, Done);
    }
}
