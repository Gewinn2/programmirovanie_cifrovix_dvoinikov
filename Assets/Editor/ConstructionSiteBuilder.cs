using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = System.Random;

// Практика 12-16: строительная площадка в городе (бульдозер, экскаватор, башенный кран, самосвал, сыпучие тела).
// Меню Tools/City/Practice 12-16/Build Construction Site. Всё строится кодом из примитивов в сцене City_Backup; повторный запуск пересоздаёт площадку.
public static class ConstructionSiteBuilder {
    const string MatDir = "Assets/Materials/Construction";
    const string MeshDir = "Assets/Models/Construction";
    // центр площадки: свободный газон к востоку от железной дороги (проверено по сцене); земля там на y=0, плоскость города на y=-0.1
    static readonly Vector3 Site = new Vector3(125f, 0f, -100f);
    const float PadW = 64f, PadD = 56f;
    static readonly Vector2 HoleCenter = new Vector2(-3.6f, -4f);   // котлован (x, z относительно центра площадки)
    static readonly Vector2 HoleSize = new Vector2(8.4f, 7.2f);
    const float PitDepth = 1.2f;

    static Material mYellow, mYellowDark, mDark, mSteel, mGlass, mOrange, mConcrete, mConcreteDark, mWhite, mRed, mPad, mStripeY, mStripeK, mBrick1, mBrick2, mGravel, mWood, mOffice, mLight;
    static Material[] sandMats, soilMats, stoneMats, gravelMats;
    static Mesh[] rockMeshes, clumpMeshes;
    static Mesh icosa;
    static PhysicsMaterial granPhys;
    static Random rnd;
    static readonly List<Rigidbody> granules = new List<Rigidbody>();

    // ------------------------------------------------------------------ материалы и меши

