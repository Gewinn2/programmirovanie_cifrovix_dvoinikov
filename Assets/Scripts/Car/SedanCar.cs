using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Седан: к нему можно подойти, открыть капот и багажник (E по ним), сесть (E по двери/кузову) и поехать.
// Езда аркадная, но с настоящей кинематикой руля: угловая скорость = v / база * tan(угол колёс), угол колёс уменьшается со скоростью.
// Кузов едет как кинематическое тело (Machine): упирается в здания и другую технику, наклоняется на разгоне, торможении и поворотах.
// Двигатель: I - завести / заглушить (можно выйти и оставить работать - тогда под открытым капотом видны поршни), L - фары.
public class SedanCar : Machine {
    [Header("Детали (заполняет билдер)")]
    public Transform steerLeft, steerRight;        // повороты передних колёс (вокруг Y)
    public Transform[] wheels;                      // вращающиеся колёса (вокруг X)
    public Transform steeringWheel;
    public CarHinge hood, trunk, driverDoor;
    public EngineAnimator engine;
    public CarAudio audio;
    public Light[] headLights;
    public Renderer[] headRenderers, tailRenderers, brakeRenderers, reverseRenderers;

    [Header("Параметры")]
    public float wheelBase = 2.7f;
    public float wheelRadius = 0.33f;
    public float maxSpeed = 38f;                    // м/с (~137 км/ч)
    public float maxReverse = 7f;
    public float maxSteerDeg = 32f;
    public float idleRpm = 850f, redlineRpm = 6200f;

    // состояние
    bool engineOn;
    float starter;                                   // >0 - идёт запуск стартером
    public float rpm;
    float steerAngle;                                // -1..1
    public bool lightsOn;
    bool brakeLamp;
    int gear = 1;
    float pitchDeg, rollDeg, pitchVel, rollVel, accelLong, yawRate;
    float groundY;
    bool wasDriven;
    bool toggleEngine, toggleLights;
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    static readonly int BaseId = Shader.PropertyToID("_BaseColor");
    MaterialPropertyBlock mpb;
    Rigidbody bodyRb;

    // границы передач, км/ч
    static readonly float[] gearTop = { 30f, 55f, 85f, 120f, 999f };

    public bool EngineOn { get { return engineOn && starter <= 0f; } }
    public int Gear { get { return gear; } }
    public float Kmh { get { return Mathf.Abs(speed) * 3.6f; } }

    public override string Help {
        get { return "W / S - газ / тормоз и задний ход      A / D - руль\nI - завести / заглушить двигатель      L - фары\nE - выйти (двигатель останется заведённым)"; }
    }

    public override string Status() {
        string eng = starter > 0f ? "запуск..." : engineOn ? "заведён" : "заглушен";
        return "Двигатель: " + eng + "   " + Mathf.RoundToInt(rpm) + " об/мин\nСкорость: " + Mathf.RoundToInt(Kmh) + " км/ч" + (speed < -0.3f ? " (задний ход)" : "   передача " + gear) + "\nФары: " + (lightsOn ? "включены" : "выключены");
    }

    public override void ReadKeys(Keyboard kb) {
        Set("drive", K(kb.wKey, kb.sKey));
        Set("steer", K(kb.dKey, kb.aKey));
        if (kb.iKey.wasPressedThisFrame) toggleEngine = true;
        if (kb.lKey.wasPressedThisFrame) toggleLights = true;
    }

    public override string Prompt { get { return driven ? "" : "E - сесть в машину"; } }

    public override void Interact(PlayerInteractor who) {
        if (driven) return;
        if (driverDoor != null) driverDoor.Pulse(1.6f);
        base.Interact(who);
    }

    protected override void Awake() {
        base.Awake();
        bodyRb = transform.Find("Body").GetComponent<Rigidbody>();
        groundY = pos.y;
        mpb = new MaterialPropertyBlock();
    }

    // ---- управление двигателем и светом для кода/тестов
    public void SetEngine(bool on) {
        if (on && !engineOn) { engineOn = true; starter = 0.9f; }
        else if (!on) { engineOn = false; starter = 0f; }
    }
    public void SetLights(bool on) { lightsOn = on; }

