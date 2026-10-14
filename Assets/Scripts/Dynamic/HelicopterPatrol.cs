using UnityEngine;

// Вертолёт взлетает с площадки, облетает город по маршруту и садится обратно.
// Работает в LateUpdate, поэтому переопределяет "парение" из демо-скрипта Helicopter.
public class HelicopterPatrol : MonoBehaviour {
    public enum Phase { Pad, Climb, Cruise, Descend }

    public Vector3[] route;
    public float cruiseAltitude = 55f;
    public float cruiseSpeed = 14f;
    public float climbSpeed = 3.2f;
    public float padWait = 10f;

    public Phase phase = Phase.Pad;
    Vector3 pad, pos, vel;
    float yaw, bank, pitch, timer;
    int wp;

    void Start() {
        pad = transform.position; pos = pad;
        yaw = transform.eulerAngles.y;
        if (route == null || route.Length < 2) enabled = false;
        timer = Random.Range(3f, padWait);
    }

    void LateUpdate() {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;
        Vector3 target = pos; float speed = cruiseSpeed;
        Vector3 prev = pos;
        switch (phase) {
            case Phase.Pad:
                timer -= dt;
                if (timer <= 0f) phase = Phase.Climb;
                break;
            case Phase.Climb:
                target = new Vector3(pad.x, pad.y + cruiseAltitude, pad.z);
                pos = Vector3.MoveTowards(pos, target, climbSpeed * dt * Mathf.Clamp01(1f + (pos.y - pad.y) / 8f));
                if (Mathf.Abs(pos.y - target.y) < 0.3f) { phase = Phase.Cruise; wp = 0; }
                break;
            case Phase.Cruise: {
                Vector3 w = route[wp]; w.y = pad.y + cruiseAltitude;
                Vector3 to = w - pos; to.y = 0;
                float d = to.magnitude;
                float slow = Mathf.Clamp01(d / 20f) * 0.6f + 0.4f;
                vel = Vector3.Lerp(vel, to.normalized * cruiseSpeed * slow, 1f - Mathf.Exp(-0.8f * dt));
                pos += vel * dt;
                pos.y = Mathf.MoveTowards(pos.y, w.y, 2f * dt);
                if (d < 6f) {
                    wp++;
                    if (wp >= route.Length) phase = Phase.Descend;
                }
                break;
            }
            case Phase.Descend: {
                Vector3 to = new Vector3(pad.x, pos.y, pad.z) - pos;
                float d = to.magnitude;
                if (d > 1.0f) {
                    vel = Vector3.Lerp(vel, to.normalized * Mathf.Min(cruiseSpeed * 0.7f, d * 0.5f + 1f), 1f - Mathf.Exp(-1.0f * dt));
                    pos += vel * dt;
                } else {
                    vel = Vector3.Lerp(vel, Vector3.zero, 1f - Mathf.Exp(-2f * dt));
                    float h = pos.y - pad.y;
                    pos.y = Mathf.MoveTowards(pos.y, pad.y, Mathf.Clamp(h * 0.35f, 0.4f, 3.5f) * dt);
                    if (h < 0.05f) { pos = pad; phase = Phase.Pad; timer = padWait; vel = Vector3.zero; }
                }
                break;
            }
        }

        Vector3 move = (pos - prev) / dt;
        Vector3 flat = new Vector3(move.x, 0, move.z);
        if (flat.magnitude > 1.2f) {
            float targetYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            float newYaw = Mathf.MoveTowardsAngle(yaw, targetYaw, 40f * dt);
            bank = Mathf.Lerp(bank, Mathf.Clamp(-Mathf.DeltaAngle(yaw, newYaw) / dt * 0.25f, -14f, 14f), 1f - Mathf.Exp(-2f * dt));
            yaw = newYaw;
        } else bank = Mathf.Lerp(bank, 0f, 1f - Mathf.Exp(-2f * dt));
        pitch = Mathf.Lerp(pitch, Mathf.Clamp(flat.magnitude * 0.8f, 0f, 12f), 1f - Mathf.Exp(-2f * dt));

        transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, yaw, bank));
    }
}
