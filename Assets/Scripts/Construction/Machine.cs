using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Основа любой управляемой строительной техники.
//  - Машина состоит из кинематических частей (Rigidbody): шасси, стрела, ковш, кузов...
//    Каждую физическую часть двигаем через MovePosition/MoveRotation в FixedUpdate: тогда физика знает её скорость
//    и ковш/отвал по-настоящему сдвигают и зачерпывают сыпучие тела (песок, камни, кирпичи), а не просто телепортируются сквозь них.
//  - Корневой объект сам не двигается: положение машины хранится в pos/yaw, а позы частей считаются из него и углов суставов.
//  - Ввод - словарь осей (drive, steer, ...) со значениями -1..1; клавиатуру читает MachineOperator (или тест кладёт значения сам).
public abstract class Machine : Interactable {
    public string machineName = "техника";
    public float cameraDistance = 12f;
    public Vector3 cameraTargetLocal = new Vector3(0f, 2f, 0f);
    public Vector3 exitLocal = new Vector3(-3.5f, 0f, 0f);
    // коробка, которой машина проверяет препятствия при движении (в системе машины)
    public Vector3 footCenter = new Vector3(0f, 1f, 0f);
    public Vector3 footHalf = new Vector3(1.4f, 0.6f, 2f);

    [System.NonSerialized] public bool driven;
    [System.NonSerialized] public bool testInput;   // тест сам кладёт значения в axes
    public readonly Dictionary<string, float> axes = new Dictionary<string, float>();

    protected Vector3 pos;
    protected float yaw;
    protected float speed;
    Rigidbody[] parts;
    static readonly Collider[] buf = new Collider[64];
    static readonly List<Machine> allMachines = new List<Machine>();
    public static bool CheckMachineContacts = true;   // выключается только в автотестах для сравнения

    public abstract string Help { get; }
    public abstract void ReadKeys(Keyboard kb);
    protected abstract void Step(float dt);
    protected abstract void ApplyPose(bool snap);
    public virtual string Status() { return ""; }

    public override string Prompt { get { return driven ? "" : "E - сесть: " + machineName; } }
    public override void Interact(PlayerInteractor who) { MachineOperator.Enter(this, who); }

    protected bool Probing { get { return probing; } }
    public Vector3 Position { get { return pos; } }
    public float Speed { get { return speed; } }
    public bool Turning { get; private set; }
    public float Yaw { get { return yaw; } }
    protected Quaternion FQ { get { return Quaternion.Euler(0f, yaw, 0f); } }
    protected Vector3 W(Vector3 local) { return pos + FQ * local; }
    public virtual Vector3 CameraTarget() { return W(cameraTargetLocal); }
    public virtual float CameraYaw() { return yaw; }
    public Vector3 ExitPoint() { return W(exitLocal); }

    protected float A(string n) { float v; return axes.TryGetValue(n, out v) ? v : 0f; }
    protected void Set(string n, float v) { axes[n] = v; }
    protected static float K(UnityEngine.InputSystem.Controls.KeyControl plus, UnityEngine.InputSystem.Controls.KeyControl minus) {
        return (plus.isPressed ? 1f : 0f) - (minus.isPressed ? 1f : 0f);
    }

    protected virtual void Awake() {
        pos = transform.position;
        yaw = transform.eulerAngles.y;
        CollectParts();
    }

    void OnEnable() { if (!allMachines.Contains(this)) allMachines.Add(this); }
    void OnDisable() { allMachines.Remove(this); }

