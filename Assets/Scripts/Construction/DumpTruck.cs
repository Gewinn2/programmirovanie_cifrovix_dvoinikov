using UnityEngine;
using UnityEngine.InputSystem;

// Самосвал: колёсный ход (W/S - газ и тормоз, A/D - руль) и опрокидывание кузова (R - поднять, F - опустить).
// Кузов - открытый ящик из коллайдеров: экскаватор может высыпать в него грунт; при подъёме кузова задний борт открывается и груз ссыпается.
public class DumpTruck : Machine {
    public Vector3 bedHinge = new Vector3(0f, 1.35f, -3.5f);     // ось опрокидывания кузова (задний нижний край)
    public Vector3 gateHinge = new Vector3(0f, 1.0f, 0f);         // верхняя ось заднего борта (в системе кузова)
    public float maxSpeed = 9f;
    public float turnRate = 38f;
    public float tiltMax = 58f;
    public float tiltSpeed = 14f;
    public Transform[] wheels;                                    // оси колёс (вращаем вокруг X)
    public float wheelRadius = 0.5f;
    public float bedStaticFriction = 0.25f, bedDynamicFriction = 0.18f;   // скользкий стальной кузов: груз начинает сходить примерно с 22-25 градусов
    public float gateOpenFrom = 5f, gateOpenRate = 10f;                  // задний борт начинает открываться с 5 градусов и полностью открыт к ~12
    Rigidbody chassisRb, bedRb, gateRb;
    float tilt;
    float gate;

    public override string Help { get { return "W / S - газ / тормоз и задний ход      A / D - руль\nR - поднять кузов (разгрузка)      F - опустить кузов"; } }
    public override string Status() { return "Кузов поднят на " + Mathf.RoundToInt(tilt) + "°"; }

    public override void ReadKeys(Keyboard kb) {
        Set("drive", K(kb.wKey, kb.sKey));
        Set("steer", K(kb.dKey, kb.aKey));
        Set("tilt", K(kb.rKey, kb.fKey));
    }

    protected override void Awake() {
        base.Awake();
        chassisRb = transform.Find("Chassis").GetComponent<Rigidbody>();
        bedRb = transform.Find("Bed").GetComponent<Rigidbody>();
        gateRb = transform.Find("Gate").GetComponent<Rigidbody>();
        // Minimum: у сыпучих тел трение "среднее", поэтому именно материал кузова (минимум из двух) определяет, когда груз поедет
        var slip = new PhysicsMaterial("dump_bed") { staticFriction = bedStaticFriction, dynamicFriction = bedDynamicFriction, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
        foreach (var c in bedRb.GetComponentsInChildren<Collider>()) c.sharedMaterial = slip;
        foreach (var c in gateRb.GetComponentsInChildren<Collider>()) c.sharedMaterial = slip;
    }

    protected override void Step(float dt) {
        // на поднятом кузове ехать нельзя - как на настоящем самосвале
        float drive = tilt > 3f ? 0f : A("drive");
        DriveGround(drive, A("steer"), dt, false, maxSpeed, 4f, turnRate);
        Spin(wheels, speed * dt, wheelRadius);
        tilt = Mathf.Clamp(tilt + A("tilt") * tiltSpeed * dt, 0f, tiltMax);
        float gateTarget = Mathf.Clamp((tilt - gateOpenFrom) * gateOpenRate, 0f, 70f);
        gate = Mathf.MoveTowards(gate, gateTarget, 120f * dt);
    }

    protected override Vector3[] GroundContacts() {
        return new[] { new Vector3(-1.2f, 0f, 2.4f), new Vector3(1.2f, 0f, 2.4f), new Vector3(-1.2f, 0f, -1.3f), new Vector3(1.2f, 0f, -1.3f), new Vector3(-1.2f, 0f, -2.7f), new Vector3(1.2f, 0f, -2.7f) };
    }
    protected override float MarkWidth { get { return 0.5f; } }

    protected override void SaveJoints(System.Collections.Generic.List<float> s) { s.Add(tilt); s.Add(gate); }
    protected override void LoadJoints(float[] s, int i) { tilt = s[i]; gate = s[i + 1]; }

    protected override void ApplyPose(bool snap) {
        Place(chassisRb, W(Vector3.zero), FQ, snap);
        Quaternion bq = FQ * Quaternion.Euler(-tilt, 0f, 0f);
        Vector3 bp = W(bedHinge);
        Place(bedRb, bp, bq, snap);
        Place(gateRb, bp + bq * gateHinge, bq * Quaternion.Euler(gate, 0f, 0f), snap);
    }
}
