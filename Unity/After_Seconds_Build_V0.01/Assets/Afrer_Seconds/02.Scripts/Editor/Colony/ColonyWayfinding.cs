using System;
using System.Collections.Generic;
using UnityEngine;

// Eye-level route signs beside doorways. Small worn enamel plates: destination ID, short name,
// and a zone line only when the door leaves the current zone.
public static class ColonyWayfinding
{
    const float EyeHeight = 1.55f;
    static readonly Vector2 PlateSize = new Vector2(.56f, .34f);
    static readonly HashSet<string> Always = new HashSet<string> { "X01", "R01", "C01", "C02" };

    public static void Add(Transform room, ColonyRoom plan)
    {
        if (plan == null || plan.doors == null || plan.id == "F") return;
        bool crossZone = false;
        foreach (var d in plan.doors) if (Zone(d.to) != Zone(plan.id)) crossZone = true;
        // Small inner rooms with one or two doors already have the over-door plate.
        if (!Always.Contains(plan.id) && plan.doors.Length < 3 && !crossZone) return;

        var group = ColonyArt.Group(room, "Route signs");
        var placed = new List<Vector3>();
        foreach (var door in plan.doors)
        {
            if (!TryPlace(plan, door, placed, out var pos, out var outward, out int side))
            {
                Debug.LogWarning("Route sign skipped: no clear wall beside " + plan.id + " -> " + door.to);
                continue;
            }
            placed.Add(pos);
            Plate(group, plan.id, door.to, pos, outward, side);
        }
    }

    static string Zone(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        if (id == "R01") return "STAFF ACCESS";
        if (id == "X01") return "TEST HALL";
        if (id == "F" || id == "OUT") return "SURFACE EXIT";
        switch (id[0])
        {
            case 'H': return "HABITAT";
            case 'R': return "RESEARCH";
            case 'W': return "STAFF";
            case 'C': return "SECURITY";
            case 'P': return "LOGISTICS";
            default: return "";
        }
    }

    static string ShortName(string id)
    {
        switch (id)
        {
            case "F": return "SURFACE";
            case "OUT": return "EXIT";
            case "X01": return "TEST HALL";
            case "R01": return "STAFF ANTEROOM";
            case "C01": return "SECURITY HALL";
            case "C02": return "ACCESS HALL";
            default:
                if (Names.Count == 0) Register(ColonyBuilder.ReadPlan());
                return Names.TryGetValue(id, out var n) ? n : "";
        }
    }

    // Filled from the plan on each Add call so names follow level.json.
    static readonly Dictionary<string, string> Names = new Dictionary<string, string>();
    public static void Register(ColonyPlan plan)
    {
        Names.Clear();
        if (plan?.rooms == null) return;
        foreach (var r in plan.rooms)
            if (!string.IsNullOrEmpty(r.name)) Names[r.id] = r.name.ToUpperInvariant();
    }

    // Placement: first on the inner face of the arched portal (beside the opening), then on the
    // curved wall just past the portal. Rejected if outside the outline, in another doorway,
    // on top of a fixture, or crowding a sign already placed.
    static bool TryPlace(ColonyRoom r, ColonyDoor door, List<Vector3> placed, out Vector3 pos, out Vector3 outward, out int side)
    {
        var fwd = door.direction; fwd.y = 0;
        if (fwd.sqrMagnitude < .25f) fwd = new Vector3(door.at.x, 0, door.at.z);
        fwd.Normalize();
        var right = Vector3.Cross(Vector3.up, fwd);
        var at = new Vector3(door.at.x, 0, door.at.z);
        float portalReach = door.half * 1.67f + .6f;
        foreach (int s in new[] { 1, -1 })
        {
            var p = at - fwd * .535f + right * s * (door.half + (portalReach - door.half) * .5f);
            if (Clear(r, door, p, placed)) { pos = p + Vector3.up * EyeHeight; outward = fwd; side = s; return true; }
        }
        foreach (int s in new[] { 1, -1 })
        {
            var w = NearestWall(r, at + right * s * (portalReach + .7f), out var inward);
            var p = w + inward * .05f;
            if (Clear(r, door, p, placed)) { pos = p + Vector3.up * EyeHeight; outward = -inward; side = s; return true; }
        }
        pos = default; outward = fwd; side = 0; return false;
    }

    static bool Clear(ColonyRoom r, ColonyDoor own, Vector3 p, List<Vector3> placed)
    {
        if (!Inside(r, p, .03f)) return false;
        foreach (var d in r.doors)
        {
            if (d == own) continue;
            if (Vector3.Distance(Flat(d.at), p) < d.half * 1.67f + .6f + PlateSize.x) return false;
        }
        if (r.fixtures != null)
            foreach (var f in r.fixtures)
                if (Vector3.Distance(Flat(f.pos), p) < 1.25f) return false;
        foreach (var q in placed)
            if (Vector3.Distance(Flat(q), p) < .9f) return false;
        return true;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

    static List<Vector2> Polygon(ColonyRoom r)
    {
        var poly = new List<Vector2>();
        const int n = 256;
        for (int i = 0; i < n; i++) { var o = ColonyShell.Outline(r, i * 2 * Mathf.PI / n); poly.Add(new Vector2(o.x, o.z)); }
        return poly;
    }

    // Inside the outline and at least margin away from its edge.
    static bool Inside(ColonyRoom r, Vector3 p, float margin)
    {
        var poly = Polygon(r); var q = new Vector2(p.x, p.z);
        bool inside = false; float best = float.MaxValue;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            Vector2 a = poly[i], b = poly[j];
            if ((a.y > q.y) != (b.y > q.y) && q.x < (b.x - a.x) * (q.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-8f));
            best = Mathf.Min(best, Vector2.Distance(q, a + ab * t));
        }
        return inside && best >= margin;
    }

