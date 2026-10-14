using System.Collections.Generic;
using UnityEngine;

// Создаёт пешеходов (простые человечки из примитивов - в паке Toon City нет моделей людей) и расставляет их по тротуарам.
[System.Serializable]
public class PedestrianCharacter {
    public GameObject prefab;
    public float weight = 1f;
    public float scale = 1f;
    public float minSpeed = 1f, maxSpeed = 1.4f;
    public float height = 1.7f;           // для коллайдера
    public float radius = 0.3f;
}

public class PedestrianManager : MonoBehaviour {
    public int count = 60;
    public Material[] clothes;
    public Material[] pants;
    public Material[] skin;
    public Material hair;
    [Header("Готовые модели (если заданы - вместо человечков из примитивов)")]
    public PedestrianCharacter[] characters;

    TrafficManager traffic;
    Transform container;

    void Start() {
        traffic = TrafficManager.Instance != null ? TrafficManager.Instance : FindAnyObjectByType<TrafficManager>();
        if (traffic == null || traffic.Network == null || traffic.Network.walkLinks.Count == 0) {
            Debug.LogWarning("[Pedestrians] нет сети тротуаров (нужен TrafficManager в сцене)");
            return;
        }
        container = new GameObject("Pedestrians (runtime)").transform;
        container.SetParent(transform, false);
        var links = new List<RoadNetwork.WalkLink>();
        float total = 0f;
        foreach (var l in traffic.Network.walkLinks) if (!l.crossing) { links.Add(l); total += l.length; }
        for (int i = 0; i < count; i++) {
            float pick = Random.value * total, acc = 0f;
            RoadNetwork.WalkLink chosen = links[0];
            foreach (var l in links) { acc += l.length; if (acc >= pick) { chosen = l; break; } }
            var go = (characters != null && characters.Length > 0) ? CreateCharacter(i) : CreatePedestrian(i);
            var agent = go.GetComponent<PedestrianAgent>();
            agent.Place(chosen, Random.Range(0f, chosen.length), Random.value < 0.5f ? 1 : -1);
        }
        Debug.Log($"[Pedestrians] spawned {count}");
    }

    static Material Fallback(Color c) {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var m = new Material(sh) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        return m;
    }

    Material Pick(Material[] arr, Color fallback) {
        if (arr != null && arr.Length > 0) return arr[Random.Range(0, arr.Length)];
        return Fallback(fallback);
    }

    static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat) {
        var g = GameObject.CreatePrimitive(type);
        g.name = name;
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        return g;
    }

    GameObject CreateCharacter(int index) {
        float total = 0f;
        foreach (var c in characters) if (c != null && c.prefab != null) total += c.weight;
        float pick = Random.value * total, acc = 0f;
        PedestrianCharacter ch = null;
        foreach (var c in characters) { if (c == null || c.prefab == null) continue; ch = c; acc += c.weight; if (acc >= pick) break; }
        var root = new GameObject(ch.prefab.name + " " + index);
        root.transform.SetParent(container, false);
        var model = Instantiate(ch.prefab, root.transform);
        model.name = ch.prefab.name;
        model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = model.transform.localScale * ch.scale;
        var col = root.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0, ch.height * 0.5f, 0); col.radius = ch.radius; col.height = ch.height;
        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true; rb.useGravity = false;
        var agent = root.AddComponent<PedestrianAgent>();
        agent.minSpeed = ch.minSpeed; agent.maxSpeed = ch.maxSpeed;
        agent.animator = model.GetComponentInChildren<Animator>();
        agent.plant = model.GetComponentInChildren<PlantHopAnimator>();
        if (agent.animator != null) agent.animator.applyRootMotion = false;

        return root;
    }

    public GameObject CreatePedestrian(int index) {
        var root = new GameObject("Pedestrian " + index);
        root.transform.SetParent(container, false);
        float h = Random.Range(0.93f, 1.07f);
        Material top = Pick(clothes, new Color(Random.value, Random.value, Random.value));
        Material bottom = Pick(pants, new Color(0.15f, 0.18f, 0.3f));
        Material skinM = Pick(skin, new Color(0.9f, 0.72f, 0.58f));
        Material hairM = hair != null ? hair : Fallback(new Color(0.18f, 0.12f, 0.08f));

        var body = new GameObject("Body").transform;
        body.SetParent(root.transform, false);
        body.localScale = Vector3.one * h;
        Part(PrimitiveType.Cube, "Torso", body, new Vector3(0, 1.17f, 0), new Vector3(0.40f, 0.56f, 0.22f), top);
        Part(PrimitiveType.Sphere, "Head", body, new Vector3(0, 1.62f, 0), new Vector3(0.23f, 0.25f, 0.24f), skinM);
        Part(PrimitiveType.Sphere, "Hair", body, new Vector3(0, 1.69f, -0.015f), new Vector3(0.245f, 0.18f, 0.25f), hairM);

        Transform Limb(string name, Vector3 pivotPos, Vector3 meshCenter, Vector3 scale, Material m, PrimitiveType type) {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(body, false);
            pivot.localPosition = pivotPos;
            Part(type, name + " mesh", pivot, meshCenter, scale, m);
            return pivot;
        }
        var legL = Limb("LegL", new Vector3(-0.1f, 0.9f, 0), new Vector3(0, -0.42f, 0), new Vector3(0.16f, 0.45f, 0.16f), bottom, PrimitiveType.Capsule);
        var legR = Limb("LegR", new Vector3(0.1f, 0.9f, 0), new Vector3(0, -0.42f, 0), new Vector3(0.16f, 0.45f, 0.16f), bottom, PrimitiveType.Capsule);
        var armL = Limb("ArmL", new Vector3(-0.27f, 1.42f, 0), new Vector3(0, -0.27f, 0), new Vector3(0.11f, 0.29f, 0.11f), top, PrimitiveType.Capsule);
        var armR = Limb("ArmR", new Vector3(0.27f, 1.42f, 0), new Vector3(0, -0.27f, 0), new Vector3(0.11f, 0.29f, 0.11f), top, PrimitiveType.Capsule);

        var col = root.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0, 0.9f * h, 0); col.radius = 0.28f; col.height = 1.75f * h;
        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true; rb.useGravity = false;

        var agent = root.AddComponent<PedestrianAgent>();
        agent.body = body; agent.legL = legL; agent.legR = legR; agent.armL = armL; agent.armR = armR;
        return root;
    }
}
