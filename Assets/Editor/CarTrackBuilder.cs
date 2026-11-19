using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Практика 17: седан с открывающимися капотом и багажником, работающим двигателем в разрезе и отдельная трасса к югу от города.
// Меню Tools/City/Practice 17/Build Sedan And Track. Всё строится кодом из примитивов в открытой сцене City_Backup; повторный запуск пересоздаёт объект CarTrack.
public static class CarTrackBuilder {
    const string MatDir = "Assets/Materials/Car";
    const string MeshDir = "Assets/Models/Car";
    // начало координат трассы (юг от города: город кончается примерно на z = -190; трасса ставится вплотную к южной окраине,
    // сдвинута на запад от x=61, где проходят рельсы поезда)
    public static readonly Vector3 Origin = new Vector3(-20f, 0f, -235f);
    public const float TrackWidth = 10f;
    public const float TrackScale = 0.6f;   // во сколько раз трасса меньше исходной (применяется к геометрии трассы)

    static Material mPaint, mTrim, mSteel, mChrome, mRubber, mRim, mGlass, mCut, mSeat, mEngine, mEngineDark, mRust, mRed, mRadiator, mBattery, mCoolant, mWasher, mHeadlamp, mTail, mReverse, mAsphalt, mLineW, mLineY, mBrake, mPlate, mCoilBlue;
    static readonly List<Renderer> headR = new List<Renderer>(), tailR = new List<Renderer>(), brakeR = new List<Renderer>(), revR = new List<Renderer>();

    // ------------------------------------------------------------------ материалы

    static Material Mat(string name, Color c, float smooth = 0.3f, float metal = 0f, bool emissive = false, float fill = 0.35f) {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        // в сцене почти нет рассеянного света: добавляем слабое собственное свечение цвета, чтобы теневые стороны не были чёрными
        if (emissive) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        else if (fill > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * fill); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        EditorUtility.SetDirty(m);
        return m;
    }

