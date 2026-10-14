using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Практическое занятие 6-7: добавляет в сцену City_Backup динамические объекты
// (трафик со светофорами, пешеходы, поезд со станцией, самолёт, вертолёт).
// Меню: Tools / City / Practice 6-7 / Build Dynamic Objects
public static class DynamicCityBuilder {
    const string ScenePath = "Assets/Scenes/City_Backup.unity";
    const string Pack = "Assets/Loading Games/Toon City Pack/Prefabs/";
    const string MatDir = "Assets/Materials/Dynamic";
    const string RootName = "DynamicCity";
    const string RailRootName = "RailExtension";

    static readonly string[] VehiclePrefabs = {
        "Vehicles/Civil Vehicles/civil-car-A", "Vehicles/Civil Vehicles/civil-car-B", "Vehicles/Civil Vehicles/civil-car-C",
        "Vehicles/Civil Vehicles/civil-car-D", "Vehicles/Civil Vehicles/civil-truck-A", "Vehicles/Civil Vehicles/civil-truck-B",
        "Vehicles/Government Vehicles/taxi", "Vehicles/Government Vehicles/police-car", "Vehicles/Government Vehicles/ambulance",
        "Vehicles/Government Vehicles/fire-truck", "Vehicles/Government Vehicles/city-bus", "Vehicles/Government Vehicles/school-bus"
    };

    const float TrackSouthZ = -262f;   // откуда приезжает поезд
    const float TrackEastX = 250f;     // куда уезжает
    const float TrainCenterBehindPivot = 23.2f;

    [MenuItem("Tools/City/Practice 6-7/Build Dynamic Objects")]
    public static void Build() {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Run(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[DynamicCityBuilder] готово, сцена сохранена: " + ScenePath);
    }

    public static void BuildBatch() {
        Build();
    }

    static void Run(UnityEngine.SceneManagement.Scene scene) {
        // повторный запуск: убираем предыдущий результат
        foreach (var n in new[] { RootName, RailRootName }) {
            var old = GameObject.Find(n);
            if (old != null) Object.DestroyImmediate(old);
        }

        var root = new GameObject(RootName);
        BuildTraffic(root);
        BuildPedestrians(root);
        BuildTrain(root);
        BuildAircraft(root);
        BuildHelicopter();
        EditorSceneManager.MarkSceneDirty(scene);
    }

    // ---------- трафик ----------
    static void BuildTraffic(GameObject root) {
        var go = new GameObject("Traffic");
        go.transform.SetParent(root.transform, false);
        var tm = go.AddComponent<TrafficManager>();
        var list = new List<GameObject>();
        foreach (var p in VehiclePrefabs) {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Pack + p + ".prefab");
            if (prefab == null) Debug.LogWarning("Нет префаба " + p); else list.Add(prefab);
        }
        tm.vehiclePrefabs = list.ToArray();
        tm.targetVehicles = 36;
    }

