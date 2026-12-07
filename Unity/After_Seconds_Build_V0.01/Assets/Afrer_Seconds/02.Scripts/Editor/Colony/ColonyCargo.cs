using System;
using System.Collections.Generic;
using UnityEngine;

// Editor-only passage dressing. Call after the shell has built this section's floor collider.
public static class ColonyCargo
{
    const string Library = "Assets/Afrer_Seconds/05.Model/Props/";
    const float LaneRadius = 1.30f;
    const float OuterLane = .85f;
    const float RailInset = .20f;
    const float MaxLength = 1.88f;

    sealed class Load
    {
        public readonly string label, first, second;
        public Load(string label, string first, string second)
        {
            this.label = label;
            this.first = Library + first + ".fbx";
            this.second = Library + second + ".fbx";
        }
    }

    static readonly Load Linen = new Load("Linen returns", "Common/CFD_LinenHamper", "B5/SF_LinenReturnCart");
    static readonly Load Meals = new Load("Meal dispatch", "B5/OD_SealedMealCart", "B5/RD_MealTransportCart");
    static readonly Load Samples = new Load("Specimen transfer", "B3/BRL_BR_B3_LoadedTransferCart_LOD1", "B3/BL_BS_SampleRack_1_LOD1");
    static readonly Load Files = new Load("Archive transfer", "Common/P04_RecordsCabinet_B5_L0", "B5/SF_ArchiveCaseRack");
    static readonly Load Servers = new Load("Server exchange", "B3/BL_BS_ServerRack_1_LOD1", "B3/BS_ArchiveUPS");
    static readonly Load Plant = new Load("Maintenance supply", "B2/VA_SD_CylinderTrolley", "B2/BC_ToolTrolley");
    static readonly Load Freight = new Load("Freight staging", "B5/OD_PalletLoad_0", "B5/RD_SealedSupplyCrates");
    static readonly Load Salvage = new Load("Factory salvage", "1F/FD_PartsRack", "1F/FD_CrateLoad_B");
    static readonly Load Security = new Load("Security stores", "B4/FL_BX_EquipmentCaseRack_LOD1", "B5/SC_GearLockers");

    static Load ForRoom(string id)
    {
        switch (id)
        {
            case "F": return Salvage;
            case "H02": case "H09": case "W01": case "W02": case "W03": case "P03": return Meals;
            case "H01": case "H03": case "H04": case "H05": case "H06": case "H07": case "H08": case "H10":
            case "W04": case "W05": case "W06": case "W08": case "P09": return Linen;
            case "X01": case "R01": case "R02": case "R03": case "R04": case "W07": return Samples;
            case "R05": case "R06": case "R08": case "R09": case "C06": return Files;
            case "R07": case "C04": case "P06": return Servers;
            case "P04": case "P05": case "P07": case "P08": case "P10": return Plant;
            case "C01": case "C02": case "C03": case "C05": return Security;
            default: return Freight;
        }
    }

    sealed class Route
    {
        public readonly Vector3[] points, right;
        public readonly float[] distance;
        public readonly float half, startClear, endClear;
        public float Length => distance[distance.Length - 1];

        public Route(ColonyLink link, bool gateStart, bool gateEnd)
        {
            points = link.points;
            half = link.half;
            startClear = gateStart ? 5f : 4f;
            endClear = gateEnd ? 5f : 4f;
            right = new Vector3[points.Length];
            distance = new float[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 tangent = points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Max(0, i - 1)];
                right[i] = Vector3.Cross(Vector3.up, tangent).normalized;
                if (i > 0)
                    distance[i] = distance[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            }
        }

        public void Sample(float station, out Vector3 center, out Vector3 across)
        {
            int i = 1;
            while (i < distance.Length - 1 && distance[i] < station) i++;
            float t = Mathf.InverseLerp(distance[i - 1], distance[i], station);
            center = Vector3.Lerp(points[i - 1], points[i], t);
            across = Vector3.Lerp(right[i - 1], right[i], t).normalized;
        }
    }

    // Test the whole horizontal projection, including the overhang of a tilted load on a ramp.
    // Keeping the expanded rectangle away from the two polylines also protects the inside of bends.
    static bool Touches(Bounds rectangle, Vector3 a, Vector3 b, float margin)
    {
        a.y = b.y = rectangle.center.y;
        rectangle.Expand(new Vector3(margin * 2, 0, margin * 2));
        if (rectangle.Contains(a) || rectangle.Contains(b)) return true;
        Vector3 delta = b - a;
        return delta.sqrMagnitude > .000001f &&
               rectangle.IntersectRay(new Ray(a, delta.normalized), out float hit) && hit <= delta.magnitude;
    }

    static bool Fits(Route route, Bounds sizeInFrame, Vector3 foot, Quaternion heading, int side, bool bypass)
    {
        Quaternion inverse = Quaternion.Inverse(heading);
        Vector3 Local(Vector3 p) => inverse * (p - foot);
        for (int i = 0; i < route.points.Length; i++)
        {
            Vector3 p = route.points[i];
            Vector3 rail = route.right[i] * (side * route.half);
            if (i == 0 || i == route.points.Length - 1)
            {
                float clear = i == 0 ? route.startClear : route.endClear;
                if (Touches(sizeInFrame, Local(p - rail), Local(p + rail), clear)) return false;
            }
            if (i == 0) continue;
            Vector3 prev = route.points[i - 1];
            Vector3 prevRail = route.right[i - 1] * (side * route.half);
            if (Touches(sizeInFrame, Local(prev), Local(p), LaneRadius) ||
                Touches(sizeInFrame, Local(prev + prevRail), Local(p + rail), RailInset + (bypass ? OuterLane : 0)))
                return false;
        }
        return true;
    }

