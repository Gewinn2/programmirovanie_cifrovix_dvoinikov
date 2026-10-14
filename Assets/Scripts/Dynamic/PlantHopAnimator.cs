using UnityEngine;

// Процедурная "ходьба" растения без скелета: прыжки с приседанием (squash & stretch), покачивание и наклон вперёд.
// Двигает дочерний объект Visual, корень остаётся на тротуаре.
public class PlantHopAnimator : MonoBehaviour {
    public Transform visual;
    public float hopHeight = 0.18f;
    public float hopsPerMeter = 1.1f;      // сколько прыжков на метр пути
    public float tilt = 7f;                // наклон вперёд при движении, град
    public float sway = 5f;                // покачивание из стороны в сторону, град
    public float squash = 0.12f;

    float phase, move, idlePhase;
    Vector3 baseScale = Vector3.one, basePos;
    bool init;

    void Init() {
        if (visual == null) visual = transform.childCount > 0 ? transform.GetChild(0) : transform;
        baseScale = visual.localScale; basePos = visual.localPosition;
        phase = Random.value * 6.28f; idlePhase = Random.value * 6.28f;
        init = true;
    }

    public void Tick(float dt, bool moving, float speed) {
        if (!init) Init();
        move = Mathf.MoveTowards(move, moving ? 1f : 0f, dt * 4f);
        idlePhase += dt * 2.2f;
        if (moving) phase += speed * hopsPerMeter * 6.2832f * dt;

        float s = Mathf.Sin(phase);
        float hop = Mathf.Abs(s);                         // 0 - на земле, 1 - в верхней точке
        float y = hop * hopHeight * move;
        float landing = Mathf.Pow(1f - hop, 6f);          // приседание в момент приземления
        float sq = (landing * squash - hop * squash * 0.5f) * move;
        float idle = Mathf.Sin(idlePhase) * (1f - move);
        Vector3 sc = baseScale;
        sc.y *= 1f - sq + idle * 0.02f;
        sc.x *= 1f + sq * 0.6f; sc.z *= 1f + sq * 0.6f;
        visual.localScale = sc;
        visual.localPosition = basePos + Vector3.up * y;
        float roll = Mathf.Cos(phase) * sway * move + idle * 2f;
        float pitch = tilt * move + Mathf.Sin(phase * 2f) * 2f * move;
        visual.localRotation = Quaternion.Euler(pitch, 0f, roll);
    }
}