    // ---------- пешеходы ----------
    static Material MakeMat(string name, Color c) {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        m = new Material(sh);
        m.SetColor("_BaseColor", c); m.color = c;
        m.SetFloat("_Smoothness", 0.1f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static void BuildPedestrians(GameObject root) {
        if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Dynamic");
        var go = new GameObject("Pedestrians");
        go.transform.SetParent(root.transform, false);
        var pm = go.AddComponent<PedestrianManager>();
        pm.count = 60;
        Color[] tops = {
            new Color(0.85f, 0.2f, 0.2f), new Color(0.2f, 0.45f, 0.85f), new Color(0.95f, 0.8f, 0.2f), new Color(0.25f, 0.7f, 0.35f),
            new Color(0.9f, 0.9f, 0.9f), new Color(0.6f, 0.3f, 0.7f), new Color(0.95f, 0.5f, 0.15f), new Color(0.15f, 0.15f, 0.18f)
        };
        Color[] bottoms = { new Color(0.12f, 0.15f, 0.3f), new Color(0.2f, 0.2f, 0.22f), new Color(0.35f, 0.28f, 0.2f), new Color(0.15f, 0.25f, 0.35f) };
        Color[] skins = { new Color(0.96f, 0.8f, 0.68f), new Color(0.85f, 0.65f, 0.5f), new Color(0.62f, 0.44f, 0.32f), new Color(0.4f, 0.27f, 0.2f) };
        var cl = new List<Material>(); for (int i = 0; i < tops.Length; i++) cl.Add(MakeMat("ped_top_" + i, tops[i]));
        var pn = new List<Material>(); for (int i = 0; i < bottoms.Length; i++) pn.Add(MakeMat("ped_pants_" + i, bottoms[i]));
        var sk = new List<Material>(); for (int i = 0; i < skins.Length; i++) sk.Add(MakeMat("ped_skin_" + i, skins[i]));
        pm.clothes = cl.ToArray(); pm.pants = pn.ToArray(); pm.skin = sk.ToArray();
        pm.hair = MakeMat("ped_hair", new Color(0.16f, 0.1f, 0.07f));
        AssignCharacters(pm);
        AssetDatabase.SaveAssets();
    }

    // Скорость поезда (м/с и м/с^2). Значения на компоненте сохраняются в сцене, поэтому меняются здесь, а не только в скрипте
    [MenuItem("Tools/City/Practice 6-7/Apply Train Speed (x2)")]
    public static void ApplyTrainSpeed() {
        var tc = Object.FindAnyObjectByType<TrainController>();
        if (tc == null) { Debug.LogError("В открытой сцене нет TrainController"); return; }
        tc.cruiseSpeed = 36f; tc.curveSpeed = 6.5f; tc.acceleration = 1.6f; tc.braking = 2.0f;
        EditorUtility.SetDirty(tc);
        var scene = tc.gameObject.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[Train] скорость поезда x2: cruise=" + tc.cruiseSpeed + " curve=" + tc.curveSpeed);
    }

    // Модели из Plants vs Zombies (если импортированы) заменяют человечков из примитивов
    public static void AssignCharacters(PedestrianManager pm) {
        var list = new List<PedestrianCharacter>();
        var zomboss = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/PvZ/DrZomboss.prefab");
        var pea = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/PvZ/Peashooter.prefab");
        var zombie = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/PvZ/FootballZombie.prefab");
        if (zomboss != null) list.Add(new PedestrianCharacter { prefab = zomboss, weight = 1f, scale = 1.4f, minSpeed = 0.9f, maxSpeed = 1.2f, height = 1.6f, radius = 0.3f });
        if (zombie != null) list.Add(new PedestrianCharacter { prefab = zombie, weight = 1f, scale = 1f, minSpeed = 0.9f, maxSpeed = 1.2f, height = 1.7f, radius = 0.35f });
        if (pea != null) list.Add(new PedestrianCharacter { prefab = pea, weight = 1f, scale = 0.7f, minSpeed = 1.2f, maxSpeed = 1.5f, height = 1.2f, radius = 0.4f });
        pm.characters = list.ToArray();
        EditorUtility.SetDirty(pm);
    }

    [MenuItem("Tools/City/Practice 6-7/Assign PvZ Characters To Pedestrians")]
    public static void AssignCharactersMenu() {
        var pm = Object.FindAnyObjectByType<PedestrianManager>();
        if (pm == null) { Debug.LogError("В открытой сцене нет PedestrianManager"); return; }
        AssignCharacters(pm);
        var scene = pm.gameObject.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[PvZ] персонажи назначены: " + pm.characters.Length);
    }

    // ---------- поезд ----------
    static Transform FindByMesh(string meshName) {
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
            if (mf.sharedMesh != null && mf.sharedMesh.name == meshName) return mf.transform;
        return null;
    }

    static void BuildTrain(GameObject root) {
        var curved = FindByMesh("railroad-track-curved-piece");
        var station = FindByMesh("infrastructure-building-train-station");
        Transform engine = null;
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
            if (mf.sharedMesh != null && mf.sharedMesh.name.StartsWith("train-engine")) engine = mf.transform;
        if (curved == null || station == null || engine == null) { Debug.LogError("Не найдены рельсы/станция/поезд"); return; }

        // 1. достраиваем рельсы на юг и на восток
        var rails = new GameObject(RailRootName);
        var linearPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Pack + "Infrastructure/Roads-Streets-Highways/railroad-track-linear-piece.prefab");
        Transform southRef = null, eastRef = null;
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include)) {
            if (mf.sharedMesh == null || mf.sharedMesh.name != "railroad-track-linear-piece") continue;
            var t = mf.transform;
            if (Mathf.Abs(t.position.x - curved.position.x) < 0.5f && t.position.z < curved.position.z) {
                if (southRef == null || t.position.z < southRef.position.z) southRef = t;
            }
            if (Mathf.Abs(t.position.z - (curved.position.z + 11.9f)) < 1.5f && t.position.x > curved.position.x) {
                if (eastRef == null || t.position.x > eastRef.position.x) eastRef = t;
            }
        }
        int added = 0;
        if (southRef != null) {
            for (float z = southRef.position.z - 6f; z > TrackSouthZ; z -= 6f) { AddRail(linearPrefab, rails.transform, new Vector3(southRef.position.x, southRef.position.y, z), southRef.rotation); added++; }
        }
        if (eastRef != null) {
            for (float x = eastRef.position.x + 6f; x < TrackEastX; x += 6f) { AddRail(linearPrefab, rails.transform, new Vector3(x, eastRef.position.y, eastRef.position.z), eastRef.rotation); added++; }
        }
        Debug.Log($"[Train] добавлено рельсов: {added}");

