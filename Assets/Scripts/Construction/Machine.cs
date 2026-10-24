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

    public abstract string Help { get; }
    public abstract void ReadKeys(Keyboard kb);
    protected abstract void Step(float dt);
    protected abstract void ApplyPose(bool snap);
    public virtual string Status() { return ""; }

    public override string Prompt { get { return driven ? "" : "E - сесть: " + machineName; } }
    public override void Interact(PlayerInteractor who) { MachineOperator.Enter(this, who); }

    public Vector3 Position { get { return pos; } }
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

    void CollectParts() {
        parts = GetComponentsInChildren<Rigidbody>();
        foreach (var rb in parts) {
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    protected virtual void Start() { ApplyPose(true); }

    void FixedUpdate() {
        if (!driven && !testInput) {
            var keys = new List<string>(axes.Keys);
            foreach (var k in keys) axes[k] = 0f;
        }
        Step(Time.fixedDeltaTime);
        ApplyPose(false);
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
