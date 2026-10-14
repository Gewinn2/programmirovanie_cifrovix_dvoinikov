using UnityEngine;

// Поезд: приезжает по рельсам, плавно тормозит у станции, стоит, затем разгоняется и уезжает по кривой (с ограничением
// скорости в повороте). Каждый вагон независимо едет по пути, поэтому на кривой состав "ломается" как настоящий.
public class TrainController : MonoBehaviour {
    public enum State { Dwell, Depart, Away, Approach }

    [Header("Состав (0 - локомотив, далее вагоны)")]
    public Transform[] cars;
    public float[] carOffset;           // расстояние от оси локомотива назад до центра вагона
    public float[] carBogie;            // половина базы тележек

    [Header("Путь (мировые точки оси рельсов)")]
    public Vector3[] path;
    public float stopDistance;          // длина пути до точки остановки (по оси локомотива)
    public float curveStart, curveEnd;  // участок кривой
    public float trainLength = 62f;

    [Header("Динамика")]
    public float cruiseSpeed = 36f;
    public float curveSpeed = 6.5f;
    public float acceleration = 1.6f;
    public float braking = 2.0f;
    public float dwellTime = 20f;
    public float awayTime = 14f;
    public bool startAtStation = true;

    public State state;
    public float speed;
    public float distance;              // положение локомотива вдоль пути

    float[] cum;
    float total;
    float timer;
    Quaternion[] baseRot;
    float[] baseY;
    float engineCenter = 0.9f;

    void Start() {
        if (path == null || path.Length < 2 || cars == null || cars.Length == 0) { enabled = false; return; }
        cum = new float[path.Length];
        for (int i = 1; i < path.Length; i++) cum[i] = cum[i - 1] + Vector3.Distance(path[i - 1], path[i]);
        total = cum[path.Length - 1];

        Vector3 f = cars[0].forward; f.y = 0; f.Normalize();
        Quaternion look = Quaternion.LookRotation(f, Vector3.up);
        baseRot = new Quaternion[cars.Length]; baseY = new float[cars.Length];
        for (int i = 0; i < cars.Length; i++) {
            baseRot[i] = Quaternion.Inverse(look) * cars[i].rotation;
            baseY[i] = cars[i].position.y;
        }
        var rb = cars[0].GetComponent<Rigidbody>();
        if (rb == null && cars[0].GetComponent<Collider>() != null) {
            rb = cars[0].gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
        }
        if (startAtStation) { state = State.Dwell; distance = stopDistance; speed = 0f; timer = Random.Range(2f, 6f); }
        else { state = State.Approach; distance = 0f; speed = cruiseSpeed * 0.8f; }
        Pose();
    }

    void Sample(float s, out Vector3 p, out Vector3 dir) {
        if (s <= 0f) { dir = (path[1] - path[0]).normalized; p = path[0] + dir * s; return; }
        if (s >= total) { dir = (path[path.Length - 1] - path[path.Length - 2]).normalized; p = path[path.Length - 1] + dir * (s - total); return; }
        int i = 0;
        while (i < path.Length - 2 && cum[i + 1] < s) i++;
        float seg = cum[i + 1] - cum[i];
        float t = seg > 1e-5f ? (s - cum[i]) / seg : 0f;
        p = Vector3.Lerp(path[i], path[i + 1], t);
        dir = (path[i + 1] - path[i]).normalized;
    }

    float CurveLimit(float s) {
        float zoneEnd = curveEnd + trainLength;
        if (s >= curveStart && s <= zoneEnd) return curveSpeed;
        if (s < curveStart) return Mathf.Sqrt(curveSpeed * curveSpeed + 2f * braking * (curveStart - s));
        return cruiseSpeed;
    }

    void Update() {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;
        switch (state) {
            case State.Dwell:
                speed = 0f; timer += dt;
                if (timer >= dwellTime) { state = State.Depart; }
                break;
            case State.Depart: {
                float target = Mathf.Min(cruiseSpeed, CurveLimit(distance));
                speed = Approach(speed, target, dt);
                distance += speed * dt;
                if (distance - trainLength > total + 5f) { state = State.Away; timer = 0f; speed = 0f; }
                break;
            }
            case State.Away:
                timer += dt;
                if (timer >= awayTime) { distance = 0f; speed = cruiseSpeed * 0.8f; state = State.Approach; }
                break;
            case State.Approach: {
                float remain = stopDistance - distance;
                float target = Mathf.Min(cruiseSpeed, Mathf.Sqrt(2f * braking * Mathf.Max(0f, remain)) + 0.05f);
                target = Mathf.Min(target, CurveLimit(distance));
                speed = Approach(speed, target, dt);
                distance += speed * dt;
                if (remain < 0.08f || (remain < 1.5f && speed < 0.15f)) {
                    distance = stopDistance; speed = 0f; timer = 0f; state = State.Dwell;
                }
                break;
            }
        }
        Pose();
    }

    float Approach(float v, float target, float dt) {
        if (target > v) return Mathf.Min(target, v + acceleration * dt);
        return Mathf.Max(target, v - braking * 1.3f * dt);
    }

    void Pose() {
        for (int i = 0; i < cars.Length; i++) {
            float off = carOffset != null && i < carOffset.Length ? carOffset[i] : 0f;
            float bogie = carBogie != null && i < carBogie.Length ? carBogie[i] : 5f;
            float c = distance - off + (i == 0 ? engineCenter : 0f);
            Sample(c + bogie, out Vector3 pf, out _);
            Sample(c - bogie, out Vector3 pr, out _);
            Vector3 dir = pf - pr; dir.y = 0; dir.Normalize();
            Vector3 mid = (pf + pr) * 0.5f;
            if (i == 0) mid -= dir * engineCenter;
            mid.y = baseY[i];
            cars[i].SetPositionAndRotation(mid, Quaternion.LookRotation(dir, Vector3.up) * baseRot[i]);
        }
    }

    void OnDrawGizmosSelected() {
        if (path == null) return;
        Gizmos.color = Color.magenta;
        for (int i = 0; i < path.Length - 1; i++) Gizmos.DrawLine(path[i] + Vector3.up, path[i + 1] + Vector3.up);
    }
}