    static Vector3 NearestWall(ColonyRoom r, Vector3 target, out Vector3 inward)
    {
        const int n = 256; float bestD = float.MaxValue, bestA = 0;
        for (int i = 0; i < n; i++)
        {
            float a = i * 2 * Mathf.PI / n; float d = Vector3.Distance(ColonyShell.Outline(r, a), target);
            if (d < bestD) { bestD = d; bestA = a; }
        }
        var t = ColonyShell.Outline(r, bestA + .004f) - ColonyShell.Outline(r, bestA - .004f);
        inward = Vector3.Cross(t, Vector3.up).normalized;
        return ColonyShell.Outline(r, bestA);
    }

    static void Plate(Transform parent, string here, string to, Vector3 pos, Vector3 outward, int side)
    {
        var plate = ColonyArt.Group(parent, "Route sign " + to, pos);
        plate.localRotation = Quaternion.LookRotation(outward);
        bool zoneChange = Zone(to) != Zone(here);
        float h = zoneChange ? PlateSize.y + .09f : PlateSize.y;
        // Viewer stands inside the room looking out; plate front faces local -z.
        ColonyArt.Box(plate, "Enamel backplate", Vector3.zero, new Vector3(PlateSize.x, h, .018f), ColonyArt.Surface("dark"), false);
        ColonyArt.Box(plate, "Steel rim", new Vector3(0, 0, .004f), new Vector3(PlateSize.x + .03f, h + .03f, .012f), ColonyArt.Surface("steel"), false);
        ColonyArt.Box(plate, "Zone band", new Vector3(0, -h * .5f + .022f, -.011f), new Vector3(PlateSize.x - .04f, .026f, .004f), ColonyArt.Surface(ZoneSurface(to)), false);
        foreach (float x in new[] { -1f, 1f })
            ColonyArt.Box(plate, "Fixing screw", new Vector3(x * (PlateSize.x * .5f - .035f), h * .5f - .035f, -.012f), new Vector3(.016f, .016f, .006f), ColonyArt.Surface("steel"), false);
        // Wear: chipped enamel at the lower corner most hands brush past.
        ColonyArt.Box(plate, "Chipped enamel", new Vector3(-side * (PlateSize.x * .5f - .05f), -h * .5f + .05f, -.0105f), new Vector3(.045f, .028f, .002f), ColonyArt.Surface("rust"), false);

        string arrow = side > 0 ? "<" : ">";
        float top = h * .5f;
        Text(plate, "Destination ID", to + "  " + arrow, new Vector3(0, top - .085f, -.014f), .043f, new Color(.95f, .93f, .84f));
        string name = ShortName(to);
        if (name.Length > 0) Text(plate, "Destination name", name, new Vector3(0, top - .185f, -.014f), name.Length > 16 ? .016f : .020f, new Color(.86f, .86f, .78f));
        if (zoneChange) Text(plate, "Zone", Zone(to), new Vector3(0, top - .265f, -.014f), .017f, ZoneColor(to));
    }

    static string ZoneSurface(string id)
    {
        switch (Zone(id))
        {
            case "SECURITY": return "steel";
            case "LOGISTICS": return "orange";
            case "STAFF": case "STAFF ACCESS": return "teal";
            case "RESEARCH": return "light";
            case "SURFACE EXIT": return "amber";
            default: return "brass";
        }
    }

    static Color ZoneColor(string id)
    {
        switch (Zone(id))
        {
            case "SECURITY": return new Color(.80f, .76f, .95f);
            case "LOGISTICS": return new Color(1f, .70f, .38f);
            case "STAFF": case "STAFF ACCESS": return new Color(.45f, .88f, .80f);
            case "RESEARCH": return new Color(.95f, .86f, .45f);
            case "SURFACE EXIT": return new Color(1f, .82f, .50f);
            default: return new Color(.86f, .66f, .36f);
        }
    }

    static void Text(Transform parent, string label, string text, Vector3 local, float size, Color color)
    {
        var t = ColonyArt.Group(parent, label, local);
        var mesh = t.gameObject.AddComponent<TextMesh>();
        mesh.text = text; mesh.fontSize = 48; mesh.characterSize = size; mesh.anchor = TextAnchor.MiddleCenter;
        mesh.alignment = TextAlignment.Center; mesh.color = color;
        if (!mesh.font)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font) { mesh.font = font; t.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
        }
        t.localScale = Vector3.one * .36f;
    }
}
