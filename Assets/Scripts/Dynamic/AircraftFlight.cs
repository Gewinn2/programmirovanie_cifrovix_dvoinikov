using System.Collections.Generic;
using UnityEngine;

// Самолёт облетает город по замкнутой сплайн-траектории: заход со снижением над центром и набор высоты после пролёта.
// Крен рассчитывается из скорости поворота, тангаж - из наклона траектории.
public class AircraftFlight : MonoBehaviour {
    public Vector3[] waypoints;
    public float speed = 42f;
    public float modelYawOffset = 0f;     // 180, если нос модели смотрит в -Z
    public float maxBank = 28f;
    public float startDelay = 0f;

    readonly List<Vector3> samples = new List<Vector3>();
    readonly List<float> cum = new List<float>();
    float total, s, bank;
    Vector3 lastDir = Vector3.forward;
    float delay;

    void Start() {
        if (waypoints == null || waypoints.Length < 4) { enabled = false; return; }
        BuildSpline();
        delay = startDelay;
        Place(0f);
    }

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t) {
        return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t);
    }

    void BuildSpline() {
        int n = waypoints.Length;
        samples.Clear(); cum.Clear();
        for (int i = 0; i < n; i++) {
            Vector3 p0 = waypoints[(i - 1 + n) % n], p1 = waypoints[i], p2 = waypoints[(i + 1) % n], p3 = waypoints[(i + 2) % n];
            int steps = Mathf.Max(8, Mathf.CeilToInt(Vector3.Distance(p1, p2) / 8f));
            for (int k = 0; k < steps; k++) samples.Add(CatmullRom(p0, p1, p2, p3, k / (float)steps));
        }
        float acc = 0f;
        for (int i = 0; i < samples.Count; i++) {
            if (i > 0) acc += Vector3.Distance(samples[i - 1], samples[i]);
            cum.Add(acc);
        }
        acc += Vector3.Distance(samples[samples.Count - 1], samples[0]);
        total = acc;
    }

    Vector3 At(float dist, out Vector3 dir) {
        dist = Mathf.Repeat(dist, total);
        int lo = 0, hi = cum.Count - 1;
        while (lo < hi - 1) { int mid = (lo + hi) / 2; if (cum[mid] <= dist) lo = mid; else hi = mid; }
        int nxt = (lo + 1) % samples.Count;
        float segLen = (lo + 1 < cum.Count ? cum[lo + 1] : total) - cum[lo];
        float t = segLen > 1e-4f ? (dist - cum[lo]) / segLen : 0f;
        Vector3 p = Vector3.Lerp(samples[lo], samples[nxt], t);
        dir = (samples[nxt] - samples[lo]).normalized;
        return p;
    }

    void Place(float dist) {
        Vector3 p = At(dist, out Vector3 d);
        lastDir = d;
        transform.SetPositionAndRotation(p, Quaternion.LookRotation(d) * Quaternion.Euler(0, modelYawOffset, 0));
    }

    void Update() {
        if (delay > 0f) { delay -= Time.deltaTime; return; }
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        s += speed * dt;
        Vector3 p = At(s, out Vector3 d);
        Vector3 ahead = At(s + 20f, out Vector3 d2);
        float yawRate = Vector3.SignedAngle(Flat(d), Flat(d2), Vector3.up);     // град на 20 м
        float targetBank = Mathf.Clamp(-yawRate * 2.2f, -maxBank, maxBank);
        bank = Mathf.Lerp(bank, targetBank, 1f - Mathf.Exp(-1.5f * dt));
        Quaternion rot = Quaternion.LookRotation(d, Vector3.up) * Quaternion.Euler(0, modelYawOffset, 0) * Quaternion.AngleAxis(bank, Vector3.forward);
        transform.SetPositionAndRotation(p, rot);
        lastDir = d;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

    void OnDrawGizmosSelected() {
        if (waypoints == null) return;
        Gizmos.color = Color.cyan;
        for (int i = 0; i < waypoints.Length; i++) Gizmos.DrawLine(waypoints[i], waypoints[(i + 1) % waypoints.Length]);
    }
}
