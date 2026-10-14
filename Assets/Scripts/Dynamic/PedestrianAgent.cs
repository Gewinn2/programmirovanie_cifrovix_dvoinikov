using System.Collections.Generic;
using UnityEngine;

// Пешеход идёт по тротуарам (граф WalkLink), на перекрёстках переходит дорогу на разрешающий для пешеходов сигнал.
public class PedestrianAgent : MonoBehaviour {
    public static readonly List<PedestrianAgent> All = new List<PedestrianAgent>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    public float walkSpeed = 1.4f;
    public float minSpeed = 1.2f, maxSpeed = 1.6f;
    [Header("Модель с анимацией (если не задана - человечек из примитивов)")]
    public Animator animator;
    public PlantHopAnimator plant;
    public float animBaseSpeed = 1.0f;     // скорость, при которой клип ходьбы выглядит естественно
    static readonly int SpeedParam = Animator.StringToHash("Speed");
    public Vector3 Velocity { get; private set; }

    RoadNetwork.WalkLink link;
    float t;
    int dir = 1;
    float lateral;
    float waitTime;
    float phase;
    Vector3 heading = Vector3.forward;

    // части тела для анимации ходьбы
    public Transform legL, legR, armL, armR, body;
    float swing;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public void Place(RoadNetwork.WalkLink l, float s, int direction) {
        link = l; t = s; dir = direction;
        lateral = Random.Range(-0.35f, 0.35f);
        phase = Random.Range(0f, 6.28f);
        walkSpeed = Random.Range(minSpeed, maxSpeed);
        Vector3 p = Position(t, out Vector3 d);
        heading = d * dir;
        transform.SetPositionAndRotation(p, Quaternion.LookRotation(heading, Vector3.up));
    }

    Vector3 Position(float s, out Vector3 tangent) {
        Vector3 p = link.Sample(s);
        Vector3 q = link.Sample(Mathf.Min(link.length, s + 0.3f));
        Vector3 q0 = link.Sample(Mathf.Max(0f, s - 0.3f));
        tangent = q - q0; tangent.y = 0;
        tangent = tangent.sqrMagnitude > 1e-6f ? tangent.normalized : Vector3.forward;
        if (!link.crossing) p += new Vector3(tangent.z, 0, -tangent.x) * lateral;
        return p;
    }

    bool CanCross(RoadNetwork.WalkLink l) {
        if (l.signal == null) return true;
        float need = l.length / walkSpeed + 1.5f;
        return l.signal.GetColor(l.group) == SignalColor.Red && l.signal.TimeToGreen(l.group) > need;
    }

    void Update() {
        if (link == null) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;

        bool moving = true;
        // ждём у перехода
        if (link.crossing && ((dir > 0 && t <= 0.01f) || (dir < 0 && t >= link.length - 0.01f))) {
            if (!CanCross(link)) { moving = false; waitTime += dt; }
            else waitTime = 0f;
        }

        Vector3 prev = transform.position;
        if (moving) {
            t += dir * walkSpeed * dt;
            if (t >= link.length || t <= 0f) {
                bool atB = t >= link.length;
                var node = atB ? link.b : link.a;
                t = atB ? link.length : 0f;
                ChooseNext(node);
            }
        }

        Vector3 p = Position(t, out Vector3 tan);
        Vector3 want = tan * dir;
        heading = Vector3.Slerp(heading, want, 1f - Mathf.Exp(-8f * dt)).normalized;
        transform.SetPositionAndRotation(p, Quaternion.LookRotation(heading, Vector3.up));
        Velocity = moving ? (p - prev) / dt : Vector3.zero;
        Animate(dt, moving);
    }

    void ChooseNext(RoadNetwork.WalkNode node) {
        var options = new List<RoadNetwork.WalkLink>(4);
        foreach (var l in node.links) if (l != link) options.Add(l);
        RoadNetwork.WalkLink next;
        if (options.Count == 0) next = link;          // тупик - разворачиваемся
        else {
            // переходы выбираем реже, чем идём по тротуару
            RoadNetwork.WalkLink pick = null;
            for (int tries = 0; tries < 4 && pick == null; tries++) {
                var c = options[Random.Range(0, options.Count)];
                if (c.crossing && Random.value > 0.35f) continue;
                pick = c;
            }
            if (pick == null) {
                foreach (var l in options) if (!l.crossing) { pick = l; break; }
                if (pick == null) pick = options[0];
            }
            next = pick;
        }
        if (next == link) dir = -dir;
        else { link = next; dir = (next.a == node) ? 1 : -1; t = dir > 0 ? 0f : next.length; }
        lateral = Random.Range(-0.35f, 0.35f);
    }

    void Animate(float dt, bool moving) {
        if (animator != null) {
            animator.SetFloat(SpeedParam, moving ? walkSpeed : 0f);
            animator.speed = moving ? walkSpeed / animBaseSpeed : 1f;
            return;
        }
        if (plant != null) { plant.Tick(dt, moving, walkSpeed); return; }
        float target = moving ? 1f : 0f;
        swing = Mathf.Lerp(swing, target, 1f - Mathf.Exp(-8f * dt));
        phase += walkSpeed * 4.2f * dt * (moving ? 1f : 0f);
        float a = Mathf.Sin(phase) * 32f * swing;
        if (legL != null) legL.localRotation = Quaternion.Euler(a, 0, 0);
        if (legR != null) legR.localRotation = Quaternion.Euler(-a, 0, 0);
        if (armL != null) armL.localRotation = Quaternion.Euler(-a * 0.8f, 0, 0);
        if (armR != null) armR.localRotation = Quaternion.Euler(a * 0.8f, 0, 0);
        if (body != null) body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Cos(phase)) * 0.03f * swing, 0);
    }
}