        // 2. путь по оси колеи (через мировые координаты кривой детали)
        var pts = new List<Vector3>();
        float southLocal = curved.position.z - TrackSouthZ;
        pts.Add(curved.TransformPoint(new Vector3(0, 0, -southLocal)));
        pts.Add(curved.TransformPoint(new Vector3(0, 0, 4.26f)));
        float curveStartDist = Vector3.Distance(pts[0], pts[1]);
        const float R = 7.5f;
        int steps = 24;
        for (int i = 1; i < steps; i++) {
            float a = Mathf.Lerp(180f, 90f, i / (float)steps) * Mathf.Deg2Rad;
            pts.Add(curved.TransformPoint(new Vector3(R + R * Mathf.Cos(a), 0, 4.26f + R * Mathf.Sin(a))));
        }
        pts.Add(curved.TransformPoint(new Vector3(R, 0, 4.26f + R)));
        float curveEndDist = curveStartDist + R * Mathf.PI * 0.5f;
        float eastLocal = TrackEastX - curved.position.x;
        pts.Add(curved.TransformPoint(new Vector3(eastLocal, 0, 4.26f + R)));

        // 3. состав
        var cars = new List<Transform> { engine };
        var offsets = new List<float> { 0f };
        var bogies = new List<float> { 4.5f };
        var kids = new List<Transform>();
        foreach (Transform c in engine) if (c.name.StartsWith("train-car")) kids.Add(c);
        Vector3 f = engine.forward; f.y = 0; f.Normalize();
        kids.Sort((a, b) => Vector3.Dot(engine.position - a.position, f).CompareTo(Vector3.Dot(engine.position - b.position, f)));
        foreach (var k in kids) { cars.Add(k); offsets.Add(Vector3.Dot(engine.position - k.position, f)); bogies.Add(5f); }

        float trainLen = offsets[offsets.Count - 1] + 8.03f + 7.9f;
        float stopPivotZ = station.position.z + TrainCenterBehindPivot;
        float stopDistance = stopPivotZ - pts[0].z;

        var old = engine.GetComponent<TrainController>();
        if (old != null) Object.DestroyImmediate(old);
        var tc = engine.gameObject.AddComponent<TrainController>();
        tc.cars = cars.ToArray(); tc.carOffset = offsets.ToArray(); tc.carBogie = bogies.ToArray();
        tc.path = pts.ToArray();
        tc.stopDistance = stopDistance; tc.curveStart = curveStartDist; tc.curveEnd = curveEndDist; tc.trainLength = trainLen;
        Debug.Log($"[Train] длина состава {trainLen:F1} м, остановка на пути {stopDistance:F1} м, кривая {curveStartDist:F1}..{curveEndDist:F1}");

