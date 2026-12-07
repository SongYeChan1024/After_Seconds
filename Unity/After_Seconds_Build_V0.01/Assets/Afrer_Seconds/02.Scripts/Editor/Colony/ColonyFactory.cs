using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class ColonyFactory
{
    private const string Art = "Assets/Afrer_Seconds/05.Model/";
    private const string Environment = Art + "Environment/1F/";
    private const string Props = Art + "Props/1F/";
    private const uint FactoryLightLayer = 1u << 7;

    public static void Build(Transform room, float radiusX, float radiusZ, Vector3 approach, Vector3 outside)
    {
        approach.y = outside.y = 0f;
        Vector3 span = outside - approach;
        if (radiusX <= 0f || radiusZ <= 0f || span.sqrMagnitude < 1f)
            throw new ArgumentException("Factory bounds must include two distinct doorways.");

        Transform hall = Child(room, "F_FactoryHall", (approach + outside) * .5f);
        hall.localRotation = Quaternion.LookRotation(span.normalized, Vector3.up);
        Vector3 across = hall.localRotation * Vector3.right;
        float halfWidth = Mathf.Sqrt(Mathf.Pow(radiusX * across.x, 2f) + Mathf.Pow(radiusZ * across.z, 2f));
        float halfLength = span.magnitude * .5f;
        const float eave = 5.3f;

        // Both end walls meet the exact layout anchors. The apron and first interior slab share the same grade.
        Block(hall, "Worn floor", 0, -.19f, 0, halfWidth * 2 + .4f, .38f, halfLength * 2 + .35f, "Floor");
        EndWall(hall, -halfLength, halfWidth, eave, 2.45f);
        EndWall(hall, halfLength, halfWidth, eave, 2.65f);
        SideWalls(hall, halfWidth, halfLength, eave);
        Roof(hall, halfWidth, halfLength, eave);
        DressHall(hall, radiusX, radiusZ, halfWidth, halfLength);
        Transform yard = Child(hall, "F_Exterior", Vector3.forward * halfLength);
        Terrain land = Exterior(yard);
        MeshCollider grade = GroundAroundHall(hall, halfWidth, halfLength, land);
        DressOutsideWalls(hall, halfWidth, halfLength, grade);
        YardPerimeter(hall, land, grade, yard.Find("Gravel yard").GetComponent<BoxCollider>());
        Lighting(hall, halfWidth, halfLength);
    }

    private static void EndWall(Transform hall, float z, float halfWidth, float top, float halfDoor)
    {
        halfDoor = Mathf.Min(halfDoor, halfWidth * .58f);
        const float lintel = 3.4f;
        float wing = halfWidth - halfDoor;
        foreach (int sign in new[] { -1, 1 })
        {
            float x = sign * (halfDoor + wing * .5f);
            Block(hall, "Spalled end wall", x, top * .5f, z, wing, top, .35f, "Concrete");
            Block(hall, "Jamb channel", sign * (halfDoor + .07f), lintel * .5f, z, .14f, lintel, .45f, "Corrosion");
        }
        Block(hall, "Door head", 0, (top + lintel) * .5f, z, halfDoor * 2, top - lintel, .35f, "Concrete");
        Block(hall, "Header angle", 0, lintel + .09f, z, halfDoor * 2 + .45f, .18f, .46f, "Steel");
    }

    private static void SideWalls(Transform hall, float w, float l, float top)
    {
        int bays = Mathf.Max(3, Mathf.RoundToInt(2f * l / 5f));
        float step = l * 2 / bays;
        foreach (int side in new[] { -1, 1 })
        {
            float x = w * side;
            for (int i = 0; i < bays; i++)
            {
                float z = -l + (i + .5f) * step;
                // One texture repeat per wall bay keeps form marks and aggregate at the scale of the window.
                ColonyArt.Box(hall, "Weathered formwork bay", new Vector3(x, 1.09f, z),
                    new Vector3(.31f, 2.22f, step), ColonyFinish.Get("Formwork", 5));
                Block(hall, "Patchy plaster spandrel", x, (top + 3.95f) * .5f, z, .27f, top - 3.95f, step, "Plaster");
                Block(hall, "Exposed foundation course", x + side * .06f, .18f, z, .31f, .64f, step - .032f, "FallenConcrete", false);
                float opening = step * .59f;
                float pier = (step - opening) * .5f;
                foreach (int end in new[] { -1, 1 })
                    Block(hall, "Window pier", x, 3.075f, z + end * (opening + pier) * .5f, .31f, 1.75f, pier, "Concrete");
                Block(hall, "Iron sill", x, 2.22f, z, .42f, .10f, opening, "Corrosion", false);
                Block(hall, "Sash transom", x, 3.13f, z, .10f, .055f, opening, "Steel", false);
                for (int pane = 0; pane < 3; pane++)
                {
                    float pz = z + (pane - 1) * opening / 3;
                    if (pane > 0)
                        Block(hall, "Sash mullion", x, 3.075f, pz - opening / 6, .09f, 1.75f, .05f, "Corrosion", false);
                    if ((i + pane + (side > 0 ? 1 : 0)) % 3 == 0)
                        continue;
                    Block(hall, "Surviving upper glass", x, 3.54f, pz, .024f, .75f, opening / 3 - .06f, "Glass", false);
                }
                if (side == 1 && i == bays * 2 / 3)
                {
                    var sash = Block(hall, "F04 Broken sash", x - .08f, 2.87f, z,
                        .06f, 1.13f, .05f, "Steel", false);
                    sash.transform.localRotation = Quaternion.Euler(23, 0, 0);
                }
                Block(hall, "Riveted column", x - side * .18f, top * .5f, z - step * .5f, .22f, top, .23f, "Steel");
            }
        }
    }

    private static void Roof(Transform hall, float w, float l, float y)
    {
        Transform mount = Child(hall, "F_TornCorrugatedRoof", Vector3.up * y);
        GameObject metal = Model(mount, Environment, "AE_C01_Roof", "Torn sheets and exposed fasteners",
            Vector3.zero, 0, new Vector3(w * 2, 0, l * 2), false);
        // The source roof belonged to a differently proportioned bay. Stretch its envelope, keeping its torn mesh.
        Bounds b = BoundsIn(mount, metal);
        metal.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
        mount.localScale = new Vector3((w * 2 + .75f) / b.size.x, 1f, (l * 2 + .85f) / b.size.z);
        // The source is a pitched sheet roof. Close the end-wall triangles below its ridge.
        const int sheets = 21;
        float sheetWidth = 2 * w / sheets;
        foreach (int end in new[] { -1, 1 })
        {
            for (int i = 0; i < sheets; i++)
            {
                float x = -w + (i + .5f) * sheetWidth;
                float h = .14f + .84f * b.size.y * (1 - Mathf.Abs(x) / w);
                ColonyArt.Box(hall, "Gable infill sheet", new Vector3(x, y + h * .5f - .04f, end * l),
                    new Vector3(sheetWidth + .012f, h, .12f), ColonyFinish.Get("Roof", 5), false);
            }
        }
        for (int i = 0; i < 4; i++)
        {
            float z = Mathf.Lerp(-l + .35f, l - .35f, i / 3f);
            Block(hall, "Truss bottom flange", 0, y - .19f, z, 2 * w, .065f, .28f, "Steel", false);
            Block(hall, "Truss web", 0, y - .02f, z, 2 * w, .31f, .085f, "Corrosion", false);
        }
    }

    private static void DressHall(Transform hall, float radiusX, float radiusZ, float w, float l)
    {
        // SVG percentages use right/down; Unity uses +X/-Z. The shell itself is rotated to meet the doors.
        Vector3 Plan(float x, float down)
        {
            return hall.InverseTransformPoint(hall.parent.TransformPoint(new Vector3(x * radiusX, 0, -down * radiusZ)));
        }
        float hallYaw = hall.localEulerAngles.y;
        MeshCollision(Model(hall, Environment, "AE_C01_CollapsePile", "F01 Collapse debris", Plan(-.4f, -.25f),
            20 - hallYaw, new Vector3(w * .66f, 1.35f, l * .72f), false));
        GameObject belt = Model(hall, Props, "FD_ConveyorLong", "F02 Stalled conveyor",
            Plan(.35f, -.35f), -15 - hallYaw, new Vector3(w * .64f, 1.4f, l * .62f));
        Bounds beltBounds = BoundsIn(hall, belt);
        Transform nest = Child(hall, "Nest on idle belt", new Vector3(beltBounds.center.x, beltBounds.max.y, beltBounds.center.z));
        for (int i = 0; i < 14; i++)
        {
            float a = i * 360f / 14f;
            Vector3 twig = Quaternion.Euler(0, a, 0) * Vector3.forward * (.115f + .018f * (i % 2));
            GameObject strand = Block(nest, "Dry twig", twig.x, .012f + .007f * (i % 3), twig.z,
                .12f, .012f, .012f, "Wood", false);
            strand.transform.localRotation = Quaternion.Euler(i % 3 * 5f, a + 12f, 7f);
        }
        Model(nest, Environment, "WD_GrassC", "Dried lining", Vector3.zero, 11, new Vector3(.25f, .09f, .23f), false);
        Transform crate = Child(hall, "F03 Empty crate", Plan(-.30f, .45f));
        crate.localRotation = Quaternion.Euler(0, -hallYaw, 0);
        var pallet = Model(crate, Props, "FD_PalletStack", "Broken pallet", Vector3.zero, 0, new Vector3(1.65f, .25f, 1.5f));
        float palletTop = BoundsIn(crate, pallet).max.y;
        Block(crate, "Crate base", 0, palletTop + .06f, 0, 1.36f, .12f, 1.0f, "Wood");
        for (int slat = 0; slat < 3; slat++)
        {
            float y = palletTop + .21f + slat * .21f;
            foreach (int s in new[] { -1, 1 })
            {
                Block(crate, "Box end plank", 0, y, s * .49f, 1.37f, .19f, .06f, "Wood");
                Block(crate, "Box side plank", s * .65f, y, 0, .06f, .19f, .94f, "Wood");
            }
        }
        Model(hall, Props, "PR_CableReel", "Abandoned cable drum", new Vector3(w * .72f, 0, l * .53f),
            67, new Vector3(1.3f, 1.3f, 1.25f));
        Model(hall, Props, "PR_ToolCart", "Tool trolley below broken window", Plan(.45f, .30f),
            -9, new Vector3(1.05f, 1.10f, .70f));

        // The roller bed feeds the press from the dispatch end; the low bin catches cutoffs at its side.
        var pressBay = Child(hall, "Retired press line", new Vector3(-w * .60f, 0, l * .06f));
        Model(pressBay, Props, "PR_Press", "Power press with idle controls", Vector3.zero, 82f,
            new Vector3(3.70f, 4.10f, 2.65f));
        Model(pressBay, Props, "F1_ConveyorShort", "Disconnected feed rollers",
            new Vector3(.08f, 0, 3.98f), 90f, new Vector3(3.20f, 1.05f, 1.56f));
        Model(pressBay, Props, "F1_ScrapBin", "Offcut hopper", new Vector3(2.67f, 0, .80f),
            -9f, new Vector3(1.45f, .92f, 1.15f));
    }

    private static Terrain Exterior(Transform yard)
    {
        const float yardLength = 76f;
        Block(yard, "Gravel yard", 0, -.48f, yardLength * .5f, 100f, .90f, yardLength, "Earth");
        Block(yard, "Level loading apron", 0, -.09f, 4.6f, 9f, .18f, 9.4f, "FallenConcrete");
        Terrain land = Landscape(yard);
        string[] stones = { "WD_RockA", "WD_RockB", "WD_RockC" };
        string[] shrubs = { "WD_ShrubA", "WD_ShrubB", "WD_ShrubC", "WD_GrassB", "WD_GrassD" };
        var rng = new System.Random(711);
        for (int i = 0; i < 68; i++)
        {
            float z = 3f + (float)rng.NextDouble() * 67f;
            float x = (i % 2 == 0 ? -1 : 1) * (4.6f + (float)rng.NextDouble() * 33f);
            float size = .35f + (float)rng.NextDouble() * 1.2f;
            bool rock = i % 5 == 0;
            if (rock) size *= 2.3f;
            string source = rock ? stones[(i / 5) % stones.Length] : shrubs[i % shrubs.Length];
            Vector3 pos = YardSurface(yard, land, x, z);
            GameObject plantOrRock = Model(yard, Environment, source, source, pos, rng.Next(360), new Vector3(size, 0, size), false);
            if (rock) MeshCollision(plantOrRock);
        }
        MeshCollision(Model(yard, Environment, "AE_ExteriorProcessRuins", "Disused process tanks", YardSurface(yard, land, -30, 38),
            -21, new Vector3(20, 9, 13), false));
        Model(yard, Props, "PR_Forklift", "Abandoned forklift", YardSurface(yard, land, 7.2f, 7.4f),
            103, new Vector3(3.8f, 2.5f, 2.6f));
        LoadingStand(yard, land);
        Model(yard, Environment, "AE_DeadTrees", "Wind-bent trunks", YardSurface(yard, land, 24, 40),
            -32, new Vector3(16, 6.5f, 12), false);
        return land;
    }

    private static void LoadingStand(Transform yard, Terrain land)
    {
        var stand = Child(yard, "Retired loading stand", YardSurface(yard, land, 9f, 2.90f));
        // These two open hoist frames straddle the stock. Only the steelwork should stop the player.
        var frame = Model(stand, Art + "Environment/B2/", "CD_S01_MaintenanceGantry", "Twin chain hoists",
            Vector3.zero, 0, new Vector3(8.35f, 3.70f, 4.95f), false);
        MeshCollision(frame);
        foreach (var renderer in frame.GetComponentsInChildren<MeshRenderer>())
        {
            var mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i].name == "B4O_Coat") mats[i] = MaterialFor("Green");
                else if (mats[i].name == "B4O_Steel") mats[i] = MaterialFor("Corrosion");
            }
            renderer.sharedMaterials = mats;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        Model(stand, Props, "F1_ShippingCage", "Empty return cage under the far hook",
            new Vector3(2.81f, 0, .65f), -4f, new Vector3(2.02f, 2.23f, 1.94f));
        var pallet = Model(stand, Props, "P12_SteelPallet", "Steel skid under the near hook",
            new Vector3(-2.81f, 0, -.42f), 5f, new Vector3(1.82f, .24f, 1.52f));
        MeshCollision(pallet);
        float skidTop = BoundsIn(stand, pallet).max.y;
        Model(stand, Props, "FD_LiftHoist", "Removed winch on the skid",
            new Vector3(-2.81f, skidTop, -.42f), 5f, new Vector3(1.54f, .62f, 1f));
    }

    // This is a one-sided ground surface, not a solid dirt block through the rising C02 tunnel.
    // Its rectangular hole ends inside the existing wall thickness; the OUT apron meets the same grade.
    private static MeshCollider GroundAroundHall(Transform hall, float w, float l, Terrain land)
    {
        var plan = ColonyBuilder.ReadPlan();
        var room = Array.Find(plan.rooms, r => r.id == "F");
        var tunnel = Array.Find(plan.links, edge => (edge.a == "C02" && edge.b == "F") || (edge.a == "F" && edge.b == "C02"));
        if (room == null || tunnel == null || tunnel.points == null || tunnel.points.Length < 2)
            throw new InvalidOperationException("Missing C02-F tunnel alignment in the colony plan.");
        var bore = Array.ConvertAll(tunnel.points,
            p => hall.InverseTransformPoint(hall.parent.TransformPoint(p - room.pos)));
        var xs = GroundAxis(w - .12f);
        var zs = GroundAxis(l - .12f);
        var vertices = new Vector3[xs.Count * zs.Count];
        var uv = new Vector2[vertices.Length];
        var triangles = new List<int>();
        for (int j = 0; j < zs.Count; j++)
        {
            for (int i = 0; i < xs.Count; i++)
            {
                int a = j * xs.Count + i;
                float x = xs[i], z = zs[j];
                float h = GroundHeight(hall, land, bore, tunnel.half, x, z, w, l);
                vertices[a] = new Vector3(x, h, z);
                uv[a] = new Vector2(x, z) * .28f;
                if (j == 0 || i == 0) continue;
                float mx = (x + xs[i - 1]) * .5f, mz = (z + zs[j - 1]) * .5f;
                if (Mathf.Abs(mx) < w - .12f && Mathf.Abs(mz) < l - .12f) continue;
                int b = a - 1, c = a - xs.Count, d = c - 1;
                triangles.Add(d); triangles.Add(b); triangles.Add(a);
                triangles.Add(d); triangles.Add(a); triangles.Add(c);
            }
        }

        const string meshName = "F_ExteriorGrade";
        var mesh = new Mesh { name = meshName, vertices = vertices, uv = uv, triangles = triangles.ToArray() };
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        string path = ColonyShell.MeshDir + "/" + meshName + ".asset";
        var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (saved)
        {
            EditorUtility.CopySerialized(mesh, saved);
            UnityEngine.Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(saved);
        }
        else { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
        var site = Child(hall, "F_ErodedFactorySite", Vector3.zero).gameObject;
        site.AddComponent<MeshFilter>().sharedMesh = saved;
        site.AddComponent<MeshRenderer>().sharedMaterial = MaterialFor("Earth");
        var surface = site.AddComponent<MeshCollider>();
        surface.sharedMesh = saved;
        return surface;
    }

    private static List<float> GroundAxis(float opening)
    {
        // Exact building-edge samples, fine increments over the tunnel, long reaches to a low horizon.
        float[] knots = { -300f, -65f, -opening, 0f, opening, 65f, 300f };
        var values = new List<float> { knots[0] };
        for (int i = 1; i < knots.Length; i++)
        {
            float a = knots[i - 1], b = knots[i];
            int steps = Mathf.CeilToInt((b - a) / (i == 1 || i == knots.Length - 1 ? 10f : 1.4f));
            for (int j = 1; j <= steps; j++) values.Add(Mathf.Lerp(a, b, (float)j / steps));
        }
        return values;
    }

    private static float GroundHeight(Transform hall, Terrain land, Vector3[] bore, float halfBore,
        float x, float z, float w, float l)
    {
        float wallDistance = Mathf.Max(0f, Mathf.Max(Mathf.Abs(x) - w, Mathf.Abs(z) - l));
        float roughness = Mathf.SmoothStep(0f, 1f, wallDistance / 14f);
        float near = Mathf.PerlinNoise(43 + x * .085f, 71 + z * .085f);
        float far = Mathf.PerlinNoise(16 + x * .014f, 37 + z * .014f);
        float ridge = Mathf.SmoothStep(0f, 1f, (wallDistance - 48f) / 102f);
        float height = -.14f + roughness * ((near - .5f) * .74f + (far - .48f) * 1.5f)
            + ridge * (3.3f + 9f * far);
        // Keep the old apron, yard and forward terrain visible. Fade the new ground beneath them.
        if (z >= l && z < l + 77f && Mathf.Abs(x) < 51f) height = Mathf.Min(height, -.16f);
        Vector3 p = hall.TransformPoint(new Vector3(x, 0f, z)) - land.GetPosition();
        Vector3 size = land.terrainData.size;
        float edge = Mathf.Min(Mathf.Min(p.x, size.x - p.x), Mathf.Min(p.z, size.z - p.z));
        if (edge > 0f)
        {
            float nativeHeight = land.GetPosition().y + land.terrainData.GetInterpolatedHeight(p.x / size.x, p.z / size.z) - hall.position.y;
            height = Mathf.Lerp(height, Mathf.Min(height, nativeHeight - .25f), Mathf.SmoothStep(0f, 1f, edge / 5f));
        }

        if (z > -l + halfBore + 10f) return height;
        // Cover every cross section across its full width. The original bore crown is 3.06 m above its floor.
        for (int i = 1; i < bore.Length; i++)
        {
            Vector3 a = bore[i - 1], b = bore[i];
            Vector2 axis = new Vector2(b.x - a.x, b.z - a.z);
            Vector2 offset = new Vector2(x - a.x, z - a.z);
            float t = Mathf.Clamp01(Vector2.Dot(offset, axis) / Mathf.Max(axis.sqrMagnitude, .0001f));
            float distance = (offset - axis * t).magnitude;
            float cover = 1f - Mathf.SmoothStep(0f, 1f, (distance - halfBore - 1.8f) / 7f);
            float top = Mathf.Lerp(a.y, b.y, t) + 4.42f;
            height = Mathf.Max(height, Mathf.Lerp(height, top, cover));
        }
        return height;
    }

    private static void DressOutsideWalls(Transform hall, float w, float l, MeshCollider grade)
    {
        // Sample the baked triangles, so wheels, weeds and rubble touch the grade on both sides.
        Physics.SyncTransforms();
        Vector3 Feet(float x, float z)
        {
            var from = hall.TransformPoint(new Vector3(x, 16, z));
            if (grade.Raycast(new Ray(from, Vector3.down), out RaycastHit hit, 35f))
                return hall.InverseTransformPoint(hit.point);
            throw new InvalidOperationException("Exterior furnishing missed factory ground at " + x + ", " + z);
        }
        foreach (int side in new[] { -1, 1 })
        {
            float x = side * (w + .36f);
            Block(hall, "Oxidised eaves channel", x, 5.26f, 0, .24f, .16f, l * 2, "Corrosion", false);
            for (int i = 0; i < 2; i++)
            {
                float z = (i == 0 ? -.70f : .61f) * l;
                GameObject pipe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pipe.name = "Dry cast iron downpipe";
                pipe.transform.SetParent(hall, false);
                pipe.transform.localPosition = new Vector3(x, 2.7f, z);
                pipe.transform.localScale = new Vector3(.14f, 2.48f, .14f);
                pipe.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Corrosion");
                UnityEngine.Object.DestroyImmediate(pipe.GetComponent<Collider>());
                for (int band = 0; band < 3; band++)
                    Block(hall, "Drain strap", x - side * .06f, .8f + band * 1.79f, z, .31f, .06f, .21f, "Steel", false);
            }
            Model(hall, Environment, "AE_C02_Debris", "Brick spalls at the footing",
                Feet(side * (w + 1.8f), -.38f * l), side * 21, new Vector3(2.7f, .48f, 4.6f), false);
            for (int i = 0; i < 11; i++)
            {
                float z = Mathf.Lerp(-l - 2f, l - 1f, i / 10f);
                float offset = .5f + Mathf.PerlinNoise(i * .81f, side + 7f) * 2.7f;
                float s = .46f + .44f * Mathf.PerlinNoise(i * .7f, side + 22f);
                Model(hall, Environment, i % 4 == 0 ? "WD_ShrubA" : "WD_GrassD", "Weeds along footing",
                    Feet(side * (w + offset), z), 41f * i, new Vector3(s, 0, s), false);
            }
        }
        Model(hall, Props, "FD_DrumGroup", "Weathered drums below the eaves", Feet(-w - 1.5f, l * .28f), 27,
            new Vector3(2.2f, 1.30f, 2.1f));
        Model(hall, Props, "FD_ScrapBin", "Abandoned scrap hopper", Feet(w + 1.7f, l * .35f), -14,
            new Vector3(2.6f, 1.6f, 2.1f));
        Model(hall, Props, "FD_Switchgear", "Decommissioned service cabinet", Feet(w + .91f, -l * .64f), 90,
            new Vector3(1.35f, 1.9f, 1.05f));
        for (int i = 0; i < 18; i++)
        {
            int side = i % 2 == 0 ? 1 : -1;
            float x = side * (w + 4f + 22f * Mathf.PerlinNoise(i * .74f, 13f));
            float z = -l - 1f - 45f * Mathf.PerlinNoise(i * .48f, 28f);
            float s = 1.0f + (i % 5) * .51f;
            var rock = Model(hall, Environment, i % 3 == 0 ? "WD_RockB" : "WD_RockC", "Outcrop on the cut bank",
                Feet(x, z), i * 49f, new Vector3(s, 0, s), false);
            MeshCollision(rock);
        }
    }

    private static void YardPerimeter(Transform hall, Terrain land, MeshCollider grade, BoxCollider gravel)
    {
        Physics.SyncTransforms();
        var terrain = land.GetComponent<TerrainCollider>();
        var root = Child(hall, "F_YardPerimeter", Vector3.zero);
        var obstacles = new List<Bounds>();
        foreach (var c in hall.GetComponentsInChildren<Collider>())
            if (c.enabled && !c.isTrigger && c != grade && c != terrain && c != gravel) obstacles.Add(c.bounds);

        float rayTop = Mathf.Max(grade.bounds.max.y, terrain.bounds.max.y, gravel.bounds.max.y) + 2f;
        float range = rayTop - grade.bounds.min.y + 2f;
        float Floor(Vector3 local)
        {
            Vector3 world = hall.TransformPoint(local);
            var ray = new Ray(new Vector3(world.x, rayTop, world.z), Vector3.down);
            if (!grade.Raycast(ray, out var ground, range))
                throw new InvalidOperationException("Factory perimeter missed its site grade at " + local);
            float y = ground.point.y;
            if (terrain.Raycast(ray, out var natural, range)) y = Mathf.Max(y, natural.point.y);
            if (gravel.Raycast(ray, out var yardHit, range)) y = Mathf.Max(y, yardHit.point.y);
            return y - hall.position.y;
        }

        var sheet = ColonyFinish.Get("Roof", 5);
        var precast = ColonyFinish.Get("Formwork", 5);
        var rust = MaterialFor("Corrosion");
        Vector3[] corners = {
            new Vector3(-49, 0, -54), new Vector3(49, 0, -54),
            new Vector3(49, 0, 94), new Vector3(-49, 0, 94)
        };
        for (int edge = 0; edge < corners.Length; edge++)
        {
            Vector3 start = corners[edge], end = corners[(edge + 1) % corners.Length];
            Vector3 along = (end - start).normalized;
            Vector3 inward = Vector3.Cross(along, Vector3.up);
            Quaternion turn = Quaternion.LookRotation(-inward, Vector3.up);
            int panels = Mathf.CeilToInt(Vector3.Distance(start, end) / 4f);
            float span = Vector3.Distance(start, end) / panels;
            for (int i = 0; i < panels; i++)
            {
                Vector3 a = start + along * (i * span), b = a + along * span, mid = (a + b) * .5f;
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                // Follow all three walkable surfaces, including the gravel edge and the ramp over the tunnel.
                // The solid wall starts just below grade. Its top also clears nearby uphill takeoff positions.
                for (int k = 0; k <= 8; k++)
                {
                    Vector3 p = Vector3.Lerp(a, b, k / 8f);
                    float surface = Floor(p);
                    low = Mathf.Min(low, surface);
                    high = Mathf.Max(high, surface, Floor(p + inward * 2.5f), Floor(p + inward * 5f));
                }
                Bounds near = new Bounds(hall.TransformPoint(a), Vector3.zero);
                near.Encapsulate(hall.TransformPoint(b));
                near.Expand(new Vector3(10f, 0, 10f));
                foreach (var obstacle in obstacles)
                    if (near.min.x <= obstacle.max.x && near.max.x >= obstacle.min.x &&
                        near.min.z <= obstacle.max.z && near.max.z >= obstacle.min.z)
                        high = Mathf.Max(high, obstacle.max.y - hall.position.y);

                float bottom = low - .24f, top = high + 2.45f, height = top - bottom;
                var panel = ColonyArt.Box(root, "Perimeter panel", mid + Vector3.up * ((top + bottom) * .5f),
                    new Vector3(span - .016f, height, .16f), (i / 5 + edge) % 4 == 1 ? precast : sheet);
                panel.transform.localRotation = turn;
                // Hide the overlap in the rusted seam. Adjacent boxes also overlap at a ninety-degree corner.
                panel.GetComponent<BoxCollider>().size = new Vector3((span + .24f) / (span - .016f), 1f, 1f);
                ColonyArt.Box(root, "Rusted upright", a + Vector3.up * ((top + bottom) * .5f + .035f),
                    new Vector3(.14f, height + .07f, .22f), rust, false).transform.localRotation = turn;
            }
        }
        // Retired traffic-control posts mark the outside face of the sealed delivery boundary.
        foreach (float x in new[] { -3.4f, 3.4f })
        {
            var foot = new Vector3(x, 0, 94.55f);
            foot.y = Floor(foot);
            Model(root, Props, "F1_BarrierPedestal", "Retired gate pedestal", foot, 180f,
                new Vector3(.48f, 1.12f, .48f), false);
        }
    }

    private static Terrain Landscape(Transform yard)
    {
        TerrainData data = Asset<TerrainData>(Environment + "FW_WildernessTerrain.asset");
        // Unity terrains are axis aligned. Start at the outward-facing edge, never across the C02 approach.
        Vector3 forward = yard.forward;
        bool alongX = Mathf.Abs(forward.x) >= Mathf.Abs(forward.z);
        float u = alongX ? (forward.x > 0 ? 0f : 1f) : .22f;
        float v = alongX ? .47f : (forward.z > 0 ? 0f : 1f);
        Vector3 seam = yard.TransformPoint(new Vector3(0, -.10f, 20f));
        Vector3 origin = seam - new Vector3(u * data.size.x, data.GetInterpolatedHeight(u, v), v * data.size.z);
        GameObject ground = Terrain.CreateTerrainGameObject(data);
        ground.name = "F_Wilderness";
        ground.transform.SetParent(yard, false);
        ground.transform.SetPositionAndRotation(origin, Quaternion.identity);
        Terrain terrain = ground.GetComponent<Terrain>();
        terrain.materialTemplate = MaterialFor("Terrain");
        terrain.allowAutoConnect = false;
        terrain.drawInstanced = true;
        terrain.heightmapPixelError = 8f;
        terrain.basemapDistance = 420f;
        terrain.renderingLayerMask |= FactoryLightLayer;
        return terrain;
    }

    private static Vector3 YardSurface(Transform yard, Terrain land, float x, float z)
    {
        Vector3 point = yard.TransformPoint(new Vector3(x, -.03f, z));
        Vector3 uv = point - land.GetPosition();
        Vector3 size = land.terrainData.size;
        if (uv.x >= 0 && uv.z >= 0 && uv.x <= size.x && uv.z <= size.z)
            point.y = Mathf.Max(point.y, land.GetPosition().y + land.terrainData.GetInterpolatedHeight(uv.x / size.x, uv.z / size.z));
        return yard.InverseTransformPoint(point);
    }

    private static void Lighting(Transform hall, float width, float length)
    {
        foreach (Renderer renderer in hall.GetComponentsInChildren<Renderer>(true))
        {
            renderer.renderingLayerMask |= FactoryLightLayer;
            if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        Transform sunRoot = Child(hall, "F_LowSun", new Vector3(0, 12, length + 13));
        Light sun = sunRoot.gameObject.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, .73f, .47f);
        sun.intensity = .92f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = .86f;
        sun.shadowNormalBias = .25f;
        sun.GetUniversalAdditionalLightData().renderingLayers = FactoryLightLayer;
        Material sky = Asset<Material>(Environment + "Materials/FS_SunsetSky.mat");
        Vector3 toSun = sky.GetVector("_SunDirection");
        sunRoot.rotation = Quaternion.LookRotation(-toSun, Vector3.up);
        // Diffuse daylight enters through the torn sheets above the press. No powered fixture is present.
        Light spill = Child(hall, "F_SkylightBounce", new Vector3(-width * .32f, 5.15f, length * .03f)).gameObject.AddComponent<Light>();
        Vector3 pressFloor = hall.TransformPoint(new Vector3(-width * .60f, 0, length * .06f));
        spill.transform.rotation = Quaternion.LookRotation(pressFloor - spill.transform.position, hall.forward);
        spill.type = LightType.Spot;
        spill.spotAngle = 118f;
        spill.innerSpotAngle = 77f;
        spill.color = new Color(.75f, .81f, .89f);
        spill.range = 15f;
        spill.intensity = 9f;
        spill.shadows = LightShadows.None;
        spill.GetUniversalAdditionalLightData().renderingLayers = FactoryLightLayer;

        // RenderSettings belongs to the active scene; restore the caller's active scene after editing F.
        Scene previous = SceneManager.GetActiveScene();
        Scene factory = hall.gameObject.scene;
        if (previous != factory && !SceneManager.SetActiveScene(factory))
            throw new InvalidOperationException("Factory scene must be loaded to assign its sky.");
        try
        {
            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
        }
        finally
        {
            if (previous != factory) SceneManager.SetActiveScene(previous);
        }
    }

    private static Transform Child(Transform parent, string label, Vector3 localPosition)
    {
        var result = new GameObject(label).transform;
        result.SetParent(parent, false);
        result.localPosition = localPosition;
        return result;
    }

    private static GameObject Model(Transform parent, string directory, string source, string label, Vector3 feet,
        float yaw, Vector3 size, bool solid = true)
    {
        GameObject model = ColonyArt.Model(parent, directory + source + ".fbx", feet, yaw, size, label);
        if (!solid)
            foreach (Collider c in model.GetComponentsInChildren<Collider>(true))
            {
                c.enabled = false;
                if (PrefabUtility.IsPartOfPrefabInstance(c)) PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            }
        var renderers = model.GetComponentsInChildren<MeshRenderer>();
        if (renderers.Length == 3 && !model.GetComponentInChildren<LODGroup>())
        {
            var levels = new LOD[3];
            for (int i = 0; i < levels.Length; i++)
            {
                var r = Array.Find(renderers, item => item.name.EndsWith("LOD" + i, StringComparison.Ordinal));
                if (!r) return model;
                levels[i] = new LOD(i == 0 ? .35f : i == 1 ? .09f : .003f, new Renderer[] { r });
            }
            var lod = model.AddComponent<LODGroup>();
            lod.SetLODs(levels);
            lod.RecalculateBounds();
        }
        return model;
    }

    private static void MeshCollision(GameObject model)
    {
        var filters = model.GetComponentsInChildren<MeshFilter>();
        bool hasMid = Array.Exists(filters, f => f.name.EndsWith("LOD1", StringComparison.Ordinal));
        foreach (var filter in filters)
        {
            if (!filter.sharedMesh || (hasMid && !filter.name.EndsWith("LOD1", StringComparison.Ordinal))) continue;
            var collider = filter.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = filter.sharedMesh;
        }
    }

    private static GameObject Block(Transform parent, string label, float x, float y, float z,
        float sx, float sy, float sz, string finish, bool solid = true)
    {
        return ColonyArt.Box(parent, label, new Vector3(x, y, z), new Vector3(sx, sy, sz), MaterialFor(finish), solid);
    }

    private static Material MaterialFor(string finish)
    {
        string file = finish == "Terrain" ? "AE_Terrain" : "AE_M_" + finish;
        return Asset<Material>(Environment + "Materials/" + file + ".mat");
    }

    private static T Asset<T>(string path) where T : UnityEngine.Object
    {
        return AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing factory asset: " + path);
    }

    private static Bounds BoundsIn(Transform reference, GameObject root)
    {
        var bounds = new Bounds();
        bool found = false;
        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!filter.sharedMesh) continue;
            Bounds mesh = filter.sharedMesh.bounds;
            Matrix4x4 matrix = reference.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 vertex = new Vector3((i & 1) == 0 ? mesh.min.x : mesh.max.x,
                    (i & 2) == 0 ? mesh.min.y : mesh.max.y, (i & 4) == 0 ? mesh.min.z : mesh.max.z);
                Vector3 p = matrix.MultiplyPoint3x4(vertex);
                if (found) bounds.Encapsulate(p);
                else { bounds = new Bounds(p, Vector3.zero); found = true; }
            }
        }
        if (!found) throw new InvalidOperationException("No factory mesh bounds: " + root.name);
        return bounds;
    }
}
