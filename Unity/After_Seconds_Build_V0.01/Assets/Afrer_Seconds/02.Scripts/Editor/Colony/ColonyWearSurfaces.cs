using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Editor-only dressing of the existing combined shell renderers. The mesh stays shared with
// its collider; only the primary UV channel and its derived tangent frame can change.
public static class ColonyWearSurfaces
{
    const string Root = "Assets/Afrer_Seconds/05.Model/Environment/Colony/Surfaces/Wear";
    const string Materials = Root + "/Materials";

    readonly struct Finish
    {
        public readonly string floor, wall, roof, use;
        public Finish(string floor, string wall, string roof, string use = null)
        { this.floor = floor; this.wall = wall; this.roof = roof; this.use = use; }
    }

    static Finish RoomFinish(string id)
    {
        switch (id)
        {
            case "H01": return new Finish("PodRubber", "FormLiner", "RibDeck");
            case "H02": return new Finish("QuarryTile", "EnamelPanel", "SprayVault");
            case "H03": case "H04": case "H05": return new Finish("SheetVinyl", "AcousticPanel", "SeamedCanopy");
            case "H06": return new Finish("PodRubber", "EnamelPanel", "SeamedCanopy");
            case "H07": case "W03": case "P09": return new Finish("QuarryTile", "GlazedBlock", "SeamedCanopy");
            case "H08": case "W07": return new Finish("SheetVinyl", "GlazedBlock", "SeamedCanopy");
            case "H09": case "W02": return new Finish("QuarryTile", "GlazedBlock", "RibDeck");
            case "H10": case "W06": return new Finish("PodRubber", "GlazedBlock", "RibDeck");
            case "X01": return new Finish("PodRubber", "FormLiner", "SprayVault");
            case "R01": return new Finish("SheetVinyl", "EnamelPanel", "SeamedCanopy");
            case "R02": case "R03": return new Finish("StaticPanel", "GlazedBlock", "SeamedCanopy");
            case "R04": return new Finish("SteelTread", "EnamelPanel", "SeamedCanopy");
            case "R05": case "R07": return new Finish("StaticPanel", "AcousticPanel", "RibDeck");
            case "R06": case "R09": return new Finish("SheetVinyl", "AcousticPanel", "SprayVault");
            case "R08": return new Finish("PlantSlab", "EnamelPanel", "SeamedCanopy");
            case "W01": return new Finish("QuarryTile", "AcousticPanel", "SeamedCanopy");
            case "W04": case "W05": return new Finish("SheetVinyl", "EnamelPanel", "SprayVault");
            case "W08": return new Finish("SheetVinyl", "AcousticPanel", "SeamedCanopy");
            case "C01": return new Finish("StaticPanel", "FormLiner", "RibDeck");
            case "C02": return new Finish("SteelTread", "FormLiner", "SprayVault");
            case "C03": return new Finish("SheetVinyl", "EnamelPanel", "RibDeck");
            case "C04": case "C06": return new Finish("StaticPanel", "AcousticPanel", "SeamedCanopy");
            case "C05": return new Finish("PodRubber", "EnamelPanel", "RibDeck");
            case "P01": case "P02": return new Finish("PlantSlab", "FormLiner", "RibDeck");
            case "P03": return new Finish("QuarryTile", "EnamelPanel", "SeamedCanopy");
            case "P04": return new Finish("SteelTread", "FormLiner", "RibDeck");
            case "P05": case "P06": return new Finish("PodRubber", "EnamelPanel", "RibDeck");
            case "P07": return new Finish("QuarryTile", "FormLiner", "SprayVault");
            case "P08": return new Finish("SteelTread", "FormLiner", "SprayVault");
            case "P10": return new Finish("PlantSlab", "GlazedBlock", "RibDeck");
            default: throw new ArgumentException("Unmapped colony dome " + id);
        }
    }

    static Finish PassageFinish(ColonyLink link)
    {
        if (link.a == "F" || link.b == "F") return new Finish("HaulLane", "BoreRing", "BoreCrown", "Plant");
        if (link.a == "P07" || link.b == "P07" || link.a == "P08" || link.b == "P08")
            return new Finish("ServiceLane", "BoreRing", "BoreCrown", "Plant");
        if (link.a[0] == 'P' || link.b[0] == 'P') return new Finish("HaulLane", "BoreRing", "BoreCrown", "Carts");
        if (link.a[0] == 'R' || link.b[0] == 'R') return new Finish("CleanLane", "BoreEnamel", "BoreBlanket", "Sterile");
        if (link.a[0] == 'C' || link.b[0] == 'C') return new Finish("ServiceLane", "BoreEnamel", "BoreCrown", "Carts");
        if (link.a[0] == 'W' || link.b[0] == 'W') return new Finish("CleanLane", "BoreRing", "BoreBlanket", "Foot");
        return new Finish("ServiceLane", "BoreRing", "BoreBlanket", "Foot");
    }

