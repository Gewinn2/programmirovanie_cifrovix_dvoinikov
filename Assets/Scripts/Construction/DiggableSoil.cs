using System.Collections.Generic;
using UnityEngine;

// Грунтовая насыпь, которую можно копать: сетка кубиков-ячеек в несколько слоёв.
// Когда ковш экскаватора заходит в ячейку, она исчезает, а на её месте появляются комки грунта (обычные сыпучие тела) прямо в ковше.
// Ячейки снизу получают коллайдер, как только открываются сверху, так что копать можно до самой площадки - остаётся яма в насыпи.
public class DiggableSoil : MonoBehaviour {
    public static readonly List<DiggableSoil> All = new List<DiggableSoil>();

    public int nx = 14, nz = 12, layers = 3;
    public float cell = 0.6f, layerHeight = 0.4f;
    public int clodsPerCell = 3;
    public Mesh clodMesh;
    public Material[] clodMaterials;
    public PhysicsMaterial clodPhysics;

    GameObject[,,] cells;
    int removed;
    Transform clodRoot;
    static readonly Collider[] buf = new Collider[256];

    public int Removed { get { return removed; } }
    public int Total { get { return nx * nz * layers; } }

    void Awake() {
        // ячейки лежат детьми в порядке (i, j, k)
        cells = new GameObject[nx, nz, layers];
        int n = 0;
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
                for (int k = 0; k < layers; k++) cells[i, j, k] = transform.GetChild(n++).gameObject;
        var cr = new GameObject("DugSoil");
        cr.transform.SetParent(transform.parent, false);
        clodRoot = cr.transform;
    }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    // Точка над котлованом (по горизонтали)?
    public bool ContainsXZ(Vector3 world, float margin = 0f) {
        Vector3 l = transform.InverseTransformPoint(world);
        return Mathf.Abs(l.x) < nx * cell * 0.5f + margin && Mathf.Abs(l.z) < nz * cell * 0.5f + margin;
    }

    // Грубая проверка: может ли точка быть внутри насыпи
    public bool Near(Vector3 world, float margin) {
        Vector3 l = transform.InverseTransformPoint(world);
        return Mathf.Abs(l.x) < nx * cell * 0.5f + margin && Mathf.Abs(l.z) < nz * cell * 0.5f + margin && l.y < layers * layerHeight + margin && l.y > -margin;
    }

    // Выкопать ячейку, в которой лежит точка; комки появятся в spawn. Возвращает true, если ячейка была.
    public bool Dig(Vector3 world, Vector3 spawn) {
        Vector3 l = transform.InverseTransformPoint(world);
        int i = Mathf.FloorToInt((l.x + nx * cell * 0.5f) / cell);
        int j = Mathf.FloorToInt((l.z + nz * cell * 0.5f) / cell);
        int k = Mathf.FloorToInt(l.y / layerHeight);
        if (i < 0 || j < 0 || k < 0 || i >= nx || j >= nz || k >= layers) return false;
        var c = cells[i, j, k];
        if (c == null) return false;
        c.SetActive(false);
        cells[i, j, k] = null;
        removed++;
        // нижняя ячейка теперь верхняя: ей нужен коллайдер
        if (k > 0 && cells[i, j, k - 1] != null) { var bc = cells[i, j, k - 1].GetComponent<Collider>(); if (bc != null) bc.enabled = true; }
        for (int n = 0; n < clodsPerCell; n++) SpawnClod(spawn + Random.insideUnitSphere * 0.12f);
        return true;
    }

    void SpawnClod(Vector3 pos) {
        var g = new GameObject("Soil");
        g.transform.SetParent(clodRoot, false);
        g.transform.position = pos;
        g.transform.rotation = Random.rotationUniform;
        float d = 0.3f + Random.value * 0.05f;
        g.transform.localScale = new Vector3(d, d * (0.85f + Random.value * 0.25f), d);
        g.AddComponent<MeshFilter>().sharedMesh = clodMesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = clodMaterials[Random.Range(0, clodMaterials.Length)];
        var bc = g.AddComponent<BoxCollider>();
        bc.size = Vector3.one * 0.74f; bc.sharedMaterial = clodPhysics;
        var rb = g.AddComponent<Rigidbody>();
        rb.mass = 1f;
        rb.linearDamping = 0.1f; rb.angularDamping = 3f;
        rb.sleepThreshold = 0.25f;
        rb.maxDepenetrationVelocity = 2.5f;
        g.AddComponent<Granule>().kind = GranuleKind.Sand;
    }

    // сколько сыпучих тел уже лежит в ковше (чтобы не копать сверх вместимости)
    public static int CountGranules(Vector3 center, Vector3 half, Quaternion rot) {
        int n = Physics.OverlapBoxNonAlloc(center, half, buf, rot, ~0, QueryTriggerInteraction.Ignore);
        int c = 0;
        for (int i = 0; i < n; i++) if (buf[i].GetComponent<Granule>() != null) c++;
        return c;
    }
}
