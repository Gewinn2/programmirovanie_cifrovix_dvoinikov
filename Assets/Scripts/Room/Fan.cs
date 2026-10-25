using System.Collections.Generic;
using UnityEngine;

// Вентилятор: лопасти раскручиваются/тормозят плавно; настольный ещё и дует - лёгкие предметы в потоке сдвигаются и слетают со стола.
// Поток - конус от windOrigin вдоль его оси forward. Сила падает с расстоянием, поэтому тяжёлое (монитор, клавиатура, книги) остаётся на месте:
// предмет скользит, только если сила превышает трение (~ m*g*mu).
public class Fan : Interactable {
    public string label = "вентилятор";
    public Transform blades;
    public Vector3 spinAxis = Vector3.forward;   // локальная ось вращения лопастей
    public float maxSpeed = 1100f;               // градусов в секунду
    public float spinUpTime = 1.6f;
    public bool isOn;

    [Header("Поток воздуха")]
    public bool blowsItems = true;
    public Transform windOrigin;
    public float windForce = 3f;                 // сила у самого вентилятора, Н
    public float windRange = 1.4f;
    public float windHalfAngle = 30f;
    public float maxAffectedMass = 1f;           // тела тяжелее (монитор 3 кг, лампа 1.2 кг) поток не двигает

    float speed;
    Rigidbody self;
    readonly HashSet<Rigidbody> done = new HashSet<Rigidbody>();

    public float SpinFraction { get { return speed / maxSpeed; } }

    void Awake() { self = GetComponent<Rigidbody>(); }

    void Update() {
        speed = Mathf.MoveTowards(speed, isOn ? maxSpeed : 0f, maxSpeed / Mathf.Max(0.1f, spinUpTime) * Time.deltaTime);
        if (blades != null && speed > 0.01f) blades.Rotate(spinAxis, speed * Time.deltaTime, Space.Self);
    }

    void FixedUpdate() {
        if (!blowsItems) return;
        float f = SpinFraction;
        if (f < 0.5f) return;
        Transform o = windOrigin != null ? windOrigin : transform;
        Vector3 origin = o.position, fwd = o.forward;
        done.Clear();
        foreach (var c in Physics.OverlapSphere(origin, windRange, ~0, QueryTriggerInteraction.Ignore)) {
            var rb = c.attachedRigidbody;
            if (rb == null || rb.isKinematic || rb == self || rb.mass > maxAffectedMass || !done.Add(rb)) continue;
            Vector3 to = rb.worldCenterOfMass - origin;
            float d = to.magnitude;
            if (d < 0.03f || d > windRange || Vector3.Angle(fwd, to) > windHalfAngle) continue;
            rb.AddForce(fwd * (windForce * (1f - d / windRange) * f), ForceMode.Force);
        }
    }

    public override string Prompt { get { return (isOn ? "E - выключить " : "E - включить ") + label; } }

    public override void Interact(PlayerInteractor who) { isOn = !isOn; }
}
