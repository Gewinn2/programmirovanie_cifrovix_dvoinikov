using System.Collections.Generic;
using UnityEngine;

// Управляет уличным движением: строит граф дорог, светофоры, "оживляет" машины, уже стоящие в сцене,
// и создаёт (Instantiate) новые из пула префабов. Машины, доехавшие до края карты, возвращаются в пул.
[DefaultExecutionOrder(-100)]
public class TrafficManager : MonoBehaviour {
    public static TrafficManager Instance { get; private set; }

    [Header("Машины")]
    public GameObject[] vehiclePrefabs;
    public int targetVehicles = 36;
    [Tooltip("Оживить автомобили, уже стоящие на дорогах сцены")]
    public bool adoptSceneVehicles = true;
    public float spawnClearance = 14f;

    [Header("Отладка")]
    public bool drawLanes;

    public RoadNetwork Network { get; private set; }
    public Transform Player { get; private set; }

    readonly List<VehicleAgent> pool = new List<VehicleAgent>();
    Transform container;
    float spawnTimer;
    Camera cam;

    static readonly HashSet<string> VehicleMeshes = new HashSet<string> {
        "civil-car-A", "civil-car-B", "civil-car-C", "civil-car-D", "civil-truck-A", "civil-truck-B",
        "taxi", "police-car", "ambulance", "fire-truck", "city-bus", "school-bus"
    };

    public struct Obstacle {
        public Vector3 pos, fwd, vel;
        public float ext, radius;
        public VehicleAgent agent;
    }
    readonly List<Obstacle> nearby = new List<Obstacle>(64);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    void Awake() {
        Instance = this;
        Network = new RoadNetwork();
        Network.Build();
        Network.BuildSidewalks();
        int lights = Network.BindLights();
        container = new GameObject("Vehicles (runtime)").transform;
        container.SetParent(transform, false);
        var fpc = FindAnyObjectByType<FirstPersonController>();
        if (fpc != null) Player = fpc.transform;
        Debug.Log($"[Traffic] pieces={Network.pieces.Count} lanes={Network.segments.Count} sources={Network.sources.Count} signals={Network.signals.Count} (lights bound: {lights}) walkLinks={Network.walkLinks.Count}");
    }

    void Start() {
        cam = Camera.main;
        if (adoptSceneVehicles) AdoptSceneVehicles();
        int need = targetVehicles - VehicleAgent.All.Count;
        for (int i = 0; i < need * 4 && VehicleAgent.All.Count < targetVehicles; i++) SpawnAtRandomPlace();
        Debug.Log($"[Traffic] active vehicles at start: {VehicleAgent.All.Count}");
    }

    void Update() {
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        foreach (var sg in Network.signals) sg.Tick(dt);

        spawnTimer += dt;
        if (spawnTimer > 0.7f) {
            spawnTimer = 0f;
            if (VehicleAgent.All.Count < targetVehicles) SpawnAtSource();
        }
    }

    // ---------- маршруты ----------
    static Vector3 EndDir(LaneSegment s) {
        Vector3 d = s.pts[s.pts.Length - 1] - s.pts[Mathf.Max(0, s.pts.Length - 2)]; d.y = 0;
        return d.normalized;
    }

    readonly List<LaneSegment> choices = new List<LaneSegment>(4);

    // Выбор следующей полосы. На сигнальных перекрёстках левые повороты запрещены (нет конфликта со встречным потоком).
    public LaneSegment PickNext(LaneSegment from) {
        var n = from.next;
        if (n.Count == 1) return n[0];
        choices.Clear();
        Vector3 inDir = EndDir(from);
        foreach (var c in n) {
            if (c.signal != null) {
                float turn = Vector3.SignedAngle(inDir, EndDir(c), Vector3.up);   // < 0 - налево
                if (turn < -35f) continue;
            }
            choices.Add(c);
        }
        if (choices.Count == 0) return n[Random.Range(0, n.Count)];
        return choices[Random.Range(0, choices.Count)];
    }

