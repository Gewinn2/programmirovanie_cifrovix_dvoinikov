using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Подготовка моделей из Plants vs Zombies (Dr. Zomboss, горохострел):
// материалы URP, анимации ходьбы/ожидания, префабы для пешеходов.
// Меню: Tools / City / PvZ
public static class PvzSetup {
    const string Dir = "Assets/Models/PvZ";
    const float FillLight = 0.75f;
    const string MatDir = Dir + "/Materials";
    const string AnimDir = Dir + "/Animations";
    const string PrefabDir = "Assets/Prefabs/PvZ";
    const string ZombossFbx = Dir + "/DrZomboss/drzomboss_mesh.fbx";
    const string PeaObj = Dir + "/Peashooter/peashooter.obj";
    const string FootballFbx = Dir + "/FootballZombie/footballzombie.fbx";

    // ---------- материалы и импорт ----------
    static Material Mat(string name, string baseTex, string normalTex = null, float smooth = 0.25f) {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(baseTex));
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
        // в сцене нет рассеянного света: сторона персонажа, отвёрнутая от солнца, получается чёрной.
        // Подсветка текстурой имитирует заполняющий свет только для этих моделей, не трогая освещение города
        var baseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(baseTex);
        m.SetTexture("_EmissionMap", baseTexture);
        m.SetColor("_EmissionColor", Color.white * FillLight);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        // URP берёт приём теней из материала (флаг Renderer.receiveShadows им игнорируется) - без этого на персонажей
        // падают их собственные тени и они становятся чёрными
        m.SetFloat("_ReceiveShadows", 0f);
        m.EnableKeyword("_RECEIVE_SHADOWS_OFF");
        if (normalTex != null) {
            var ni = AssetImporter.GetAtPath(normalTex) as TextureImporter;
            if (ni != null && ni.textureType != TextureImporterType.NormalMap) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }
            m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalTex)); m.EnableKeyword("_NORMALMAP");
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    [MenuItem("Tools/City/PvZ/1 Import and Materials")]
    public static void ImportAndMaterials() {
        AssetDatabase.Refresh();
        var skin = Mat("Zomboss_Skin", Dir + "/DrZomboss/DrZomBoss_BodySkin_DrZomboss_Color.png");
        var costume = Mat("Zomboss_Costume", Dir + "/DrZomboss/DrZomBoss_BodyCostume_DrZomboss_Color.png");
        var eyes = Mat("Zomboss_Eyes", Dir + "/DrZomboss/ZombieEyes_Color.png", null, 0.6f);
        var pea = Mat("Peashooter", Dir + "/Peashooter/texture_diffuse.png", Dir + "/Peashooter/texture_normal.png", 0.35f);

        // Humanoid-аватар у этой модели получается "скрюченным" (рестовая поза не T-поза), поэтому rig Generic,
        // а анимация считается по костям напрямую (см. MakeClip)
        var zi = (ModelImporter)AssetImporter.GetAtPath(ZombossFbx);
        zi.animationType = ModelImporterAnimationType.Generic;
        zi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        zi.importAnimation = false;            // единственный клип в файле - 110-секундный ролик
        zi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        zi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Material.001"), skin);
        zi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Material.002"), eyes);
        zi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Material.003"), costume);
        zi.SaveAndReimport();

        var fbody = Mat("Football_Body", Dir + "/FootballZombie/Footballer.png");
        var fhelm = Mat("Football_Helmet", Dir + "/FootballZombie/Footballer_Helmet.png");
        var fi = (ModelImporter)AssetImporter.GetAtPath(FootballFbx);
        fi.animationType = ModelImporterAnimationType.Generic;
        fi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        fi.importAnimation = false;
        fi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        fi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Footballer"), fbody);
        fi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Footballer_Helmet"), fhelm);
        fi.SaveAndReimport();

        var pi = (ModelImporter)AssetImporter.GetAtPath(PeaObj);
        pi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "defaultMat"), pea);
        pi.SaveAndReimport();
        AssetDatabase.SaveAssets();

        // реимпорт моделей выше может сбросить ключевые слова материалов - выставляем их в самом конце
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { MatDir })) {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            mat.EnableKeyword("_EMISSION");
            mat.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            EditorUtility.SetDirty(mat);
        }
        AssetDatabase.SaveAssets();
    }

    // ---------- анимации: углы поворота костей в мировых осях ----------
    // Персонаж смотрит в +Z: X - вправо (ось качания ног/рук), Y - вверх, Z - вперёд.
    // Rx(+) наклоняет вертикаль вперёд (корпус вперёд, а свисающая нога/рука - назад), Rx(-) выносит ногу/руку вперёд.
    static Quaternion Rx(float d) { return Quaternion.AngleAxis(d, Vector3.right); }
    static Quaternion Ry(float d) { return Quaternion.AngleAxis(d, Vector3.up); }
    static Quaternion Rz(float d) { return Quaternion.AngleAxis(d, Vector3.forward); }
    static float S(float p) { return Mathf.Sin(p); }
    static float C(float p) { return Mathf.Cos(p); }

    delegate Quaternion Delta(float phase);

    static Dictionary<string, Delta> WalkDeltas() {
        const float A = 28f;            // размах бедра, град
        var d = new Dictionary<string, Delta>();
        foreach (var side in new[] { "Left", "Right" }) {
            float off = side == "Left" ? 0f : Mathf.PI;
            float sgn = side == "Left" ? 1f : -1f;
            d[side + "UpLeg"] = p => Rx(-A * S(p + off));
            d[side + "Leg"] = p => Rx(42f * Mathf.Max(0f, C(p + off)));
            d[side + "Foot"] = p => Rx(A * S(p + off) - 42f * Mathf.Max(0f, C(p + off)) + 4f);
            d[side + "Arm"] = p => Rx(-48f + 7f * sgn * S(p)) * Rz(sgn * -4f);
            d[side + "ForeArm"] = p => Rx(-6f);
        }
        d["Hips"] = p => Ry(7f * S(p)) * Rz(3f * S(p));
        d["Spine"] = p => Rx(4f) * Ry(-4f * S(p));
        d["Spine1"] = p => Rx(4f) * Ry(-4f * S(p));
        d["Spine2"] = p => Rx(3f) * Rz(-2f * S(p));
        d["Neck"] = p => Rx(-6f);
        d["Head"] = p => Rx(-5f) * Rz(6f * S(p)) * Ry(5f * C(p));
        return d;
    }

    static Dictionary<string, Delta> IdleDeltas() {
        var d = new Dictionary<string, Delta>();
        foreach (var side in new[] { "Left", "Right" }) {
            float sgn = side == "Left" ? 1f : -1f;
            d[side + "Arm"] = p => Rx(-36f + 3f * sgn * S(p)) * Rz(sgn * -4f);
            d[side + "ForeArm"] = p => Rx(-5f);
        }
        d["Spine"] = p => Rx(5f + 1f * S(p));
        d["Spine1"] = p => Rx(4f);
        d["Neck"] = p => Rx(-6f);
        d["Head"] = p => Rx(-4f) * Rz(5f * S(p)) * Ry(10f * S(p * 0.5f + 1f));
        return d;
    }

    static Transform FindBone(Transform root, string name) {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static AnimationClip MakeClip(string modelPath, Dictionary<string, string> boneMap, string name, float period, Dictionary<string, Delta> deltas) {
        if (!AssetDatabase.IsValidFolder(AnimDir)) AssetDatabase.CreateFolder(Dir, "Animations");
        string path = AnimDir + "/" + name + ".anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves();
        clip.frameRate = 30;

        var inst = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
        inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        const int N = 36;
        foreach (var kv in deltas) {
            string boneName = boneMap != null && boneMap.TryGetValue(kv.Key, out var mapped) ? mapped : kv.Key;
            var bone = FindBone(inst.transform, boneName);
            if (bone == null) { Debug.LogWarning("[PvZ] нет кости " + boneName); continue; }
            Quaternion restLocal = bone.localRotation;
            Quaternion parentWorld = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
            string bpath = AnimationUtility.CalculateTransformPath(bone, inst.transform);
            var cx = new AnimationCurve(); var cy = new AnimationCurve(); var cz = new AnimationCurve(); var cw = new AnimationCurve();
            Quaternion prev = restLocal;
            for (int i = 0; i <= N; i++) {
                float phase = 2f * Mathf.PI * (i % N) / N;
                Quaternion local = Quaternion.Inverse(parentWorld) * kv.Value(phase) * parentWorld * restLocal;
                if (Quaternion.Dot(local, prev) < 0f) local = new Quaternion(-local.x, -local.y, -local.z, -local.w);
                prev = local;
                float tm = period * i / N;
                cx.AddKey(tm, local.x); cy.AddKey(tm, local.y); cz.AddKey(tm, local.z); cw.AddKey(tm, local.w);
            }
            foreach (var c in new[] { cx, cy, cz, cw }) for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(bpath, typeof(Transform), "m_LocalRotation.x"), cx);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(bpath, typeof(Transform), "m_LocalRotation.y"), cy);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(bpath, typeof(Transform), "m_LocalRotation.z"), cz);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(bpath, typeof(Transform), "m_LocalRotation.w"), cw);
        }
        Object.DestroyImmediate(inst);
        var s = AnimationUtility.GetAnimationClipSettings(clip);
        s.loopTime = true; s.loopBlendOrientation = false;
        AnimationUtility.SetAnimationClipSettings(clip, s);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    static readonly Dictionary<string, string> FootballBones = new Dictionary<string, string> {
        { "LeftUpLeg", "Bip01 L Thigh" }, { "LeftLeg", "Bip01 L Calf" }, { "LeftFoot", "Bip01 L Foot" },
        { "RightUpLeg", "Bip01 R Thigh" }, { "RightLeg", "Bip01 R Calf" }, { "RightFoot", "Bip01 R Foot" },
        { "LeftArm", "Bip01 L UpperArm" }, { "LeftForeArm", "Bip01 L Forearm" },
        { "RightArm", "Bip01 R UpperArm" }, { "RightForeArm", "Bip01 R Forearm" },
        { "Hips", "Bip01 Pelvis" }, { "Spine", "Bip01 Spine" }, { "Spine1", "Bip01 Spine1" }, { "Spine2", "Bip01 Spine2" },
        { "Neck", "Bip01 Neck" }, { "Head", "Bip01 Head" }
    };

    // Собирает контроллер (Idle/Walk) и префаб персонажа с Generic-скелетом
    static void BuildZombie(string modelPath, Dictionary<string, string> boneMap, string clipPrefix, float walkPeriod, string prefabName) {
        var walk = MakeClip(modelPath, boneMap, clipPrefix + "_Walk", walkPeriod, WalkDeltas());
        var idle = MakeClip(modelPath, boneMap, clipPrefix + "_Idle", 3.0f, IdleDeltas());

        string ctrlPath = AnimDir + "/" + clipPrefix + ".controller";
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
        if (ctrl == null) ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
        var sm = ctrl.layers[0].stateMachine;
        foreach (var st in sm.states) sm.RemoveState(st.state);
        if (ctrl.parameters.Length == 0) ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        var sIdle = sm.AddState("Idle"); sIdle.motion = idle;
        var sWalk = sm.AddState("Walk"); sWalk.motion = walk;
        sm.defaultState = sIdle;
        var t1 = sIdle.AddTransition(sWalk); t1.hasExitTime = false; t1.duration = 0.15f; t1.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
        var t2 = sWalk.AddTransition(sIdle); t2.hasExitTime = false; t2.duration = 0.15f; t2.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs")) AssetDatabase.CreateFolder("Assets", "Prefabs");
        if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/Prefabs", "PvZ");

        var zm = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
        PrefabUtility.UnpackPrefabInstance(zm, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        var root = new GameObject(prefabName);
        zm.transform.SetParent(root.transform, false);
        var anim = zm.GetComponent<Animator>();
        if (anim == null) anim = zm.AddComponent<Animator>();
        anim.avatar = AssetDatabase.LoadAssetAtPath<Avatar>(modelPath);
        anim.runtimeAnimatorController = ctrl;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        // персонажи получают тени от самих себя и становятся чёрными - тени они только отбрасывают
        foreach (var r in root.GetComponentsInChildren<Renderer>()) r.receiveShadows = false;
        string prefabPath = PrefabDir + "/" + prefabName + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.ImportAsset(ctrlPath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);
    }

    [MenuItem("Tools/City/PvZ/2 Build Animations and Prefabs")]
    public static void BuildAnimationsAndPrefabs() {
        BuildZombie(ZombossFbx, null, "Zomboss", 0.9f, "DrZomboss");
        BuildZombie(FootballFbx, FootballBones, "Football", 1.35f, "FootballZombie");

        // Горохострел: модель смещена так, чтобы стоять на земле, + прыжковая анимация
        var pm = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PeaObj));
        var proot = new GameObject("Peashooter");
        var vis = new GameObject("Visual").transform; vis.SetParent(proot.transform, false);
        pm.transform.SetParent(vis, false);
        var rs = pm.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        pm.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
        foreach (var r in proot.GetComponentsInChildren<Renderer>()) r.receiveShadows = false;
        var hop = proot.AddComponent<PlantHopAnimator>(); hop.visual = vis;
        PrefabUtility.SaveAsPrefabAsset(proot, PrefabDir + "/Peashooter.prefab");
        Object.DestroyImmediate(proot);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(PrefabDir + "/Peashooter.prefab", ImportAssetOptions.ForceUpdate);
        Debug.Log("[PvZ] animations and prefabs built");
    }
}
