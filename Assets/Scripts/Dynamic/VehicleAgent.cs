using System.Collections.Generic;
using UnityEngine;

// Автомобиль, едущий по графу полос. Продольная динамика - модель IDM (Intelligent Driver Model):
// плавный разгон, торможение перед лидером, светофором и поворотами.
public class VehicleAgent : MonoBehaviour {
    public static readonly List<VehicleAgent> All = new List<VehicleAgent>();
    static int nextId;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); nextId = 0; }

    [Header("Динамика")]
    public float desiredSpeed = 9f;
    public float maxAccel = 2.2f;
    public float comfortDecel = 3f;
    public float timeGap = 1.2f;
    public float minGap = 2f;

    public float speed;
    public int id;
    public float halfLen = 2.2f, halfWidth = 0.9f;
    public bool IsMoving => speed > 0.3f;
    public Vector3 Forward => fwd;
    public VehicleAgent Blocker => blocker;
    public float enterTime = float.MaxValue;
    public RoadPiece CurrentPiece => route.Count > 0 ? route[0].piece : null;
    public string DebugSegment => route.Count > 0 ? route[0].label : "";
    public bool InJunction => route.Count > 0 && route[0].isJunction;

    TrafficManager mgr;
    readonly List<LaneSegment> route = new List<LaneSegment>();
    float s;
    Vector3 pathPos, fwd = Vector3.forward, offset;
    VehicleAgent blocker;
    float stuckTime, ghostTime;
    float steerAngle, roll;

    struct Wheel { public Transform t; public Quaternion baseRot; public bool front; public float radius; }
    Wheel[] wheels;

    void Awake() {
        id = ++nextId;
        MeasureBody();
        FindWheels();
    }

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void MeasureBody() {
        var mf = GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null) {
            Bounds b = mf.sharedMesh.bounds;
            halfLen = b.extents.z; halfWidth = b.extents.x;
        }
    }

    void FindWheels() {
        var list = new List<Wheel>();
        foreach (var mf in GetComponentsInChildren<MeshFilter>()) {
            if (mf.transform == transform || !mf.name.ToLowerInvariant().Contains("wheel")) continue;
            Bounds b = mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one * 0.7f);
            list.Add(new Wheel {
                t = mf.transform, baseRot = mf.transform.localRotation,
                front = mf.name.ToLowerInvariant().Contains("front"),
                radius = Mathf.Max(0.2f, Mathf.Max(b.extents.y, b.extents.z))
            });
        }
        wheels = list.ToArray();
    }

    public void Place(TrafficManager manager, LaneSegment seg, float sOnSeg, float initialSpeed) {
        mgr = manager;
        route.Clear(); route.Add(seg);
        s = Mathf.Clamp(sOnSeg, 0f, seg.length);
        speed = initialSpeed;
        offset = Vector3.zero; blocker = null; stuckTime = 0; ghostTime = 0;
        EnsureRoute();
        seg.Sample(s, out pathPos, out Vector3 d);
        fwd = d;
        ApplyPose(0f, true);
    }

    public float DistanceTo(Vector3 p) { return Vector3.Distance(transform.position, p); }

    // ---------- маршрут ----------
    void EnsureRoute() {
        float ahead = route[0].length - s;
        for (int i = 1; i < route.Count; i++) ahead += route[i].length;
        while (ahead < 90f) {
            var last = route[route.Count - 1];
            if (last.next.Count == 0) break;
            var n = mgr.PickNext(last);
            route.Add(n);
            ahead += n.length;
        }
    }

    bool PointAhead(float d, out Vector3 p, out Vector3 dir) {
        float rem = s + d;
        for (int i = 0; i < route.Count; i++) {
            var seg = route[i];
            if (rem <= seg.length || i == route.Count - 1) {
                seg.Sample(rem, out p, out dir);
                return rem <= seg.length + 0.01f;
            }
            rem -= seg.length;
        }
        p = pathPos; dir = fwd; return false;
    }

    // ---------- обновление ----------
    void Update() {
        if (mgr == null) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;
        EnsureRoute();
        if (InJunction) { if (enterTime == float.MaxValue) enterTime = Time.time; } else enterTime = float.MaxValue;

        float lookDist = Mathf.Max(35f, speed * speed / (2f * comfortDecel) + 18f);

        // 1. допустимая скорость по профилю кривизны и светофоры
        float allowed = Mathf.Min(desiredSpeed, route[0].CapAt(s));
        float signalGap = float.PositiveInfinity;
        float d0 = -s;
        bool signalDone = false;
        for (int i = 0; i < route.Count && d0 < lookDist; i++) {
            var seg = route[i];
            if (i > 0 && !signalDone && seg.signal != null) {
                SignalColor col = seg.signal.GetColor(seg.group);
                float gap = d0 - halfLen - 1.4f;
                bool canStop = speed * speed / (2f * 4.0f) <= gap + 0.5f;
                bool stop = col == SignalColor.Red || (col == SignalColor.Yellow && canStop);
                if (stop && gap > -0.8f) signalGap = Mathf.Max(0.05f, gap);
                signalDone = true;
            }
            for (int k = 0; k < seg.pts.Length; k++) {
                float d = d0 + seg.cum[k];
                if (d < 0f) continue;
                if (d > lookDist) break;
                float a = Mathf.Sqrt(seg.cap[k] * seg.cap[k] + 2f * 2.6f * d);
                if (a < allowed) allowed = a;
            }
            d0 += seg.length;
        }

        // 2. препятствия на пути
        float obstacleGap = float.PositiveInfinity, obstacleSpeed = 0f;
        VehicleAgent newBlocker = null;
        float obsLook = Mathf.Min(45f, speed * 2.8f + 9f);
        bool ghost = ghostTime > 0f && InJunction;
        if (ghost) ghostTime -= dt;
        mgr.GatherNearby(this, obsLook + 14f);
        for (float D = 0f; D <= obsLook; D += 1.0f) {
            if (!PointAhead(D, out Vector3 probe, out Vector3 pdir)) break;
            if (mgr.ObstacleAt(this, probe, pdir, ghost, out float oSpeed, out VehicleAgent who)) {
                obstacleGap = Mathf.Max(0.05f, D);
                obstacleSpeed = oSpeed; newBlocker = who;
                break;
            }
        }
        blocker = newBlocker;
        if (signalGap < obstacleGap) { obstacleGap = signalGap; obstacleSpeed = 0f; blocker = null; }

        // конец дороги (открытый порт): подъезжаем, ждём пока машину не видно, и убираем в пул
        var lastSeg = route[route.Count - 1];
        if (lastSeg.isSink && lastSeg.next.Count == 0) {
            float remaining = route[0].length - s;
            for (int i = 1; i < route.Count; i++) remaining += route[i].length;
            float endGap = remaining - halfLen - 0.8f;
            if (endGap < obstacleGap) { obstacleGap = Mathf.Max(0.05f, endGap); obstacleSpeed = 0f; blocker = null; }
            if (endGap < 2.5f && speed < 0.6f && !mgr.IsVisible(transform.position)) { mgr.Release(this); return; }
        }

        // 3. IDM
        float v0 = Mathf.Max(0.5f, allowed);
        float accel = maxAccel * (1f - Mathf.Pow(speed / v0, 4f));
        if (obstacleGap < float.PositiveInfinity) {
            float sStar = minGap + Mathf.Max(0f, speed * timeGap + speed * (speed - obstacleSpeed) / (2f * Mathf.Sqrt(maxAccel * comfortDecel)));
            accel -= maxAccel * (sStar / obstacleGap) * (sStar / obstacleGap);
        }
        accel = Mathf.Clamp(accel, -9f, maxAccel);
        speed = Mathf.Max(0f, speed + accel * dt);

        // "терпение": затор не должен висеть вечно
        if (speed < 0.15f && blocker != null && InJunction) {
            stuckTime += dt;
            if (stuckTime > 6f) { ghostTime = 4f; stuckTime = 0f; }
        } else stuckTime = 0f;

        float move = speed * dt;
        s += move;
        while (s > route[0].length) {
            if (route.Count < 2) { s = route[0].length; break; }
            Vector3 endPt = route[0].pts[route[0].pts.Length - 1];
            s -= route[0].length;
            route.RemoveAt(0);
            offset += endPt - route[0].pts[0];
            EnsureRoute();
        }

        route[0].Sample(s, out pathPos, out Vector3 dir);
        ApplyPose(dt, false, dir, move);
    }

    void ApplyPose(float dt, bool snap, Vector3 dir = default, float move = 0f) {
        if (dir == default) dir = fwd;
        Vector3 prevFwd = fwd;
        fwd = snap ? dir : Vector3.Slerp(fwd, dir, 1f - Mathf.Exp(-14f * Mathf.Max(dt, 0.0001f))).normalized;
        offset = Vector3.Lerp(offset, Vector3.zero, 1f - Mathf.Exp(-2.5f * Mathf.Max(dt, 0.0001f)));
        transform.SetPositionAndRotation(pathPos + offset, Quaternion.LookRotation(fwd, Vector3.up));

        if (wheels == null || wheels.Length == 0) return;
        float yawRate = dt > 0f ? Vector3.SignedAngle(prevFwd, fwd, Vector3.up) * Mathf.Deg2Rad / dt : 0f;
        float curvature = speed > 0.5f ? yawRate / speed : 0f;
        float targetSteer = Mathf.Clamp(Mathf.Atan(2.6f * curvature) * Mathf.Rad2Deg, -32f, 32f);
        steerAngle = Mathf.Lerp(steerAngle, targetSteer, 1f - Mathf.Exp(-10f * Mathf.Max(dt, 0.0001f)));
        foreach (var w in wheels) {
            w.t.localRotation = Quaternion.Euler(0, w.front ? steerAngle : 0f, 0) * w.baseRot * Quaternion.AngleAxis(roll, Vector3.right);
        }
        roll = Mathf.Repeat(roll + move / wheels[0].radius * Mathf.Rad2Deg, 360f);
    }
}