    static Bounds Envelope(Vector3 size, Quaternion rotation)
    {
        var box = new Bounds(Vector3.zero, Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3((i & 1) == 0 ? -.5f : .5f, (i & 2) == 0 ? 0f : 1f, (i & 4) == 0 ? -.5f : .5f);
            box.Encapsulate(rotation * Vector3.Scale(size, corner));
        }
        return box;
    }

    static bool Place(Transform bay, string path, string label, Route route, MeshCollider floor,
                      float station, int side, float height, bool bypass, List<Bounds> placed)
    {
        float outer = route.half - (bypass ? OuterLane + .31f : .36f);
        const float inner = LaneRadius + .18f;
        if (outer - inner < .42f) return false;

        // The common importer centers the bottom of the visible mesh and fits the collision box.
        var item = ColonyArt.Model(bay, path, Vector3.zero, 0, Vector3.up * height, label);
        try
        {
            var collider = item.GetComponent<BoxCollider>();
            if (!collider || collider.isTrigger)
                throw new InvalidOperationException("Expected a fitted solid box on cargo: " + path);
            Vector3 size = collider.size;
            bool turn = size.x > size.z;
            float width = Mathf.Min(size.x, size.z);
            float length = Mathf.Max(size.x, size.z);
            float scale = Mathf.Min(1f, (outer - inner) / width, MaxLength / length);
            if (size.y * scale < 1.10f) return false;

            route.Sample(station, out Vector3 center, out Vector3 across);
            Vector3 forward = Vector3.Cross(across, Vector3.up);
            if (forward.sqrMagnitude < .5f) return false;
            float offset = bypass ? inner + width * scale * .5f : outer - width * scale * .5f;
            Vector3 probe = center + across * (side * offset) + Vector3.up * .85f;
            if (!floor.Raycast(new Ray(probe, Vector3.down), out var hit, 1.7f) || hit.normal.y < .70f)
                return false;

            Quaternion heading = Quaternion.LookRotation(forward);
            Quaternion pose = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, hit.normal), hit.normal);
            pose *= Quaternion.Euler(0, (turn ? 90 : 0) + (side < 0 ? 180 : 0), 0);
            size *= scale;
            if (!Fits(route, Envelope(size, Quaternion.Inverse(heading) * pose), hit.point, heading, side, bypass))
                return false;
            Bounds world = Envelope(size, pose);
            world.center += hit.point;
            foreach (Bounds other in placed)
                if (world.Intersects(other)) return false;

            item.transform.localScale *= scale;
            item.transform.SetPositionAndRotation(hit.point, pose);
            placed.Add(world);
            item = null;
            return true;
        }
        finally
        {
            if (item) UnityEngine.Object.DestroyImmediate(item);
        }
    }

    public static void Dress(Transform tunnel, ColonyLink link, bool gateStart, bool gateEnd)
    {
        var previous = tunnel.Find("Cargo lay-bys");
        if (link.half < 2.35f || link.points == null || link.points.Length < 2)
        {
            if (previous) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            return;
        }
        var route = new Route(link, gateStart, gateEnd);
        float usable = route.Length - route.startClear - route.endClear;
        if (usable < 2.5f)
        {
            if (previous) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            return;
        }

        var floor = tunnel.GetComponentInChildren<MeshCollider>();
        if (!floor) throw new InvalidOperationException("Build the passage floor before cargo: " + tunnel.name);
        Physics.SyncTransforms();
        var root = ColonyArt.Group(tunnel, "Cargo lay-bys");
        try
        {
            Fill(root, link, route, floor, gateStart, gateEnd, usable);
        }
        catch
        {
            UnityEngine.Object.DestroyImmediate(root.gameObject);
            throw;
        }
        if (previous) UnityEngine.Object.DestroyImmediate(previous.gameObject);
        if (root.childCount == 0) UnityEngine.Object.DestroyImmediate(root.gameObject);
    }

    static void Fill(Transform root, ColonyLink link, Route route, MeshCollider floor,
                     bool gateStart, bool gateEnd, float usable)
    {
        var placed = new List<Bounds>();
        int seed = 0;
        foreach (char ch in link.a + link.b) seed = (seed * 31 + ch) % 997;
        int side = (seed % 2 == 0 ? 1 : -1) * (gateStart ? -1 : 1);
        int count = Mathf.Max(1, Mathf.FloorToInt((usable + 2f) / 7.0f));
        float cell = usable / count;
        for (int i = 0; i < count; i++)
        {
            float station = route.startClear + (i + .5f) * cell;
            bool nearA = gateEnd || (!gateStart && station < route.Length * .5f);
            Load load = ForRoom(nearA ? link.a : link.b);
            // Every approach to the factory shares its retired stock; internal routes can mix loads by endpoint.
            if (link.a == "F" || link.b == "F") load = Salvage;
            var bay = ColonyArt.Group(root, load.label + " " + (i + 1));
            bool bypass = route.half >= 3.45f && (seed + i) % 3 != 0;
            route.Sample(station, out Vector3 center, out Vector3 across);
            bay.position = center + across * (side * (bypass ? 1.85f : route.half - .75f));
            bool pair = cell >= 5.7f;
            float shift = pair ? 1.22f : 0;
            bool first = Place(bay, load.first, "Staged load", route, floor, station - shift, side, 1.52f, bypass, placed);
            if (pair || !first)
                Place(bay, load.second, "Companion load", route, floor, station + shift, side, 1.30f, bypass, placed);
            if (bay.childCount > 0) side = -side;
            else UnityEngine.Object.DestroyImmediate(bay.gameObject);
        }
    }
}