    void CollectParts() {
        parts = GetComponentsInChildren<Rigidbody>();
        foreach (var rb in parts) {
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    protected virtual void Start() {
        ApplyPose(true);
        // следы и пыль от хода (в сцене ничего настраивать не нужно)
        var pts = GroundContacts();
        if (Application.isPlaying && pts != null) {
            var tm = gameObject.AddComponent<TrackMarks>();
            tm.contacts = pts; tm.width = MarkWidth; tm.maxMarks = 70 * pts.Length;
        }
    }

    // точки опоры на землю в системе машины (для следов); null - без следов
    protected virtual Vector3[] GroundContacts() { return null; }
    protected virtual float MarkWidth { get { return 0.8f; } }

    void FixedUpdate() {
        if (!driven && !testInput) {
            var keys = new List<string>(axes.Keys);
            foreach (var k in keys) axes[k] = 0f;
        }
        // Звенья машины не должны проходить сквозь другую технику: если после шага звено вошло в чужое звено (глубже, чем было), шаг отменяется
        bool active = (driven || testInput) && CheckMachineContacts;
        float before = 0f;
        float[] saved = null;
        if (active) { saved = SaveState(); before = Penetration(); }
        Step(Time.fixedDeltaTime);
        if (active) {
            float after = Penetration();
            if (after > 0.03f && after >= before - 0.002f) { LoadState(saved); speed = 0f; }
        }
        ApplyPose(false);
    }

    // состояние для отката шага: положение, курс, скорость + суставы конкретной машины
    float[] SaveState() {
        var l = new List<float> { pos.x, pos.y, pos.z, yaw, speed };
        SaveJoints(l);
        return l.ToArray();
    }

    void LoadState(float[] a) {
        pos = new Vector3(a[0], a[1], a[2]); yaw = a[3]; speed = a[4];
        LoadJoints(a, 5);
    }

    protected virtual void SaveJoints(List<float> state) { }
    protected virtual void LoadJoints(float[] state, int index) { }

    // ---- проверка столкновений звеньев с другой техникой (по настоящим коллайдерам, в позе, которую займут звенья после шага)

    struct PartPose { public Rigidbody rb; public Vector3 p; public Quaternion q; }
    readonly List<PartPose> probed = new List<PartPose>();
    bool probing;
    readonly Dictionary<Rigidbody, ColliderRel[]> rels = new Dictionary<Rigidbody, ColliderRel[]>();

    struct ColliderRel { public Collider c; public Vector3 pos; public Quaternion rot; public float radius; }

    ColliderRel[] RelsOf(Rigidbody rb) {
        ColliderRel[] r;
        if (rels.TryGetValue(rb, out r)) return r;
        var list = new List<ColliderRel>();
        foreach (var c in rb.GetComponentsInChildren<Collider>()) {
            if (c.isTrigger) continue;
            // положение коллайдера относительно звена (звено = Rigidbody; коллайдеры лежат в его иерархии)
            Vector3 lp = Vector3.zero; Quaternion lr = Quaternion.identity;
            for (var t = c.transform; t != rb.transform; t = t.parent) { lp = t.localPosition + t.localRotation * lp; lr = t.localRotation * lr; }
            list.Add(new ColliderRel { c = c, pos = lp, rot = lr, radius = c.bounds.extents.magnitude });
        }
        r = list.ToArray();
        rels[rb] = r;
        return r;
    }

    // глубина самого сильного проникновения звеньев этой машины в звенья другой техники (0 - касаний нет)
    float Penetration() {
        if (allMachines.Count < 2) return 0f;
        probed.Clear();
        probing = true;
        ApplyPose(false);
        probing = false;
        float worst = 0f;
        foreach (var pp in probed) {
            foreach (var cr in RelsOf(pp.rb)) {
                Vector3 cp = pp.p + pp.q * cr.pos;
                Quaternion cq = pp.q * cr.rot;
                foreach (var m in allMachines) {
                    if (m == this) continue;
                    if (m.parts == null) continue;
                    foreach (var rb in m.parts) {
                        foreach (var ocr in m.RelsOf(rb)) {
                            var oc = ocr.c;
                            if (oc == null || !oc.enabled) continue;
                            Bounds ob = oc.bounds;
                            if ((ob.center - cp).sqrMagnitude > (ob.extents.magnitude + cr.radius) * (ob.extents.magnitude + cr.radius)) continue;
                            Vector3 dir; float dist;
                            if (Physics.ComputePenetration(cr.c, cp, cq, oc, oc.transform.position, oc.transform.rotation, out dir, out dist)) worst = Mathf.Max(worst, dist);
                        }
                    }
                }
            }
        }
        return worst;
    }

    // Показать машину в позе, как если бы она стояла в сцене (для проверки в редакторе)
    [ContextMenu("Apply pose (editor)")]
    public void EditorApplyPose() {
        Awake();
        ApplyPose(true);
    }

    readonly Dictionary<Rigidbody, KeyValuePair<Vector3, Quaternion>> lastPose = new Dictionary<Rigidbody, KeyValuePair<Vector3, Quaternion>>();

    protected void Place(Rigidbody rb, Vector3 p, Quaternion q, bool snap) {
        if (rb == null) return;
        if (probing) { probed.Add(new PartPose { rb = rb, p = p, q = q }); return; }
        if (snap) {
            rb.transform.SetPositionAndRotation(p, q);
            if (Application.isPlaying) { rb.position = p; rb.rotation = q; }
            lastPose[rb] = new KeyValuePair<Vector3, Quaternion>(p, q);
        } else {
            // неподвижную часть не трогаем: MovePosition на каждом шаге будил бы все сыпучие тела, которые она касается (куча никогда не засыпала бы)
            KeyValuePair<Vector3, Quaternion> last;
            if (lastPose.TryGetValue(rb, out last) && (last.Key - p).sqrMagnitude < 1e-9f && Quaternion.Angle(last.Value, q) < 0.002f) return;
            rb.MovePosition(p);
            rb.MoveRotation(q);
            lastPose[rb] = new KeyValuePair<Vector3, Quaternion>(p, q);
        }
    }

    // Ходовая часть: гусеничная (разворот на месте) или колёсная (поворот только в движении)
    protected void DriveGround(float throttle, float steer, float dt, bool pivotTurn, float maxSpeed, float accel, float turnRate) {
        float target = throttle * maxSpeed;
        bool braking = Mathf.Abs(target) < Mathf.Abs(speed) || (target != 0f && Mathf.Sign(target) != Mathf.Sign(speed));
        speed = Mathf.MoveTowards(speed, target, accel * dt * (braking ? 2f : 1f));
        float turn;
        if (pivotTurn) turn = steer * turnRate * dt * (Mathf.Abs(throttle) > 0.1f ? 0.6f : 1f);
        else turn = steer * turnRate * dt * Mathf.Clamp(speed / (maxSpeed * 0.4f), -1f, 1f);
        Turning = Mathf.Abs(turn) > 1e-3f;
        if (Mathf.Abs(speed) < 0.01f && Mathf.Abs(turn) < 1e-4f) return;
        float ny = yaw + turn;
        Vector3 np = pos + Quaternion.Euler(0f, yaw + turn * 0.5f, 0f) * Vector3.forward * (speed * dt);
        if (!Blocked(np, ny) || Blocked(pos, yaw)) { pos = np; yaw = ny; }
        else speed = 0f;
    }

    // В новой позе машина упрётся в здание, забор, игрока или другую технику? Сыпучие тела (динамические Rigidbody) и триггеры не мешают - их толкают.
    protected bool Blocked(Vector3 p, float y) {
        Quaternion q = Quaternion.Euler(0f, y, 0f);
        // котлован с грунтом: техника на колёсах и гусеницах в него не заезжает
        foreach (var s in DiggableSoil.All)
            foreach (var sx in new[] { -1f, 0f, 1f }) foreach (var sz in new[] { -1f, 0f, 1f })
                if (s.ContainsXZ(p + q * new Vector3(footHalf.x * sx, 0f, footHalf.z * sz) + q * footCenter, 0.2f)) return true;
        int n = Physics.OverlapBoxNonAlloc(p + q * footCenter, footHalf, buf, q, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) {
            var c = buf[i];
            if (c.GetComponentInParent<Machine>() == this) continue;
            var rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic) continue;
            return true;
        }
        return false;
    }

    // колёса: вращаем визуальные "оси" на пройденный путь
    protected static void Spin(Transform[] wheels, float meters, float radius) {
        if (wheels == null) return;
        float deg = meters / radius * Mathf.Rad2Deg;
        foreach (var w in wheels) if (w != null) w.Rotate(deg, 0f, 0f, Space.Self);
    }
}
