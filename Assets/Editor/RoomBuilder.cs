using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Практика 8-9: портал из города в комнату + комната с мебелью, предметами, выключателем света и порталом обратно.
// Всё строится кодом в сцене City_Backup (меню Tools/City/Practice 8-9/Build Room And Portals), повторный запуск пересоздаёт всё заново.
public static class RoomBuilder {
    const string MatDir = "Assets/Materials/Room";
    const string TexDir = "Assets/Materials/Room/Textures";
    const string MeshDir = "Assets/Models/Room";
    // комната лежит далеко от города, чтобы не пересекаться с ним; локальные координаты: x - восток 0..7, z - север 0..6, y - вверх 0..3
    static readonly Vector3 RoomOrigin = new Vector3(2000f, 0f, 0f);
    static readonly Vector3 CityPortalPos = new Vector3(46.5f, 0f, -118f); // газон справа от дороги, где стартует игрок
    const float CityPortalYaw = 270f;                                    // портал смотрит на запад, на дорогу

    static Material mFloor, mWallLong, mWallShort, mCeiling, mBase, mWood, mWoodDark, mWhite, mBlack, mMetal, mFabric, mFabricDark, mLeaf, mTerracotta,
        mCurtain, mRug, mFrame, mPic1, mPic2, mScreenMon, mScreenTv, mLampShade, mWindowPane, mCardboard, mGlass, mPlate, mPlateIn, mLeverMat;
    static Material[] bookMats, toyMats;
    static Material mGrass, mRoomDoor, mRoomDoorPanel, mFanBody, mFanBlade, mFanCage, mBlindSlat, mCeilBlade, mHouseWhite, mHouseWall, mHouseRoof, mDoorWood, mDoorWoodDark, mDark, mStone, mBrick, mWindowDay, mHouseLight, mDaylight;
    static PhysicsMaterial ballPhys, furniturePhys;
    static List<GameObject> furnitureRoots = new List<GameObject>();
    static System.Random rnd;
    static int pickableCount, furnitureCount;