    protected override void Step(float dt) {
        if (toggleEngine) { toggleEngine = false; SetEngine(!engineOn); }
        if (toggleLights) { toggleLights = false; lightsOn = !lightsOn; }

        // --- двигатель
        if (starter > 0f) { starter -= dt; rpm = Mathf.MoveTowards(rpm, 260f, 3000f * dt); if (starter <= 0f) starter = 0f; }

        float throttle = A("drive");
        bool run = EngineOn;

        // --- продольная динамика
        brakeLamp = false;
        float a = 0f;
        float v = speed;
        if (throttle > 0.01f) {
            if (v < -0.4f) { a = 10f; brakeLamp = true; }
            else if (run) a = Mathf.Lerp(4.4f, 0.2f, Mathf.Pow(Mathf.Clamp01(v / maxSpeed), 1.5f)) * throttle;
        } else if (throttle < -0.01f) {
            if (v > 0.4f) { a = -10f; brakeLamp = true; }
            else if (run) a = -3.2f * (v > -maxReverse + 0.5f ? 1f : 0f);
        } else if (run && Mathf.Abs(v) > 0.2f) {
            a = -Mathf.Sign(v) * 0.9f;                   // торможение двигателем
        }
        float drag = (0.25f + 0.0006f * v * v) * Mathf.Sign(v);
        if (Mathf.Abs(v) < 0.3f && Mathf.Abs(throttle) < 0.01f) { speed = 0f; }
        else {
            float nv = v + (a - drag) * dt;
            // тормоз и сопротивление не должны разворачивать машину
            if (Mathf.Sign(nv) != Mathf.Sign(v) && Mathf.Abs(a) >= 0f && (throttle * v < 0f || Mathf.Abs(throttle) < 0.01f)) nv = 0f;
            speed = Mathf.Clamp(nv, -maxReverse, maxSpeed);
        }
        accelLong = Mathf.Lerp(accelLong, (speed - v) / Mathf.Max(dt, 1e-4f), 0.15f);

        // --- руль
        float steerIn = A("steer");
        steerAngle = Mathf.MoveTowards(steerAngle, steerIn, (Mathf.Abs(steerIn) > 0.01f ? 2.6f : 3.4f) * dt);
        float vv = Mathf.Abs(speed);
        float delta = steerAngle * maxSteerDeg / (1f + (vv / 8f) * (vv / 8f));            // угол передних колёс, градусы
        yawRate = speed / wheelBase * Mathf.Tan(delta * Mathf.Deg2Rad) * Mathf.Rad2Deg;   // град/с (при заднем ходе знак меняется сам)

        // --- перемещение с проверкой препятствий
        if (Mathf.Abs(speed) > 0.01f) {
            float ny = yaw + yawRate * dt;
            Vector3 np = pos + Quaternion.Euler(0f, (yaw + ny) * 0.5f, 0f) * Vector3.forward * (speed * dt);
            if (!Blocked(np, ny) || Blocked(pos, yaw)) { pos.x = np.x; pos.z = np.z; yaw = ny; }
            else { speed = -speed * 0.12f; yawRate = 0f; }
        }
        SampleGround(dt);

        // --- обороты и передача
        UpdateGearAndRpm(throttle, run, dt);

        // --- кузов: наклон на разгоне и в поворотах
        float latAcc = speed * yawRate * Mathf.Deg2Rad;                                    // м/с2, вправо +
        float tp = Mathf.Clamp(-accelLong * 0.45f, -3.5f, 3.5f);                           // разгон - нос вверх (отрицательный pitch)
        float tr = Mathf.Clamp(latAcc * 0.55f, -4f, 4f);
        pitchDeg = Mathf.SmoothDamp(pitchDeg, tp, ref pitchVel, 0.18f, Mathf.Infinity, dt);
        rollDeg = Mathf.SmoothDamp(rollDeg, tr, ref rollVel, 0.2f, Mathf.Infinity, dt);

        Spin(wheels, speed * dt, wheelRadius);
        if (steerLeft != null) steerLeft.localRotation = Quaternion.Euler(0f, delta, 0f);
        if (steerRight != null) steerRight.localRotation = Quaternion.Euler(0f, delta, 0f);
        if (steeringWheel != null) steeringWheel.localRotation = Quaternion.Euler(0f, 0f, -steerAngle * 270f);
        if (engine != null) engine.rpm = rpm;
    }