    // полупрозрачный материал (стёкла, прозрачные стенки блока цилиндров)
    static Material Trans(string name, Color c, float smooth = 0.8f) {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", 5f); m.SetFloat("_DstBlend", 10f);
        m.SetFloat("_SrcBlendAlpha", 1f); m.SetFloat("_DstBlendAlpha", 10f);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = 3000;
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetShaderPassEnabled("ShadowCaster", false);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void MakeMaterials() {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(MeshDir);
        mPaint = Mat("car_paint", new Color(0.07f, 0.2f, 0.55f), 0.75f, 0.35f);
        mTrim = Mat("car_trim", new Color(0.09f, 0.09f, 0.1f), 0.3f);
        mSteel = Mat("car_steel", new Color(0.52f, 0.54f, 0.58f), 0.55f, 0.6f);
        mChrome = Mat("car_chrome", new Color(0.82f, 0.83f, 0.86f), 0.92f, 1f);
        mRubber = Mat("car_rubber", new Color(0.06f, 0.06f, 0.065f), 0.15f);
        mRim = Mat("car_rim", new Color(0.7f, 0.71f, 0.75f), 0.85f, 0.9f);
        mGlass = Trans("car_glass", new Color(0.32f, 0.5f, 0.62f, 0.32f), 0.9f);
        mCut = Trans("car_cutaway", new Color(0.62f, 0.8f, 0.95f, 0.16f), 0.95f);
        mSeat = Mat("car_seat", new Color(0.24f, 0.21f, 0.18f), 0.2f);
        mEngine = Mat("car_engine", new Color(0.55f, 0.57f, 0.6f), 0.5f, 0.7f);
        mEngineDark = Mat("car_engine_dark", new Color(0.17f, 0.18f, 0.2f), 0.4f, 0.5f);
        mRust = Mat("car_exhaust", new Color(0.38f, 0.24f, 0.16f), 0.3f, 0.6f);
        mRed = Mat("car_red", new Color(0.72f, 0.06f, 0.05f), 0.4f);
        mRadiator = Mat("car_radiator", new Color(0.13f, 0.13f, 0.14f), 0.25f, 0.4f);
        mBattery = Mat("car_battery", new Color(0.1f, 0.12f, 0.16f), 0.3f);
        mCoolant = Trans("car_coolant", new Color(0.2f, 0.75f, 0.35f, 0.55f), 0.7f);
        mWasher = Trans("car_washer", new Color(0.3f, 0.5f, 0.95f, 0.5f), 0.7f);
        mBrake = Mat("car_caliper", new Color(0.8f, 0.08f, 0.06f), 0.5f);
        mPlate = Mat("car_plate", new Color(0.92f, 0.92f, 0.9f), 0.3f);
        mCoilBlue = Mat("car_coil", new Color(0.12f, 0.2f, 0.45f), 0.4f);
        mHeadlamp = Mat("car_headlamp", new Color(0.88f, 0.88f, 0.84f), 0.35f, 0f, true);
        mTail = Mat("car_taillamp", new Color(0.5f, 0.03f, 0.02f), 0.8f, 0f, true);
        mReverse = Mat("car_reverselamp", new Color(0.82f, 0.82f, 0.82f), 0.8f, 0f, true);
        mAsphalt = Mat("track_asphalt", new Color(0.17f, 0.17f, 0.185f), 0.15f, 0f, false, 0.55f);
        mLineW = Mat("track_line_white", new Color(0.92f, 0.92f, 0.9f), 0.1f, 0f, false, 0.8f);
        mLineY = Mat("track_line_yellow", new Color(0.95f, 0.78f, 0.1f), 0.1f, 0f, false, 0.8f);
    }

    // ------------------------------------------------------------------ примитивы

    static GameObject Empty(Transform parent, string name, Vector3 pos, Vector3 euler = default) {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(euler);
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

    // цилиндр: d - диаметр, h - высота, ось по Y (euler поворачивает)
    static GameObject Cyl(Transform parent, string name, Vector3 pos, float d, float h, Material m, Vector3 euler = default) {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(euler);
        g.transform.localScale = new Vector3(d, h * 0.5f, d);
        g.GetComponent<Renderer>().sharedMaterial = m;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }

    static GameObject Part(Transform root, string name, Vector3 pos) {
        var g = Empty(root, name, pos);
        var rb = g.AddComponent<Rigidbody>();
        rb.isKinematic = true; rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        return g;
    }

    static T Add<T>(GameObject g, System.Action<T> init) where T : Component { var c = g.AddComponent<T>(); init(c); return c; }

    // ------------------------------------------------------------------ запуск

    [MenuItem("Tools/City/Practice 17/Build Sedan And Track")]
    public static void Build() {
        var old = GameObject.Find("CarTrack");
        if (old != null) Object.DestroyImmediate(old);
        MakeMaterials();
        headR.Clear(); tailR.Clear(); brakeR.Clear(); revR.Clear();

        var root = new GameObject("CarTrack");
        root.transform.position = Origin;
        float len = BuildTrack(root.transform);
        // машина стоит на парковке рядом со стартовой прямой, капотом по ходу трассы
        Vector3 carPos = Origin + new Vector3(-45f * TrackScale, 0f, -50f * TrackScale);
        var car = BuildSedan(root.transform, carPos, 90f);
        car.EditorApplyPose();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log("Седан и трасса построены: длина трассы " + (len * TrackScale).ToString("F0") + " м, машина на " + carPos);
    }

    // ------------------------------------------------------------------ трасса

    // контрольные точки замкнутого кольца в системе трассы (x, z): длинная стартовая прямая, пологие и крутые повороты, S-образная часть
    public static readonly Vector2[] Ctrl = {
        new Vector2(-70f, -40f), new Vector2(-10f, -40f), new Vector2(55f, -40f), new Vector2(95f, -32f),
        new Vector2(112f, -5f), new Vector2(100f, 25f), new Vector2(68f, 30f), new Vector2(45f, 12f),
        new Vector2(20f, 8f), new Vector2(0f, 28f), new Vector2(-28f, 48f), new Vector2(-62f, 42f),
        new Vector2(-88f, 20f), new Vector2(-96f, -12f) };

    public static List<Vector3> Centerline(float step, out float length) {
        var pts = new List<Vector3>();
        int n = Ctrl.Length;
        // центростремительный Catmull-Rom: без петель и перерегулирования на неравных отрезках
        float Tj(float ti, Vector2 a, Vector2 b) { return ti + Mathf.Pow((b - a).magnitude, 0.5f); }
        length = 0f;
        var dense = new List<Vector2>();
        for (int i = 0; i < n; i++) {
            Vector2 p0 = Ctrl[(i + n - 1) % n], p1 = Ctrl[i], p2 = Ctrl[(i + 1) % n], p3 = Ctrl[(i + 2) % n];
            float t0 = 0f, t1 = Tj(t0, p0, p1), t2 = Tj(t1, p1, p2), t3 = Tj(t2, p2, p3);
            for (int k = 0; k < 40; k++) {
                float t = Mathf.Lerp(t1, t2, k / 40f);
                Vector2 A1 = (t1 - t) / (t1 - t0) * p0 + (t - t0) / (t1 - t0) * p1;
                Vector2 A2 = (t2 - t) / (t2 - t1) * p1 + (t - t1) / (t2 - t1) * p2;
                Vector2 A3 = (t3 - t) / (t3 - t2) * p2 + (t - t2) / (t3 - t2) * p3;
                Vector2 B1 = (t2 - t) / (t2 - t0) * A1 + (t - t0) / (t2 - t0) * A2;
                Vector2 B2 = (t3 - t) / (t3 - t1) * A2 + (t - t1) / (t3 - t1) * A3;
                dense.Add((t2 - t) / (t2 - t1) * B1 + (t - t1) / (t2 - t1) * B2);
            }
        }
        // равномерная дискретизация по длине
        float acc = 0f, next = 0f;
        for (int i = 0; i < dense.Count; i++) {
            Vector2 a = dense[i], b = dense[(i + 1) % dense.Count];
            float seg = (b - a).magnitude;
            while (next <= acc + seg) { float f = (next - acc) / Mathf.Max(seg, 1e-5f); Vector2 p = Vector2.Lerp(a, b, f); pts.Add(new Vector3(p.x, 0f, p.y)); next += step; }
            acc += seg;
        }
        length = acc;
        return pts;
    }

    static float BuildTrack(Transform root) {
        float length;
        var c = Centerline(1.5f, out length);
        int n = c.Count;
        var tr = Empty(root, "Track", Vector3.zero).transform;

        // нормали и минимальный радиус поворота (для отчёта)
        var nrm = new Vector3[n];
        float minR = float.MaxValue;
        for (int i = 0; i < n; i++) {
            Vector3 a = c[(i + n - 1) % n], b = c[(i + 1) % n];
            Vector3 t = (b - a).normalized;
            nrm[i] = new Vector3(t.z, 0f, -t.x);                 // вправо по ходу
            Vector3 pa = c[i] - a, pb = b - c[i];
            float ang = Vector3.Angle(pa, pb) * Mathf.Deg2Rad;
            if (ang > 1e-3f) minR = Mathf.Min(minR, (pa.magnitude + pb.magnitude) * 0.5f / ang);
        }
        Debug.Log("Трасса: длина " + (length * TrackScale).ToString("F0") + " м, минимальный радиус поворота " + (minR * TrackScale).ToString("F0") + " м");

        // асфальт
        var asphalt = Strip("track_asphalt", c, nrm, -TrackWidth / 2f, TrackWidth / 2f, 0f);
        var ag = new GameObject("Asphalt");
        ag.transform.SetParent(tr, false);
        ag.AddComponent<MeshFilter>().sharedMesh = asphalt;
        ag.AddComponent<MeshRenderer>().sharedMaterial = mAsphalt;
        ag.AddComponent<MeshCollider>().sharedMesh = asphalt;

        // кромочные линии и пунктир по оси
        Line(tr, "EdgeLeft", c, nrm, -TrackWidth / 2f + 0.35f, 0.22f, mLineW);
        Line(tr, "EdgeRight", c, nrm, TrackWidth / 2f - 0.35f, 0.22f, mLineW);
        Dashes(tr, "Center", c, nrm, 0f, 0.18f, 3.0f, 4.5f, mLineY);
        // стартовая линия поперёк трассы в начале круга (x = -10)
        Box(tr, "StartLine", new Vector3(-10f, 0.012f, -40f), new Vector3(0.7f, 0.012f, TrackWidth - 0.8f), mLineW);

        // парковка рядом со стартовой прямой (южнее неё): площадка 22 x 10, машина ставится поперёк, носом к трассе - вдоль, у стартовой прямой
        var pad = Empty(tr, "ParkingPad", new Vector3(-45f, 0f, -50f)).transform;
        Box(pad, "Slab", new Vector3(0f, -0.02f, 0f), new Vector3(22f, 0.04f, 10f), mAsphalt, true);
        foreach (float x in new[] { -4.5f, 4.5f })
            Box(pad, "ParkLine", new Vector3(x, 0.012f, 0f), new Vector3(0.12f, 0.012f, 6f), mLineW);
        Box(pad, "ParkLineBack", new Vector3(0f, 0.012f, -3f), new Vector3(9.2f, 0.012f, 0.12f), mLineW);
        tr.localScale = Vector3.one * TrackScale;   // уменьшаем всю трассу целиком
        return length;
    }

    static Mesh Strip(string name, List<Vector3> c, Vector3[] nrm, float offA, float offB, float y) {
        int n = c.Count;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        float s = 0f;
        for (int i = 0; i <= n; i++) {
            int k = i % n;
            if (i > 0) s += (c[k] - c[(k + n - 1) % n]).magnitude;
            v.Add(c[k] + nrm[k] * offA + Vector3.up * y); uv.Add(new Vector2(0f, s * 0.1f));
            v.Add(c[k] + nrm[k] * offB + Vector3.up * y); uv.Add(new Vector2(1f, s * 0.1f));
        }
        for (int i = 0; i < n; i++) {
            int a = i * 2, b = a + 1, cc = a + 2, d = a + 3;
            tri.Add(a); tri.Add(cc); tri.Add(b); tri.Add(b); tri.Add(cc); tri.Add(d);
        }
        return SaveMesh(name, v, uv, tri);
    }

    static void Line(Transform parent, string name, List<Vector3> c, Vector3[] nrm, float off, float width, Material m) {
        var mesh = Strip("track_" + name, c, nrm, off - width / 2f, off + width / 2f, 0.012f);
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = m;
    }

    static void Dashes(Transform parent, string name, List<Vector3> c, Vector3[] nrm, float off, float width, float dash, float gap, Material m) {
        int n = c.Count;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        float acc = 0f, period = dash + gap;
        for (int i = 0; i < n; i++) {
            int j = (i + 1) % n;
            float seg = (c[j] - c[i]).magnitude;
            float p0 = acc % period, p1 = (acc + seg) % period;
            if (p0 < dash) {
                Vector3 a = c[i] + nrm[i] * off + Vector3.up * 0.012f, b = c[j] + nrm[j] * off + Vector3.up * 0.012f;
                int b0 = v.Count;
                v.Add(a - nrm[i] * width / 2f); v.Add(a + nrm[i] * width / 2f); v.Add(b - nrm[j] * width / 2f); v.Add(b + nrm[j] * width / 2f);
                uv.Add(Vector2.zero); uv.Add(Vector2.right); uv.Add(Vector2.up); uv.Add(Vector2.one);
                tri.Add(b0); tri.Add(b0 + 2); tri.Add(b0 + 1); tri.Add(b0 + 1); tri.Add(b0 + 2); tri.Add(b0 + 3);
            }
            acc += seg;
        }
        var mesh = SaveMesh("track_" + name, v, uv, tri);
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = m;
    }

    static Mesh SaveMesh(string name, List<Vector3> v, List<Vector2> uv, List<int> tri) {
        var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        string path = MeshDir + "/" + name + ".asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { old.Clear(); EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); EditorUtility.SetDirty(old); return old; }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ------------------------------------------------------------------ седан

    // Система координат машины: +Z вперёд, +X вправо, +Y вверх; начало - на земле посередине между осями. Водитель слева (x < 0).
    static SedanCar BuildSedan(Transform parent, Vector3 pos, float yaw) {
        var root = Empty(parent, "Sedan", Vector3.zero);
        root.transform.position = pos;
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        var car = root.AddComponent<SedanCar>();
        car.machineName = "седан";
        car.cameraDistance = 7.5f;
        car.cameraTargetLocal = new Vector3(0f, 1.1f, 0.5f);
        car.exitLocal = new Vector3(-2.0f, 0f, 0.35f);
        car.footCenter = new Vector3(0f, 0.9f, 0f);
        car.footHalf = new Vector3(0.95f, 0.55f, 2.35f);

        var body = Part(root.transform, "Body", Vector3.zero).transform;

        // звук на кузове: едет вместе с машиной, а не остаётся на парковке у статичного корня Sedan
        var audio = body.gameObject.AddComponent<CarAudio>();
        car.audio = audio;
        audio.engine = body.gameObject.AddComponent<AudioSource>();
        audio.road = body.gameObject.AddComponent<AudioSource>();
        audio.fx = body.gameObject.AddComponent<AudioSource>();

        // --- каркас: пол, лонжероны, пороги, колёсные арки (боковые панели с вырезами под колёса)
        Box(body, "Floor", new Vector3(0f, 0.40f, 0f), new Vector3(1.72f, 0.06f, 4.5f), mTrim);
        foreach (int s in new[] { -1, 1 }) {
            // передние крылья: над аркой и перед ней
            Box(body, "FenderUpper", new Vector3(0.9f * s, 0.86f, 1.65f), new Vector3(0.06f, 0.28f, 1.3f), mPaint);
            Box(body, "FenderFront", new Vector3(0.9f * s, 0.585f, 2.065f), new Vector3(0.06f, 0.27f, 0.47f), mPaint);
            // задние крылья
            Box(body, "QuarterUpper", new Vector3(0.9f * s, 0.86f, -1.6f), new Vector3(0.06f, 0.28f, 1.4f), mPaint);
            Box(body, "QuarterRear", new Vector3(0.9f * s, 0.585f, -1.965f), new Vector3(0.06f, 0.27f, 0.67f), mPaint);
            Box(body, "Sill", new Vector3(0.9f * s, 0.47f, 0.02f), new Vector3(0.08f, 0.12f, 1.9f), mTrim);
            // задние двери (неоткрываемые): панель и стекло
            Box(body, "RearDoor", new Vector3(0.9f * s, 0.725f, -0.45f), new Vector3(0.06f, 0.55f, 0.9f), mPaint, true);
            Box(body, "RearGlass", new Vector3(0.9f * s, 1.225f, -0.45f), new Vector3(0.03f, 0.45f, 0.9f), mGlass);
            Box(body, "RearHandle", new Vector3(0.93f * s, 0.93f, -0.75f), new Vector3(0.03f, 0.04f, 0.14f), mChrome);
            // стойки: А (наклонная), В, С
            Box(body, "PillarA", new Vector3(0.8f * s, 1.225f, 0.91f), new Vector3(0.06f, 0.485f, 0.08f), mTrim, false, new Vector3(-21.8f, 0f, 0f));
            Box(body, "PillarB", new Vector3(0.88f * s, 1.225f, 0.0f), new Vector3(0.06f, 0.45f, 0.1f), mTrim);
            Box(body, "PillarC", new Vector3(0.8f * s, 1.225f, -0.97f), new Vector3(0.06f, 0.485f, 0.08f), mTrim, false, new Vector3(20f, 0f, 0f));
            Box(body, "RoofRail", new Vector3(0.84f * s, 1.45f, -0.05f), new Vector3(0.08f, 0.06f, 1.8f), mPaint);
        }
        Box(body, "Roof", new Vector3(0f, 1.45f, -0.05f), new Vector3(1.62f, 0.06f, 1.8f), mPaint);
        Box(body, "Windshield", new Vector3(0f, 1.21f, 0.915f), new Vector3(1.56f, 0.51f, 0.02f), mGlass, false, new Vector3(-19.5f, 0f, 0f));
        Box(body, "RearWindow", new Vector3(0f, 1.21f, -1.0125f), new Vector3(1.56f, 0.51f, 0.02f), mGlass, false, new Vector3(20f, 0f, 0f));

        // --- перед: радиаторная панель, решётка, бампер, фары
        Box(body, "RadiatorSupport", new Vector3(0f, 0.57f, 2.15f), new Vector3(1.6f, 0.4f, 0.06f), mTrim);
        Box(body, "Grille", new Vector3(0f, 0.57f, 2.29f), new Vector3(0.9f, 0.18f, 0.03f), mTrim);
        for (int i = 0; i < 3; i++) Box(body, "GrilleBar", new Vector3(0f, 0.51f + i * 0.06f, 2.31f), new Vector3(0.9f, 0.02f, 0.02f), mChrome);
        Box(body, "FrontBumper", new Vector3(0f, 0.45f, 2.25f), new Vector3(1.8f, 0.28f, 0.18f), mPaint);
        Box(body, "FrontPlate", new Vector3(0f, 0.43f, 2.35f), new Vector3(0.5f, 0.12f, 0.02f), mPlate);
        foreach (int s in new[] { -1, 1 }) {
            var hl = Box(body, "Headlamp", new Vector3(0.62f * s, 0.82f, 2.27f), new Vector3(0.38f, 0.16f, 0.08f), mHeadlamp);
            headR.Add(hl.GetComponent<Renderer>());
        }

        // --- зад: панель, фонари, бампер, выхлопная труба
        Box(body, "BackPanel", new Vector3(0f, 0.75f, -2.27f), new Vector3(1.76f, 0.4f, 0.06f), mPaint);
        foreach (int s in new[] { -1, 1 }) {
            var tl = Box(body, "Taillamp", new Vector3(0.68f * s, 0.9f, -2.3f), new Vector3(0.34f, 0.14f, 0.06f), mTail);
            tailR.Add(tl.GetComponent<Renderer>());
            var rl = Box(body, "ReverseLamp", new Vector3(0.36f * s, 0.62f, -2.33f), new Vector3(0.12f, 0.07f, 0.04f), mReverse);
            revR.Add(rl.GetComponent<Renderer>());
        }
        Box(body, "RearBumper", new Vector3(0f, 0.45f, -2.25f), new Vector3(1.8f, 0.28f, 0.18f), mPaint);
        Box(body, "RearPlate", new Vector3(0f, 0.55f, -2.36f), new Vector3(0.5f, 0.12f, 0.02f), mPlate);
        Cyl(body, "Exhaust", new Vector3(0.55f, 0.3f, -2.3f), 0.07f, 0.3f, mChrome, new Vector3(90f, 0f, 0f));

        // --- салон
        BuildInterior(body, car);

        // --- моторный отсек
        BuildEngineBay(body, car);

        // --- багажник (внутри)
        Box(body, "TrunkFloor", new Vector3(0f, 0.55f, -1.62f), new Vector3(1.5f, 0.04f, 1.3f), mTrim);
        foreach (int s in new[] { -1, 1 }) Box(body, "TrunkWall", new Vector3(0.78f * s, 0.78f, -1.62f), new Vector3(0.05f, 0.4f, 1.3f), mTrim);
        Box(body, "TrunkBulkhead", new Vector3(0f, 0.8f, -0.97f), new Vector3(1.6f, 0.5f, 0.05f), mTrim);
        var spare = Cyl(body, "SpareWheel", new Vector3(0f, 0.68f, -1.68f), 0.62f, 0.15f, mRubber);
        Cyl(spare.transform, "SpareRim", new Vector3(0f, 0.55f, 0f), 0.6f, 0.2f, mRim);
        // запаску можно взять из багажника (E), когда он открыт; лежит кинематически, чтобы ехала вместе с машиной
        var spareRb = spare.AddComponent<Rigidbody>();
        spareRb.isKinematic = true; spareRb.useGravity = false; spareRb.mass = 4f;
        spareRb.interpolation = RigidbodyInterpolation.Interpolate;
        spareRb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var spareCol = spare.AddComponent<BoxCollider>();
        spareCol.size = new Vector3(0.62f, 0.16f, 0.62f);
        var sparePk = spare.AddComponent<Pickable>();
        sparePk.displayName = "запасная шина";
        Box(body, "Jack", new Vector3(0.5f, 0.62f, -1.2f), new Vector3(0.18f, 0.12f, 0.12f), mEngine);

        // --- откидные части на петлях
        var hoodH = Empty(body, "HoodHinge", new Vector3(0f, 0.95f, 1.0f));
        var hood = Add<CarHinge>(hoodH, h => { h.label = "капот"; h.axis = Vector3.right; h.openAngle = -66f; h.openTime = 0.8f; });
        Box(hoodH.transform, "Hood", new Vector3(0f, 0.025f, 0.65f), new Vector3(1.76f, 0.05f, 1.3f), mPaint, true);
        Box(hoodH.transform, "HoodRib", new Vector3(0f, -0.02f, 0.65f), new Vector3(1.4f, 0.04f, 1.0f), mTrim);
        car.hood = hood;

        var trunkH = Empty(body, "TrunkHinge", new Vector3(0f, 0.95f, -1.0f));
        var trunk = Add<CarHinge>(trunkH, h => { h.label = "багажник"; h.axis = Vector3.right; h.openAngle = 68f; h.openTime = 0.8f; });
        Box(trunkH.transform, "TrunkLid", new Vector3(0f, 0.025f, -0.65f), new Vector3(1.76f, 0.05f, 1.3f), mPaint, true);
        Box(trunkH.transform, "TrunkLidRib", new Vector3(0f, -0.02f, -0.65f), new Vector3(1.4f, 0.04f, 1.0f), mTrim);
        car.trunk = trunk;

        // передние двери: петля на переднем ребре; левая (водителя) садит за руль, правая открывается
        foreach (int s in new[] { -1, 1 }) {
            var dh = Empty(body, s < 0 ? "DoorFL" : "DoorFR", new Vector3(0.9f * s, 0f, 0.95f));
            var hinge = Add<CarHinge>(dh, h => { h.label = "дверь"; h.axis = Vector3.up; h.openAngle = s < 0 ? 72f : -72f; h.openTime = 0.55f; h.interactive = s > 0; });
            Box(dh.transform, "Door", new Vector3(0f, 0.725f, -0.475f), new Vector3(0.06f, 0.55f, 0.95f), mPaint, true);
            Box(dh.transform, "DoorGlass", new Vector3(0f, 1.225f, -0.475f), new Vector3(0.03f, 0.45f, 0.9f), mGlass);
            Box(dh.transform, "DoorHandle", new Vector3(0.035f * s, 0.93f, -0.8f), new Vector3(0.03f, 0.04f, 0.14f), mChrome);
            Box(dh.transform, "Mirror", new Vector3(0.1f * s, 1.02f, -0.1f), new Vector3(0.14f, 0.1f, 0.07f), mPaint);
            if (s < 0) car.driverDoor = hinge;
        }

        // --- столкновения / наведение: два бокса, чуть уже панелей, чтобы лучи игрока сначала попадали в двери, капот и багажник
        var hullL = Box(body, "HullLower", new Vector3(0f, 0.62f, 0f), new Vector3(1.72f, 0.5f, 4.5f), mTrim, true);
        hullL.GetComponent<Renderer>().enabled = false;
        var hullC = Box(body, "HullCabin", new Vector3(0f, 1.17f, -0.05f), new Vector3(1.6f, 0.55f, 1.8f), mTrim, true);
        hullC.GetComponent<Renderer>().enabled = false;

        // --- колёса и подвеска
        var wheels = new List<Transform>();
        Transform fl = null, fr = null;
        foreach (int s in new[] { -1, 1 })
            foreach (float z in new[] { 1.45f, -1.25f }) {
                bool front = z > 0f;
                Transform mount = body;
                if (front) {
                    var pivot = Empty(body, s < 0 ? "SteerL" : "SteerR", new Vector3(0.78f * s, 0.33f, z));
                    mount = pivot.transform;
                    if (s < 0) fl = pivot.transform; else fr = pivot.transform;
                }
                var spin = Empty(mount, "WheelSpin", front ? Vector3.zero : new Vector3(0.78f * s, 0.33f, z));
                wheels.Add(spin.transform);
                Cyl(spin.transform, "Tire", Vector3.zero, 0.66f, 0.22f, mRubber, new Vector3(0f, 0f, 90f));
                Cyl(spin.transform, "Rim", new Vector3(0.02f * s, 0f, 0f), 0.42f, 0.225f, mRim, new Vector3(0f, 0f, 90f));
                for (int k = 0; k < 5; k++) {
                    var arm = Empty(spin.transform, "Spoke", Vector3.zero, new Vector3(k * 72f, 0f, 0f));
                    Box(arm.transform, "SpokeBar", new Vector3(0.05f * s, 0.12f, 0f), new Vector3(0.02f, 0.2f, 0.05f), mChrome);
                }
                Cyl(spin.transform, "Hub", new Vector3(0.08f * s, 0f, 0f), 0.09f, 0.04f, mChrome, new Vector3(0f, 0f, 90f));
                Cyl(spin.transform, "Disc", new Vector3(-0.03f * s, 0f, 0f), 0.33f, 0.02f, mSteel, new Vector3(0f, 0f, 90f));
                Box(mount, "Caliper", (front ? Vector3.zero : new Vector3(0.78f * s, 0.33f, z)) + new Vector3(-0.03f * s, 0.17f, 0f), new Vector3(0.06f, 0.1f, 0.14f), mBrake);
            }
        car.steerLeft = fl; car.steerRight = fr;
        car.wheels = wheels.ToArray();
        car.wheelRadius = 0.33f;

        // --- фары
        var lights = new List<Light>();
        foreach (int s in new[] { -1, 1 }) {
            var lg = Empty(body, "HeadLight", new Vector3(0.62f * s, 0.82f, 2.35f));
            var l = lg.AddComponent<Light>();
            l.type = LightType.Spot; l.color = new Color(1f, 0.95f, 0.8f); l.intensity = 14f; l.range = 32f; l.spotAngle = 70f; l.innerSpotAngle = 35f;
            l.shadows = LightShadows.None; l.enabled = false;
            lights.Add(l);
        }
        car.headLights = lights.ToArray();
        car.headRenderers = headR.ToArray();
        car.tailRenderers = tailR.ToArray();
        car.brakeRenderers = tailR.ToArray();
        car.reverseRenderers = revR.ToArray();
        return car;
    }

    static void BuildInterior(Transform body, SedanCar car) {
        // сиденья: передние отдельные, задний диван
        foreach (float x in new[] { -0.4f, 0.4f }) {
            Box(body, "SeatBase", new Vector3(x, 0.55f, 0.25f), new Vector3(0.5f, 0.12f, 0.55f), mSeat);
            Box(body, "SeatBack", new Vector3(x, 0.85f, -0.05f), new Vector3(0.5f, 0.55f, 0.1f), mSeat, false, new Vector3(-10f, 0f, 0f));
            Box(body, "Headrest", new Vector3(x, 1.2f, -0.1f), new Vector3(0.26f, 0.15f, 0.08f), mSeat);
        }
        Box(body, "RearSeatBase", new Vector3(0f, 0.55f, -0.55f), new Vector3(1.4f, 0.12f, 0.55f), mSeat);
        Box(body, "RearSeatBack", new Vector3(0f, 0.85f, -0.85f), new Vector3(1.4f, 0.55f, 0.1f), mSeat, false, new Vector3(-10f, 0f, 0f));
        Box(body, "Dashboard", new Vector3(0f, 0.86f, 0.86f), new Vector3(1.6f, 0.22f, 0.3f), mTrim);
        Box(body, "Console", new Vector3(0f, 0.62f, 0.3f), new Vector3(0.18f, 0.3f, 0.7f), mTrim);
        Box(body, "RearMirror", new Vector3(0f, 1.36f, 0.7f), new Vector3(0.22f, 0.07f, 0.03f), mTrim);
        // руль: корень повёрнут к водителю, внутри вращающаяся группа (вокруг локальной Z)
        var rootW = Empty(body, "SteeringWheelRoot", new Vector3(-0.4f, 0.96f, 0.62f));
        rootW.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, 0.45f, -0.9f).normalized, Vector3.up);
        Cyl(rootW.transform, "Column", new Vector3(0f, 0f, 0.15f), 0.05f, 0.3f, mTrim, new Vector3(90f, 0f, 0f));
        var spin = Empty(rootW.transform, "WheelSpin", Vector3.zero);
        for (int k = 0; k < 14; k++) {
            float a = k * (360f / 14f);
            var seg = Empty(spin.transform, "Rim", Vector3.zero, new Vector3(0f, 0f, a));
            Box(seg.transform, "RimSeg", new Vector3(0f, 0.17f, 0f), new Vector3(0.09f, 0.035f, 0.035f), mTrim);
        }
        foreach (float a in new[] { 90f, 210f, 330f }) {
            var sp = Empty(spin.transform, "Spoke", Vector3.zero, new Vector3(0f, 0f, a));
            Box(sp.transform, "SpokeBar", new Vector3(0f, 0.085f, 0f), new Vector3(0.035f, 0.17f, 0.03f), mTrim);
        }
        Cyl(spin.transform, "Hub", Vector3.zero, 0.09f, 0.04f, mChrome, new Vector3(90f, 0f, 0f));
        car.steeringWheel = spin.transform;
    }

    // ------------------------------------------------------------------ моторный отсек и двигатель в разрезе

    static void BuildEngineBay(Transform body, SedanCar car) {
        // конструкция отсека
        Box(body, "Firewall", new Vector3(0f, 0.7f, 1.0f), new Vector3(1.7f, 0.5f, 0.05f), mTrim);
        Box(body, "BayFloor", new Vector3(0f, 0.28f, 1.6f), new Vector3(1.3f, 0.04f, 1.2f), mTrim);
        foreach (int s in new[] { -1, 1 }) {
            Cyl(body, "StrutTower", new Vector3(0.58f * s, 0.8f, 1.35f), 0.2f, 0.25f, mEngineDark);
            Cyl(body, "StrutTop", new Vector3(0.58f * s, 0.94f, 1.35f), 0.08f, 0.03f, mChrome);
            Box(body, "InnerWall", new Vector3(0.84f * s, 0.78f, 1.65f), new Vector3(0.03f, 0.3f, 1.2f), mTrim);
            // нижняя боковая стенка отсека: закрывает щель между полом отсека и крылом, чтобы сквозь моторный отсек не был виден асфальт
            Box(body, "InnerFender", new Vector3(0.6f * s, 0.44f, 1.6f), new Vector3(0.1f, 0.32f, 1.2f), mTrim);
        }
        // радиатор и вентилятор
        Box(body, "Radiator", new Vector3(0f, 0.565f, 2.05f), new Vector3(1.1f, 0.36f, 0.08f), mRadiator);
        for (int i = 0; i < 8; i++) Box(body, "RadiatorFin", new Vector3(0f, 0.4f + i * 0.043f, 2.0f), new Vector3(1.08f, 0.012f, 0.04f), mEngineDark);
        foreach (int s in new[] { -1, 1 }) Box(body, "RadiatorTank", new Vector3(0.58f * s, 0.565f, 2.05f), new Vector3(0.06f, 0.36f, 0.1f), mEngineDark);
        var fanRoot = Empty(body, "Fan", new Vector3(0f, 0.57f, 1.92f));
        Cyl(fanRoot.transform, "FanHub", Vector3.zero, 0.1f, 0.05f, mEngineDark, new Vector3(90f, 0f, 0f));
        for (int k = 0; k < 7; k++) {
            var arm = Empty(fanRoot.transform, "FanArm", Vector3.zero, new Vector3(0f, 0f, k * (360f / 7f)));
            Box(arm.transform, "Blade", new Vector3(0f, 0.14f, 0f), new Vector3(0.08f, 0.18f, 0.012f), mTrim, false, new Vector3(0f, 25f, 0f));
        }
        Box(body, "FanShroud", new Vector3(0f, 0.57f, 1.99f), new Vector3(0.6f, 0.36f, 0.02f), mTrim);
        // бачки, аккумулятор, воздушный фильтр
        Box(body, "CoolantTank", new Vector3(-0.55f, 0.8f, 1.85f), new Vector3(0.14f, 0.15f, 0.1f), mCoolant);
        Cyl(body, "CoolantCap", new Vector3(-0.55f, 0.89f, 1.85f), 0.05f, 0.03f, mRed);
        Box(body, "WasherTank", new Vector3(0.62f, 0.78f, 1.85f), new Vector3(0.16f, 0.2f, 0.1f), mWasher);
        var bat = Box(body, "Battery", new Vector3(0.58f, 0.8f, 1.12f), new Vector3(0.24f, 0.17f, 0.17f), mBattery);
        Box(bat.transform, "Plus", new Vector3(-0.3f, 0.6f, 0f), new Vector3(0.14f, 0.2f, 0.14f), mRed);
        Box(bat.transform, "Minus", new Vector3(0.3f, 0.6f, 0f), new Vector3(0.14f, 0.2f, 0.14f), mEngineDark);
        Box(body, "AirFilterBox", new Vector3(-0.58f, 0.8f, 1.15f), new Vector3(0.3f, 0.16f, 0.22f), mEngineDark);
        Cyl(body, "AirDuct", new Vector3(-0.3f, 0.78f, 1.28f), 0.08f, 0.36f, mTrim, new Vector3(0f, 0f, 90f));
        Box(body, "BrakeBooster", new Vector3(-0.38f, 0.74f, 1.1f), new Vector3(0.2f, 0.2f, 0.12f), mEngine);
        Cyl(body, "MasterCylinder", new Vector3(-0.38f, 0.74f, 1.04f), 0.09f, 0.14f, mEngine, new Vector3(90f, 0f, 0f));

        // двигатель (рядная четвёрка, поперечно): начало координат объекта Engine = начало системы машины
        var eng = Empty(body, "Engine", Vector3.zero);
        var an = eng.AddComponent<EngineAnimator>();
        Vector3 C = new Vector3(0f, 0.45f, 1.55f);
        float r = 0.056f, l = 0.19f;
        float[] xs = { -0.1875f, -0.0625f, 0.0625f, 0.1875f };
        an.crankCenter = C; an.crankRadius = r; an.rodLength = l; an.cylinderX = xs; an.vibrating = eng.transform;
        an.phaseDeg = new[] { 0f, 180f, 180f, 0f };
        var et = eng.transform;

        // картер, блок, головка, крышка клапанов
        Box(et, "OilPan", new Vector3(0f, 0.27f, C.z), new Vector3(0.54f, 0.1f, 0.34f), mEngineDark);
        Box(et, "BlockBack", new Vector3(0f, 0.55f, C.z - 0.15f), new Vector3(0.54f, 0.46f, 0.04f), mEngine);
        foreach (int s in new[] { -1, 1 }) Box(et, "BlockEnd", new Vector3(0.27f * s, 0.55f, C.z), new Vector3(0.03f, 0.46f, 0.34f), mEngine);
        Box(et, "BlockFrontGlass", new Vector3(0f, 0.55f, C.z + 0.17f), new Vector3(0.54f, 0.46f, 0.02f), mCut);
        Box(et, "Deck", new Vector3(0f, 0.795f, C.z), new Vector3(0.54f, 0.03f, 0.34f), mEngine);
        Box(et, "Head", new Vector3(0f, 0.84f, C.z), new Vector3(0.54f, 0.07f, 0.34f), mEngine);
        Box(et, "ValveCover", new Vector3(0f, 0.887f, C.z), new Vector3(0.5f, 0.03f, 0.28f), mEngineDark);
        Box(et, "Badge", new Vector3(0f, 0.9035f, C.z), new Vector3(0.2f, 0.004f, 0.07f), mChrome);
        Cyl(et, "OilCap", new Vector3(0.18f, 0.906f, C.z - 0.07f), 0.04f, 0.012f, mRed);
        // катушки зажигания (синие) сбоку крышки
        for (int i = 0; i < 4; i++) Box(et, "Coil", new Vector3(xs[i], 0.875f, C.z + 0.165f), new Vector3(0.04f, 0.035f, 0.04f), mCoilBlue);
        // оба коллектора сзади (со стороны моторного щита), чтобы передняя прозрачная стенка блока была открыта для обзора поршней
        Box(et, "ExhaustManifold", new Vector3(0f, 0.6f, C.z - 0.225f), new Vector3(0.46f, 0.06f, 0.07f), mRust);
        for (int i = 0; i < 4; i++) Cyl(et, "ExhaustRunner", new Vector3(xs[i], 0.6f, C.z - 0.19f), 0.04f, 0.08f, mRust, new Vector3(90f, 0f, 0f));
        Cyl(et, "ExhaustDown", new Vector3(-0.22f, 0.4f, C.z - 0.24f), 0.06f, 0.35f, mRust);
        Box(et, "IntakeManifold", new Vector3(0f, 0.775f, C.z - 0.225f), new Vector3(0.46f, 0.08f, 0.1f), mEngineDark);
        for (int i = 0; i < 4; i++) Cyl(et, "IntakeRunner", new Vector3(xs[i], 0.8f, C.z - 0.19f), 0.04f, 0.1f, mEngineDark);
        Cyl(et, "ThrottleBody", new Vector3(0.3f, 0.775f, C.z - 0.225f), 0.07f, 0.1f, mEngine, new Vector3(0f, 0f, 90f));
        // трансмиссия справа, генератор слева
        Box(et, "Gearbox", new Vector3(0.43f, 0.5f, C.z), new Vector3(0.26f, 0.34f, 0.3f), mEngineDark);
        Cyl(et, "Alternator", new Vector3(-0.4f, 0.5f, C.z - 0.1f), 0.13f, 0.14f, mEngine, new Vector3(0f, 0f, 90f));
        var alt = Cyl(et, "AlternatorPulley", new Vector3(-0.5f, 0.5f, C.z - 0.1f), 0.08f, 0.03f, mChrome, new Vector3(0f, 0f, 90f));
        an.pulley = alt.transform;

        // цилиндры: стеклянные гильзы, поршни с кольцами и пальцем, шатуны
        var pistons = new List<Transform>(); var rods = new List<Transform>();
        for (int i = 0; i < 4; i++) {
            Cyl(et, "Liner", new Vector3(xs[i], 0.6f, C.z), 0.12f, 0.36f, mCut);
            var p = Empty(et, "Piston" + (i + 1), new Vector3(xs[i], C.y + r + l, C.z));
            Cyl(p.transform, "PistonBody", new Vector3(0f, 0.02f, 0f), 0.105f, 0.095f, mChrome);
            Cyl(p.transform, "Ring1", new Vector3(0f, 0.052f, 0f), 0.109f, 0.008f, mEngineDark);
            Cyl(p.transform, "Ring2", new Vector3(0f, 0.036f, 0f), 0.109f, 0.008f, mEngineDark);
            Cyl(p.transform, "WristPin", Vector3.zero, 0.02f, 0.1f, mSteel, new Vector3(0f, 0f, 90f));
            pistons.Add(p.transform);
            var rod = Empty(et, "Rod" + (i + 1), Vector3.zero);
            Box(rod.transform, "RodBeam", Vector3.zero, new Vector3(0.026f, 0.032f, l - 0.04f), mSteel);
            Cyl(rod.transform, "BigEnd", new Vector3(0f, 0f, -l * 0.5f), 0.052f, 0.034f, mSteel);
            Cyl(rod.transform, "SmallEnd", new Vector3(0f, 0f, l * 0.5f), 0.032f, 0.034f, mSteel);
            rods.Add(rod.transform);
        }
        an.pistons = pistons.ToArray(); an.rods = rods.ToArray();

        // коленвал: вращающаяся группа (ось X) с коренной шейкой, шатунными шейками, щеками, противовесами, маховиком и шкивом
        var crank = Empty(et, "Crankshaft", C);
        Cyl(crank.transform, "MainJournal", Vector3.zero, 0.04f, 0.56f, mSteel, new Vector3(0f, 0f, 90f));
        for (int i = 0; i < 4; i++) {
            float phi = an.phaseDeg[i];
            Vector3 dir = new Vector3(0f, Mathf.Cos(phi * Mathf.Deg2Rad), Mathf.Sin(phi * Mathf.Deg2Rad));
            Cyl(crank.transform, "CrankPin", new Vector3(xs[i], dir.y * r, dir.z * r), 0.04f, 0.05f, mChrome, new Vector3(0f, 0f, 90f));
            foreach (float dx in new[] { -0.03f, 0.03f }) {
                var web = Empty(crank.transform, "Web", new Vector3(xs[i] + dx, 0f, 0f), new Vector3(phi, 0f, 0f));
                Box(web.transform, "WebPlate", new Vector3(0f, r * 0.5f, 0f), new Vector3(0.012f, r + 0.07f, 0.06f), mSteel);
                Box(web.transform, "Counterweight", new Vector3(0f, -0.055f, 0f), new Vector3(0.012f, 0.06f, 0.095f), mEngineDark);
            }
        }
        Cyl(crank.transform, "Flywheel", new Vector3(0.335f, 0f, 0f), 0.34f, 0.04f, mEngineDark, new Vector3(0f, 0f, 90f));
        Cyl(crank.transform, "RingGear", new Vector3(0.335f, 0f, 0f), 0.35f, 0.015f, mSteel, new Vector3(0f, 0f, 90f));
        Cyl(crank.transform, "CrankPulley", new Vector3(-0.33f, 0f, 0f), 0.13f, 0.03f, mChrome, new Vector3(0f, 0f, 90f));
        an.crank = crank.transform;
        an.fan = fanRoot.transform;
        car.engine = an;
    }
}
