using System.Collections.Generic;
using UnityEngine;

// Груз, который башенный кран может зацепить крюком: контейнер с кирпичом, бетонные блоки.
[RequireComponent(typeof(Rigidbody))]
public class CraneLoad : MonoBehaviour {
    public static readonly List<CraneLoad> All = new List<CraneLoad>();
    public string displayName = "груз";
    public Vector3 attachLocal = new Vector3(0f, 1f, 0f);   // точка строповки (в системе груза)
    [System.NonSerialized] public bool held;
    public Rigidbody Body { get; private set; }

    void Awake() { Body = GetComponent<Rigidbody>(); }
    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    Vector3 prevVel;

    // Сильный удар о землю (падение с высоты): содержимое контейнера (кирпичи) подбрасывает и разбрасывает.
    // Раньше кирпичи падали вместе с контейнером как приклеенные и на ударе просто втыкались в его дно.
    // Удар определяем по резкой потере скорости между двумя физическими шагами.
    void FixedUpdate() {
        if (Body == null) return;
        Vector3 v = Body.isKinematic ? Vector3.zero : Body.linearVelocity;
        float drop = prevVel.magnitude - v.magnitude;
        prevVel = v;
        if (held || drop < 4f) return;
        Scatter(Mathf.Min(drop, 22f));
    }

    void Scatter(float v) {
        var b = new Bounds(transform.position, Vector3.zero);
        foreach (var col in GetComponentsInChildren<Collider>()) b.Encapsulate(col.bounds);
        int n = Physics.OverlapBoxNonAlloc(b.center + Vector3.up * 0.1f, b.extents * 0.95f, buf, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        int tossed = 0;
        for (int i = 0; i < n; i++) {
            Granule g;
            if (!buf[i].TryGetComponent(out g) || g.kind != GranuleKind.Brick || buf[i].attachedRigidbody == null) continue;
            var rb = buf[i].attachedRigidbody;
            Vector3 flat = rb.position - b.center; flat.y = 0f;
            Vector3 dir = flat.normalized * 0.6f + Random.insideUnitSphere * 0.5f; dir.y = 0f;
            rb.linearVelocity = dir.normalized * Random.Range(0.12f, 0.35f) * v + Vector3.up * Random.Range(0.25f, 0.55f) * v;
            rb.angularVelocity = Random.insideUnitSphere * v * 0.5f;
            rb.WakeUp();
            tossed++;
        }
        if (tossed > 0) SiteDust.Puff(transform.position + Vector3.up * 0.2f, 3, 0.5f + v * 0.06f, SiteDust.Stone);
    }
    static readonly Collider[] buf = new Collider[128];
    public Vector3 AttachWorld { get { return transform.TransformPoint(attachLocal); } }
}