    void UpdateGearAndRpm(float throttle, bool run, float dt) {
        if (starter > 0f) return;
        if (!engineOn) { rpm = Mathf.MoveTowards(rpm, 0f, 1800f * dt); return; }
        float kmh = Kmh;
        // автомат: гистерезис между передачами
        while (gear < 5 && kmh > gearTop[gear - 1]) gear++;
        while (gear > 1 && kmh < gearTop[gear - 2] - 5f) gear--;
        float low = gear == 1 ? 0f : gearTop[gear - 2], high = gear == 5 ? 170f : gearTop[gear - 1];
        float target;
        if (kmh < 2f) target = idleRpm + Mathf.Max(0f, throttle) * 3200f;                   // стоим: можно "газануть"
        else target = Mathf.Lerp(gear == 1 ? 1400f : 2200f, redlineRpm - 300f, Mathf.Clamp01((kmh - low) / Mathf.Max(1f, high - low))) + Mathf.Max(0f, throttle) * 250f;
        target = Mathf.Max(target, idleRpm);
        rpm = Mathf.MoveTowards(rpm, target, 4500f * dt);
        if (speed < -0.3f) gear = 1;
    }

    // высота земли под машиной (асфальт, бордюр, обочина): тот же луч, что и у игрока, но мимо самой техники
    static readonly RaycastHit[] hits = new RaycastHit[16];
    void SampleGround(float dt) {
        int n = Physics.RaycastNonAlloc(pos + Vector3.up * 1.5f, Vector3.down, hits, 4f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;
        for (int i = 0; i < n; i++) {
            var c = hits[i].collider;
            if (c.GetComponentInParent<Machine>() != null) continue;
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
            if (hits[i].point.y > best) best = hits[i].point.y;
        }
        if (!float.IsNegativeInfinity(best)) groundY = Mathf.MoveTowards(groundY, best, 3f * dt);
        pos.y = groundY;
    }

    protected override void ApplyPose(bool snap) {
        Place(bodyRb, W(Vector3.zero), FQ * Quaternion.Euler(pitchDeg, 0f, rollDeg), snap);
    }

    void Update() {
        if (wasDriven && !driven && driverDoor != null) driverDoor.Pulse(1.4f);   // вышли - дверь на секунду открыта
        wasDriven = driven;
        if (audio != null) { audio.rpm = rpm; audio.engineOn = engineOn; audio.speed = speed; }
        UpdateLights();
    }

    void UpdateLights() {
        bool head = lightsOn;
        if (headLights != null) foreach (var l in headLights) if (l != null) l.enabled = head;
        bool reverse = speed < -0.2f;
        Emit(headRenderers, head ? 1f : 0f, new Color(1f, 0.96f, 0.8f));
        Emit(tailRenderers, brakeLamp ? 1f : (head ? 0.45f : 0f), new Color(1f, 0.05f, 0.03f));
        Emit(brakeRenderers, brakeLamp ? 1f : 0f, new Color(1f, 0.05f, 0.03f));
        Emit(reverseRenderers, reverse ? 1f : 0f, new Color(1f, 1f, 1f));
    }

    void Emit(Renderer[] rs, float k, Color c) {
        if (rs == null) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();
        foreach (var r in rs) {
            if (r == null) continue;
            r.GetPropertyBlock(mpb);
            mpb.SetColor(EmissionId, c * (k * 2.2f));
            r.SetPropertyBlock(mpb);
        }
    }

    public override Vector3 CameraTarget() {
        // камера едет за визуально-интерполированным кузовом (Rigidbody.interpolation), а не за дискретным pos из FixedUpdate —
        // иначе на 50 Гц физики машина и камера дёргаются рывками
        if (bodyRb != null) return bodyRb.transform.TransformPoint(new Vector3(0f, 1.15f, 0.6f));
        return W(new Vector3(0f, 1.15f, 0.6f));
    }

    public override float CameraYaw() {
        if (bodyRb != null) return bodyRb.transform.eulerAngles.y;
        return yaw;
    }

    protected override void SaveJoints(List<float> s) { s.Add(steerAngle); s.Add(pitchDeg); s.Add(rollDeg); }
    protected override void LoadJoints(float[] s, int i) { steerAngle = s[i]; pitchDeg = s[i + 1]; rollDeg = s[i + 2]; }

    public void ResetTo(Vector3 p, float yawDeg) { pos = p; yaw = yawDeg; speed = 0f; groundY = p.y; ApplyPose(true); }
}
