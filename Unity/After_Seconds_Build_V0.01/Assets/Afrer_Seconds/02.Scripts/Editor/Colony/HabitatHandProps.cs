using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// 도면 위치는 물건 바닥면 중심이다. 같은 치수와 모델은 하나의 줍기·손 표시·투척 프리팹을 공유한다.
public static class HabitatHandProps
{
    const string Root = "Assets/Afrer_Seconds/";
    const string Library = Root + "05.Model/Props/";
    const string Folder = Root + "04.Prefabs/Items/Habitat";
    static readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();

    public static GameObject Place(Transform parent, string label, Vector3 worldBottom, float yaw, Vector3 size, string modelPath = null)
    {
        if (!parent || string.IsNullOrWhiteSpace(label) || Mathf.Min(size.x, size.y, size.z) <= 0)
            throw new ArgumentException("Invalid portable prop: " + label);
        // 키트 모델은 놓이는 자리(받침 가구·방)까지 보고 고른다. 수건 5종이 여기서 갈린다.
        string model = HabitatAssetKit.Model(label, parent, worldBottom) ?? (string.IsNullOrEmpty(modelPath) ? Model(label) : modelPath);
        // 단말에 연결된 모니터·녹화 장치 같은 고정 장비는 줍기(F)·투척 대상이 아니다.
        if (IsFixed(label)) return PlaceFixed(parent, label, worldBottom, yaw, size, model);
        string path = PrefabPath(label, size, model);
        if (!templates.TryGetValue(path, out var prefab) || !prefab)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Root + "04.Prefabs/Items", "Habitat");
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab || !prefab.GetComponent<WorldItem>().Definition || !prefab.GetComponent<WorldItem>().Definition.WorldPrefab)
                prefab = Create(path, label, size, model);
            templates[path] = prefab;
        }
        var item = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        item.name = label;
        item.transform.SetPositionAndRotation(worldBottom + Vector3.up * (size.y * .5f), Quaternion.Euler(0, yaw, 0));
        // 가벼운 물건은 처음부터 물리로 놓는다: 몸·투척물·다른 물건에 부딪히면 밀리고 넘어진다.
        // 바닥면 위에 정확히 놓으므로 시작할 때 가라앉거나 튀지 않는다. 런타임 WorldItem.Awake도 같은 상태를 보장한다.
        var body = item.GetComponent<Rigidbody>();
        body.isKinematic = false;
        PrefabUtility.RecordPrefabInstancePropertyModifications(body);
        PrefabUtility.RecordPrefabInstancePropertyModifications(item.transform);
        return item;
    }

    // 같은 이름·치수·모델이면 같은 프리팹. 키트 모델은 비율 유지 표시로 바뀌어 예전(늘린) 프리팹과 키를 나눈다.
    public static string PrefabPath(string label, Vector3 size, string model)
    {
        var mm = Vector3Int.RoundToInt(size * 1000f);
        string ratio = HabitatAssetKit.IsKit(model) ? "/ratio" : "";
        string key = label + "-" + Hash128.Compute(mm.x + "/" + mm.y + "/" + mm.z + "/" + model + ratio).ToString().Substring(0, 10);
        foreach (char c in Path.GetInvalidFileNameChars()) key = key.Replace(c, '_');
        return Folder + "/" + key + ".prefab";
    }

    static GameObject Create(string path, string label, Vector3 size, string model)
    {
        string dataPath = Path.ChangeExtension(path, ".asset");
        var definition = AssetDatabase.LoadAssetAtPath<ItemDefinition>(dataPath);
        if (!definition)
        {
            definition = ScriptableObject.CreateInstance<ItemDefinition>();
            AssetDatabase.CreateAsset(definition, dataPath);
        }
        var item = new GameObject(label);
        try
        {
            var hit = item.AddComponent<BoxCollider>();
            hit.size = size;
            var body = item.AddComponent<Rigidbody>();
            body.mass = Mathf.Clamp(size.x * size.y * size.z * 320f, .035f, 4.5f);
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var wi = item.AddComponent<WorldItem>();
            var fields = new SerializedObject(wi);
            fields.FindProperty("definition").objectReferenceValue = definition;
            fields.ApplyModifiedPropertiesWithoutUndo();
            if (model != null) CopyModel(item.transform, model, size);
            else BuildProp(item.transform, label, size);

            var prefab = PrefabUtility.SaveAsPrefabAsset(item, path);
            if (!prefab) throw new IOException("Could not save " + path);
            var info = new SerializedObject(definition);
            info.FindProperty("displayName").stringValue = label;
            info.FindProperty("worldPrefab").objectReferenceValue = prefab.GetComponent<ThrownObject>();
            info.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(definition);
            return prefab;
        }
        finally { Object.DestroyImmediate(item); }
    }

    // 고정 장비: 다른 장비에 연결돼 있어 손으로 떼어 가지 않는 것. 휴대 스캐너·무전기·녹음기는 들 수 있는 물건으로 남긴다.
    public static bool IsFixed(string label) => Has(label, "모니터", "단말", "녹화 장치", "판독기");

    // 고정 장비는 WorldItem·Rigidbody 없이 보이는 모델과 움직이지 않는 충돌체만 둔다.
    static GameObject PlaceFixed(Transform parent, string label, Vector3 worldBottom, float yaw, Vector3 size, string model)
    {
        var fixture = new GameObject(label);
        fixture.transform.SetParent(parent, false);
        fixture.transform.SetPositionAndRotation(worldBottom + Vector3.up * (size.y * .5f), Quaternion.Euler(0, yaw, 0));
        fixture.AddComponent<BoxCollider>().size = size;
        if (model != null) CopyModel(fixture.transform, model, size);
        else BuildProp(fixture.transform, label, size);
        return fixture;
    }

    static bool Has(string value, params string[] words)
    {
        foreach (string word in words) if (value.Contains(word)) return true;
        return false;
    }

    static string Model(string s)
    {
        string path = null;
        if (Has(s, "상자", "꽂이", "디스펜서", "수저통", "랙")) return null;
        if (Has(s, "트레이", "식판")) path = "B5/MealTray";
        else if (Has(s, "국자", "스푼", "숟가락")) path = "B5/Pickup_Spoon";
        else if (Has(s, "컵")) path = "B5/Pickup_MetalCup";
        else if (Has(s, "물병", "보온병")) path = "B5/Pickup_WaterBottle";
        else if (Has(s, "시료병", "시약병", "약병", "소독병")) path = "B3/Pickup_SampleCanister";
        else if (Has(s, "기록판", "차트", "점검표")) path = "B4/Pickup_Clipboard";
        else if (Has(s, "서류철", "기록철", "봉투")) path = "Common/Pickup_DocumentFolder";
        else if (Has(s, "잡지", "책")) path = "B1/Pickup_ResearchNotebook";
        else if (Has(s, "무전기")) path = "Common/Pickup_Radio";
        else if (Has(s, "녹음기")) path = "B1/Pickup_VoiceRecorder";
        else if (Has(s, "진압봉")) path = "Common/Pickup_SecurityBaton";
        else if (Has(s, "시계")) path = "B4/Pickup_Stopwatch";
        else if (Has(s, "측정 도구", "혈압계", "스캐너")) path = "B4/Pickup_HandMeter";
        else if (Has(s, "체온계")) path = "B3/Pickup_Thermometer";
        else if (Has(s, "헬멧")) path = "1F/Pickup_Helmet";
        else if (Has(s, "소지품 가방", "세탁물 자루")) path = "VarcoDaily/Duffel";
        else if (Has(s, "세면도구", "바구니")) path = "VarcoDaily/WashCaddy";
        else if (Has(s, "장비 케이스", "제세동기")) path = "VarcoDaily/MeterCase";
        return path == null ? null : Library + path + ".fbx";
    }

    // 모델에는 보이는 메시와 재질만 복사한다. 물리·투척 판정은 루트 중앙 콜라이더 하나를 쓴다.
    static void CopyModel(Transform parent, string path, Vector3 size)
    {
        var original = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!original) throw new FileNotFoundException("Missing portable prop model", path);
        var source = Object.Instantiate(original);
        try
        {
            var visual = ColonyArt.Group(parent, "Model");
            var bounds = new Bounds();
            bool first = true;
            foreach (var mesh in source.GetComponentsInChildren<MeshFilter>())
            {
                var renderer = mesh.GetComponent<MeshRenderer>();
                if (!renderer || !renderer.enabled || !mesh.sharedMesh) continue;
                var child = ColonyArt.Group(visual, mesh.name);
                child.SetPositionAndRotation(mesh.transform.position, mesh.transform.rotation);
                child.localScale = mesh.transform.lossyScale;
                child.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var copy = child.gameObject.AddComponent<MeshRenderer>();
                copy.sharedMaterials = renderer.sharedMaterials;
                if (first) { bounds = copy.bounds; first = false; }
                else bounds.Encapsulate(copy.bounds);
            }
            if (first) throw new InvalidOperationException("No visible mesh on " + path);
            if (HabitatAssetKit.IsKit(path))
            {
                // 키트 모델: 원본 비율 그대로 칸 안에 맞추고, 긴 쪽이 칸의 긴 쪽과 어긋나면 90° 돌린다. 바닥은 칸 바닥에 맞춘다.
                bool turn = (size.x >= size.z) != (bounds.size.x >= bounds.size.z);
                var turned = Quaternion.Euler(0f, turn ? 90f : 0f, 0f);
                var b = turn ? new Vector3(bounds.size.z, bounds.size.y, bounds.size.x) : bounds.size;
                float s = Mathf.Min(size.x / Mathf.Max(.0001f, b.x), size.y / Mathf.Max(.0001f, b.y), size.z / Mathf.Max(.0001f, b.z));
                visual.localRotation = turned;
                visual.localScale = Vector3.one * s;
                visual.localPosition = new Vector3(0f, (b.y * s - size.y) * .5f, 0f) - turned * (bounds.center * s);
            }
            else
            {
                var scale = new Vector3(size.x / Mathf.Max(.0001f, bounds.size.x), size.y / Mathf.Max(.0001f, bounds.size.y), size.z / Mathf.Max(.0001f, bounds.size.z));
                visual.localScale = scale;
                visual.localPosition = -Vector3.Scale(bounds.center, scale);
            }
        }
        finally { Object.DestroyImmediate(source); }
    }

    static void BuildProp(Transform parent, string label, Vector3 size)
    {
        // 치수는 전체 바운드에 대한 비율이다. 잡을 수 있는 메시에는 별도 충돌체가 없다.
        void Part(string name, PrimitiveType shape, string material, float x, float y, float z, float w, float h, float d)
        {
            var go = GameObject.CreatePrimitive(shape);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.Scale(new Vector3(x, y, z), size);
            go.transform.localScale = Vector3.Scale(new Vector3(w, shape == PrimitiveType.Cylinder ? h * .5f : h, d), size);
            go.GetComponent<MeshRenderer>().sharedMaterial = ColonyArt.Surface(material);
        }
        var box = PrimitiveType.Cube;
        var can = PrimitiveType.Cylinder;
        if (Has(label, "상자", "키트", "서류함", "팩", "보드게임"))
        {
            Part("Case", box, "paint", 0, -.04f, 0, 1, .92f, 1);
            Part("Lid", box, "steel", 0, .45f, 0, 1, .1f, 1);
            Part("Seal", box, "teal", .2f, .01f, .495f, .27f, .24f, .01f);
        }
        else if (Has(label, "모니터", "단말", "전화", "판독기", "녹화", "표적"))
        {
            Part("Foot", box, "steel", 0, -.46f, 0, .65f, .08f, 1);
            Part("Stem", box, "dark", 0, -.28f, 0, .16f, .34f, .22f);
            Part("Housing", box, "rubber", 0, .15f, 0, 1, .7f, .36f);
            Part("Face", box, "teal", 0, .16f, -.19f, .9f, .56f, .02f);
        }
        else if (Has(label, "통", "용기", "드럼", "소독", "병", "샴푸", "소화기", "양동이", "스탠드", "도장"))
        {
            string surface = Has(label, "소화기") ? "orange" : Has(label, "소독", "샴푸") ? "teal" : "steel";
            Part("Body", can, surface, 0, -.08f, 0, 1, .84f, 1);
            Part("Top", can, "dark", 0, .42f, 0, .63f, .16f, .63f);
            Part("Band", can, "paint", 0, .08f, 0, 1.005f, .12f, 1.005f);
        }
        else if (Has(label, "옷", "담요", "수건", "시트", "베개", "린넨", "복", "장갑", "걸레", "양말", "자루", "쿠션", "의류", "실내화", "신발", "비누"))
        {
            Part("Fold", PrimitiveType.Sphere, "paint", 0, -.14f, 0, 1, .72f, 1);
            Part("Hem", PrimitiveType.Sphere, "coat", 0, .12f, -.015f, .97f, .76f, .96f);
        }
        else if (Has(label, "서식", "종이", "카드", "근무표", "번호표", "공지", "표지"))
        {
            Part("Backing", box, "coat", 0, 0, 0, 1, .94f, 1);
            Part("Heading", box, "teal", 0, .48f, .26f, .78f, .04f, .13f);
        }
        else if (Has(label, "케이블", "릴", "붕대", "휴지", "줄자"))
        {
            Part("Roll", can, "coat", 0, 0, 0, 1, 1, 1);
            Part("Core", can, "dark", 0, .49f, 0, .32f, .02f, .32f);
        }
        else if (Has(label, "집게", "솔", "옷걸이"))
        {
            Part("Handle", box, "rubber", 0, 0, -.22f, .32f, 1, .56f);
            Part("Tip L", box, "steel", -.25f, 0, .18f, .34f, .75f, .64f);
            Part("Tip R", box, "steel", .25f, 0, .18f, .34f, .75f, .64f);
        }
        else
        {
            Part("Base", box, "steel", 0, -.08f, 0, 1, .84f, 1);
            Part("Panel", box, "dark", 0, .42f, 0, .74f, .16f, .68f);
        }
    }
}