    [MenuItem("Tools/City/Practice 8-9/Build Room And Portals")]
    public static void Build() {
        var scene = SceneManager.GetActiveScene();
        if (!scene.path.EndsWith("City_Backup.unity")) { Debug.LogError("[Room] Откройте сцену City_Backup"); return; }
        var player = Object.FindAnyObjectByType<FirstPersonController>();
        if (player == null) { Debug.LogError("[Room] В сцене нет Player (FirstPersonController)"); return; }

        var old = GameObject.Find("Practice89");
        if (old != null) Object.DestroyImmediate(old);
        EnsureFolder("Assets/Materials", "Room");
        EnsureFolder(MatDir, "Textures");
        EnsureFolder("Assets", "Models");
        EnsureFolder("Assets/Models", "Room");

        rnd = new System.Random(7);
        pickableCount = 0; furnitureCount = 0; furnitureRoots.Clear();
        MakeMaterials();

        var root = new GameObject("Practice89").transform;
        var room = new GameObject("Room").transform;
        room.SetParent(root, false);
        room.position = RoomOrigin;

        BuildShell(room);
        BuildFurnitureAndItems(room);
        var lightSwitch = BuildLightingAndSwitch(room);
        BuildCeilingFan(room);
        BuildBlinds(room);
        var zone = Empty(room, "RoomZone", new Vector3(3.5f, 1.5f, 3f));
        var zbc = zone.AddComponent<BoxCollider>();
        zbc.isTrigger = true; zbc.size = new Vector3(7f, 3f, 6f);
        zone.AddComponent<RoomZone>();

        // точка появления игрока в комнате (перед дверью, лицом в комнату)
        var roomSpawn = new GameObject("RoomSpawn").transform;
        roomSpawn.SetParent(room, false);
        roomSpawn.localPosition = new Vector3(2.0f, 0f, 1.3f);
        roomSpawn.localRotation = Quaternion.Euler(0f, 90f, 0f);

        // домик с дверью в городе и дверь-выход в комнате
        float gy = GroundY(CityPortalPos);
        var cityPos = new Vector3(CityPortalPos.x, gy, CityPortalPos.z);
        var citySpawn = BuildCityHouse(root, cityPos, CityPortalYaw, roomSpawn);
        BuildRoomDoor(room, citySpawn);

        // игрок: взаимодействие с предметами и толкание мебели
        var pi = player.GetComponent<PlayerInteractor>();
        if (pi == null) pi = player.gameObject.AddComponent<PlayerInteractor>();
        pi.cam = player.GetComponentInChildren<Camera>();
        // у стены камера (внутри капсулы радиусом 0.35) с near=0.3 заглядывала сквозь стену и показывала пустоту
        pi.cam.nearClipPlane = 0.05f;
        EditorUtility.SetDirty(pi.cam);
        pi.holdDistance = 0.7f;                      // значения в сцене сохраняются, поэтому задаём явно
        pi.handOffset = new Vector2(0.22f, -0.2f);
        // иначе игрок "взбирается" на журнальный столик и стулья (они ниже 0.4 м шага) вместо того, чтобы их толкать
        var pcc = player.GetComponent<CharacterController>();
        pcc.stepOffset = 0.3f;
        EditorUtility.SetDirty(pcc);
        EditorUtility.SetDirty(pi);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[Room] built: pickables=" + pickableCount + " furniture=" + furnitureCount + " house=" + cityPos + " roomOrigin=" + RoomOrigin
            + " switch=" + (lightSwitch != null));
    }

    // ------------------------------------------------------------------ материалы и текстуры

    static void EnsureFolder(string parent, string name) {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }

    static float Hash(int a, int b) {
        float s = Mathf.Sin(a * 12.9898f + b * 78.233f) * 43758.5453f;
        return s - Mathf.Floor(s);
    }

    static Texture2D Tex(string name, int size, Func<float, float, Color> f, bool clamp = false) {
        string path = TexDir + "/" + name + ".png";
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++) t.SetPixel(x, y, f((x + 0.5f) / size, (y + 0.5f) / size));
        File.WriteAllBytes(Application.dataPath + "/../" + path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        imp.mipmapEnabled = true;
        imp.anisoLevel = 4;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material Mat(string name, Color c, float smooth = 0.3f, float metal = 0f, Texture2D tex = null, Vector2? tiling = null) {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        m.SetTexture("_BaseMap", tex);
        if (tex != null) m.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Glow(string name, Color c, Color emission, float smooth = 0.3f) {
        var m = Mat(name, c, smooth);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", emission);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; // иначе URP при импорте сбрасывает ключевое слово _EMISSION
        EditorUtility.SetDirty(m);
        return m;
    }

    // на улице у сцены нет ambient-света, и теневые стороны построек получаются чёрными: подмешиваем слабое собственное свечение цвета
    static Material Fill(string name, Color c, float smooth) { return Glow(name, c, c * 0.55f, smooth); }

    static void MakeMaterials() {
        var parquet = Tex("parquet", 512, (u, v) => {
            int row = Mathf.FloorToInt(v * 8f);
            float x2 = u * 2f + row * 0.37f;
            int bi = Mathf.FloorToInt(x2);
            float fx = x2 - bi, fy = v * 8f - row;
            float k = 0.9f + 0.2f * Hash(row, bi);
            float grain = 0.97f + 0.03f * Mathf.Sin((u * 40f + row * 3f + Hash(bi, row) * 6f) * 3f);
            Color c = new Color(0.86f, 0.68f, 0.43f) * (k * grain);
            if (fx < 0.012f || fy < 0.03f) c = new Color(0.36f, 0.26f, 0.16f);
            c.a = 1f; return c;
        });
        var wall = Tex("wallpaper", 256, (u, v) => {
            float dx = Mathf.Abs(Mathf.Repeat(u * 2f, 1f) - 0.5f), dy = Mathf.Abs(Mathf.Repeat(v * 2f, 1f) - 0.5f);
            float d = dx + dy;
            float dx2 = Mathf.Abs(Mathf.Repeat(u * 2f + 0.5f, 1f) - 0.5f), dy2 = Mathf.Abs(Mathf.Repeat(v * 2f + 0.5f, 1f) - 0.5f);
            float d2 = dx2 + dy2;
            Color c = new Color(0.93f, 0.88f, 0.74f);
            if (d < 0.2f) c = Color.Lerp(c, new Color(0.84f, 0.77f, 0.6f), Mathf.SmoothStep(0f, 1f, (0.2f - d) / 0.06f));
            if (d2 < 0.1f) c = Color.Lerp(c, new Color(0.88f, 0.82f, 0.66f), Mathf.SmoothStep(0f, 1f, (0.1f - d2) / 0.04f));
            c.a = 1f; return c;
        });
        var sunset = Tex("pic_sunset", 128, (u, v) => {
            Color top = new Color(0.15f, 0.12f, 0.3f), mid = new Color(0.95f, 0.5f, 0.2f), low = new Color(0.1f, 0.1f, 0.12f);
            Color c = v > 0.35f ? Color.Lerp(mid, top, (v - 0.35f) / 0.65f) : low;
            float sun = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.42f)) / 0.12f);
            c = Color.Lerp(c, new Color(1f, 0.9f, 0.5f), sun);
            c.a = 1f; return c;
        }, true);
        var abstractPic = Tex("pic_abstract", 128, (u, v) => {
            Color c = new Color(0.2f, 0.45f, 0.6f);
            if (Mathf.Abs(u - 0.5f) + Mathf.Abs(v - 0.5f) < 0.3f) c = new Color(0.9f, 0.75f, 0.3f);
            if (Vector2.Distance(new Vector2(u, v), new Vector2(0.3f, 0.7f)) < 0.15f) c = new Color(0.8f, 0.25f, 0.2f);
            c.a = 1f; return c;
        }, true);

        mFloor = Mat("room_floor", Color.white, 0.35f, 0f, parquet, new Vector2(7f, 6f));
        mWallLong = Mat("room_wall_long", Color.white, 0.1f, 0f, wall, new Vector2(12f, 5f));
        mWallShort = Mat("room_wall_short", Color.white, 0.1f, 0f, wall, new Vector2(10f, 5f));
        mCeiling = Mat("room_ceiling", new Color(0.95f, 0.94f, 0.9f), 0.05f);
        mBase = Mat("room_baseboard", new Color(0.95f, 0.93f, 0.88f), 0.3f);
        mWood = Mat("room_wood", new Color(0.88f, 0.72f, 0.47f), 0.35f);
        mWoodDark = Mat("room_wood_dark", new Color(0.3f, 0.2f, 0.14f), 0.35f);
        mWhite = Mat("room_white", new Color(0.92f, 0.92f, 0.9f), 0.3f);
        mBlack = Mat("room_black", new Color(0.05f, 0.05f, 0.06f), 0.5f);
        mMetal = Mat("room_metal", new Color(0.65f, 0.65f, 0.68f), 0.6f, 0.8f);
        mFabric = Mat("room_fabric", new Color(0.9f, 0.86f, 0.76f), 0.1f);
        mFabricDark = Mat("room_fabric_dark", new Color(0.35f, 0.4f, 0.45f), 0.1f);
        mLeaf = Mat("room_leaf", new Color(0.2f, 0.5f, 0.22f), 0.3f);
        mTerracotta = Mat("room_terracotta", new Color(0.72f, 0.38f, 0.25f), 0.2f);
        mCurtain = Mat("room_curtain", new Color(0.86f, 0.83f, 0.72f), 0.1f);
        mRug = Mat("room_rug", new Color(0.4f, 0.5f, 0.55f), 0.05f);
        mFrame = Mat("room_frame", new Color(0.25f, 0.17f, 0.12f), 0.4f);
        mPic1 = Mat("room_pic_sunset", Color.white, 0.2f, 0f, sunset);
        mPic2 = Mat("room_pic_abstract", Color.white, 0.2f, 0f, abstractPic);
        mScreenMon = Glow("room_screen_monitor", new Color(0.1f, 0.12f, 0.2f), new Color(0.25f, 0.4f, 0.8f) * 0.55f, 0.7f);
        mScreenTv = Glow("room_screen_tv", new Color(0.02f, 0.02f, 0.03f), new Color(0.1f, 0.14f, 0.2f) * 0.6f, 0.8f);
        mLampShade = Glow("room_lamp_shade", new Color(0.95f, 0.9f, 0.75f), new Color(1f, 0.85f, 0.55f) * 1.6f, 0.2f);
        mWindowPane = Glow("room_window_pane", new Color(0.05f, 0.07f, 0.15f), new Color(0.08f, 0.12f, 0.3f), 0.9f);
        mCardboard = Mat("room_cardboard", new Color(0.7f, 0.55f, 0.35f), 0.1f);
        mGlass = Mat("room_jar", new Color(0.65f, 0.8f, 0.75f), 0.8f);
        mPlate = Mat("room_switch_plate", new Color(0.16f, 0.11f, 0.08f), 0.4f, 0.3f);
        mPlateIn = Mat("room_switch_inner", new Color(0.1f, 0.07f, 0.05f), 0.3f);
        mLeverMat = Mat("room_switch_lever", new Color(0.95f, 0.94f, 0.9f), 0.5f);

        mGrass = Fill("outside_grass", new Color(0.4f, 0.6f, 0.22f), 0.05f);
        mRoomDoor = Mat("room_door_wood", new Color(0.5f, 0.3f, 0.17f), 0.3f);
        mRoomDoorPanel = Mat("room_door_wood_panel", new Color(0.4f, 0.23f, 0.12f), 0.3f);
        mFanBody = Mat("fan_body", new Color(0.7f, 0.8f, 0.9f), 0.5f);
        mFanBlade = Mat("fan_blade", new Color(0.18f, 0.2f, 0.24f), 0.4f);
        mFanCage = Mat("fan_cage", new Color(0.9f, 0.92f, 0.95f), 0.7f, 0.6f);
        mBlindSlat = Mat("blind_slat", new Color(0.92f, 0.91f, 0.86f), 0.5f);
        mCeilBlade = Mat("ceiling_fan_blade", new Color(0.45f, 0.27f, 0.17f), 0.4f);
        mHouseWall = Fill("house_wall", new Color(0.93f, 0.84f, 0.66f), 0.1f);
        mHouseRoof = Fill("house_roof", new Color(0.72f, 0.3f, 0.2f), 0.15f);
        mDoorWood = Fill("door_wood", new Color(0.5f, 0.3f, 0.17f), 0.3f);
        mDoorWoodDark = Fill("door_wood_panel", new Color(0.4f, 0.23f, 0.12f), 0.3f);
        mHouseWhite = Fill("house_white", new Color(0.93f, 0.93f, 0.9f), 0.3f);
        mDark = Mat("door_tunnel_dark", new Color(0.22f, 0.16f, 0.12f), 0.1f);
        mStone = Fill("house_stone", new Color(0.62f, 0.6f, 0.57f), 0.1f);
        mBrick = Fill("house_brick", new Color(0.6f, 0.3f, 0.22f), 0.1f);
        mWindowDay = Glow("house_window", new Color(0.25f, 0.35f, 0.45f), new Color(0.5f, 0.4f, 0.25f) * 0.5f, 0.8f);
        mHouseLight = Glow("house_inside_glow", new Color(0.9f, 0.75f, 0.5f), new Color(1f, 0.75f, 0.45f) * 0.8f, 0.1f);
        mDaylight = Glow("room_outside_glow", new Color(0.8f, 0.9f, 1f), new Color(0.65f, 0.8f, 1f) * 0.8f, 0.1f);

        Color[] bc = {
            new Color(0.7f, 0.15f, 0.15f), new Color(0.15f, 0.3f, 0.6f), new Color(0.15f, 0.5f, 0.3f), new Color(0.85f, 0.65f, 0.15f),
            new Color(0.4f, 0.2f, 0.45f), new Color(0.9f, 0.9f, 0.85f), new Color(0.2f, 0.2f, 0.25f), new Color(0.75f, 0.4f, 0.15f)
        };
        bookMats = new Material[bc.Length];
        for (int i = 0; i < bc.Length; i++) bookMats[i] = Mat("room_book_" + i, bc[i], 0.25f);

        toyMats = new[] { Mat("room_toy1", new Color(0.9f, 0.2f, 0.2f)), Mat("room_toy2", new Color(0.2f, 0.7f, 0.3f)), Mat("room_toy3", new Color(0.95f, 0.8f, 0.15f)) };
        string pp = MatDir + "/ball_bouncy.asset";
        ballPhys = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(pp);
        if (ballPhys == null) { ballPhys = new PhysicsMaterial("ball_bouncy"); AssetDatabase.CreateAsset(ballPhys, pp); }
        ballPhys.bounciness = 0.7f; ballPhys.dynamicFriction = 0.4f; ballPhys.staticFriction = 0.4f;
        ballPhys.bounceCombine = PhysicsMaterialCombine.Maximum;
        EditorUtility.SetDirty(ballPhys);

        // мебель скользит по полу легче обычного (иначе её не сдвинуть), но не как по льду
        string fp = MatDir + "/furniture.asset";
        furniturePhys = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(fp);
        if (furniturePhys == null) { furniturePhys = new PhysicsMaterial("furniture"); AssetDatabase.CreateAsset(furniturePhys, fp); }
        furniturePhys.dynamicFriction = 0.15f; furniturePhys.staticFriction = 0.2f; furniturePhys.bounciness = 0f;
        EditorUtility.SetDirty(furniturePhys);
    }

    // ------------------------------------------------------------------ примитивы

    static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material m, bool col = true, Vector3 euler = default) {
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

    static GameObject Sph(Transform parent, string name, Vector3 pos, float d, Material m, bool col = false) {
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = Vector3.one * d;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (!col) Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }

    static Pickable MakePickable(GameObject g, string display, float mass) {
        var rb = g.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearDamping = 0.1f;
        rb.angularDamping = 0.6f;
        var p = g.AddComponent<Pickable>();
        p.displayName = display;
        pickableCount++;
        return p;
    }

    static Rigidbody MakeFurniture(GameObject root, float mass) {
        var rb = root.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.linearDamping = 1.2f;
        rb.angularDamping = 4f;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        furnitureCount++;
        furnitureRoots.Add(root);
        return rb;
    }

    static GameObject Empty(Transform parent, string name, Vector3 pos, float yaw = 0f) {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return g;
    }

    // ------------------------------------------------------------------ предметы

    static Material RandBook() { return bookMats[rnd.Next(bookMats.Length)]; }
    static float R(float a, float b) { return a + (float)rnd.NextDouble() * (b - a); }

    // стоячая книга: корешок смотрит в -x, ряд идёт вдоль z. surfaceY - высота полки
    static void BooksRow(Transform parent, float x, float z0, float z1, float surfaceY, float maxH) {
        float z = z0;
        while (true) {
            float t = R(0.025f, 0.05f), h = R(maxH * 0.65f, maxH), d = R(0.17f, 0.21f);
            if (z + t > z1) break;
            var b = Box(parent, "Book", new Vector3(x, surfaceY + h * 0.5f + 0.002f, z + t * 0.5f), new Vector3(d, h, t), RandBook());
            MakePickable(b, "книга", 0.4f);
            z += t + 0.003f;
        }
    }

    static void BookStack(Transform parent, Vector3 pos, int count, float yaw) {
        float y = pos.y;
        for (int i = 0; i < count; i++) {
            float th = R(0.025f, 0.04f);
            var b = Box(parent, "Book", new Vector3(pos.x, y + th * 0.5f + 0.002f, pos.z), new Vector3(0.22f - i * 0.004f, th, 0.16f), RandBook(), true, new Vector3(0, yaw + R(-6f, 6f), 0));
            MakePickable(b, "книга", 0.4f);
            y += th + 0.002f;
        }
    }

    static GameObject Mug(Transform parent, Vector3 pos, Material m) {
        var g = Cyl(parent, "Mug", new Vector3(pos.x, pos.y + 0.047f, pos.z), 0.08f, 0.09f, m, true);
        var handle = Box(g.transform, "Handle", new Vector3(0.58f, 0f, 0f), new Vector3(0.4f, 0.5f, 0.2f), m, false);
        MakePickable(g, "кружка", 0.3f);
        return g;
    }

    static GameObject Jar(Transform parent, Vector3 pos, float d, float h, Material m, string name = "банка") {
        var g = Cyl(parent, "Jar", new Vector3(pos.x, pos.y + h * 0.5f + 0.002f, pos.z), d, h, m, true);
        var lid = Cyl(g.transform, "Lid", new Vector3(0f, 1f + 0.03f / h, 0f), 1.05f, 1f, mMetal, false);
        lid.transform.localScale = new Vector3(1.05f, 0.03f / h, 1.05f);
        MakePickable(g, name, 0.3f);
        return g;
    }

    static GameObject Ball(Transform parent, Vector3 pos, float d, Material m, string name = "мяч") {
        var g = Sph(parent, "Ball", new Vector3(pos.x, pos.y + d * 0.5f + 0.002f, pos.z), d, m, true);
        g.GetComponent<SphereCollider>().sharedMaterial = ballPhys;
        MakePickable(g, name, 0.4f);
        return g;
    }

    static GameObject BoxItem(Transform parent, Vector3 pos, Vector3 size, Material m, string name, float mass, float yaw = 0f) {
        var g = Box(parent, name, new Vector3(pos.x, pos.y + size.y * 0.5f + 0.002f, pos.z), size, m, true, new Vector3(0, yaw, 0));
        MakePickable(g, name, mass);
        return g;
    }

    static GameObject PlantPot(Transform parent, Vector3 pos, float scale, string name = "горшок с растением") {
        float potH = 0.22f * scale, potD = 0.2f * scale;
        var root = Empty(parent, "Plant", new Vector3(pos.x, pos.y + 0.002f, pos.z));
        Cyl(root.transform, "Pot", new Vector3(0, potH * 0.5f, 0), potD, potH, mTerracotta, true);
        Cyl(root.transform, "Soil", new Vector3(0, potH, 0), potD * 0.88f, 0.012f, mWoodDark, false);
        for (int i = 0; i < 7; i++) {
            float a = i * 51f * Mathf.Deg2Rad;
            float rad = 0.05f * scale;
            var leaf = Sph(root.transform, "Leaf", new Vector3(Mathf.Cos(a) * rad, potH + (0.1f + 0.05f * (i % 3)) * scale, Mathf.Sin(a) * rad), 1f, mLeaf, false);
            leaf.transform.localScale = new Vector3(0.05f, 0.2f, 0.09f) * scale;
            leaf.transform.localRotation = Quaternion.Euler(0f, -i * 51f, 30f);
        }
        MakePickable(root, name, 1.5f * scale);
        return root;
    }

    // ------------------------------------------------------------------ мебель

    static GameObject Table(Transform parent, string name, Vector2 xz, Vector2 size, float h, Material top, Material legs, float mass, float yaw = 0f) {
        var root = Empty(parent, name, new Vector3(xz.x, 0f, xz.y), yaw);
        Box(root.transform, "Top", new Vector3(0, h - 0.02f, 0), new Vector3(size.x, 0.04f, size.y), top);
        float lx = size.x * 0.5f - 0.05f, lz = size.y * 0.5f - 0.05f;
        for (int i = 0; i < 4; i++)
            Box(root.transform, "Leg", new Vector3((i % 2 == 0 ? -lx : lx), (h - 0.04f) * 0.5f, (i < 2 ? -lz : lz)), new Vector3(0.05f, h - 0.04f, 0.05f), legs);
        MakeFurniture(root, mass);
        return root;
    }

    // стул: перед (куда "смотрит" сиденье) - локальный +z, спинка сзади
    static GameObject Chair(Transform parent, string name, Vector2 xz, float yaw, bool office) {
        var root = Empty(parent, name, new Vector3(xz.x, 0f, xz.y), yaw);
        float seatH = office ? 0.56f : 0.52f;
        Box(root.transform, "Seat", new Vector3(0, seatH, 0), new Vector3(0.48f, 0.07f, 0.48f), mFabric);
        Box(root.transform, "Back", new Vector3(0, seatH + 0.3f, -0.21f), new Vector3(0.48f, 0.5f, 0.06f), mFabric);
        if (office) {
            Box(root.transform, "Post", new Vector3(0, seatH * 0.5f - 0.03f, 0), new Vector3(0.06f, seatH - 0.1f, 0.06f), mMetal);
            Box(root.transform, "Base1", new Vector3(0, 0.04f, 0), new Vector3(0.6f, 0.05f, 0.07f), mBlack);
            Box(root.transform, "Base2", new Vector3(0, 0.04f, 0), new Vector3(0.07f, 0.05f, 0.6f), mBlack);
            MakeFurniture(root, 7f);
        } else {
            for (int i = 0; i < 4; i++)
                Box(root.transform, "Leg", new Vector3(i % 2 == 0 ? -0.2f : 0.2f, (seatH - 0.035f) * 0.5f, i < 2 ? -0.2f : 0.2f), new Vector3(0.04f, seatH - 0.035f, 0.04f), mWood);
            MakeFurniture(root, 5f);
        }
        return root;
    }

    static void Picture(Transform parent, string name, Vector3 pos, Vector2 size, float yaw, Material pic) {
        var f = Empty(parent, name, pos, yaw);
        Box(f.transform, "Frame", Vector3.zero, new Vector3(size.x, size.y, 0.03f), mFrame, false);
        var p = Box(f.transform, "Canvas", new Vector3(0, 0, 0.0165f), new Vector3(size.x - 0.07f, size.y - 0.07f, 0.004f), pic, false);
    }

    static void BuildFurnitureAndItems(Transform room) {
        var items = Empty(room, "Contents", Vector3.zero).transform;

        // --- рабочий стол в северо-западном углу (двигается) + офисное кресло
        var desk = Table(items, "Desk", new Vector2(1.15f, 5.58f), new Vector2(1.6f, 0.7f), 0.75f, mWood, mWood, 18f);
        desk.GetComponent<Rigidbody>().constraints |= RigidbodyConstraints.FreezeRotationY; // стол не поворачивается (и не крутит стоящие на нём предметы)
        Box(desk.transform, "Drawers", new Vector3(-0.55f, 0.355f, 0f), new Vector3(0.45f, 0.71f, 0.6f), mWood);
        for (int i = 0; i < 3; i++) Box(desk.transform, "Handle", new Vector3(-0.55f, 0.14f + i * 0.2f, -0.31f), new Vector3(0.12f, 0.02f, 0.015f), mMetal, false);
        Chair(items, "OfficeChair", new Vector2(1.15f, 4.7f), 0f, true);

        float top = 0.75f;
        // монитор
        var mon = Empty(items, "Monitor", desk.transform.TransformPoint(new Vector3(0.1f, top, 0.15f)) - room.position);
        Box(mon.transform, "Base", new Vector3(0, 0.0075f, 0), new Vector3(0.22f, 0.015f, 0.17f), mBlack);
        Box(mon.transform, "Neck", new Vector3(0, 0.105f, 0), new Vector3(0.04f, 0.18f, 0.03f), mBlack);
        Box(mon.transform, "Panel", new Vector3(0, 0.375f, 0), new Vector3(0.58f, 0.36f, 0.025f), mBlack);
        Box(mon.transform, "Screen", new Vector3(0, 0.375f, -0.0128f), new Vector3(0.54f, 0.32f, 0.002f), mScreenMon, false);
        MakePickable(mon, "монитор", 3f).GetComponent<Rigidbody>().angularDamping = 20f; // не поворачивается от толчков и потока
        // клавиатура, мышь, кружка, блокнот, лампа, книги, телефон
        var kb = BoxItem(items, desk.transform.TransformPoint(new Vector3(0.1f, top, -0.17f)) - room.position, new Vector3(0.42f, 0.02f, 0.14f), mBlack, "клавиатура", 0.6f);
        kb.GetComponent<Rigidbody>().linearDamping = 2.5f; // клавиатура сползает от потока медленно
        BoxItem(items, desk.transform.TransformPoint(new Vector3(0.45f, top, -0.15f)) - room.position, new Vector3(0.06f, 0.03f, 0.1f), mWhite, "мышь", 0.1f, 8f);
        Mug(items, desk.transform.TransformPoint(new Vector3(-0.45f, top, -0.12f)) - room.position, mWhite);
        BoxItem(items, desk.transform.TransformPoint(new Vector3(-0.7f, top, -0.22f)) - room.position, new Vector3(0.2f, 0.015f, 0.28f), mFabricDark, "блокнот", 0.2f, 12f);
        BoxItem(items, desk.transform.TransformPoint(new Vector3(-0.55f, top, -0.05f)) - room.position, new Vector3(0.07f, 0.008f, 0.14f), mBlack, "телефон", 0.15f, -15f);
        BoxItem(items, desk.transform.TransformPoint(new Vector3(-0.42f, top, -0.28f)) - room.position, new Vector3(0.21f, 0.002f, 0.297f), mWhite, "листок бумаги", 0.02f, 8f);
        BuildDeskFan(items, desk.transform.TransformPoint(new Vector3(-0.6f, top, 0.15f)) - room.position);
        BookStack(items, desk.transform.TransformPoint(new Vector3(0.65f, top, 0.2f)) - room.position, 3, 5f);
        BuildDeskLamp(items, desk.transform.TransformPoint(new Vector3(0.3f, top, 0.22f)) - room.position);

        // --- журнальный столик + стулья вокруг
        var coffee = Table(items, "CoffeeTable", new Vector2(3.5f, 2.9f), new Vector2(1.2f, 0.6f), 0.55f, mWoodDark, mWoodDark, 12f);
        float ct = 0.55f;
        Vector3 CT(float x, float z) { return coffee.transform.TransformPoint(new Vector3(x, ct, z)) - room.position; }
        Mug(items, CT(-0.35f, -0.05f), mTerracotta);
        BookStack(items, CT(0.25f, 0.08f), 2, 20f);
        BoxItem(items, CT(0.0f, -0.17f), new Vector3(0.05f, 0.015f, 0.17f), mBlack, "пульт", 0.1f, 70f);
        var appleMat = Mat("room_apple", new Color(0.8f, 0.12f, 0.1f), 0.5f);
        for (int i = 0; i < 2; i++) {
            var a = Sph(items, "Apple", CT(-0.3f + i * 0.09f, 0.1f + i * 0.03f) + new Vector3(0, 0.0395f, 0), 0.075f, appleMat, true);
            MakePickable(a, "яблоко", 0.15f).GetComponent<Rigidbody>().angularDamping = 6f;
        }
        Chair(items, "ArmchairA", new Vector2(2.2f, 2.9f), 90f, false);
        Chair(items, "ArmchairB", new Vector2(4.8f, 2.9f), -90f, false);
        Chair(items, "ChairC", new Vector2(3.5f, 4.05f), 180f, false);
        Box(room, "Rug", new Vector3(3.5f, 0.007f, 2.9f), new Vector3(3.2f, 0.014f, 2.2f), mRug, false);

        // --- стенка с телевизором (север, статичная; отсеки открытые)
        foreach (var fr in furnitureRoots) foreach (var c in fr.GetComponentsInChildren<Collider>()) c.sharedMaterial = furniturePhys;
        BuildTvUnit(room, items);
        // --- книжный стеллаж и шкаф с дверцей (восток)
        BuildBookcase(room, items);
        BuildCupboard(room, items);

        // --- предметы на полу
        Ball(items, new Vector3(5.1f, 0f, 4.6f), 0.22f, Mat("room_ball", new Color(0.9f, 0.3f, 0.1f), 0.6f));
        Ball(items, new Vector3(2.3f, 0f, 1.0f), 0.14f, Mat("room_ball2", new Color(0.2f, 0.5f, 0.9f), 0.6f), "маленький мяч");
        BoxItem(items, new Vector3(4.6f, 0f, 1.2f), Vector3.one * 0.08f, toyMats[0], "кубик", 0.1f, 0f);
        BoxItem(items, new Vector3(4.72f, 0f, 1.2f), Vector3.one * 0.08f, toyMats[1], "кубик", 0.1f, 10f);
        BoxItem(items, new Vector3(4.66f, 0.082f, 1.2f), Vector3.one * 0.08f, toyMats[2], "кубик", 0.1f, 25f);
        var cardboardBox = BoxItem(items, new Vector3(5.7f, 0f, 5.2f), new Vector3(0.5f, 0.35f, 0.4f), mCardboard, "картонная коробка", 1.5f, 15f);
        BoxItem(items, new Vector3(5.7f, 0.35f, 5.2f), new Vector3(0.25f, 0.18f, 0.2f), mCardboard, "коробочка", 0.4f, 15f);
        PlantPot(items, new Vector3(6.35f, 0f, 5.55f), 1.7f);
        var shoeMat = Mat("room_shoe", new Color(0.25f, 0.18f, 0.12f), 0.4f);
        BoxItem(items, new Vector3(0.7f, 0f, 0.55f), new Vector3(0.11f, 0.1f, 0.28f), shoeMat, "ботинок", 0.5f, 20f);
        BoxItem(items, new Vector3(0.9f, 0f, 0.6f), new Vector3(0.11f, 0.1f, 0.28f), shoeMat, "ботинок", 0.5f, 5f);
        var bin = Cyl(items, "TrashBin", new Vector3(0.45f, 0.15f + 0.002f, 4.05f), 0.28f, 0.3f, mMetal, true);
        MakePickable(bin, "мусорное ведро", 0.8f);

        // --- декор на стенах
        Picture(room, "PictureDesk", new Vector3(1.15f, 1.75f, 5.985f), new Vector2(0.8f, 0.55f), 180f, mPic1);
        Picture(room, "PictureWest", new Vector3(0.015f, 1.7f, 4.5f), new Vector2(0.6f, 0.8f), 90f, mPic2);
        Picture(room, "PictureEast", new Vector3(6.985f, 2.35f, 4.7f), new Vector2(0.5f, 0.35f), -90f, mPic1);
        // часы над телевизором
        var clock = Empty(room, "Clock", new Vector3(3.3f, 2.15f, 5.985f), 180f);
        Cyl(clock.transform, "Rim", Vector3.zero, 0.36f, 0.03f, mBlack, false, new Vector3(90, 0, 0));
        Cyl(clock.transform, "Face", new Vector3(0, 0, 0.016f), 0.33f, 0.005f, mWhite, false, new Vector3(90, 0, 0));
        Box(clock.transform, "HandH", new Vector3(0.035f, 0.025f, 0.022f), new Vector3(0.012f, 0.1f, 0.006f), mBlack, false, new Vector3(0, 0, -40));
        Box(clock.transform, "HandM", new Vector3(-0.03f, 0.05f, 0.026f), new Vector3(0.008f, 0.14f, 0.006f), mBlack, false, new Vector3(0, 0, 25));
    }

    static void BuildDeskLamp(Transform parent, Vector3 pos) {
        var lamp = Empty(parent, "DeskLamp", pos);
        Cyl(lamp.transform, "Base", new Vector3(0, 0.01f, 0), 0.15f, 0.02f, mBlack, true);
        Cyl(lamp.transform, "Arm", new Vector3(0.02f, 0.17f, 0f), 0.02f, 0.3f, mMetal, true, new Vector3(0, 0, -8));
        var shade = Cyl(lamp.transform, "Shade", new Vector3(0.06f, 0.33f, 0f), 0.14f, 0.09f, mLampShade, true, new Vector3(0, 0, 0));
        var l = Empty(lamp.transform, "LampLight", new Vector3(0.06f, 0.3f, 0f));
        l.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var spot = l.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.color = new Color(1f, 0.82f, 0.55f);
        spot.intensity = 4f; spot.range = 3f; spot.spotAngle = 85f; spot.innerSpotAngle = 40f;
        spot.shadows = LightShadows.None;
        var sw = lamp.AddComponent<LightSwitch>();
        sw.label = "настольную лампу";
        sw.lights = new[] { spot };
        sw.glowRenderers = new[] { shade.GetComponent<Renderer>() };
        sw.isOn = false;
        spot.enabled = false;
        // чтобы лампа не опрокидывалась от лёгкого толчка и целилась в стол: тяжёлая основа
        var rb = lamp.AddComponent<Rigidbody>();
        rb.mass = 1.2f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.linearDamping = 0.5f; rb.angularDamping = 2f;
        // у лампы коллайдер только в основании: добавлен через Cyl(col=true)
    }

    static void BuildTvUnit(Transform room, Transform items) {
        var u = Empty(room, "TvUnit", new Vector3(3.3f, 0f, 5.75f)).transform;
        Box(u, "Top", new Vector3(0, 0.485f, 0), new Vector3(2.4f, 0.03f, 0.5f), mWood);
        Box(u, "Bottom", new Vector3(0, 0.025f, 0), new Vector3(2.4f, 0.03f, 0.5f), mWood);
        Box(u, "SideL", new Vector3(-1.185f, 0.25f, 0), new Vector3(0.03f, 0.5f, 0.5f), mWood);
        Box(u, "SideR", new Vector3(1.185f, 0.25f, 0), new Vector3(0.03f, 0.5f, 0.5f), mWood);
        Box(u, "Divider", new Vector3(0, 0.25f, 0), new Vector3(0.03f, 0.5f, 0.5f), mWood);
        Box(u, "Back", new Vector3(0, 0.25f, 0.245f), new Vector3(2.4f, 0.5f, 0.01f), mWoodDark);
        // телевизор
        Box(u, "TvFoot", new Vector3(0, 0.51f, 0.05f), new Vector3(0.4f, 0.02f, 0.25f), mBlack);
        Box(u, "TvNeck", new Vector3(0, 0.575f, 0.1f), new Vector3(0.06f, 0.13f, 0.04f), mBlack);
        Box(u, "Tv", new Vector3(0, 1.0f, 0.1f), new Vector3(1.3f, 0.75f, 0.05f), mBlack);
        Box(u, "TvScreen", new Vector3(0, 1.0f, 0.1f - 0.0265f), new Vector3(1.22f, 0.68f, 0.003f), mScreenTv, false);
        // предметы в отсеках (открытые полки)
        // книги в отсеке стоят вдоль x: корешком к игроку
        for (int i = 0; i < 6; i++) {
            float t = R(0.03f, 0.05f), h = R(0.22f, 0.32f);
            var b = Box(items, "Book", new Vector3(2.25f + i * 0.07f, 0.04f + h * 0.5f, 5.78f), new Vector3(t, h, R(0.18f, 0.22f)), RandBook());
            MakePickable(b, "книга", 0.4f);
        }
        // стопка дисков/коробок в правом отсеке
        BoxItem(items, new Vector3(3.9f, 0.04f, 5.78f), new Vector3(0.25f, 0.05f, 0.18f), mBlack, "коробка с дисками", 0.3f, 4f);
        BoxItem(items, new Vector3(3.9f, 0.095f, 5.78f), new Vector3(0.22f, 0.04f, 0.16f), mWhite, "коробка с дисками", 0.3f, -6f);
        Ball(items, new Vector3(4.25f, 0.04f, 5.75f), 0.12f, Mat("room_ball3", new Color(0.95f, 0.85f, 0.2f), 0.6f), "мячик");
        // на крышке
        BoxItem(items, new Vector3(2.4f, 0.5f, 5.7f), new Vector3(0.05f, 0.015f, 0.17f), mBlack, "пульт", 0.1f, 25f);
        PlantPot(items, new Vector3(4.2f, 0.5f, 5.7f), 0.7f, "маленькое растение");

        // двери отсеков: петли по внешним краям, открываются в комнату
        var dl = CabinetDoor(u, "DoorL", new Vector3(-1.2f, 0.045f, -0.26f), Vector3.right, 1.17f, 0.44f, 0.02f, 90f, "дверцу тумбы", Vector3.back);
        var dr = CabinetDoor(u, "DoorR", new Vector3(1.2f, 0.045f, -0.26f), Vector3.left, 1.17f, 0.44f, 0.02f, -90f, "дверцу тумбы", Vector3.back);
        Gate(items, new Bounds(new Vector3(2.7f, 0.27f, 5.75f), new Vector3(1.2f, 0.45f, 0.5f)), dl);
        Gate(items, new Bounds(new Vector3(3.9f, 0.27f, 5.75f), new Vector3(1.2f, 0.45f, 0.5f)), dr);
    }

    static void BuildBookcase(Transform room, Transform items) {
        var bc = Empty(room, "Bookcase", Vector3.zero).transform;
        float cx = 6.825f;
        Box(bc, "Back", new Vector3(6.995f, 1.0f, 1.7f), new Vector3(0.01f, 2.0f, 2.4f), mWoodDark);
        foreach (float z in new[] { 0.515f, 2.885f }) Box(bc, "Side", new Vector3(cx, 1.0f, z), new Vector3(0.35f, 2.0f, 0.03f), mWood);
        foreach (float z in new[] { 1.3f, 2.1f }) Box(bc, "Divider", new Vector3(cx, 1.0f, z), new Vector3(0.35f, 1.9f, 0.025f), mWood);
        float[] boards = { 0.1f, 0.5f, 0.9f, 1.3f, 1.7f, 1.9875f };
        foreach (float y in boards) Box(bc, "Board", new Vector3(cx, y, 1.7f), new Vector3(0.35f, 0.025f, 2.4f), mWood);

        float bx = 6.81f;
        float s0 = 0.1125f, s1 = 0.5125f, s2 = 0.9125f, s3 = 1.3125f, s4 = 1.7125f, s5 = 2.0f;
        // нижний ряд
        BoxItem(items, new Vector3(6.82f, s0, 0.9f), new Vector3(0.3f, 0.28f, 0.34f), mCardboard, "коробка", 0.8f);
        BookStack(items, new Vector3(6.82f, s0, 1.7f), 6, 90f);
        for (int i = 0; i < 3; i++) BoxItem(items, new Vector3(6.85f, s0, 2.3f + i * 0.17f), Vector3.one * 0.09f, toyMats[i], "кубик", 0.1f, 10f * i);
        // второй ряд
        BooksRow(items, bx, 0.545f, 1.28f, s1, 0.33f);
        BooksRow(items, bx, 1.32f, 1.78f, s1, 0.33f);
        BookStack(items, new Vector3(6.82f, s1, 1.95f), 2, 95f);
        Jar(items, new Vector3(6.85f, s1, 2.25f), 0.1f, 0.2f, mGlass);
        Jar(items, new Vector3(6.85f, s1, 2.5f), 0.1f, 0.16f, mGlass);
        Jar(items, new Vector3(6.85f, s1, 2.75f), 0.12f, 0.22f, mGlass);
        // третий ряд
        var photo = Box(items, "PhotoFrame", new Vector3(6.85f, s2 + 0.09f, 0.85f), new Vector3(0.02f, 0.18f, 0.14f), mFrame, true, new Vector3(0, 0, 0));
        MakePickable(photo, "рамка с фото", 0.2f);
        PlantPot(items, new Vector3(6.85f, s2, 1.12f), 0.55f, "маленькое растение");
        BooksRow(items, bx, 1.32f, 2.08f, s2, 0.32f);
        var globe = Sph(items, "Globe", new Vector3(6.85f, s2 + 0.105f, 2.5f), 0.18f, Mat("room_globe", new Color(0.2f, 0.45f, 0.8f), 0.5f), true);
        MakePickable(globe, "глобус", 0.5f);
        // четвёртый ряд - книги во всех секциях
        BooksRow(items, bx, 0.545f, 1.28f, s3, 0.3f);
        BooksRow(items, bx, 1.32f, 2.08f, s3, 0.3f);
        BooksRow(items, bx, 2.13f, 2.86f, s3, 0.3f);
        // пятый ряд
        Jar(items, new Vector3(6.85f, s4, 0.9f), 0.14f, 0.23f, Mat("room_vase", new Color(0.3f, 0.45f, 0.75f), 0.8f), "ваза");
        BoxItem(items, new Vector3(6.82f, s4, 1.7f), new Vector3(0.26f, 0.12f, 0.3f), mCardboard, "коробка", 0.6f);
        BoxItem(items, new Vector3(6.82f, s4 + 0.122f, 1.7f), new Vector3(0.2f, 0.1f, 0.22f), mCardboard, "коробочка", 0.4f, 12f);
        BooksRow(items, bx, 2.14f, 2.5f, s4, 0.24f);
        // верх стеллажа
        PlantPot(items, new Vector3(6.85f, s5, 1.2f), 1.1f);
        BookStack(items, new Vector3(6.82f, s5, 2.3f), 4, 85f);

        // дверцы нижнего ряда (по одной на секцию), открываются в комнату
        float[] zs = { 0.54f, 1.32f, 2.12f }, ze = { 1.28f, 2.08f, 2.86f };
        for (int i = 0; i < 3; i++) {
            var d = CabinetDoor(bc, "BookcaseDoor" + i, new Vector3(6.64f, 0.1125f, zs[i] - 0.005f), Vector3.forward, ze[i] - zs[i] + 0.01f, 0.375f, 0.015f, -90f, "дверцу стеллажа", Vector3.left);
            Gate(items, new Bounds(new Vector3(6.825f, 0.3f, (zs[i] + ze[i]) * 0.5f), new Vector3(0.36f, 0.4f, ze[i] - zs[i])), d);
        }
    }

    static void BuildCupboard(Transform room, Transform items) {
        var c = Empty(room, "Cupboard", Vector3.zero).transform;
        float cx = 6.75f;
        Box(c, "Back", new Vector3(6.995f, 0.95f, 3.9f), new Vector3(0.01f, 1.9f, 1.0f), mWoodDark);
        foreach (float z in new[] { 3.415f, 4.385f }) Box(c, "Side", new Vector3(cx, 0.95f, z), new Vector3(0.5f, 1.9f, 0.03f), mWood);
        Box(c, "Top", new Vector3(cx, 1.885f, 3.9f), new Vector3(0.5f, 0.03f, 1.0f), mWood);
        float[] boards = { 0.05f, 0.55f, 1.0f, 1.45f };
        foreach (float y in boards) Box(c, "Shelf", new Vector3(cx, y, 3.9f), new Vector3(0.5f, 0.025f, 0.97f), mWood);

        // дверца: петля у z=3.4, створка уходит в +z; открывается внутрь комнаты
        var hinge = Empty(c, "DoorHinge", new Vector3(6.5f, 0f, 3.4f));
        Box(hinge.transform, "Door", new Vector3(-0.0125f, 0.95f, 0.5f), new Vector3(0.025f, 1.9f, 1.0f), mWood);
        Box(hinge.transform, "Handle", new Vector3(-0.04f, 0.95f, 0.92f), new Vector3(0.03f, 0.2f, 0.025f), mMetal, false);
        var hrb = hinge.AddComponent<Rigidbody>();
        hrb.isKinematic = true;
        var door = hinge.AddComponent<DoorOpenable>();
        door.label = "шкаф";
        door.openAngle = -100f;

        float s0 = 0.0625f, s1 = 0.5625f, s2 = 1.0125f, s3 = 1.4625f;
        BoxItem(items, new Vector3(6.75f, s0, 3.65f), new Vector3(0.3f, 0.22f, 0.3f), mCardboard, "коробка", 0.8f);
        BoxItem(items, new Vector3(6.75f, s0, 4.08f), new Vector3(0.32f, 0.26f, 0.3f), mCardboard, "коробка", 0.9f, 8f);
        var tin = Mat("room_can", new Color(0.8f, 0.2f, 0.15f), 0.6f, 0.5f);
        for (int i = 0; i < 4; i++) {
            var can = Cyl(items, "Can", new Vector3(6.8f, s1 + 0.06f, 3.55f + i * 0.2f), 0.075f, 0.11f, tin, true);
            MakePickable(can, "консервная банка", 0.4f);
        }
        BoxItem(items, new Vector3(6.75f, s1, 4.3f), new Vector3(0.2f, 0.07f, 0.12f), mMetal, "жестяная коробка", 0.3f);
        for (int i = 0; i < 4; i++) BoxItem(items, new Vector3(6.75f, s2 + i * 0.045f, 3.7f), new Vector3(0.28f, 0.04f, 0.22f), i % 2 == 0 ? mFabricDark : mFabric, "сложенная одежда", 0.4f, i * 3f);
        for (int i = 0; i < 3; i++) BoxItem(items, new Vector3(6.75f, s2 + i * 0.045f, 4.15f), new Vector3(0.28f, 0.04f, 0.22f), i % 2 == 0 ? mTerracotta : mFabric, "сложенная одежда", 0.4f, -i * 4f);
        Ball(items, new Vector3(6.75f, s3, 3.65f), 0.2f, Mat("room_ball4", new Color(0.3f, 0.7f, 0.3f), 0.6f), "зелёный мяч");
        Jar(items, new Vector3(6.8f, s3, 4.05f), 0.11f, 0.2f, mGlass);
        Jar(items, new Vector3(6.8f, s3, 4.25f), 0.09f, 0.14f, mGlass);
        Gate(items, new Bounds(new Vector3(6.75f, 0.95f, 3.9f), new Vector3(0.5f, 1.9f, 0.97f)), door);
    }

    // ------------------------------------------------------------------ оболочка комнаты

    static void BuildShell(Transform room) {
        Box(room, "Floor", new Vector3(3.5f, -0.1f, 3f), new Vector3(7.4f, 0.2f, 6.4f), mFloor);
        Box(room, "Ceiling", new Vector3(3.5f, 3.1f, 3f), new Vector3(7.4f, 0.2f, 6.4f), mCeiling);
        // южная стена с настоящим проёмом под окно (x 3.2..4.8, y 1.0..2.2): через него в комнату падает солнце
        Box(room, "WallSouthL", new Vector3(1.5f, 1.5f, -0.1f), new Vector3(3.4f, 3f, 0.2f), mWallLong);
        Box(room, "WallSouthR", new Vector3(6.0f, 1.5f, -0.1f), new Vector3(2.4f, 3f, 0.2f), mWallLong);
        Box(room, "WallSouthBelow", new Vector3(4.0f, 0.5f, -0.1f), new Vector3(1.6f, 1.0f, 0.2f), mWallLong);
        Box(room, "WallSouthAbove", new Vector3(4.0f, 2.6f, -0.1f), new Vector3(1.6f, 0.8f, 0.2f), mWallLong);
        // улица за окном: трава до горизонта
        Box(room, "OutsideGround", new Vector3(3.5f, -0.2f, -30.2f), new Vector3(160f, 0.4f, 60f), mGrass, false);
        Box(room, "WallNorth", new Vector3(3.5f, 1.5f, 6.1f), new Vector3(7.4f, 3f, 0.2f), mWallLong);
        Box(room, "WallEast", new Vector3(7.1f, 1.5f, 3f), new Vector3(0.2f, 3f, 6f), mWallShort);
        // плинтусы
        Box(room, "BaseS", new Vector3(3.5f, 0.05f, 0.008f), new Vector3(7f, 0.1f, 0.016f), mBase, false);
        Box(room, "BaseN", new Vector3(3.5f, 0.05f, 5.992f), new Vector3(7f, 0.1f, 0.016f), mBase, false);
        Box(room, "BaseW1", new Vector3(0.008f, 0.05f, 0.375f), new Vector3(0.016f, 0.1f, 0.75f), mBase, false);
        Box(room, "BaseW2", new Vector3(0.008f, 0.05f, 3.925f), new Vector3(0.016f, 0.1f, 4.15f), mBase, false);
        Box(room, "BaseE", new Vector3(6.992f, 0.05f, 3f), new Vector3(0.016f, 0.1f, 6f), mBase, false);

        // окно на южной стене (ночь) со шторами и батареей
        var w = Empty(room, "Window", new Vector3(4.0f, 1.6f, 0f)).transform;
        Box(w, "FrameT", new Vector3(0, 0.62f, 0.02f), new Vector3(1.72f, 0.06f, 0.04f), mWhite, false);
        Box(w, "FrameB", new Vector3(0, -0.62f, 0.03f), new Vector3(1.8f, 0.06f, 0.07f), mWhite, false);
        Box(w, "FrameL", new Vector3(-0.83f, 0, 0.02f), new Vector3(0.06f, 1.24f, 0.04f), mWhite, false);
        Box(w, "FrameR", new Vector3(0.83f, 0, 0.02f), new Vector3(0.06f, 1.24f, 0.04f), mWhite, false);
        Box(w, "BarV", new Vector3(0, 0, 0.02f), new Vector3(0.04f, 1.2f, 0.03f), mWhite, false);
        Box(w, "BarH", new Vector3(0, 0, 0.02f), new Vector3(1.6f, 0.04f, 0.03f), mWhite, false);
        Box(room, "CurtainL", new Vector3(2.95f, 1.75f, 0.1f), new Vector3(0.55f, 2.2f, 0.07f), mCurtain, false);
        Box(room, "CurtainR", new Vector3(5.05f, 1.75f, 0.1f), new Vector3(0.55f, 2.2f, 0.07f), mCurtain, false);
        Box(room, "CurtainRod", new Vector3(4.0f, 2.88f, 0.1f), new Vector3(2.4f, 0.03f, 0.03f), mMetal, false);
        Box(room, "Radiator", new Vector3(4.0f, 0.4f, 0.06f), new Vector3(1.2f, 0.5f, 0.1f), mWhite, false);
    }

    // свет (потолочная лампа, заполняющие лампы, лунный свет из окна) + выключатель на западной стене
    static LightSwitch BuildLightingAndSwitch(Transform room) {
        var lampRoot = Empty(room, "CeilingLamp", new Vector3(3.5f, 0f, 3f));
        var shade = Cyl(lampRoot.transform, "Shade", new Vector3(0, 2.94f, 0), 0.5f, 0.1f, mLampShade, false);
        var bulb = Sph(lampRoot.transform, "Bulb", new Vector3(0, 2.86f, 0), 0.2f, mLampShade, false);

        var main = AddPoint(lampRoot.transform, "MainLight", new Vector3(0, 2.5f, 0), new Color(1f, 0.88f, 0.7f), 2.8f, 11f, true);
        var f1 = AddPoint(lampRoot.transform, "Fill1", new Vector3(-2.1f, 2.2f, -1.4f), new Color(1f, 0.9f, 0.75f), 1.0f, 7f, false);
        var f2 = AddPoint(lampRoot.transform, "Fill2", new Vector3(2.1f, 2.2f, 1.6f), new Color(1f, 0.9f, 0.75f), 1.0f, 7f, false);
        var f3 = AddPoint(lampRoot.transform, "Fill3", new Vector3(-2.2f, 2.2f, 2.0f), new Color(1f, 0.9f, 0.75f), 0.9f, 7f, false);
        var f4 = AddPoint(lampRoot.transform, "Fill4", new Vector3(2.2f, 2.2f, -1.8f), new Color(1f, 0.9f, 0.75f), 0.9f, 7f, false);

        // постоянный слабый лунный свет из окна - при выключенной лампе комната не чёрная
        // дневной свет из окна: прожектор-"солнце" снаружи светит через проём (тени от стены и жалюзи дают световое пятно на полу) + мягкий свет неба
        var sunGo = Empty(room, "SunLight", new Vector3(4.0f, 4.6f, -3.6f));
        sunGo.transform.rotation = Quaternion.LookRotation(new Vector3(4.0f, 0f, 2.4f) - sunGo.transform.localPosition);
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Spot;
        sun.color = new Color(1f, 0.95f, 0.8f);
        sun.intensity = 380f; sun.range = 16f; sun.spotAngle = 30f; sun.innerSpotAngle = 24f;
        sun.shadows = LightShadows.Soft;
        AddPoint(room, "SkyLight", new Vector3(4.0f, 1.8f, 0.6f), new Color(0.78f, 0.88f, 1f), 1.6f, 5.5f, false);

        // выключатель: пластина с рычажком (как на картинке из тетради)
        var plate = Empty(room, "LightSwitch", new Vector3(0.007f, 1.3f, 2.7f));
        var pb = Box(plate.transform, "Plate", Vector3.zero, new Vector3(0.014f, 0.22f, 0.16f), mPlate, true);
        Box(plate.transform, "Inner", new Vector3(0.008f, 0f, 0f), new Vector3(0.004f, 0.17f, 0.12f), mPlateIn, false);
        Box(plate.transform, "Slot", new Vector3(0.011f, 0f, 0f), new Vector3(0.003f, 0.09f, 0.04f), mBlack, false);
        foreach (float y in new[] { 0.085f, -0.085f }) Cyl(plate.transform, "Screw", new Vector3(0.009f, y, 0f), 0.02f, 0.004f, mMetal, false, new Vector3(0, 0, 90));
        var pivot = Empty(plate.transform, "LeverPivot", new Vector3(0.016f, 0f, 0f));
        Box(pivot.transform, "Lever", new Vector3(0.012f, 0.03f, 0f), new Vector3(0.022f, 0.07f, 0.03f), mLeverMat, false);
        var sw = pb.AddComponent<LightSwitch>();
        sw.label = "свет";
        sw.lights = new[] { main, f1, f2, f3, f4 };
        sw.glowRenderers = new[] { shade.GetComponent<Renderer>(), bulb.GetComponent<Renderer>() };
        sw.lever = pivot.transform;
        sw.isOn = true;
        return sw;
    }

    static Light AddPoint(Transform parent, string name, Vector3 pos, Color c, float intensity, float range, bool shadows) {
        var g = Empty(parent, name, pos);
        var l = g.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = c; l.intensity = intensity; l.range = range;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        return l;
    }

    // ------------------------------------------------------------------ двери: домик в городе и дверь из комнаты

    static float GroundY(Vector3 p) {
        var hits = Physics.RaycastAll(new Vector3(p.x, 30f, p.z), Vector3.down, 80f);
        float best = 0f; float bd = float.MaxValue;
        foreach (var h in hits) {
            if (h.collider.GetComponentInParent<FirstPersonController>() != null) continue;
            if (h.distance < bd) { bd = h.distance; best = h.point.y; }
        }
        return bd < float.MaxValue ? best : 0f;
    }

    static Mesh SaveMesh(string name, Mesh m) {
        string path = MeshDir + "/" + name + ".asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { old.Clear(); EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); EditorUtility.SetDirty(old); return old; }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // Невидимая зона в конце тёмного коридорчика за дверью: вошёл - перенесло
    static void AddTeleport(Transform parent, string name, Vector3 localPos, Vector3 size, Transform exit) {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        var bc = g.AddComponent<BoxCollider>();
        bc.isTrigger = true; bc.size = size;
        var p = g.AddComponent<Portal>();
        p.exitPoint = exit;
        p.flashColor = Color.black;
    }

    // Входная дверь: открывается кнопками E/F. hinge - петля; створка уходит в коридорчик за дверью
    static DoorOpenable MakeDoorLeaf(Transform parent, Vector3 hingePos, float width, float height, float thickness, Vector3 handleLocal, float openAngle, Transform center, bool alongX, Material leafMat, Material panelMat) {
        var hinge = Empty(parent, "DoorHinge", hingePos);
        // створка занимает [0..width] вдоль своей оси; alongX - вдоль x, иначе вдоль z
        Vector3 size = alongX ? new Vector3(width, height, thickness) : new Vector3(thickness, height, width);
        Vector3 pos = alongX ? new Vector3(width * 0.5f, height * 0.5f, 0f) : new Vector3(0f, height * 0.5f, width * 0.5f);
        Box(hinge.transform, "Leaf", pos, size, leafMat);
        // филёнки (чисто декор)
        Vector3 off = alongX ? new Vector3(0, 0, thickness * 0.5f + 0.003f) : new Vector3(thickness * 0.5f + 0.003f, 0, 0);
        for (int i = 0; i < 2; i++) {
            float y = height * (i == 0 ? 0.27f : 0.74f), h = height * (i == 0 ? 0.32f : 0.34f);
            Vector3 pp = alongX ? new Vector3(width * 0.5f, y, 0f) + off : new Vector3(0f, y, width * 0.5f) + off;
            Vector3 ss = alongX ? new Vector3(width * 0.7f, h, 0.01f) : new Vector3(0.01f, h, width * 0.7f);
            Box(hinge.transform, "Panel", pp, ss, panelMat, false);
        }
        Sph(hinge.transform, "Handle", handleLocal, 0.07f, mMetal, false);
        var rb = hinge.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        var door = hinge.AddComponent<DoorOpenable>();
        door.label = "дверь";
        door.openAngle = openAngle;
        door.openTime = 0.7f;
        return door;
    }

    // Домик на газоне: в стене дверь, за ней тёплый коридорчик. Дверь открывается кнопкой E (смотреть на неё) или F (рядом).
    static Transform BuildCityHouse(Transform root, Vector3 pos, float yaw, Transform roomSpawn) {
        var house = new GameObject("House");
        house.transform.SetParent(root, false);
        house.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        var t = house.transform;
        // локальные оси: +z - наружу (на дорогу), -z - вглубь дома, плоскость двери z=0
        const float W = 7f, D = 6f, H = 3.4f, dw = 0.55f, dh = 2.2f, tun = 1.6f;
        float bodyH = H + 0.3f, cy = (H - 0.3f) * 0.5f;
        float sideW = W * 0.5f - dw;
        Box(t, "WallL", new Vector3(-(dw + sideW * 0.5f), cy, -D * 0.5f), new Vector3(sideW, bodyH, D), mHouseWall);
        Box(t, "WallR", new Vector3((dw + sideW * 0.5f), cy, -D * 0.5f), new Vector3(sideW, bodyH, D), mHouseWall);
        Box(t, "Lintel", new Vector3(0, (dh + H) * 0.5f, -D * 0.5f), new Vector3(2 * dw, H - dh, D), mHouseWall);
        Box(t, "BackBlock", new Vector3(0, (dh - 0.3f) * 0.5f, -(tun + D) * 0.5f), new Vector3(2 * dw, dh + 0.3f, D - tun), mHouseWall);
        // отделка стен: цоколь по фасаду
        Box(t, "Plinth", new Vector3(0, 0.2f, 0.01f), new Vector3(W + 0.04f, 0.4f, 0.02f), mStone, false);
        // коридорчик: пол, тёмная обшивка, светящаяся торцевая стена ("в доме горит свет")
        Box(t, "TunnelFloor", new Vector3(0, 0f, -tun * 0.5f), new Vector3(2 * dw, 0.04f, tun), mDark);
        Box(t, "LiningL", new Vector3(-dw + 0.01f, dh * 0.5f, -tun * 0.5f), new Vector3(0.02f, dh, tun), mDark, false);
        Box(t, "LiningR", new Vector3(dw - 0.01f, dh * 0.5f, -tun * 0.5f), new Vector3(0.02f, dh, tun), mDark, false);
        Box(t, "LiningTop", new Vector3(0, dh - 0.01f, -tun * 0.5f), new Vector3(2 * dw, 0.02f, tun), mDark, false);
        Box(t, "InsideGlow", new Vector3(0, dh * 0.5f, -tun + 0.011f), new Vector3(2 * dw, dh, 0.02f), mHouseLight, false);
        var lg = Empty(t, "InsideLight", new Vector3(0, 1.7f, -0.9f));
        var l = lg.AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(1f, 0.8f, 0.5f); l.intensity = 2.2f; l.range = 3.5f; l.shadows = LightShadows.None;

        // наличник, крыльцо, козырёк
        Box(t, "FrameL", new Vector3(-dw - 0.05f, dh * 0.5f + 0.06f, 0.04f), new Vector3(0.1f, dh + 0.12f, 0.08f), mHouseWhite, false);
        Box(t, "FrameR", new Vector3(dw + 0.05f, dh * 0.5f + 0.06f, 0.04f), new Vector3(0.1f, dh + 0.12f, 0.08f), mHouseWhite, false);
        Box(t, "FrameTop", new Vector3(0, dh + 0.06f, 0.04f), new Vector3(2 * dw + 0.2f, 0.12f, 0.08f), mHouseWhite, false);
        Box(t, "Step", new Vector3(0, 0.045f, 0.55f), new Vector3(1.9f, 0.15f, 1.1f), mStone);
        Box(t, "Awning", new Vector3(0, dh + 0.45f, 0.55f), new Vector3(2.0f, 0.08f, 1.1f), mHouseRoof, false, new Vector3(8f, 0f, 0f));
        Box(t, "PostL", new Vector3(-0.92f, (dh + 0.4f) * 0.5f, 1.02f), new Vector3(0.08f, dh + 0.4f, 0.08f), mHouseWhite, false);
        Box(t, "PostR", new Vector3(0.92f, (dh + 0.4f) * 0.5f, 1.02f), new Vector3(0.08f, dh + 0.4f, 0.08f), mHouseWhite, false);
        // окна по бокам от двери
        foreach (float wx in new[] { -2.15f, 2.15f }) {
            Box(t, "WindowFrame", new Vector3(wx, 1.65f, 0.03f), new Vector3(1.1f, 1.25f, 0.06f), mHouseWhite, false);
            Box(t, "WindowPane", new Vector3(wx, 1.65f, 0.062f), new Vector3(0.94f, 1.09f, 0.02f), mWindowDay, false);
            Box(t, "WindowBarV", new Vector3(wx, 1.65f, 0.075f), new Vector3(0.04f, 1.09f, 0.02f), mHouseWhite, false);
            Box(t, "WindowBarH", new Vector3(wx, 1.65f, 0.075f), new Vector3(0.94f, 0.04f, 0.02f), mHouseWhite, false);
            Box(t, "Sill", new Vector3(wx, 0.99f, 0.09f), new Vector3(1.25f, 0.06f, 0.16f), mHouseWhite, false);
        }
        // крыша-призма и труба
        var roof = new GameObject("Roof");
        roof.transform.SetParent(t, false);
        roof.transform.localPosition = new Vector3(0, H, 0);
        roof.AddComponent<MeshFilter>().sharedMesh = SaveMesh("HouseRoof", RoofMesh(W * 0.5f + 0.45f, 1.9f, 0.5f, -D - 0.5f));
        roof.AddComponent<MeshRenderer>().sharedMaterial = mHouseRoof;
        Box(t, "Chimney", new Vector3(1.8f, H + 1.6f, -4.2f), new Vector3(0.55f, 1.6f, 0.55f), mBrick, false);

        // створка: петля слева, открывается вглубь коридорчика вдоль стены
        var center = Empty(t, "DoorCenter", new Vector3(0, 1f, 0.2f)).transform;
        MakeDoorLeaf(t, new Vector3(-dw, 0.02f, -0.035f), 2 * dw - 0.01f, dh - 0.03f, 0.05f, new Vector3(2 * dw - 0.15f, 1.0f, 0.05f), 90f, center, true, mDoorWood, mDoorWoodDark);

        AddTeleport(t, "ToRoomTrigger", new Vector3(0, 1.0f, -tun + 0.45f), new Vector3(0.9f, 2.0f, 0.4f), roomSpawn);

        var spawn = new GameObject("CitySpawn").transform;
        spawn.SetParent(root, false);
        spawn.rotation = Quaternion.Euler(0f, yaw, 0f);
        spawn.position = pos + t.forward * 2.6f;
        return spawn;
    }

    // Дверь в западной стене комнаты (вместо стены целиком), снаружи - коридорчик с "дневным светом" в конце
    static void BuildRoomDoor(Transform room, Transform citySpawn) {
        const float z0 = 0.75f, z1 = 1.85f, dh = 2.2f, cz = (z0 + z1) * 0.5f, tun = 1.6f;
        Box(room, "WallWestS", new Vector3(-0.1f, 1.5f, z0 * 0.5f), new Vector3(0.2f, 3f, z0), mWallShort);
        Box(room, "WallWestN", new Vector3(-0.1f, 1.5f, (z1 + 6f) * 0.5f), new Vector3(0.2f, 3f, 6f - z1), mWallShort);
        Box(room, "WallWestTop", new Vector3(-0.1f, (dh + 3f) * 0.5f, cz), new Vector3(0.2f, 3f - dh, z1 - z0), mWallShort);
        // коридорчик за стеной (в комнату не заходит)
        Box(room, "DoorTunnelFloor", new Vector3(-0.2f - tun * 0.5f, -0.1f, cz), new Vector3(tun, 0.2f, z1 - z0 + 0.2f), mDark);
        Box(room, "DoorTunnelS", new Vector3(-0.2f - tun * 0.5f, 1.5f, z0 - 0.05f), new Vector3(tun, 3f, 0.1f), mDark);
        Box(room, "DoorTunnelN", new Vector3(-0.2f - tun * 0.5f, 1.5f, z1 + 0.05f), new Vector3(tun, 3f, 0.1f), mDark);
        Box(room, "DoorTunnelTop", new Vector3(-0.2f - tun * 0.5f, dh + 0.5f, cz), new Vector3(tun, 1f, z1 - z0 + 0.2f), mDark);
        Box(room, "DoorTunnelEnd", new Vector3(-0.2f - tun - 0.05f, 1.5f, cz), new Vector3(0.1f, 3.2f, z1 - z0 + 0.2f), mDark);
        Box(room, "OutsideGlow", new Vector3(-0.2f - tun + 0.006f, dh * 0.5f, cz), new Vector3(0.012f, dh, z1 - z0), mDaylight, false);
        var lg = Empty(room, "OutsideLight", new Vector3(-0.2f - tun + 0.4f, 1.6f, cz));
        var l = lg.AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(0.75f, 0.88f, 1f); l.intensity = 1.5f; l.range = 1.7f; l.shadows = LightShadows.None;

        // наличник со стороны комнаты
        Box(room, "DoorFrameS", new Vector3(0.012f, dh * 0.5f + 0.05f, z0 - 0.05f), new Vector3(0.024f, dh + 0.1f, 0.1f), mWhite, false);
        Box(room, "DoorFrameN", new Vector3(0.012f, dh * 0.5f + 0.05f, z1 + 0.05f), new Vector3(0.024f, dh + 0.1f, 0.1f), mWhite, false);
        Box(room, "DoorFrameTop", new Vector3(0.012f, dh + 0.05f, cz), new Vector3(0.024f, 0.1f, z1 - z0 + 0.2f), mWhite, false);
        // створка: петля у южного косяка, открывается наружу вдоль стенки коридорчика
        var center = Empty(room, "DoorCenter", new Vector3(0.2f, 1f, cz)).transform;
        MakeDoorLeaf(room, new Vector3(-0.04f, 0.02f, z0), z1 - z0 - 0.01f, dh - 0.03f, 0.05f, new Vector3(0.05f, 1.0f, z1 - z0 - 0.15f), -90f, center, false, mRoomDoor, mRoomDoorPanel);

        AddTeleport(room, "ToCityTrigger", new Vector3(-0.2f - tun + 0.45f, 1.0f, cz), new Vector3(0.4f, 2.0f, 0.9f), citySpawn);
    }

    // ------------------------------------------------------------------ шкафные двери, вентиляторы, жалюзи

    // Дверца шкафа на петле. along - направление, куда от петли идёт створка (по x или z), outward - наружная нормаль (там ручка)
    static DoorOpenable CabinetDoor(Transform parent, string name, Vector3 hingePos, Vector3 along, float width, float height, float thick, float openAngle, string label, Vector3 outward) {
        var hinge = Empty(parent, name, hingePos);
        bool alongX = Mathf.Abs(along.x) > 0.5f;
        Vector3 size = alongX ? new Vector3(width, height, thick) : new Vector3(thick, height, width);
        Box(hinge.transform, "Leaf", along * (width * 0.5f) + Vector3.up * (height * 0.5f), size, mWood);
        Sph(hinge.transform, "Knob", along * (width - 0.06f) + Vector3.up * (height * 0.5f) + outward * (thick * 0.5f + 0.012f), 0.035f, mMetal, false);
        var rb = hinge.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        var d = hinge.AddComponent<DoorOpenable>();
        d.label = label;
        d.openAngle = openAngle;
        d.openTime = 0.5f;
        return d;
    }

    // предметы, лежащие внутри объёма (в координатах комнаты), можно взять только при открытой дверце
    static void Gate(Transform items, Bounds roomLocal, DoorOpenable door) {
        foreach (var p in items.GetComponentsInChildren<Pickable>())
            if (roomLocal.Contains(p.transform.localPosition)) p.gate = door;
    }

    // настольный вентилятор: дует вдоль своей оси z (корень повёрнут на 135°, поток идёт по диагонали через весь стол)
    static void BuildDeskFan(Transform parent, Vector3 pos) {
        var fan = Empty(parent, "DeskFan", pos, 135f);
        var t = fan.transform;
        Cyl(t, "Base", new Vector3(0, 0.012f, 0), 0.17f, 0.024f, mFanBody, true);
        Cyl(t, "Stem", new Vector3(0, 0.1f, -0.02f), 0.035f, 0.18f, mFanBody, true);
        Cyl(t, "Motor", new Vector3(0, 0.2f, -0.05f), 0.1f, 0.1f, mFanBody, true, new Vector3(90, 0, 0));
        // защитная решётка: кольцо из отрезков + крест
        for (int i = 0; i < 12; i++) {
            float a = i * 30f * Mathf.Deg2Rad;
            var seg = Box(t, "Cage", new Vector3(Mathf.Cos(a) * 0.15f, 0.2f + Mathf.Sin(a) * 0.15f, 0.06f), new Vector3(0.09f, 0.012f, 0.012f), mFanCage, false);
            seg.transform.localRotation = Quaternion.Euler(0, 0, i * 30f + 90f);
        }
        Box(t, "CageH", new Vector3(0, 0.2f, 0.065f), new Vector3(0.3f, 0.008f, 0.008f), mFanCage, false);
        Box(t, "CageV", new Vector3(0, 0.2f, 0.065f), new Vector3(0.008f, 0.3f, 0.008f), mFanCage, false);
        // лопасти
        var bl = Empty(t, "Blades", new Vector3(0, 0.2f, 0.02f));
        Cyl(bl.transform, "Hub", Vector3.zero, 0.04f, 0.03f, mFanBlade, false, new Vector3(90, 0, 0));
        for (int i = 0; i < 3; i++) {
            var arm = Empty(bl.transform, "BladeArm", Vector3.zero);
            arm.transform.localRotation = Quaternion.Euler(0, 0, i * 120f);
            var b = Box(arm.transform, "Blade", new Vector3(0, 0.07f, 0), new Vector3(0.05f, 0.11f, 0.006f), mFanBlade, false);
            b.transform.localRotation = Quaternion.Euler(0, 28f, 0);
        }
        var wo = Empty(t, "WindOrigin", new Vector3(0, 0.2f, 0.08f));
        // коллайдер головы, чтобы в вентилятор можно было целиться
        var head = new GameObject("HeadCollider");
        head.transform.SetParent(t, false);
        head.transform.localPosition = new Vector3(0, 0.2f, 0.0f);
        head.AddComponent<BoxCollider>().size = new Vector3(0.32f, 0.32f, 0.16f);
        var rb = fan.AddComponent<Rigidbody>();
        rb.mass = 1.2f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.linearDamping = 0.5f; rb.angularDamping = 2f;
        var f = fan.AddComponent<Fan>();
        f.label = "вентилятор";
        f.blades = bl.transform;
        f.spinAxis = Vector3.forward;
        f.windOrigin = wo.transform;
        f.windForce = 8f; f.windRange = 1.6f; f.windHalfAngle = 80f; // широкий конус; вентилятор повёрнут на 135° и стоит у левого заднего угла стола; тяжёлое (монитор) не дует
    }

    // потолочный вентилятор (как на картинке в тетради): три деревянные лопасти, включается кнопкой E
    static void BuildCeilingFan(Transform room) {
        var fan = Empty(room, "CeilingFan", new Vector3(5.2f, 0f, 4.0f));
        var t = fan.transform;
        Cyl(t, "Rod", new Vector3(0, 2.875f, 0), 0.03f, 0.25f, mBlack, false);
        Cyl(t, "Motor", new Vector3(0, 2.7f, 0), 0.22f, 0.1f, mBlack, true);
        Cyl(t, "Cap", new Vector3(0, 2.63f, 0), 0.2f, 0.05f, mFabric, false);
        var bl = Empty(t, "Blades", new Vector3(0, 2.68f, 0));
        for (int i = 0; i < 3; i++) {
            var arm = Empty(bl.transform, "BladeArm", Vector3.zero);
            arm.transform.localRotation = Quaternion.Euler(0, i * 120f, 0);
            var b = Box(arm.transform, "Blade", new Vector3(0.55f, 0, 0), new Vector3(0.9f, 0.012f, 0.13f), mCeilBlade, false);
            b.transform.localRotation = Quaternion.Euler(8f, 0, 0);
        }
        var f = fan.AddComponent<Fan>();
        f.label = "потолочный вентилятор";
        f.blades = bl.transform;
        f.spinAxis = Vector3.up;
        f.maxSpeed = 420f;
        f.blowsItems = false;
    }

    // жалюзи на окне: 18 пластин, подъём + поворот; кнопка B
    static void BuildBlinds(Transform room) {
        const float top = 2.2f;
        var root = Empty(room, "Blinds", new Vector3(4.0f, 0f, 0.075f));
        var t = root.transform;
        Box(t, "HeadRail", new Vector3(0, 2.26f, 0), new Vector3(1.74f, 0.05f, 0.07f), mBase, false);
        var slats = new Transform[18];
        for (int i = 0; i < slats.Length; i++) {
            var s = Empty(t, "Slat" + i, new Vector3(0, top - i * 0.07f * 0.12f, 0)); // сразу в "открытом" (поднятом) положении, как после Awake
            Box(s.transform, "Mesh", Vector3.zero, new Vector3(1.66f, 0.008f, 0.08f), mBlindSlat, false);
            slats[i] = s.transform;
        }
        var rail = Box(t, "BottomRail", new Vector3(0, top - 17 * 0.07f * 0.12f - 0.04f, 0), new Vector3(1.7f, 0.02f, 0.04f), mBase, false);
        Cyl(t, "Cord", new Vector3(0.86f, 1.77f, 0.02f), 0.006f, 0.94f, mWhite, false);
        Sph(t, "Tassel", new Vector3(0.86f, 1.27f, 0.02f), 0.035f, mWhite, false);
        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0, 1.6f, 0); col.size = new Vector3(1.8f, 1.4f, 0.12f);
        var b = root.AddComponent<Blinds>();
        b.slats = slats; b.bottomRail = rail.transform; b.top = top; b.spacing = 0.07f;
        var ls = new List<Light>();
        foreach (var nm in new[] { "SunLight", "SkyLight" }) { var tr = room.Find(nm); if (tr != null) ls.Add(tr.GetComponent<Light>()); }
        b.lights = ls.ToArray();
    }

    // призма крыши: сечение - треугольник (±halfW, 0) - (0, h), вытянутая по z от z0 до z1; грани с плоскими нормалями
    static Mesh RoofMesh(float halfW, float h, float z0, float z1) {
        var verts = new List<Vector3>(); var tris = new List<int>();
        Vector3 c = new Vector3(0, h / 3f, (z0 + z1) * 0.5f);
        void Face(params Vector3[] p) {
            int b = verts.Count;
            verts.AddRange(p);
            for (int i = 1; i < p.Length - 1; i++) {
                Vector3 n = Vector3.Cross(p[i] - p[0], p[i + 1] - p[0]);
                Vector3 mid = (p[0] + p[i] + p[i + 1]) / 3f;
                if (Vector3.Dot(n, mid - c) >= 0f) { tris.Add(b); tris.Add(b + i); tris.Add(b + i + 1); }
                else { tris.Add(b); tris.Add(b + i + 1); tris.Add(b + i); }
            }
        }
        Vector3 a0 = new Vector3(-halfW, 0, z0), a1 = new Vector3(halfW, 0, z0), a2 = new Vector3(0, h, z0);
        Vector3 b0 = new Vector3(-halfW, 0, z1), b1 = new Vector3(halfW, 0, z1), b2 = new Vector3(0, h, z1);
        Face(a0, a1, a2); Face(b0, b1, b2);            // фронтоны
        Face(a0, a2, b2, b0); Face(a1, a2, b2, b1);    // скаты
        Face(a0, a1, b1, b0);                          // низ
        var m = new Mesh { name = "HouseRoof" };
        m.SetVertices(verts); m.SetTriangles(tris, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }
}