        // проверка: не въезжает ли путь в здания
        CheckClearance(pts);
    }

    static void AddRail(GameObject prefab, Transform parent, Vector3 pos, Quaternion rot) {
        var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, rot);
        g.name = "rail-extension";
    }

    static void CheckClearance(List<Vector3> pts) {
        int bad = 0, removed = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)) {
            if (r == null) continue;
            string n = r.gameObject.name;
            if (n.StartsWith("Plane") || n.StartsWith("rail") || n.Contains("train") || n.Contains("Chunk") || n.Contains("Terrain")) continue;
            if (r.GetComponentInParent<TrainController>() != null) continue;
            Bounds b = r.bounds;
            if (b.size.y < 0.5f || b.size.x > 150f || b.size.z > 150f) continue;
            bool hit = false;
            for (int i = 0; i < pts.Count - 1 && !hit; i++) {
                float len = Vector3.Distance(pts[i], pts[i + 1]);
                int steps = Mathf.Max(1, Mathf.CeilToInt(len));
                for (int k = 0; k <= steps; k++) {
                    Vector3 p = Vector3.Lerp(pts[i], pts[i + 1], k / (float)steps);
                    var box = new Bounds(new Vector3(p.x, b.center.y, p.z), new Vector3(3.8f, 0.1f, 3.8f));
                    if (b.Intersects(box)) {
                        bool scenery = n.StartsWith("rock-type") || n.StartsWith("tree-type") || n.StartsWith("bush-type");
                        if (scenery) {
                            var go = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
                            Debug.Log($"[Train] убираю '{n}' с полотна около ({p.x:F0},{p.z:F0})");
                            Object.DestroyImmediate(go != null ? go : r.gameObject);
                            removed++;
                        } else {
                            Debug.LogWarning($"[Train] путь пересекает объект '{r.transform.root.name}/{n}' около ({p.x:F0},{p.z:F0})");
                            bad++;
                        }
                        hit = true; break;
                    }
                }
            }
        }
        Debug.Log($"[Train] проверка пути: убрано декораций {removed}, остальных пересечений {bad}");
    }

    // ---------- самолёт ----------
    static void BuildAircraft(GameObject root) {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Pack + "Vehicles/airplane.prefab");
        if (prefab == null) { Debug.LogWarning("Нет префаба самолёта"); return; }
        var plane = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        plane.name = "airplane (flyover)";
        plane.transform.SetParent(root.transform, false);
        var col = plane.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);

        // в какую сторону смотрит нос: хвостовое оперение - самая высокая точка меша
        var mesh = plane.GetComponent<MeshFilter>().sharedMesh;
        Vector3 top = Vector3.zero; float maxY = float.MinValue;
        foreach (var v in mesh.vertices) if (v.y > maxY) { maxY = v.y; top = v; }
        float yawOffset = top.z > 0 ? 180f : 0f;

        var fl = plane.AddComponent<AircraftFlight>();
        fl.modelYawOffset = yawOffset;
        fl.speed = 42f;
        fl.waypoints = new[] {
            new Vector3(-420, 150, -170), new Vector3(-220, 115, -110), new Vector3(-30, 82, -30), new Vector3(170, 70, 50),
            new Vector3(380, 90, 190), new Vector3(520, 125, 370), new Vector3(400, 150, 540), new Vector3(120, 160, 520),
            new Vector3(-220, 155, 380), new Vector3(-440, 150, 120)
        };
        plane.transform.position = fl.waypoints[0];
        Debug.Log("[Aircraft] модель: поворот носа " + yawOffset + "°");
    }

    // ---------- вертолёт ----------
    static void BuildHelicopter() {
        var heli = Object.FindAnyObjectByType<Helicopter>();
        if (heli == null) { Debug.LogWarning("В сцене нет вертолёта"); return; }
        var old = heli.GetComponent<HelicopterPatrol>();
        if (old != null) Object.DestroyImmediate(old);
        var hp = heli.gameObject.AddComponent<HelicopterPatrol>();
        hp.route = new[] {
            new Vector3(60, 0, 40), new Vector3(110, 0, -10), new Vector3(70, 0, -80), new Vector3(-20, 0, -60),
            new Vector3(-90, 0, -5), new Vector3(-50, 0, 70), new Vector3(20, 0, 110)
        };
        hp.cruiseAltitude = 60f;
    }
}