    static int Phase(string id)
    {
        int hash = 0;
        foreach (char c in id) hash = (hash * 31 + c) % 997;
        return hash % 4;
    }

    static float TileSize(string family)
    {
        switch (family)
        {
            case "StaticPanel": return 1.35f;
            case "QuarryTile": case "GlazedBlock": return 1.65f;
            case "PodRubber": case "SteelTread": case "AcousticPanel": return 1.16f;
            case "RibDeck": case "ServiceLane": return 1.92f;
            case "SheetVinyl": case "HaulLane": return 3.0f;
            case "BoreRing": case "FormLiner": return 3.8f;
            case "SprayVault": case "PlantSlab": return 3.25f;
            default: return 2.45f;
        }
    }

    static Texture2D Texture(string rel)
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/" + rel);
        if (!tex) throw new InvalidOperationException("Missing colony finish texture " + rel);
        return tex;
    }

    // Shared wall/roof finishes and route widths reuse material assets across all stage scenes.
    // The room-specific floor detail is an atlas of traffic in that dome's own floor coordinates.
    static Material MaterialFor(string prefix, string id, string family, int phase,
        string detail = null, Vector2 detailSpan = default, Vector2 detailOrigin = default)
    {
        string path = Materials + "/" + prefix + "-" + (id == null ? "" : id + "-") + family + "-" + phase + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool created = !mat;
        if (created) mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
        bool dirty = false;
        void Tex(string key, Texture2D tex) { if (mat.GetTexture(key) != tex) { mat.SetTexture(key, tex); dirty = true; } }
        void Number(string key, float value) { if (!Mathf.Approximately(mat.GetFloat(key), value)) { mat.SetFloat(key, value); dirty = true; } }
        void Keyword(string key) { if (!mat.IsKeywordEnabled(key)) { mat.EnableKeyword(key); dirty = true; } }
        void Scale(string key, Vector2 value) { if ((mat.GetTextureScale(key)-value).sqrMagnitude > 1e-12f) { mat.SetTextureScale(key,value); dirty = true; } }
        void Offset(string key, Vector2 value) { if ((mat.GetTextureOffset(key)-value).sqrMagnitude > 1e-12f) { mat.SetTextureOffset(key,value); dirty = true; } }

        Tex("_BaseMap", Texture("Maps/" + family + "_Base.jpg"));
        Tex("_BumpMap", Texture("Maps/" + family + "_Normal.png"));
        var mask = Texture("Maps/" + family + "_Mask.png");
        Tex("_MetallicGlossMap", mask);
        Tex("_OcclusionMap", mask);
        Number("_Smoothness", .96f);
        Number("_BumpScale", .87f);
        Number("_OcclusionStrength", .76f);
        Keyword("_NORMALMAP"); Keyword("_METALLICSPECGLOSSMAP"); Keyword("_OCCLUSIONMAP");
        float tileSize = TileSize(family) * (1f + .055f * phase);
        var tileScale = Vector2.one / tileSize;
        var tileOffset = new Vector2(.173f * phase,.257f * phase);
        Scale("_BaseMap", tileScale); Offset("_BaseMap", tileOffset);
        if (detail != null)
        {
            Tex("_DetailAlbedoMap", Texture("Patterns/" + detail + ".png"));
            Number("_DetailNormalMapScale", 0f);
            Number("_DetailAlbedoMapScale", 1f);
            Keyword("_DETAIL_MULX2");
            // URP derives detail UV from already transformed base UV. Cancel its phase first.
            var ds = new Vector2(tileSize / detailSpan.x, tileSize / detailSpan.y);
            Scale("_DetailAlbedoMap", ds);
            Offset("_DetailAlbedoMap", -Vector2.Scale(tileOffset, ds) -
                new Vector2(detailOrigin.x / detailSpan.x, detailOrigin.y / detailSpan.y));
        }
        if (created) AssetDatabase.CreateAsset(mat, path);
        else if (dirty) EditorUtility.SetDirty(mat);
        return mat;
    }

    // Station is measured along the complete route. Its two sector halves then meet with
    // identical tile and tyre phase, even though their renderer origins are different.
    sealed class Route
    {
        readonly Vector3[] points;
        readonly float[] stations;
        public Route(Vector3[] points)
        {
            this.points = points; stations = new float[points.Length];
            for (int i = 1; i < points.Length; i++) stations[i] = stations[i-1] + Vector3.Distance(points[i-1], points[i]);
        }
        public Vector2 UV(int slot, Vector3 world, Vector3 normal, float half)
        {
            float best = float.PositiveInfinity, fraction = 0;
            int segment = 0;
            for (int i = 0; i < points.Length-1; i++)
            {
                var delta = points[i+1] - points[i]; delta.y = 0;
                float t = Mathf.Clamp01(Vector3.Dot(world-points[i], delta) / Mathf.Max(1e-8f, delta.sqrMagnitude));
                var offset = world - Vector3.Lerp(points[i], points[i+1], t); offset.y = 0;
                if (offset.sqrMagnitude < best) { best = offset.sqrMagnitude; segment = i; fraction = t; }
            }
            Vector3 span = points[segment+1]-points[segment];
            Vector3 right = Vector3.Cross(Vector3.up, span).normalized;
            var local = world-Vector3.Lerp(points[segment],points[segment+1],fraction);
            float side = Vector3.Dot(local,right);
            float station = Mathf.Lerp(stations[segment], stations[segment+1], fraction);
            if (slot == 0) return new Vector2(side,station);
            if (slot == 1)
            {
                bool cap = Mathf.Abs(Vector3.Dot(normal,span.normalized)) > .78f;
                return new Vector2(cap ? side : station, local.y);
            }
            float angle = Mathf.Atan2(side/half, (local.y-ColonyShell.ArchSpring(half))/ColonyShell.ArchRise(half));
            return new Vector2(station, angle * half);
        }
    }

    static void SetUV(MeshRenderer renderer, Route route, float half)
    {
        var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        var uv = mesh.uv;
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var seen = new bool[vertices.Length];
        bool changed = false;
        for (int slot = 0; slot < 3; slot++)
        {
            foreach (int index in mesh.GetIndices(slot))
            {
                if (seen[index]) continue;
                seen[index] = true;
                var p = vertices[index]; var n = normals[index];
                Vector2 basis;
                if (route != null)
                    basis = route.UV(slot,renderer.transform.TransformPoint(p),renderer.transform.TransformDirection(n),half);
                else if (slot == 1)
                    basis = new Vector2(Mathf.Abs(n.x) > Mathf.Abs(n.z) ? p.z : p.x, p.y);
                else basis = new Vector2(p.x,p.z);
                if ((uv[index]-basis).sqrMagnitude <= 1e-10f) continue;
                uv[index] = basis; changed = true;
            }
        }
        if (!changed) return;
        mesh.uv = uv;
        mesh.RecalculateTangents();
        EditorUtility.SetDirty(mesh);
    }

    static void Bind(MeshRenderer renderer, Finish finish, string scope, string key, string detail,
                     int phase, Vector2 span, Vector2 origin)
    {
        var mats = renderer.sharedMaterials;
        var floor = MaterialFor(scope+"Floor",key,finish.floor,phase,detail,span,origin);
        var wall = MaterialFor(scope+"Wall",null,finish.wall,phase);
        var roof = MaterialFor(scope+"Roof",null,finish.roof,phase);
        if (mats[0] == floor && mats[1] == wall && mats[2] == roof) return;
        mats[0] = floor; mats[1] = wall; mats[2] = roof;
        renderer.sharedMaterials = mats;
        EditorUtility.SetDirty(renderer);
    }

    public static int Apply(Transform region, int sector, ColonyPlan plan)
    {
        if (!AssetDatabase.IsValidFolder(Materials)) AssetDatabase.CreateFolder(Root, "Materials");
        var rooms = region.Find("Rooms");
        var passages = region.Find("Passages");
        int count = 0;
        foreach (var room in plan.rooms)
        {
            if (room.id == "F" || room.sector != sector) continue;
            var target = rooms.Find(room.id+" "+room.name+"/Vault and slab");
            if (!target) throw new InvalidOperationException("Dome finish target missing: "+room.id);
            var renderer = target.GetComponent<MeshRenderer>();
            Vector2 low = room.outline[0], high = low;
            foreach (var point in room.outline) { low = Vector2.Min(low,point); high = Vector2.Max(high,point); }
            Bind(renderer,RoomFinish(room.id),"Room",room.id,room.id+"_Use",Phase(room.id),high-low,low);
            SetUV(renderer,null,0);
            count++;
        }
        foreach (var link in plan.links)
        {
            string route = link.a+"-"+link.b;
            var target = passages.Find(route+"/Lined bore and service rails");
            if (!target) continue; // Only the one or two participating sectors own this link.
            var renderer = target.GetComponent<MeshRenderer>();
            var finish = PassageFinish(link);
            int phase = Phase(route);
            var span = new Vector2(2*link.half,7.6f);
            string key = finish.use+"-"+Mathf.RoundToInt(link.half*100);
            Bind(renderer,finish,"Passage",key,finish.use+"_Lane",phase,span,new Vector2(-link.half,0));
            SetUV(renderer,new Route(link.points),link.half);
            count++;
        }
        return count;
    }
}

