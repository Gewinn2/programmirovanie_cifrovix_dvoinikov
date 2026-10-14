using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CityColliderTools {

    private const string PackPrefabsFolder = "Assets/Loading Games/Toon City Pack/Prefabs";
    private const float MinColliderHeight = 0.2f;
    private const float MinPartHeight = 0.3f;
    private const float MinThickness = 0.05f;
    private const float PoleRadius = 0.2f;

    private static readonly string[] SkipPathParts = { "/Roads-Streets-Highways/" };
    private static readonly string[] PoleNames = { "street-light", "traffic-lights", "sign", "electrical-pole" };
    private static readonly string[] TreeNames = { "tree-type" };
    // Big areas: one box over the whole bounds would wall off the open space, so each part gets its own box.
    private static readonly string[] PerPartNames = {
        "airport", "baseball-field", "basketball-court", "cemetary", "park", "plaza",
        "stadium", "tennis-court", "public-stairs", "train-station", "power-plant"
    };

    private enum Shape { None, Box, PerPart, Pole, Tree }

    [MenuItem("Tools/City/Add Colliders and Player")]
    public static void Run() {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.name != "City" && !EditorUtility.DisplayDialog("City collisions",
                "The active scene is '" + scene.name + "', not 'City'. Continue anyway?", "Continue", "Cancel")) {
            return;
        }

        int prefabsChanged = ProcessPackPrefabs();
        int sceneChanged = ProcessSceneObjects(scene);
        bool playerAdded = EnsurePlayer(scene);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[CityColliderTools] prefabs updated: " + prefabsChanged + ", scene objects updated: " + sceneChanged
                  + ", player added: " + playerAdded + ". Save the scene (Ctrl+S).");
    }

    private static int ProcessPackPrefabs() {
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { PackPrefabsFolder });
        int changed = 0;
        try {
            for (int i = 0; i < guids.Length; i++) {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                EditorUtility.DisplayProgressBar("Adding colliders", path, (float)i / guids.Length);

                Shape shape = Classify(path);
                if (shape == Shape.None) {
                    continue;
                }

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try {
                    if (root.GetComponentInChildren<Collider>(true) != null) {
                        continue;
                    }
                    if (AddColliders(root, shape, false) > 0) {
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        changed++;
                    }
                } finally {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
        } finally {
            EditorUtility.ClearProgressBar();
        }
        return changed;
    }

    private static int ProcessSceneObjects(Scene scene) {
        int changed = 0;
        foreach (GameObject sceneRoot in scene.GetRootGameObjects()) {
            foreach (Transform t in sceneRoot.GetComponentsInChildren<Transform>(true)) {
                GameObject go = t.gameObject;

                if (PrefabUtility.IsOutermostPrefabInstanceRoot(go) && PrefabUtility.GetPrefabAssetType(go) == PrefabAssetType.Model) {
                    // Instances of raw FBX models: the pack prefabs above do not cover them.
                    string path = AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(go));
                    Shape shape = Classify(path);
                    if (shape != Shape.None && go.GetComponentInChildren<Collider>(true) == null && AddColliders(go, shape, true) > 0) {
                        changed++;
                    }
                } else if (!PrefabUtility.IsPartOfAnyPrefab(go) && !go.name.StartsWith("Plane")
                           && go.GetComponent<MeshRenderer>() != null && go.GetComponent<Collider>() == null) {
                    MeshFilter filter = go.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null && filter.sharedMesh.bounds.size.y * Mathf.Abs(go.transform.lossyScale.y) >= MinColliderHeight) {
                        BoxCollider box = Undo.AddComponent<BoxCollider>(go);
                        box.center = filter.sharedMesh.bounds.center;
                        box.size = Vector3.Max(filter.sharedMesh.bounds.size, Vector3.one * MinThickness);
                        changed++;
                    }
                }
            }
        }
        return changed;
    }

    private static Shape Classify(string assetPath) {
        string p = assetPath.Replace('\\', '/');
        foreach (string part in SkipPathParts) {
            if (p.Contains(part)) {
                return Shape.None;
            }
        }
        string name = Path.GetFileNameWithoutExtension(p);
        if (Matches(name, TreeNames)) return Shape.Tree;
        if (Matches(name, PoleNames)) return Shape.Pole;
        if (Matches(name, PerPartNames)) return Shape.PerPart;
        return Shape.Box;
    }

    private static bool Matches(string name, string[] parts) {
        foreach (string part in parts) {
            if (name.Contains(part)) {
                return true;
            }
        }
        return false;
    }

    private static int AddColliders(GameObject root, Shape shape, bool undo) {
        if (shape == Shape.PerPart) {
            return AddPartColliders(root, undo);
        }

        Bounds b;
        if (!TryGetLocalBounds(root.transform, out b) || b.size.y < MinColliderHeight) {
            return 0;
        }

        if (shape == Shape.Box) {
            BoxCollider box = AddComponent<BoxCollider>(root, undo);
            box.center = b.center;
            box.size = Vector3.Max(b.size, Vector3.one * MinThickness);
            return 1;
        }

        // Pole / Tree: a thin capsule at the pivot (origin is assumed to be at the base of the object).
        float maxHorizontal = Mathf.Max(b.size.x, b.size.z);
        float radius = shape == Shape.Tree ? Mathf.Clamp(0.12f * maxHorizontal, 0.2f, 0.6f) : PoleRadius;
        radius = Mathf.Min(radius, maxHorizontal * 0.5f, b.size.y * 0.5f);

        bool pivotInside = b.min.x <= 0f && b.max.x >= 0f && b.min.z <= 0f && b.max.z >= 0f;
        float cx = pivotInside ? 0f : b.center.x;
        float cz = pivotInside ? 0f : b.center.z;

        CapsuleCollider capsule = AddComponent<CapsuleCollider>(root, undo);
        capsule.direction = 1;
        capsule.radius = radius;
        capsule.height = b.size.y;
        capsule.center = new Vector3(cx, b.center.y, cz);
        return 1;
    }

    private static int AddPartColliders(GameObject root, bool undo) {
        int added = 0;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true)) {
            Mesh mesh = GetMesh(r);
            if (mesh == null || r.GetComponent<Collider>() != null || r.bounds.size.y < MinPartHeight) {
                continue;
            }
            BoxCollider box = AddComponent<BoxCollider>(r.gameObject, undo);
            box.center = mesh.bounds.center;
            box.size = Vector3.Max(mesh.bounds.size, Vector3.one * MinThickness);
            added++;
        }
        return added;
    }

    private static bool TryGetLocalBounds(Transform root, out Bounds bounds) {
        bool hasBounds = false;
        bounds = new Bounds();
        Matrix4x4 toRoot = root.worldToLocalMatrix;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true)) {
            Mesh mesh = GetMesh(r);
            if (mesh == null) {
                continue;
            }
            Matrix4x4 m = toRoot * r.transform.localToWorldMatrix;
            Vector3 c = mesh.bounds.center;
            Vector3 e = mesh.bounds.extents;
            for (int i = 0; i < 8; i++) {
                Vector3 corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!hasBounds) {
                    bounds = new Bounds(p, Vector3.zero);
                    hasBounds = true;
                } else {
                    bounds.Encapsulate(p);
                }
            }
        }
        return hasBounds;
    }

    private static Mesh GetMesh(Renderer r) {
        SkinnedMeshRenderer skinned = r as SkinnedMeshRenderer;
        if (skinned != null) {
            return skinned.sharedMesh;
        }
        MeshFilter filter = r.GetComponent<MeshFilter>();
        return filter != null ? filter.sharedMesh : null;
    }

    private static T AddComponent<T>(GameObject go, bool undo) where T : Component {
        return undo ? Undo.AddComponent<T>(go) : go.AddComponent<T>();
    }

    private static bool EnsurePlayer(Scene scene) {
        if (Object.FindAnyObjectByType<FirstPersonController>() != null) {
            return false;
        }

        Camera cam = Camera.main;
        Vector3 spawn = FindSpawn(scene, cam);

        GameObject player = new GameObject("Player");
        Undo.RegisterCreatedObjectUndo(player, "Create Player");
        player.transform.position = spawn;

        CharacterController controller = player.AddComponent<CharacterController>();
        controller.height = 1.8f;
        controller.radius = 0.35f;
        controller.center = new Vector3(0f, 0.9f, 0f);
        controller.stepOffset = 0.4f;

        GameObject pivot = new GameObject("CameraPivot");
        pivot.transform.SetParent(player.transform, false);
        pivot.transform.localPosition = new Vector3(0f, 1.6f, 0f);

        FirstPersonController fpc = player.AddComponent<FirstPersonController>();
        fpc.cameraPivot = pivot.transform;

        if (cam != null) {
            Undo.SetTransformParent(cam.transform, pivot.transform, "Parent camera to player");
            cam.transform.localPosition = Vector3.zero;
            cam.transform.localRotation = Quaternion.identity;
        }
        return true;
    }

    private static Vector3 FindSpawn(Scene scene, Camera cam) {
        foreach (GameObject sceneRoot in scene.GetRootGameObjects()) {
            foreach (Transform t in sceneRoot.GetComponentsInChildren<Transform>(true)) {
                if (t.name.StartsWith("two-lane-linear-road-piece")) {
                    return t.position + Vector3.up * 1.5f;
                }
            }
        }
        Vector3 p = cam != null ? cam.transform.position : Vector3.zero;
        return new Vector3(p.x, 1.5f, p.z);
    }
}