    public bool FindNearestLane(Vector3 pos, Vector3 fwd, float maxDist, out LaneSegment best, out float bestS) {
        best = null; bestS = 0f;
        float bd = maxDist;
        foreach (var seg in Network.segments) {
            for (int i = 0; i < seg.pts.Length - 1; i++) {
                Vector3 a = seg.pts[i], b = seg.pts[i + 1];
                Vector3 ab = b - a; ab.y = 0;
                float l2 = ab.sqrMagnitude;
                if (l2 < 1e-6f) continue;
                Vector3 ap = pos - a; ap.y = 0;
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / l2);
                Vector3 c = a + (b - a) * t;
                Vector3 dd = pos - c; dd.y = 0;
                float d = dd.magnitude;
                if (d >= bd) continue;
                if (Vector3.Dot(ab.normalized, fwd) < 0.55f) continue;
                bd = d; best = seg; bestS = seg.cum[i] + Mathf.Sqrt(l2) * t;
            }
        }
        return best != null;
    }

    // ---------- препятствия ----------
    public void GatherNearby(VehicleAgent me, float radius) {
        nearby.Clear();
        float r2 = radius * radius;
        Vector3 mp = me.transform.position;
        foreach (var v in VehicleAgent.All) {
            if (v == me) continue;
            Vector3 p = v.transform.position;
            if ((p - mp).sqrMagnitude > r2) continue;
            nearby.Add(new Obstacle {
                pos = p, fwd = v.Forward, vel = v.Forward * v.speed,
                ext = Mathf.Max(0f, v.halfLen - v.halfWidth), radius = v.halfWidth, agent = v
            });
        }
        foreach (var pd in PedestrianAgent.All) {
            Vector3 p = pd.transform.position;
            if ((p - mp).sqrMagnitude > r2) continue;
            Vector3 pv = pd.Velocity;
            nearby.Add(new Obstacle { pos = p, fwd = pv.sqrMagnitude > 0.01f ? pv.normalized : Vector3.up, vel = pv, ext = 0f, radius = 0.42f });
        }
        if (Player != null && (Player.position - mp).sqrMagnitude <= r2)
            nearby.Add(new Obstacle { pos = Player.position, fwd = Vector3.forward, vel = Vector3.zero, ext = 0f, radius = 0.55f });
    }

    static float SegSegDist(Vector2 p1, Vector2 q1, Vector2 p2, Vector2 q2) {
        Vector2 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = Vector2.Dot(d1, d1), e = Vector2.Dot(d2, d2), f = Vector2.Dot(d2, r);
        float s, t;
        if (a <= 1e-8f && e <= 1e-8f) return r.magnitude;
        if (a <= 1e-8f) { s = 0f; t = Mathf.Clamp01(f / e); }
        else {
            float c = Vector2.Dot(d1, r);
            if (e <= 1e-8f) { t = 0f; s = Mathf.Clamp01(-c / a); }
            else {
                float b = Vector2.Dot(d1, d2), denom = a * e - b * b;
                s = denom > 1e-8f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                t = (b * s + f) / e;
                if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
            }
        }
        return (p1 + d1 * s - (p2 + d2 * t)).magnitude;
    }

    // Пересекается ли кузов машины "me", сдвинутый в точку probe (направление pdir), с кем-то из ближайших объектов впереди
    public bool ObstacleAt(VehicleAgent me, Vector3 probe, Vector3 pdir, bool ghost, out float speedAlong, out VehicleAgent who) {
        speedAlong = 0f; who = null;
        Vector3 mf = me.Forward, mp = me.transform.position;
        float meExt = Mathf.Max(0f, me.halfLen - me.halfWidth);
        Vector2 pa = new Vector2(probe.x - pdir.x * meExt, probe.z - pdir.z * meExt);
        Vector2 pb = new Vector2(probe.x + pdir.x * meExt, probe.z + pdir.z * meExt);
        for (int i = 0; i < nearby.Count; i++) {
            var o = nearby[i];
            if (ghost && o.agent != null && o.agent.InJunction) continue;
            Vector3 rel = o.pos - mp; rel.y = 0;
            // едущие в ту же сторону позади нас - просто сзади; пересекающиеся и встречные учитываем всегда
            if (Vector3.Dot(o.fwd, mf) > 0.8f && Vector3.Dot(rel, mf) <= 0f) continue;
            Vector2 qa = new Vector2(o.pos.x - o.fwd.x * o.ext, o.pos.z - o.fwd.z * o.ext);
            Vector2 qb = new Vector2(o.pos.x + o.fwd.x * o.ext, o.pos.z + o.fwd.z * o.ext);
            float lim = me.halfWidth * 0.9f + o.radius + 0.2f;
            if (SegSegDist(pa, pb, qa, qb) > lim) continue;
            // взаимная блокировка: приоритет у того, кто раньше въехал в перекрёсток/кольцо
            if (o.agent != null && o.agent.Blocker == me &&
                (me.enterTime < o.agent.enterTime || (me.enterTime == o.agent.enterTime && me.id < o.agent.id))) continue;
            speedAlong = Mathf.Max(0f, Vector3.Dot(o.vel, mf));
            who = o.agent;
            return true;
        }
        return false;
    }

    // ---------- создание машин ----------
    public bool IsVisible(Vector3 p) { return Visible(p); }

    bool Visible(Vector3 p) {
        if (cam == null) cam = Camera.main;
        if (cam == null) return false;
        Vector3 v = cam.WorldToViewportPoint(p);
        bool inView = v.z > 0f && v.x > -0.05f && v.x < 1.05f && v.y > -0.05f && v.y < 1.05f && v.z < 120f;
        if (!inView && !(v.z > 0f && v.z < 25f)) return false;
        // закрыто зданием - считаем невидимым
        Vector3 from = cam.transform.position, to = p + Vector3.up * 1.2f;
        if (Physics.Linecast(from, to, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore)) {
            if (hit.distance < Vector3.Distance(from, to) - 3f && hit.collider.GetComponentInParent<VehicleAgent>() == null) return false;
        }
        return true;
    }

    bool Clear(Vector3 p, float dist) {
        foreach (var v in VehicleAgent.All) {
            Vector3 d = v.transform.position - p; d.y = 0;
            if (d.sqrMagnitude < dist * dist) return false;
        }
        if (Player != null) {
            Vector3 d = Player.position - p; d.y = 0;
            if (d.sqrMagnitude < 12f * 12f) return false;
        }
        return true;
    }

    float TypeSpeedFactor(string meshName) {
        switch (meshName) {
            case "city-bus": case "school-bus": return 0.82f;
            case "civil-truck-A": case "civil-truck-B": case "fire-truck": return 0.88f;
            case "police-car": case "ambulance": return 1.05f;
            default: return 1f;
        }
    }

    void ConfigureAgent(VehicleAgent a, string meshName) {
        a.desiredSpeed = RoadNetwork.RoadLimit * 0.92f * TypeSpeedFactor(meshName) * Random.Range(0.86f, 1.0f);
        a.maxAccel = Random.Range(1.8f, 2.6f);
        a.timeGap = Random.Range(1.0f, 1.5f);
        if (a.GetComponent<Collider>() != null && a.GetComponent<Rigidbody>() == null) {
            var rb = a.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
        }
    }

    void AdoptSceneVehicles() {
        int adopted = 0, parked = 0;
        foreach (var mf in FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude)) {
            if (mf.sharedMesh == null || !VehicleMeshes.Contains(mf.sharedMesh.name)) continue;
            if (mf.GetComponent<VehicleAgent>() != null || mf.transform.IsChildOf(container)) continue;
            Vector3 f = mf.transform.forward; f.y = 0; f.Normalize();
            if (!FindNearestLane(mf.transform.position, f, 3.6f, out var seg, out float s)) { parked++; continue; }
            seg.Sample(s, out Vector3 sp, out _);
            if (!Clear(sp, 9f)) {   // в сцене машины стоят друг в друге - лишнюю убираем в пул
                var extra = mf.gameObject.AddComponent<VehicleAgent>();
                ConfigureAgent(extra, mf.sharedMesh.name);
                mf.gameObject.SetActive(false);
                pool.Add(extra);
                continue;
            }
            var a = mf.gameObject.AddComponent<VehicleAgent>();
            ConfigureAgent(a, mf.sharedMesh.name);
            a.Place(this, seg, s, 0f);
            adopted++;
        }
        Debug.Log($"[Traffic] scene vehicles adopted: {adopted}, left parked: {parked}");
    }

    VehicleAgent NewVehicle() {
        if (pool.Count > 0) {
            int i = Random.Range(0, pool.Count);
            var v = pool[i]; pool.RemoveAt(i);
            return v;
        }
        if (vehiclePrefabs == null || vehiclePrefabs.Length == 0) return null;
        var prefab = vehiclePrefabs[Random.Range(0, vehiclePrefabs.Length)];
        if (prefab == null) return null;
        var go = Instantiate(prefab, container);
        go.name = prefab.name;
        go.SetActive(false);
        var a = go.AddComponent<VehicleAgent>();
        var mf = go.GetComponent<MeshFilter>();
        ConfigureAgent(a, mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : prefab.name);
        return a;
    }

    void SpawnAt(LaneSegment seg, float s, float speed) {
        var a = NewVehicle();
        if (a == null) return;
        a.gameObject.SetActive(true);
        a.Place(this, seg, s, speed);
    }

    void SpawnAtRandomPlace() {
        if (Network.segments.Count == 0) return;
        for (int tries = 0; tries < 40; tries++) {
            var seg = Network.segments[Random.Range(0, Network.segments.Count)];
            if (seg.isJunction || seg.signal != null || seg.length < 5f) continue;
            float s = Random.Range(1f, seg.length - 1f);
            seg.Sample(s, out Vector3 p, out _);
            if (!Clear(p, spawnClearance)) continue;
            SpawnAt(seg, s, Random.Range(0f, 4f));
            return;
        }
    }

    void SpawnAtSource() {
        if (Network.sources.Count == 0) { return; }
        for (int tries = 0; tries < 12; tries++) {
            var seg = Network.sources[Random.Range(0, Network.sources.Count)];
            seg.Sample(0f, out Vector3 p, out _);
            if (Visible(p) || !Clear(p, spawnClearance)) continue;
            SpawnAt(seg, 0f, 6f);
            return;
        }
    }

    public void Release(VehicleAgent a) {
        a.gameObject.SetActive(false);
        pool.Add(a);
    }

    void OnDrawGizmos() {
        if (!drawLanes || Network == null) return;
        foreach (var seg in Network.segments) {
            Gizmos.color = seg.isJunction ? Color.yellow : Color.cyan;
            for (int i = 0; i < seg.pts.Length - 1; i++) Gizmos.DrawLine(seg.pts[i] + Vector3.up * 0.3f, seg.pts[i + 1] + Vector3.up * 0.3f);
        }
        Gizmos.color = Color.green;
        foreach (var l in Network.walkLinks) {
            Gizmos.color = l.crossing ? Color.red : Color.green;
            for (int i = 0; i < l.pts.Length - 1; i++) Gizmos.DrawLine(l.pts[i] + Vector3.up * 0.3f, l.pts[i + 1] + Vector3.up * 0.3f);
        }
    }
}