    static Material Mat(string name, Color c, float smooth = 0.25f, float metal = 0f, float fill = 0.5f) {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        // в сцене нет рассеянного света: теневые стороны были бы чёрными, поэтому добавляем слабое собственное свечение цвета
        if (fill > 0f) {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * fill);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static void MakeMaterials() {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(MeshDir);
        mYellow = Mat("c_yellow", new Color(0.97f, 0.72f, 0.07f), 0.35f);
        mYellowDark = Mat("c_yellow_dark", new Color(0.78f, 0.53f, 0.05f), 0.3f);
        mDark = Mat("c_dark", new Color(0.13f, 0.13f, 0.14f), 0.2f, 0f, 0.6f);
        mSteel = Mat("c_steel", new Color(0.5f, 0.52f, 0.55f), 0.5f, 0.4f, 0.4f);
        mGlass = Mat("c_glass", new Color(0.25f, 0.45f, 0.6f), 0.85f, 0f, 0.5f);
        mOrange = Mat("c_orange", new Color(0.92f, 0.38f, 0.07f), 0.35f);
        mConcrete = Mat("c_concrete", new Color(0.66f, 0.66f, 0.63f), 0.1f);
        mConcreteDark = Mat("c_concrete_dark", new Color(0.5f, 0.5f, 0.48f), 0.1f);
        mWhite = Mat("c_white", new Color(0.92f, 0.92f, 0.9f), 0.3f);
        mRed = Mat("c_red", new Color(0.75f, 0.12f, 0.1f), 0.3f);
        mPad = Mat("c_pad", new Color(0.52f, 0.43f, 0.31f), 0.05f, 0f, 0.7f);
        mStripeY = Mat("c_stripe_y", new Color(0.98f, 0.8f, 0.05f), 0.2f, 0f, 0.8f);
        mStripeK = Mat("c_stripe_k", new Color(0.1f, 0.1f, 0.1f), 0.2f, 0f, 0.8f);
        mBrick1 = Mat("c_brick1", new Color(0.66f, 0.25f, 0.17f), 0.1f, 0f, 0.6f);
        mBrick2 = Mat("c_brick2", new Color(0.56f, 0.2f, 0.14f), 0.1f, 0f, 0.6f);
        mGravel = Mat("c_gravel", new Color(0.46f, 0.46f, 0.45f), 0.1f, 0f, 0.6f);
        mWood = Mat("c_wood", new Color(0.55f, 0.38f, 0.2f), 0.15f);
        mOffice = Mat("c_office", new Color(0.82f, 0.8f, 0.72f), 0.2f);
        mLight = Mat("c_headlight", new Color(1f, 0.95f, 0.7f), 0.5f, 0f, 1.5f);
        sandMats = new[] {
            Mat("c_sand1", new Color(0.8f, 0.66f, 0.38f), 0.05f, 0f, 0.65f),
            Mat("c_sand2", new Color(0.72f, 0.58f, 0.33f), 0.05f, 0f, 0.65f),
            Mat("c_sand3", new Color(0.66f, 0.52f, 0.3f), 0.05f, 0f, 0.65f),
            Mat("c_sand4", new Color(0.58f, 0.44f, 0.27f), 0.05f, 0f, 0.65f),
            Mat("c_sand5", new Color(0.50f, 0.37f, 0.22f), 0.05f, 0f, 0.65f),
            Mat("c_sand6", new Color(0.86f, 0.74f, 0.50f), 0.05f, 0f, 0.65f),
        };
        // грунт для копания: тёмнее и разнообразнее песка
        soilMats = new[] {
            Mat("c_soil1", new Color(0.44f, 0.31f, 0.18f), 0.05f, 0f, 0.6f),
            Mat("c_soil2", new Color(0.41f, 0.29f, 0.17f), 0.05f, 0f, 0.6f),
            Mat("c_soil3", new Color(0.47f, 0.34f, 0.20f), 0.05f, 0f, 0.6f),
            Mat("c_soil4", new Color(0.36f, 0.25f, 0.15f), 0.05f, 0f, 0.6f),
            Mat("c_soil5", new Color(0.52f, 0.38f, 0.23f), 0.05f, 0f, 0.6f),
            Mat("c_soil6", new Color(0.31f, 0.22f, 0.14f), 0.05f, 0f, 0.6f),
        };
        stoneMats = new[] {
            Mat("c_stone1", new Color(0.55f, 0.55f, 0.53f), 0.1f, 0f, 0.6f),
            Mat("c_stone2", new Color(0.42f, 0.42f, 0.41f), 0.1f, 0f, 0.6f),
            Mat("c_stone3", new Color(0.62f, 0.58f, 0.5f), 0.1f, 0f, 0.6f),
            Mat("c_stone4", new Color(0.48f, 0.46f, 0.44f), 0.1f, 0f, 0.6f),
            Mat("c_stone5", new Color(0.36f, 0.36f, 0.37f), 0.1f, 0f, 0.6f),
        };
        // щебень: светлые и тёмные обломки гранита/известняка
        gravelMats = new[] {
            Mat("c_gravel1", new Color(0.46f, 0.46f, 0.45f), 0.1f, 0f, 0.6f),
            Mat("c_gravel2", new Color(0.58f, 0.57f, 0.54f), 0.1f, 0f, 0.6f),
            Mat("c_gravel3", new Color(0.36f, 0.36f, 0.36f), 0.1f, 0f, 0.6f),
            Mat("c_gravel4", new Color(0.66f, 0.63f, 0.57f), 0.1f, 0f, 0.6f),
            Mat("c_gravel5", new Color(0.50f, 0.47f, 0.43f), 0.1f, 0f, 0.6f),
            Mat("c_gravel6", new Color(0.30f, 0.30f, 0.31f), 0.1f, 0f, 0.6f),
        };
        const string pp = "Assets/Materials/Construction/granule.physicMaterial";
        granPhys = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(pp);
        if (granPhys == null) { granPhys = new PhysicsMaterial("granule"); AssetDatabase.CreateAsset(granPhys, pp); }
        granPhys.dynamicFriction = 0.6f; granPhys.staticFriction = 0.8f; granPhys.bounciness = 0f;
        granPhys.frictionCombine = PhysicsMaterialCombine.Average;   // скользкий кузов самосвала (Minimum) должен перебивать трение комков
        EditorUtility.SetDirty(granPhys);
        icosa = MakeIcosa();
        // несколько неправильных форм: острые обломки породы и более округлые комки грунта
        rockMeshes = new Mesh[5]; clumpMeshes = new Mesh[7];
        for (int i = 0; i < rockMeshes.Length; i++) rockMeshes[i] = MakeLump("granule_rock" + i, 100 + i, 0.30f, true);
        for (int i = 0; i < clumpMeshes.Length; i++) clumpMeshes[i] = MakeLump("granule_clump" + i, 200 + i, 0.34f, true);
    }

    // неправильный комок: вершины икосаэдра смещены вдоль радиуса случайно, чтобы получились разные формы (flat = рубленые грани, как у щебня)
    static Mesh MakeLump(string name, int seed, float jitter, bool flat) {
        var r = new Random(seed);
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        Vector3[] v = {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1) };
        int[] f = { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                    3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
        var pv = new Vector3[v.Length];
        // немного сплющиваем и вытягиваем по осям, чтобы комок не был шаром
        Vector3 stretch = new Vector3(0.7f + (float)r.NextDouble() * 0.6f, 0.55f + (float)r.NextDouble() * 0.6f, 0.7f + (float)r.NextDouble() * 0.6f);
        for (int i = 0; i < v.Length; i++) {
            float k = 1f + ((float)r.NextDouble() * 2f - 1f) * jitter;
            var d = v[i].normalized * 0.5f * k;
            pv[i] = new Vector3(d.x * stretch.x, d.y * stretch.y, d.z * stretch.z);
        }
        var verts = new List<Vector3>(); var tris = new List<int>();
        for (int i = 0; i < f.Length; i++) { verts.Add(pv[f[i]]); tris.Add(i); }
        var m = new Mesh { name = name };
        m.SetVertices(verts); m.SetTriangles(tris, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        string path = MeshDir + "/" + name + ".asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { old.Clear(); EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); EditorUtility.SetDirty(old); return old; }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // низкополигональный камешек (икосаэдр, плоское затенение), диаметр 1
    static Mesh MakeIcosa() {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        Vector3[] v = {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1) };
        int[] f = { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                    3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
        var verts = new List<Vector3>(); var tris = new List<int>();
        for (int i = 0; i < f.Length; i++) { verts.Add(v[f[i]].normalized * 0.5f); tris.Add(i); }
        var m = new Mesh { name = "granule_icosa" };
        m.SetVertices(verts); m.SetTriangles(tris, 0); m.RecalculateNormals(); m.RecalculateBounds();
        string path = MeshDir + "/granule_icosa.asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { old.Clear(); EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); EditorUtility.SetDirty(old); return old; }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ------------------------------------------------------------------ примитивы

    static GameObject Empty(Transform parent, string name, Vector3 pos, float yaw = 0f) {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return g;
    }

    static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m, bool col = false, Vector3 euler = default) {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(euler);
        g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (!col) Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }

    // d - диаметр, h - высота; ось цилиндра по Y (euler поворачивает)
    static GameObject Cyl(Transform parent, string name, Vector3 pos, float d, float h, Material m, bool col = false, Vector3 euler = default) {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(euler);
        g.transform.localScale = new Vector3(d, h * 0.5f, d);
        g.GetComponent<Renderer>().sharedMaterial = m;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        if (col) {
            var mc = g.AddComponent<MeshCollider>();
            mc.sharedMesh = g.GetComponent<MeshFilter>().sharedMesh;
            mc.convex = true;
        }
        return g;
    }

    // звено техники: кинематическое тело, которое двигает скрипт машины
    static GameObject Part(Transform root, string name, Vector3 pos) {
        var g = Empty(root, name, pos);
        var rb = g.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        return g;
    }

    // стержень между двумя точками (для решётчатых конструкций)
    static GameObject Strut(Transform parent, string name, Vector3 a, Vector3 b, float thick, Material m) {
        var g = Box(parent, name, (a + b) * 0.5f, new Vector3(thick, thick, (b - a).magnitude), m);
        g.transform.localRotation = Quaternion.LookRotation((b - a).normalized, Mathf.Abs(Vector3.Dot((b - a).normalized, Vector3.up)) > 0.95f ? Vector3.right : Vector3.up);
        return g;
    }

    // ------------------------------------------------------------------ запуск

    [MenuItem("Tools/City/Practice 12-16/Build Construction Site")]
    public static void Build() {
        rnd = new Random(1216);
        granules.Clear();
        var old = GameObject.Find("ConstructionSite");
        if (old != null) Object.DestroyImmediate(old);
        MakeMaterials();

        var site = new GameObject("ConstructionSite");
        site.transform.position = Site;
        CarveGround(site.transform);
        BuildPadAndFence(site.transform);
        BuildFoundation(site.transform);
        BuildOffice(site.transform);
        BuildSoilMound(site.transform, new Vector3(-3.6f, 0f, -4f));

        var truck = BuildTruck(site.transform, new Vector3(-17.8f, 0f, -3.1f), 0f);
        var exc = BuildExcavator(site.transform, new Vector3(-11f, 0f, -4f), 0f);
        var dozer = BuildBulldozer(site.transform, new Vector3(12f, 0f, -14f), 0f);
        var crane = BuildCrane(site.transform, new Vector3(24f, 0f, 2f), 0f);

        // зона выгрузки для бульдозера
        BuildTargetZone(site.transform, new Vector3(12f, 0f, 14f), new Vector2(10f, 8f), "Площадка выгрузки (камни и грунт)");

        // сыпучие тела
        var gr = Empty(site.transform, "Granules", Vector3.zero);
        SpawnSandHeap(gr.transform, new Vector3(-11f, 0f, 3.2f), 1000);
        SpawnRubbleHeap(gr.transform, new Vector3(12f, 0f, -6f), 30, 360);
        SpawnBricks(gr.transform, new Vector3(24f, 0f, -12f), 70);
        SpawnCraneLoads(gr.transform);

        foreach (var m in Object.FindObjectsByType<Machine>(FindObjectsInactive.Include)) m.EditorApplyPose();
        Bake();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(site.scene);
        Debug.Log("Площадка построена: сыпучих тел " + granules.Count);
    }

    // ------------------------------------------------------------------ площадка

    static void BuildPadAndFence(Transform site) {
        // площадка с прямоугольным вырезом под котлован (в вырезе потом лежит грунт, который копает экскаватор)
        float hx0 = HoleCenter.x - HoleSize.x / 2f, hx1 = HoleCenter.x + HoleSize.x / 2f, hz0 = HoleCenter.y - HoleSize.y / 2f, hz1 = HoleCenter.y + HoleSize.y / 2f;
        float px0 = -PadW / 2f, px1 = PadW / 2f, pz0 = -PadD / 2f, pz1 = PadD / 2f;
        PadPiece(site, "PadW", px0, hx0, pz0, pz1);
        PadPiece(site, "PadE", hx1, px1, pz0, pz1);
        PadPiece(site, "PadS", hx0, hx1, pz0, hz0);
        PadPiece(site, "PadN", hx0, hx1, hz1, pz1);

        var fence = Empty(site, "Fence", Vector3.zero);
        float hx = PadW / 2f - 0.3f, hz = PadD / 2f - 0.3f;
        // бетонные блоки по периметру, въезд с запада (со стороны железной дороги)
        for (float x = -hx + 1.2f; x < hx; x += 2.45f) { FenceBlock(fence.transform, new Vector3(x, 0f, hz), 0f); FenceBlock(fence.transform, new Vector3(x, 0f, -hz), 0f); }
        for (float z = -hz + 1.2f; z < hz; z += 2.45f) {
            FenceBlock(fence.transform, new Vector3(hx, 0f, z), 90f);
            if (Mathf.Abs(z) > 6.5f) FenceBlock(fence.transform, new Vector3(-hx, 0f, z), 90f);
        }
        // въездной знак: полосатые стойки и табличка
        for (int s = -1; s <= 1; s += 2) {
            var post = Empty(fence.transform, "GatePost", new Vector3(-hx, 0f, 5.5f * s));
            for (int i = 0; i < 6; i++) Box(post.transform, "Stripe", new Vector3(0f, 0.3f + i * 0.5f, 0f), new Vector3(0.35f, 0.5f, 0.35f), i % 2 == 0 ? mStripeY : mStripeK, i == 0);
        }
        var board = Empty(fence.transform, "SignBoard", new Vector3(-hx - 0.2f, 0f, 0f), 270f);
        Box(board.transform, "Poles", new Vector3(-3f, 1.2f, 0f), new Vector3(0.12f, 2.4f, 0.12f), mDark);
        Box(board.transform, "Poles", new Vector3(3f, 1.2f, 0f), new Vector3(0.12f, 2.4f, 0.12f), mDark);
        Box(board.transform, "Board", new Vector3(0f, 2.9f, 0f), new Vector3(7.2f, 1.1f, 0.1f), mStripeY);
        var tgo = new GameObject("Text");
        tgo.transform.SetParent(board.transform, false);
        tgo.transform.localPosition = new Vector3(0f, 2.9f, -0.07f);
        tgo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        var tm = tgo.AddComponent<TextMesh>();
        tm.text = "СТРОЙПЛОЩАДКА";
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        tm.fontSize = 100; tm.characterSize = 0.065f;
        tm.color = new Color(0.1f, 0.1f, 0.1f);
        tgo.AddComponent<OneSidedLabel>();
    }

    static void FenceBlock(Transform parent, Vector3 p, float yaw) {
        var b = Box(parent, "Block", p + Vector3.up * 0.42f, new Vector3(2.4f, 0.84f, 0.55f), mConcrete, true);
        b.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        Box(b.transform, "Base", new Vector3(0f, -0.4f, 0f), new Vector3(1.04f, 0.2f, 1.5f), mConcreteDark);
    }

    static void BuildTargetZone(Transform site, Vector3 c, Vector2 size, string label) {
        var z = Empty(site, "DozerTargetZone", c);
        float t = 0.35f;
        // жёлто-чёрная рамка на земле (без коллайдеров - по ней можно ездить)
        Action<Vector3, Vector3> strip = (pos, sz) => {
            int n = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(sz.x, sz.z) / 0.8f));
            bool alongX = sz.x > sz.z;
            for (int i = 0; i < n; i++) {
                float step = (alongX ? sz.x : sz.z) / n;
                Vector3 off = (alongX ? Vector3.right : Vector3.forward) * (-(alongX ? sz.x : sz.z) / 2f + step * (i + 0.5f));
                Box(z.transform, "Stripe", pos + off + Vector3.up * 0.015f, alongX ? new Vector3(step, 0.03f, sz.z) : new Vector3(sz.x, 0.03f, step), i % 2 == 0 ? mStripeY : mStripeK);
            }
        };
        strip(new Vector3(0f, 0f, size.y / 2f), new Vector3(size.x + t, 0f, t));
        strip(new Vector3(0f, 0f, -size.y / 2f), new Vector3(size.x + t, 0f, t));
        strip(new Vector3(size.x / 2f, 0f, 0f), new Vector3(t, 0f, size.y - t));
        strip(new Vector3(-size.x / 2f, 0f, 0f), new Vector3(t, 0f, size.y - t));
        var zc = z.AddComponent<ZoneCounter>();
        zc.label = label;
        zc.centerLocal = new Vector3(0f, 0.8f, 0f);
        zc.halfSize = new Vector3(size.x / 2f, 0.8f, size.y / 2f);
        zc.brick = false;
    }

    static void BuildFoundation(Transform site) {
        var f = Empty(site, "Foundation", new Vector3(26f, 0f, 18f));
        Box(f.transform, "Slab", new Vector3(0f, 0.2f, 0f), new Vector3(10f, 0.4f, 8f), mConcrete, true);
        // арматурные колонны по углам
        foreach (var p in new[] { new Vector3(-4.6f, 0, -3.6f), new Vector3(4.6f, 0, -3.6f), new Vector3(-4.6f, 0, 3.6f), new Vector3(4.6f, 0, 3.6f) })
            Box(f.transform, "Column", p + Vector3.up * 2.4f, new Vector3(0.5f, 4f, 0.5f), mConcreteDark, true);
        Box(f.transform, "Beam", new Vector3(0f, 4.3f, -3.6f), new Vector3(9.7f, 0.4f, 0.5f), mConcreteDark);
        Box(f.transform, "Beam", new Vector3(0f, 4.3f, 3.6f), new Vector3(9.7f, 0.4f, 0.5f), mConcreteDark);
        // полоса безопасности
        var zc = f.AddComponent<ZoneCounter>();
        zc.label = "Кирпичи на фундаменте (кран)";
        zc.centerLocal = new Vector3(0f, 1.2f, 0f);
        zc.halfSize = new Vector3(4.8f, 0.9f, 3.8f);
        zc.sand = false; zc.stone = false;
    }

    static void BuildOffice(Transform site) {
        var o = Empty(site, "Office", new Vector3(-24f, 0f, 21f));
        Box(o.transform, "Hull", new Vector3(0f, 1.4f, 0f), new Vector3(6.4f, 2.6f, 2.6f), mOffice, true);
        Box(o.transform, "Roof", new Vector3(0f, 2.78f, 0f), new Vector3(6.6f, 0.16f, 2.8f), mSteel);
        Box(o.transform, "Door", new Vector3(-1.6f, 1.1f, -1.32f), new Vector3(0.9f, 2.0f, 0.06f), mWood);
        Box(o.transform, "Window", new Vector3(0.6f, 1.6f, -1.32f), new Vector3(1.6f, 0.9f, 0.06f), mGlass);
        Box(o.transform, "Window", new Vector3(2.3f, 1.6f, -1.32f), new Vector3(1.0f, 0.9f, 0.06f), mGlass);
        Box(o.transform, "Skid", new Vector3(0f, 0.12f, 0f), new Vector3(6.2f, 0.24f, 2.4f), mDark);
        // штабель труб
        var pipes = Empty(site, "Pipes", new Vector3(-26f, 0f, -20f));
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 4 - row; i++)
                Cyl(pipes.transform, "Pipe", new Vector3(-1.5f + i * 0.62f + row * 0.31f, 0.3f + row * 0.54f, 0f), 0.56f, 4.5f, mSteel, false, new Vector3(0f, 0f, 90f)).transform.localRotation = Quaternion.Euler(90f, 0f, 90f);
        Box(pipes.transform, "Collider", new Vector3(0f, 0.9f, 0f), new Vector3(4.6f, 1.8f, 2.2f), mDark, true).GetComponent<Renderer>().enabled = false;
    }

