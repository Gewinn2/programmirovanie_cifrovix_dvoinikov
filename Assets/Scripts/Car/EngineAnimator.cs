using UnityEngine;

// Рядный четырёхцилиндровый двигатель в разрезе: коленвал крутится, поршни ходят в цилиндрах на шатунах (кривошипно-шатунный механизм
// считается честно: положение поршня и угол шатуна из угла коленвала), вентилятор и шкив вращаются, весь двигатель мелко дрожит на опорах.
// Обороты задаёт машина (rpm). Показываем в замедлении (visualSlowdown): на реальных 850 об/мин поршни слились бы в мерцание.
public class EngineAnimator : MonoBehaviour {
    [Header("Детали (в системе этого объекта)")]
    public Transform crank;                 // вращающаяся группа коленвала (ось X), расположена в центре вала
    public Transform[] pistons;             // начало координат поршня = поршневой палец
    public Transform[] rods;                // шатун: меш вытянут вдоль локальной оси Z, начало в середине
    public float[] cylinderX;               // положение цилиндров вдоль вала
    public float[] phaseDeg = { 0f, 180f, 180f, 0f };   // порядок 1-3-4-2: крайние поршни вместе, средние в противофазе
    public Transform fan, pulley;
    public Transform vibrating;             // что трясётся (весь двигатель)

    [Header("Геометрия")]
    public Vector3 crankCenter = new Vector3(0f, 0.45f, 1.55f);   // в системе родителя двигателя
    public float crankRadius = 0.056f;      // половина хода поршня
    public float rodLength = 0.19f;

    [Header("Состояние")]
    public float rpm;                        // задаёт машина
    public float visualSlowdown = 0.22f;     // во сколько раз показываем медленнее реального
    public float crankAngle;                 // градусы

    Vector3 vibBase;
    bool ready;
    float noiseT;

    void Init() {
        if (ready) return;
        if (vibrating != null) vibBase = vibrating.localPosition;
        ready = true;
    }

    void Update() { Tick(Time.deltaTime); }

    public void Tick(float dt) {
        Init();
        crankAngle = Mathf.Repeat(crankAngle + rpm * 6f * visualSlowdown * dt, 360f);
        Pose();
        float spin = rpm * 6f * visualSlowdown * dt;
        if (fan != null) fan.Rotate(0f, 0f, spin * 0.9f, Space.Self);
        if (pulley != null) pulley.Rotate(0f, spin * 1.1f, 0f, Space.Self);   // шкив - цилиндр, его ось - локальная Y
        if (vibrating != null) {
            float k = Mathf.Clamp01(rpm / 1500f) * (rpm > 50f ? 1f : 0f);
            noiseT += dt * (20f + rpm * 0.01f);
            float amp = 0.0016f * k;
            vibrating.localPosition = vibBase + new Vector3((Mathf.PerlinNoise(noiseT, 0.1f) - 0.5f) * amp, (Mathf.PerlinNoise(0.3f, noiseT) - 0.5f) * amp, (Mathf.PerlinNoise(noiseT, 0.7f) - 0.5f) * amp) * 2f;
            vibrating.localRotation = Quaternion.Euler((Mathf.PerlinNoise(noiseT, 0.9f) - 0.5f) * 0.5f * k, 0f, (Mathf.PerlinNoise(0.5f, noiseT) - 0.5f) * 0.8f * k);
        }
    }

    // поставить механизм в позу по углу коленвала (вызывается каждый кадр; полезно и вручную для проверки)
    public void Pose() {
        if (crank != null) crank.localRotation = Quaternion.Euler(crankAngle, 0f, 0f);
        if (pistons == null || cylinderX == null) return;
        for (int i = 0; i < pistons.Length; i++) {
            float th = (crankAngle + phaseDeg[i]) * Mathf.Deg2Rad;
            float s = Mathf.Sin(th), c = Mathf.Cos(th);
            Vector3 pin = crankCenter + new Vector3(cylinderX[i], crankRadius * c, crankRadius * s);                       // шейка коленвала
            float y = crankCenter.y + crankRadius * c + Mathf.Sqrt(rodLength * rodLength - crankRadius * crankRadius * s * s);   // поршневой палец
            Vector3 top = new Vector3(cylinderX[i], y, crankCenter.z);
            pistons[i].localPosition = top;
            if (rods != null && i < rods.Length && rods[i] != null) {
                rods[i].localPosition = (pin + top) * 0.5f;
                rods[i].localRotation = Quaternion.LookRotation(top - pin, Vector3.right);
            }
        }
    }
}