    // ------------------------------------------------------------------ грунтовая насыпь (её копает экскаватор)

    static void PadPiece(Transform site, string name, float x0, float x1, float z0, float z1) {
        if (x1 - x0 < 0.01f || z1 - z0 < 0.01f) return;
        var pad = Box(site, name, new Vector3((x0 + x1) / 2f, -0.05f, (z0 + z1) / 2f), new Vector3(x1 - x0, 0.1f, z1 - z0), mPad, true);
        pad.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // Плоскость города (Plane) заменяем четырьмя такими же кусками вокруг котлована, иначе яма была бы закрыта землёй города
    static void CarveGround(Transform site) {
        var old = GameObject.Find("GroundWithPit");
        if (old != null) Object.DestroyImmediate(old);
        GameObject plane = null;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)) if (t.name == "Plane" && t.parent == null) { plane = t.gameObject; break; }
        if (plane == null) { Debug.LogWarning("Plane города не найден, котлован не вырезан"); return; }
        var parent = new GameObject("GroundWithPit");
        float e = plane.GetComponent<MeshRenderer>().bounds.extents.x;
        float cx = site.position.x + HoleCenter.x, cz = site.position.z + HoleCenter.y;
        float x0 = cx - HoleSize.x / 2f, x1 = cx + HoleSize.x / 2f, z0 = cz - HoleSize.y / 2f, z1 = cz + HoleSize.y / 2f;
        GroundPiece(plane, parent.transform, "Plane_W", -e, x0, -e, e);
        GroundPiece(plane, parent.transform, "Plane_E", x1, e, -e, e);
        GroundPiece(plane, parent.transform, "Plane_S", x0, x1, -e, z0);
        GroundPiece(plane, parent.transform, "Plane_N", x0, x1, z1, e);
        plane.SetActive(false);
    }

    static void GroundPiece(GameObject plane, Transform parent, string name, float x0, float x1, float z0, float z1) {
        var g = Object.Instantiate(plane, parent);
        g.name = name;
        g.SetActive(true);
        g.transform.position = new Vector3((x0 + x1) / 2f, plane.transform.position.y, (z0 + z1) / 2f);
        g.transform.rotation = Quaternion.identity;
        g.transform.localScale = new Vector3((x1 - x0) / 10f, 1f, (z1 - z0) / 10f);
    }

    static void BuildSoilMound(Transform site, Vector3 c) {
        var mats = soilMats;
        var mFloor = Mat("c_pit_floor", new Color(0.36f, 0.26f, 0.16f), 0.05f, 0f, 0.6f);
        float hw = HoleSize.x / 2f, hd = HoleSize.y / 2f;
        // дно и стенки котлована (видны, когда грунт выкопан)
        var pit = Empty(site, "Pit", new Vector3(HoleCenter.x, 0f, HoleCenter.y));
        Box(pit.transform, "Floor", new Vector3(0f, -PitDepth - 0.05f, 0f), new Vector3(HoleSize.x, 0.1f, HoleSize.y), mFloor, true);
        float wh = PitDepth - 0.05f, wy = -PitDepth + wh / 2f;
        Box(pit.transform, "WallN", new Vector3(0f, wy, hd + 0.15f), new Vector3(HoleSize.x + 0.6f, wh, 0.3f), mFloor, true);
        Box(pit.transform, "WallS", new Vector3(0f, wy, -hd - 0.15f), new Vector3(HoleSize.x + 0.6f, wh, 0.3f), mFloor, true);
        Box(pit.transform, "WallE", new Vector3(hw + 0.15f, wy, 0f), new Vector3(0.3f, wh, HoleSize.y), mFloor, true);
        Box(pit.transform, "WallW", new Vector3(-hw - 0.15f, wy, 0f), new Vector3(0.3f, wh, HoleSize.y), mFloor, true);

        // грунт в котловане: ячейки от дна до уровня земли
        var root = Empty(site, "SoilFill", new Vector3(c.x, -PitDepth, c.z));
        var ds = root.AddComponent<DiggableSoil>();
        ds.nx = Mathf.RoundToInt(HoleSize.x / 0.6f); ds.nz = Mathf.RoundToInt(HoleSize.y / 0.6f); ds.layers = 3; ds.cell = 0.6f; ds.layerHeight = PitDepth / 3f; ds.clodsPerCell = 22; ds.clodMin = 0.12f; ds.clodMax = 0.26f;
        ds.clodMesh = icosa; ds.clodMeshes = clumpMeshes; ds.clodMaterials = mats; ds.clodPhysics = granPhys;
        for (int i = 0; i < ds.nx; i++)
            for (int j = 0; j < ds.nz; j++)
                for (int k = 0; k < ds.layers; k++) {
                    var p = new Vector3((i + 0.5f - ds.nx / 2f) * ds.cell, (k + 0.5f) * ds.layerHeight, (j + 0.5f - ds.nz / 2f) * ds.cell);
                    var b = Box(root.transform, "Cell", p, new Vector3(ds.cell, ds.layerHeight, ds.cell), mats[rnd.Next(mats.Length)], true);
                    b.GetComponent<Collider>().enabled = k == ds.layers - 1;   // коллайдер только у верхнего слоя; нижние получают его, когда верх выкопан
                }
    }

    // ------------------------------------------------------------------ бульдозер

    static Machine BuildBulldozer(Transform site, Vector3 p, float yaw) {
        var root = Empty(site, "Bulldozer", p, yaw);
        var d = root.AddComponent<Bulldozer>();
        d.machineName = "бульдозер";
        d.cameraDistance = 11f;
        d.cameraTargetLocal = new Vector3(0f, 1.2f, 1.5f);
        d.exitLocal = new Vector3(-3.4f, 0f, 0f);
        d.footCenter = new Vector3(0f, 1.0f, 0.75f);
        d.footHalf = new Vector3(1.95f, 0.55f, 2.8f);

        var body = Part(root.transform, "Body", Vector3.zero).transform;
        foreach (int s in new[] { -1, 1 }) {
            Box(body, "Track", new Vector3(1.05f * s, 0.5f, 0f), new Vector3(0.85f, 1.0f, 3.9f), mDark, true);
            foreach (float z in new[] { -1.85f, 1.85f }) Cyl(body, "Wheel", new Vector3(1.05f * s, 0.5f, z), 1.0f, 0.9f, mSteel, false, new Vector3(0f, 0f, 90f));
            for (int i = 0; i < 5; i++) Cyl(body, "Roller", new Vector3(1.48f * s, 0.3f, -1.4f + i * 0.7f), 0.34f, 0.12f, mSteel, false, new Vector3(0f, 0f, 90f));
        }
        Box(body, "Hull", new Vector3(0f, 1.0f, 0.1f), new Vector3(1.5f, 0.85f, 3.2f), mYellow, true);
        Box(body, "Hood", new Vector3(0f, 1.7f, 1.0f), new Vector3(1.55f, 0.7f, 1.7f), mYellow, true);
        Box(body, "Grill", new Vector3(0f, 1.65f, 1.87f), new Vector3(1.2f, 0.5f, 0.06f), mDark);
        Box(body, "CabBase", new Vector3(0f, 1.62f, -0.6f), new Vector3(1.6f, 0.5f, 1.5f), mYellow, true);
        Box(body, "CabGlass", new Vector3(0f, 2.3f, -0.6f), new Vector3(1.45f, 1.25f, 1.35f), mGlass, true);
        Box(body, "CabRoof", new Vector3(0f, 2.98f, -0.55f), new Vector3(1.75f, 0.1f, 1.7f), mYellow);
        foreach (float x in new[] { -0.74f, 0.74f })
            foreach (float z in new[] { -1.25f, 0.1f }) Box(body, "Pillar", new Vector3(x, 2.3f, z), new Vector3(0.1f, 1.3f, 0.1f), mYellow);
        Cyl(body, "Exhaust", new Vector3(0.5f, 2.35f, 1.35f), 0.16f, 0.9f, mDark);
        Box(body, "Ripper", new Vector3(0f, 1.0f, -1.9f), new Vector3(1.2f, 0.5f, 0.6f), mYellowDark, true);
        foreach (int s in new[] { -1, 1 }) Box(body, "Light", new Vector3(0.55f * s, 1.95f, 1.9f), new Vector3(0.25f, 0.18f, 0.06f), mLight);

        var blade = Part(root.transform, "Blade", d.bladePivot).transform;
        Box(blade, "Plate", new Vector3(0f, -0.2f, 2.6f), new Vector3(3.7f, 1.1f, 0.22f), mYellow, true, new Vector3(8f, 0f, 0f));
        Box(blade, "Edge", new Vector3(0f, -0.74f, 2.66f), new Vector3(3.7f, 0.12f, 0.34f), mSteel, true);
        foreach (int s in new[] { -1, 1 }) {
            Box(blade, "Wing", new Vector3(1.85f * s, -0.25f, 2.28f), new Vector3(0.12f, 0.9f, 0.7f), mYellowDark, true);
            Box(blade, "Arm", new Vector3(1.72f * s, -0.12f, 1.2f), new Vector3(0.2f, 0.32f, 2.5f), mYellowDark);
            Box(blade, "Ram", new Vector3(1.0f * s, 0.2f, 1.4f), new Vector3(0.14f, 0.14f, 1.8f), mSteel, false, new Vector3(-10f, 0f, 0f));
        }
        return d;
    }

    // ------------------------------------------------------------------ экскаватор

    static Machine BuildExcavator(Transform site, Vector3 p, float yaw) {
        var root = Empty(site, "Excavator", p, yaw);
        var e = root.AddComponent<Excavator>();
        e.machineName = "экскаватор";
        e.cameraDistance = 15f;
        e.exitLocal = new Vector3(-3.6f, 0f, -0.5f);
        e.footCenter = new Vector3(0f, 1.0f, 0f);
        e.footHalf = new Vector3(1.85f, 0.6f, 2.2f);

        var tr = Part(root.transform, "Tracks", Vector3.zero).transform;
        foreach (int s in new[] { -1, 1 }) {
            Box(tr, "Track", new Vector3(1.3f * s, 0.5f, 0f), new Vector3(0.95f, 1.0f, 4.3f), mDark, true);
            foreach (float z in new[] { -2.0f, 2.0f }) Cyl(tr, "Wheel", new Vector3(1.3f * s, 0.5f, z), 1.0f, 0.95f, mSteel, false, new Vector3(0f, 0f, 90f));
            for (int i = 0; i < 6; i++) Cyl(tr, "Roller", new Vector3(1.8f * s, 0.3f, -1.7f + i * 0.68f), 0.34f, 0.1f, mSteel, false, new Vector3(0f, 0f, 90f));
        }
        Box(tr, "Hull", new Vector3(0f, 0.8f, 0f), new Vector3(1.7f, 0.9f, 3.0f), mYellowDark, true);
        Cyl(tr, "Ring", new Vector3(0f, 1.3f, 0f), 1.7f, 0.12f, mSteel);

        var cab = Part(root.transform, "Cabin", e.turntable).transform;
        Box(cab, "Deck", new Vector3(0f, 0.2f, -0.2f), new Vector3(2.9f, 0.4f, 3.5f), mYellow, true);
        Box(cab, "Counterweight", new Vector3(0f, 0.85f, -1.75f), new Vector3(2.7f, 1.1f, 0.9f), mDark, true);
        Box(cab, "Engine", new Vector3(0.6f, 0.85f, -0.55f), new Vector3(1.4f, 0.9f, 1.9f), mYellow, true);
        Box(cab, "Grille", new Vector3(0.6f, 0.9f, -1.52f), new Vector3(1.1f, 0.5f, 0.05f), mDark);
        Box(cab, "CabGlass", new Vector3(-0.95f, 1.2f, 0.65f), new Vector3(1.1f, 1.6f, 1.4f), mGlass, true);
        Box(cab, "CabRoof", new Vector3(-0.95f, 2.05f, 0.62f), new Vector3(1.3f, 0.1f, 1.6f), mYellow);
        foreach (float x in new[] { -1.46f, -0.44f })
            foreach (float z in new[] { 0.0f, 1.3f }) Box(cab, "Pillar", new Vector3(x, 1.2f, z), new Vector3(0.09f, 1.6f, 0.09f), mYellow);
        Box(cab, "BoomBase", new Vector3(0f, 0.9f, 1.15f), new Vector3(0.95f, 1.1f, 0.8f), mYellowDark, true);
        Cyl(cab, "Exhaust", new Vector3(1.0f, 1.8f, -0.5f), 0.16f, 0.9f, mDark);
        Box(cab, "Handrail", new Vector3(1.38f, 0.75f, 0.3f), new Vector3(0.05f, 0.05f, 2.4f), mSteel);

        var bm = Part(root.transform, "Boom", e.turntable + e.boomPivot).transform;
        float L = e.boomLength, rise = 0.55f, half = L / 2f;
        float ang = Mathf.Atan2(rise, half) * Mathf.Rad2Deg;
        float seg = Mathf.Sqrt(half * half + rise * rise);
        Box(bm, "BoomA", new Vector3(0f, rise * 0.5f, half * 0.5f), new Vector3(0.6f, 0.7f, seg), mYellow, true, new Vector3(-ang, 0f, 0f));
        Box(bm, "BoomB", new Vector3(0f, rise * 0.5f, half * 1.5f), new Vector3(0.5f, 0.6f, seg), mYellow, true, new Vector3(ang, 0f, 0f));
        Box(bm, "Ram", new Vector3(0f, -0.4f, 1.5f), new Vector3(0.22f, 0.22f, 2.3f), mSteel, false, new Vector3(-6f, 0f, 0f));

        var st = Part(root.transform, "Stick", Vector3.zero).transform;
        Box(st, "StickBody", new Vector3(0f, 0.0f, e.stickLength * 0.5f), new Vector3(0.42f, 0.5f, e.stickLength + 0.3f), mYellow, true);
        Box(st, "Ram", new Vector3(0f, 0.38f, 1.0f), new Vector3(0.18f, 0.18f, 1.6f), mSteel);

        var bk = Part(root.transform, "Bucket", Vector3.zero).transform;
        BuildBucket(bk);
        return e;
    }

    // ковш: в локальных осях ось звена +Z к зубьям, устье смотрит в -Y (внутрь "к машине" при подвороте); внутренний объём ~1.3 x 0.7 x 0.9
    static void BuildBucket(Transform b) {
        float w = 1.7f, d = 0.5f;
        Box(b, "Back", new Vector3(0f, d, 0.52f), new Vector3(w, 0.07f, 1.0f), mYellowDark, true);
        Box(b, "Top", new Vector3(0f, 0f, 0.07f), new Vector3(w, 2f * d + 0.07f, 0.1f), mYellowDark, true);
        Box(b, "Lip", new Vector3(0f, 0.28f, 1.02f), new Vector3(w, 0.7f, 0.07f), mSteel, true, new Vector3(-22f, 0f, 0f));
        foreach (int s in new[] { -1, 1 }) Box(b, "Side", new Vector3((w * 0.5f - 0.035f) * s, 0f, 0.52f), new Vector3(0.07f, 2f * d + 0.07f, 1.05f), mYellowDark, true);
        for (int i = 0; i < 6; i++) Box(b, "Tooth", new Vector3(-0.7f + i * 0.28f, -0.1f, 1.16f), new Vector3(0.1f, 0.15f, 0.26f), mSteel, false, new Vector3(18f, 0f, 0f));
        Cyl(b, "Pin", new Vector3(0f, 0.0f, 0f), 0.22f, 0.7f, mSteel, false, new Vector3(0f, 0f, 90f));
    }

    // ------------------------------------------------------------------ самосвал

    static Machine BuildTruck(Transform site, Vector3 p, float yaw) {
        var root = Empty(site, "DumpTruck", p, yaw);
        var t = root.AddComponent<DumpTruck>();
        t.machineName = "самосвал";
        t.cameraDistance = 13f;
        t.cameraTargetLocal = new Vector3(0f, 1.8f, 0f);
        t.exitLocal = new Vector3(-3.3f, 0f, 2.4f);
        t.footCenter = new Vector3(0f, 1.3f, 0f);
        t.footHalf = new Vector3(1.4f, 0.8f, 3.7f);

        var ch = Part(root.transform, "Chassis", Vector3.zero).transform;
        Box(ch, "Frame", new Vector3(0f, 0.95f, -0.2f), new Vector3(1.6f, 0.4f, 7.0f), mDark, true);
        Box(ch, "Cab", new Vector3(0f, 2.0f, 2.55f), new Vector3(2.4f, 1.6f, 1.75f), mOrange, true);
        Box(ch, "CabRoof", new Vector3(0f, 2.86f, 2.5f), new Vector3(2.5f, 0.14f, 1.9f), mOrange);
        Box(ch, "Windshield", new Vector3(0f, 2.35f, 3.44f), new Vector3(2.0f, 0.8f, 0.05f), mGlass);
        foreach (int s in new[] { -1, 1 }) {
            Box(ch, "SideWindow", new Vector3(1.21f * s, 2.35f, 2.9f), new Vector3(0.05f, 0.75f, 0.95f), mGlass);
            Box(ch, "Headlight", new Vector3(0.85f * s, 1.25f, 3.45f), new Vector3(0.35f, 0.2f, 0.06f), mLight);
            Box(ch, "Mirror", new Vector3(1.4f * s, 2.4f, 3.3f), new Vector3(0.1f, 0.5f, 0.2f), mDark);
        }
        Box(ch, "Bumper", new Vector3(0f, 0.85f, 3.55f), new Vector3(2.5f, 0.3f, 0.22f), mDark, true);
        Box(ch, "Step", new Vector3(0f, 1.1f, 3.45f), new Vector3(2.2f, 0.12f, 0.1f), mSteel);
        Cyl(ch, "Exhaust", new Vector3(1.05f, 2.7f, 1.55f), 0.16f, 1.2f, mDark);
        var wheels = new List<Transform>();
        foreach (float z in new[] { 2.4f, -1.3f, -2.7f })
            foreach (int s in new[] { -1, 1 }) {
                var spin = Empty(ch, "WheelSpin", new Vector3(1.2f * s, 0.55f, z));
                wheels.Add(spin.transform);
                Cyl(spin.transform, "Tire", Vector3.zero, 1.1f, 0.5f, mDark, false, new Vector3(0f, 0f, 90f));
                Cyl(spin.transform, "Rim", new Vector3(0.06f * s, 0f, 0f), 0.6f, 0.52f, mSteel, false, new Vector3(0f, 0f, 90f));
                Box(spin.transform, "Lug", new Vector3(0.28f * s, 0f, 0f), new Vector3(0.05f, 0.1f, 0.9f), mDark);
            }
        t.wheels = wheels.ToArray();
        t.wheelRadius = 0.55f;
        Box(ch, "Fender", new Vector3(0f, 1.35f, -2.0f), new Vector3(2.7f, 0.15f, 2.2f), mDark);

        var bed = Part(root.transform, "Bed", t.bedHinge).transform;
        Box(bed, "Floor", new Vector3(0f, 0.1f, 2.6f), new Vector3(2.5f, 0.2f, 5.2f), mSteel, true);
        foreach (int s in new[] { -1, 1 }) Box(bed, "Wall", new Vector3(1.175f * s, 0.75f, 2.6f), new Vector3(0.15f, 1.1f, 5.2f), mYellowDark, true);
        Box(bed, "Headboard", new Vector3(0f, 1.0f, 5.125f), new Vector3(2.5f, 1.6f, 0.15f), mYellowDark, true);
        Box(bed, "Canopy", new Vector3(0f, 1.85f, 4.65f), new Vector3(2.5f, 0.1f, 1.1f), mYellowDark);
        Box(bed, "Underframe", new Vector3(0f, -0.2f, 2.6f), new Vector3(1.8f, 0.3f, 5.0f), mDark);
        for (int i = 0; i < 4; i++) foreach (int s in new[] { -1, 1 }) Box(bed, "Rib", new Vector3(1.27f * s, 0.75f, 0.8f + i * 1.2f), new Vector3(0.06f, 1.0f, 0.12f), mSteel);
        var zone = bed.gameObject.AddComponent<ZoneCounter>();
        zone.label = "Грунт и камни в кузове самосвала";
        zone.centerLocal = new Vector3(0f, 0.8f, 2.6f);
        zone.halfSize = new Vector3(1.15f, 0.75f, 2.5f);
        zone.brick = false;

        var gate = Part(root.transform, "Gate", t.bedHinge + t.gateHinge).transform;
        Box(gate, "Gate", new Vector3(0f, -0.5f, -0.07f), new Vector3(2.4f, 1.0f, 0.14f), mYellowDark, true);
        Box(gate, "Brace", new Vector3(0f, -0.5f, -0.16f), new Vector3(2.2f, 0.1f, 0.06f), mSteel);
        return t;
    }

    // ------------------------------------------------------------------ башенный кран

    static Machine BuildCrane(Transform site, Vector3 p, float yaw) {
        var root = Empty(site, "TowerCrane", p, yaw);
        var c = root.AddComponent<TowerCrane>();
        c.machineName = "башенный кран (кабина)";
        c.cameraDistance = 20f;
        c.exitLocal = new Vector3(-3.6f, 0f, 0.5f);
        float top = c.towerTop.y;

        Box(root.transform, "Base", new Vector3(0f, 0.6f, 0f), new Vector3(4.4f, 1.2f, 4.4f), mConcrete, true);
        Box(root.transform, "BaseWeights", new Vector3(0f, 1.5f, 0f), new Vector3(3.2f, 0.6f, 3.2f), mConcreteDark);
        Box(root.transform, "MastCore", new Vector3(0f, top * 0.5f + 0.6f, 0f), new Vector3(1.3f, top - 1.2f, 1.3f), mYellow, true);
        // решётчатая мачта вокруг сердечника
        float ms = 0.95f;
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) Box(root.transform, "Leg", new Vector3(ms * sx, top * 0.5f + 0.6f, ms * sz), new Vector3(0.22f, top - 1.2f, 0.22f), mYellow);
        int segs = 12; float y0 = 1.2f, dy = (top - 1.2f) / segs;
        for (int i = 0; i <= segs; i++) {
            float y = y0 + i * dy;
            Box(root.transform, "RingX", new Vector3(0f, y, ms), new Vector3(ms * 2f, 0.12f, 0.12f), mYellow);
            Box(root.transform, "RingX", new Vector3(0f, y, -ms), new Vector3(ms * 2f, 0.12f, 0.12f), mYellow);
            Box(root.transform, "RingZ", new Vector3(ms, y, 0f), new Vector3(0.12f, 0.12f, ms * 2f), mYellow);
            Box(root.transform, "RingZ", new Vector3(-ms, y, 0f), new Vector3(0.12f, 0.12f, ms * 2f), mYellow);
            if (i == segs) break;
            float ya = y, yb = y + dy; bool flip = i % 2 == 0;
            Strut(root.transform, "Diag", new Vector3(flip ? -ms : ms, ya, ms), new Vector3(flip ? ms : -ms, yb, ms), 0.09f, mYellow);
            Strut(root.transform, "Diag", new Vector3(flip ? ms : -ms, ya, -ms), new Vector3(flip ? -ms : ms, yb, -ms), 0.09f, mYellow);
            Strut(root.transform, "Diag", new Vector3(ms, ya, flip ? -ms : ms), new Vector3(ms, yb, flip ? ms : -ms), 0.09f, mYellow);
            Strut(root.transform, "Diag", new Vector3(-ms, ya, flip ? ms : -ms), new Vector3(-ms, yb, flip ? -ms : ms), 0.09f, mYellow);
        }
        // лестница-ограждение сбоку
        Box(root.transform, "Ladder", new Vector3(0f, top * 0.5f + 0.6f, -1.25f), new Vector3(0.5f, top - 1.2f, 0.06f), mSteel);

        // поворотная часть: стрела вперёд, противовес назад, кабина
        var jib = Part(root.transform, "Jib", c.towerTop).transform;
        float jl = 26f;
        Cyl(jib, "SlewRing", new Vector3(0f, -0.45f, 0f), 2.4f, 0.5f, mSteel);
        Box(jib, "Turret", new Vector3(0f, 0.3f, 0f), new Vector3(1.6f, 1.2f, 2.2f), mYellow);
        foreach (int s in new[] { -1, 1 }) Box(jib, "BottomChord", new Vector3(0.6f * s, -0.2f, jl * 0.5f), new Vector3(0.14f, 0.14f, jl), mYellow);
        Box(jib, "TopChord", new Vector3(0f, 1.4f, jl * 0.5f), new Vector3(0.14f, 0.14f, jl), mYellow);
        for (int i = 0; i < 13; i++) {
            float za = i * 2f, zb = za + 2f; bool up = i % 2 == 0;
            Strut(jib, "Web", new Vector3(0.6f, -0.2f, za), new Vector3(0f, 1.4f, zb), 0.08f, mYellow);
            Strut(jib, "Web", new Vector3(-0.6f, -0.2f, za), new Vector3(0f, 1.4f, zb), 0.08f, mYellow);
            Box(jib, "Cross", new Vector3(0f, -0.2f, za), new Vector3(1.2f, 0.08f, 0.08f), mYellow);
        }
        foreach (int s in new[] { -1, 1 }) Box(jib, "CounterChord", new Vector3(0.6f * s, -0.2f, -4.2f), new Vector3(0.14f, 0.14f, 8.4f), mYellow);
        Box(jib, "CounterTop", new Vector3(0f, 1.2f, -4.2f), new Vector3(0.14f, 0.14f, 8.4f), mYellow);
        for (int i = 0; i < 4; i++) {
            Strut(jib, "CWeb", new Vector3(0.6f, -0.2f, -i * 2f), new Vector3(0f, 1.2f, -(i + 1) * 2f), 0.08f, mYellow);
            Strut(jib, "CWeb", new Vector3(-0.6f, -0.2f, -i * 2f), new Vector3(0f, 1.2f, -(i + 1) * 2f), 0.08f, mYellow);
        }
        Box(jib, "CounterWeight", new Vector3(0f, 0.15f, -7.4f), new Vector3(2.0f, 1.6f, 1.6f), mConcreteDark);
        Box(jib, "CounterWeight", new Vector3(0f, 0.15f, -5.8f), new Vector3(2.0f, 1.6f, 1.4f), mConcrete);
        // монтажная башенка и тяги
        Box(jib, "Apex", new Vector3(0f, 3.5f, 0f), new Vector3(0.3f, 4.2f, 0.3f), mYellow);
        Strut(jib, "TieFront", new Vector3(0f, 5.5f, 0f), new Vector3(0f, 1.4f, jl * 0.85f), 0.07f, mDark);
        Strut(jib, "TieFront2", new Vector3(0f, 5.5f, 0f), new Vector3(0f, 1.4f, jl * 0.45f), 0.07f, mDark);
        Strut(jib, "TieBack", new Vector3(0f, 5.5f, 0f), new Vector3(0f, 1.2f, -8.4f), 0.07f, mDark);
        // кабина оператора
        Box(jib, "OperatorCab", new Vector3(-1.5f, 0.3f, 1.1f), new Vector3(1.3f, 1.5f, 1.5f), mGlass);
        Box(jib, "CabRoof", new Vector3(-1.5f, 1.1f, 1.1f), new Vector3(1.45f, 0.1f, 1.65f), mYellow);
        Box(jib, "CabFloor", new Vector3(-1.5f, -0.5f, 1.1f), new Vector3(1.45f, 0.1f, 1.65f), mYellow);
        Box(jib, "Light", new Vector3(0f, 1.5f, jl + 0.1f), new Vector3(0.3f, 0.3f, 0.2f), mRed);

        var tr = Part(root.transform, "Trolley", Vector3.zero).transform;
        Box(tr, "TrolleyBody", Vector3.zero, new Vector3(1.4f, 0.35f, 1.0f), mDark);
        foreach (int s in new[] { -1, 1 }) Cyl(tr, "Wheel", new Vector3(0.6f * s, 0.25f, 0f), 0.35f, 0.1f, mSteel, false, new Vector3(0f, 0f, 90f));

        var hook = Part(root.transform, "Hook", Vector3.zero).transform;
        Box(hook, "Block", new Vector3(0f, 0.2f, 0f), new Vector3(0.7f, 0.9f, 0.5f), mYellowDark);
        Cyl(hook, "Pulley", new Vector3(0f, 0.55f, 0f), 0.5f, 0.2f, mSteel, false, new Vector3(0f, 0f, 90f));
        Box(hook, "Shank", new Vector3(0f, -0.45f, 0f), new Vector3(0.14f, 0.55f, 0.14f), mDark);
        Box(hook, "Hook1", new Vector3(0.12f, -0.8f, 0f), new Vector3(0.4f, 0.12f, 0.14f), mDark);
        Box(hook, "Hook2", new Vector3(0.3f, -0.68f, 0f), new Vector3(0.12f, 0.35f, 0.14f), mDark);

        var cable = Cyl(root.transform, "Cable", Vector3.zero, 0.07f, 2f, mDark);
        cable.transform.localScale = new Vector3(0.07f, 1f, 0.07f);
        return c;
    }

    // ------------------------------------------------------------------ сыпучие тела

    static void Common(GameObject g, float mass, GranuleKind kind) {
        var rb = g.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.linearDamping = kind == GranuleKind.Sand ? 0.25f : 0.05f;
        rb.angularDamping = kind == GranuleKind.Sand ? 6f : 1.5f;
        rb.sleepThreshold = 0.25f;
        // мягкое выталкивание из ковша: крошки не "стреляют" вверх, когда ковш заходит в кучу
        rb.maxDepenetrationVelocity = kind == GranuleKind.Sand ? 0.8f : 2.5f;
        if (kind == GranuleKind.Sand) { rb.solverIterations = 8; rb.solverVelocityIterations = 2; }
        rb.collisionDetectionMode = kind == GranuleKind.Brick ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.Discrete;
        g.AddComponent<Granule>().kind = kind;
        granules.Add(rb);
    }

    static float R01() { return (float)rnd.NextDouble(); }

    // комок грунта (gravel = мелкий обломок щебня): размер чаще мелкий, форма и цвет случайные
    static GameObject SandBall(Transform parent, Vector3 pos, bool gravel = false) {
        var g = new GameObject(gravel ? "Gravel" : "Soil");
        g.transform.SetParent(parent, false);
        g.transform.position = pos;
        g.transform.rotation = Quaternion.Euler(R01() * 360f, R01() * 360f, R01() * 360f);
        float d = gravel ? Mathf.Lerp(0.10f, 0.21f, Mathf.Pow(R01(), 1.5f)) : Mathf.Lerp(0.12f, 0.26f, Mathf.Pow(R01(), 1.7f));
        g.transform.localScale = new Vector3(d * (0.9f + R01() * 0.2f), d * (0.75f + R01() * 0.3f), d * (0.9f + R01() * 0.2f));
        g.AddComponent<MeshFilter>().sharedMesh = gravel ? rockMeshes[rnd.Next(rockMeshes.Length)] : clumpMeshes[rnd.Next(clumpMeshes.Length)];
        g.AddComponent<MeshRenderer>().sharedMaterial = gravel ? gravelMats[rnd.Next(gravelMats.Length)] : sandMats[rnd.Next(sandMats.Length)];
        var sc = g.AddComponent<BoxCollider>();
        sc.size = Vector3.one * (gravel ? 0.8f : 0.74f); sc.sharedMaterial = granPhys;
        Common(g, Mathf.Max(0.05f, 37f * d * d * d), GranuleKind.Sand);
        return g;
    }

    // камень покрупнее: рубленые грани, разные размеры (от булыжника до валуна)
    static GameObject Stone(Transform parent, Vector3 pos) {
        var g = new GameObject("Stone");
        g.transform.SetParent(parent, false);
        g.transform.position = pos;
        g.transform.rotation = Quaternion.Euler(R01() * 360f, R01() * 360f, R01() * 360f);
        float s = Mathf.Lerp(0.26f, 0.55f, Mathf.Pow(R01(), 1.4f));
        g.transform.localScale = new Vector3(s, s * (0.7f + R01() * 0.3f), s * (0.8f + R01() * 0.3f));
        g.AddComponent<MeshFilter>().sharedMesh = rockMeshes[rnd.Next(rockMeshes.Length)];
        g.AddComponent<MeshRenderer>().sharedMaterial = stoneMats[rnd.Next(stoneMats.Length)];
        var bc = g.AddComponent<BoxCollider>();
        bc.size = Vector3.one * 0.78f; bc.sharedMaterial = granPhys;
        Common(g, Mathf.Max(0.5f, 4f * Mathf.Pow(s / 0.45f, 3f)), GranuleKind.Stone);
        var pk = g.AddComponent<Pickable>(); pk.displayName = "камень";
        return g;
    }

    static GameObject BrickObj(Transform parent, Vector3 pos, float yaw) {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = "Brick";
        g.transform.SetParent(parent, false);
        g.transform.position = pos;
        g.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        g.transform.localScale = new Vector3(0.3f, 0.1f, 0.15f);
        g.GetComponent<Renderer>().sharedMaterial = rnd.Next(2) == 0 ? mBrick1 : mBrick2;
        g.GetComponent<Collider>().sharedMaterial = granPhys;
        Common(g, 2.5f, GranuleKind.Brick);
        var pk = g.AddComponent<Pickable>(); pk.displayName = "кирпич";
        return g;
    }

    // решётка шариков в виде столба над точкой: после запекания физикой превращается в естественный холм
    static void Lattice(Vector3 c, int n, float radius, float spacing, float y0, Func<Vector3, GameObject> make) {
        int placed = 0;
        for (int layer = 0; placed < n; layer++) {
            for (float x = -radius; x <= radius && placed < n; x += spacing)
                for (float z = -radius; z <= radius && placed < n; z += spacing) {
                    if (x * x + z * z > radius * radius) continue;
                    Vector3 j = new Vector3((float)(rnd.NextDouble() - 0.5), 0f, (float)(rnd.NextDouble() - 0.5)) * spacing * 0.2f;
                    make(c + new Vector3(x + (layer % 2) * spacing * 0.5f, y0 + layer * spacing, z) + j);
                    placed++;
                }
        }
    }

    static void SpawnSandHeap(Transform parent, Vector3 c, int n) {
        var g = Empty(parent, "SandHeap", Vector3.zero);
        Lattice(Site + c, n, 1.3f, 0.2f, 0.12f, p => SandBall(g.transform, p));
    }

    static void SpawnRubbleHeap(Transform parent, Vector3 c, int stones, int gravel) {
        var g = Empty(parent, "RubbleHeap", Vector3.zero);
        int total = stones + gravel; var list = new List<int>();
        for (int i = 0; i < total; i++) list.Add(i < stones ? 1 : 0);
        for (int i = list.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); int t = list[i]; list[i] = list[j]; list[j] = t; }
        int k = 0;
        Lattice(Site + c, total, 1.5f, 0.24f, 0.2f, p => { bool st = list[k++] == 1; return st ? Stone(g.transform, p) : SandBall(g.transform, p, true); });
    }

    static void SpawnBricks(Transform parent, Vector3 c, int n) {
        var g = Empty(parent, "BrickPile", Vector3.zero);
        int placed = 0;
        for (int layer = 0; placed < n; layer++)
            for (int i = 0; i < 5 && placed < n; i++)
                for (int j = 0; j < 4 && placed < n; j++) {
                    BrickObj(g.transform, Site + c + new Vector3((i - 2) * 0.36f, 0.08f + layer * 0.12f, (j - 1.5f) * 0.2f) + new Vector3((float)(rnd.NextDouble() - 0.5) * 0.05f, 0f, (float)(rnd.NextDouble() - 0.5) * 0.05f), (layer % 2) * 90f + (float)(rnd.NextDouble() - 0.5) * 12f);
                    placed++;
                }
    }

    static void SpawnCraneLoads(Transform parent) {
        // контейнер для кирпича
        var bin = new GameObject("BrickBin");
        bin.transform.SetParent(parent, false);
        bin.transform.position = Site + new Vector3(19f, 0.2f, -9f);
        Box(bin.transform, "Floor", new Vector3(0f, 0f, 0f), new Vector3(1.9f, 0.3f, 1.1f), mSteel, true);
        foreach (int s in new[] { -1, 1 }) {
            Box(bin.transform, "WallX", new Vector3(0.87f * s, 0.55f, 0f), new Vector3(0.16f, 0.9f, 1.1f), mYellowDark, true);
            Box(bin.transform, "WallZ", new Vector3(0f, 0.55f, 0.47f * s), new Vector3(1.9f, 0.9f, 0.16f), mYellowDark, true);
            Box(bin.transform, "Post", new Vector3(0.8f * s, 1.0f, 0f), new Vector3(0.06f, 1.0f, 0.06f), mDark);
        }
        Box(bin.transform, "Bail", new Vector3(0f, 1.5f, 0f), new Vector3(1.8f, 0.07f, 0.07f), mDark);
        Box(bin.transform, "Sling", new Vector3(0f, 1.25f, 0.0f), new Vector3(0.07f, 0.5f, 0.07f), mDark);
        var rb = bin.AddComponent<Rigidbody>();
        rb.mass = 60f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var load = bin.AddComponent<CraneLoad>();
        load.displayName = "контейнер с кирпичом";
        load.attachLocal = new Vector3(0f, 1.55f, 0f);
        granules.Add(rb);
        for (int i = 0; i < 24; i++)
            BrickObj(parent, bin.transform.position + new Vector3((i % 4 - 1.5f) * 0.33f, 0.4f + (i / 8) * 0.14f, ((i / 4) % 2 - 0.5f) * 0.4f), i % 2 * 90f);

        // бетонные блоки
        for (int i = 0; i < 3; i++) {
            var b = new GameObject("ConcreteBlock");
            b.transform.SetParent(parent, false);
            b.transform.position = Site + new Vector3(29f, 0.4f, -9.5f - i * 1.7f);
            Box(b.transform, "Body", Vector3.zero, new Vector3(1.6f, 0.7f, 1.0f), mConcrete, true);
            Box(b.transform, "Loop", new Vector3(0f, 0.45f, 0f), new Vector3(0.12f, 0.25f, 0.5f), mDark);
            var brb = b.AddComponent<Rigidbody>();
            brb.mass = 350f; brb.interpolation = RigidbodyInterpolation.Interpolate; brb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var bl = b.AddComponent<CraneLoad>();
            bl.displayName = "бетонный блок";
            bl.attachLocal = new Vector3(0f, 0.6f, 0f);
            granules.Add(brb);
        }
    }

    // Даём сыпучим телам осесть, не запуская игру: Physics.Simulate в редакторе
    static void Bake() {
        // всё, что не относится к площадке (мебель, машины города), на время запекания замораживаем - ни одна вещь вне стройки не сдвинется
        var frozen = new List<Rigidbody>();
        var site = GameObject.Find("ConstructionSite");
        foreach (var rb in Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Exclude))
            if (!rb.isKinematic && (site == null || !rb.transform.IsChildOf(site.transform))) { rb.isKinematic = true; frozen.Add(rb); }
        var prevMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        Physics.SyncTransforms();
        for (int i = 0; i < 700; i++) Physics.Simulate(0.02f);
        Physics.simulationMode = prevMode;
        foreach (var rb in frozen) if (rb != null) rb.isKinematic = false;
        int moving = 0;
        foreach (var rb in granules) { if (rb != null && rb.linearVelocity.magnitude > 0.1f) moving++; }
        Debug.Log("После запекания ещё движутся: " + moving + " из " + granules.Count);
    }

    // Обновляет уже построенную площадку: новый грунт для копания (мелкие разнообразные комки), новые кучи песка и щебня.
    // Ничего другого на площадке не трогает (машины, фундамент, кирпичи, ручные правки остаются).
    [MenuItem("Tools/City/Practice 12-16/Upgrade Soil And Rubble")]
    public static void UpgradeGranules() {
        rnd = new Random(1217);
        granules.Clear();
        MakeMaterials();
        var site = GameObject.Find("ConstructionSite");
        if (site == null) { Debug.LogError("Нет ConstructionSite"); return; }
        var gr = site.transform.Find("Granules");
        foreach (var n in new[] { "SandHeap", "RubbleHeap" }) { var t = gr.Find(n); if (t != null) Object.DestroyImmediate(t.gameObject); }
        SpawnSandHeap(gr, new Vector3(-11f, 0f, 3.2f), 1000);
        SpawnRubbleHeap(gr, new Vector3(12f, 0f, -6f), 30, 360);
        foreach (var ds in site.GetComponentsInChildren<DiggableSoil>(true)) {
            ds.clodsPerCell = 22; ds.clodMin = 0.12f; ds.clodMax = 0.26f;
            ds.clodMesh = icosa; ds.clodMeshes = clumpMeshes; ds.clodMaterials = soilMats; ds.clodPhysics = granPhys;
            // ячейки насыпи тоже перекрашиваем в новую палитру
            foreach (var r in ds.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterial = soilMats[rnd.Next(soilMats.Length)];
            EditorUtility.SetDirty(ds);
        }
        foreach (var e in site.GetComponentsInChildren<Excavator>(true)) { e.bucketCapacity = 260; EditorUtility.SetDirty(e); }
        Bake();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(site.scene);
        Debug.Log("Обновлено: сыпучих тел в новых кучах " + granules.Count);
    }
}
