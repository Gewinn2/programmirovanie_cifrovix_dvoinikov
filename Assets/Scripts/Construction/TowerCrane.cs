using UnityEngine;
using UnityEngine.InputSystem;

// Башенный кран: A/D - поворот стрелы, W/S - тележка вдоль стрелы, R/F - подъём и спуск крюка, ПРОБЕЛ - зацепить или отпустить груз.
// Зацепленный груз становится кинематическим и едет за крюком (кран его "держит"); отпущенный падает под действием физики.
public class TowerCrane : Machine {
    public Vector3 towerTop = new Vector3(0f, 26f, 0f);
    public float slewSpeed = 12f;
    public float trolleySpeed = 3.5f;
    public float hoistSpeed = 4f;
    public Vector2 trolleyRange = new Vector2(3f, 22f);
    public float trolleyDrop = 1.2f;       // тележка висит под нижним поясом стрелы
    public float minHookY = 1.0f;          // нижняя точка крюка над землёй
    public float slew;
    public float trolley = 12f;
    public float cableLen = 16f;           // от тележки до центра крюковой подвески
    public float hookTipDrop = 0.9f;       // от центра подвески до зева крюка

    Rigidbody jibRb, trolleyRb, hookRb;
    Transform cable;
    CraneLoad held;
    Quaternion heldRel;
    Vector3 heldOffsetVel;   // скорость, с которой груз подтягивается к крюку (разгоняется плавно, чтобы кирпичи в контейнере не выбрасывало)
    Vector3 heldPrev, heldVel;
    Vector3 heldOffset;   // насколько груз был смещён от точки подвеса при захвате; плавно сводим к нулю, чтобы не было рывка
    bool grabRequest;
    float vSlew, vTrolley, vHoist;

    public override string Help { get { return "A / D - повернуть стрелу      W / S - тележка вперёд / назад\nR / F - поднять / опустить крюк\nПРОБЕЛ - зацепить груз под крюком / отпустить"; } }
    string grabHint; float grabHintUntil;
    public bool HasLoad { get { return held != null; } }
    public override string Status() {
        string s = "Груз: " + (held != null ? held.displayName : "нет") + "      Высота крюка: " + HookTip().y.ToString("F1") + " м";
        if (held == null && Time.time < grabHintUntil) s += "\n" + grabHint;
        return s;
    }

    public override void ReadKeys(Keyboard kb) {
        Set("slew", K(kb.dKey, kb.aKey));
        Set("trolley", K(kb.wKey, kb.sKey));
        Set("hoist", K(kb.rKey, kb.fKey));
        if (kb.spaceKey.wasPressedThisFrame) grabRequest = true;
    }

    protected override void Awake() {
        base.Awake();
        jibRb = transform.Find("Jib").GetComponent<Rigidbody>();
        trolleyRb = transform.Find("Trolley").GetComponent<Rigidbody>();
        hookRb = transform.Find("Hook").GetComponent<Rigidbody>();
        cable = transform.Find("Cable");
    }

    Quaternion JibQ() { return Quaternion.Euler(0f, yaw + slew, 0f); }
    Vector3 TrolleyPos() { return W(towerTop) + JibQ() * new Vector3(0f, -trolleyDrop, trolley); }
    public Vector3 HookTip() { return TrolleyPos() + Vector3.down * (cableLen + hookTipDrop); }

    public override float CameraYaw() { return yaw + slew; }
    public override Vector3 CameraTarget() { return TrolleyPos() + Vector3.down * Mathf.Min(cableLen, 12f); }

    protected override void Step(float dt) {
        // плавный разгон и торможение, чтобы груз и кирпичи в контейнере не подбрасывало
        vSlew = Mathf.MoveTowards(vSlew, A("slew") * slewSpeed, 10f * dt);
        vTrolley = Mathf.MoveTowards(vTrolley, A("trolley") * trolleySpeed, 3f * dt);
        // Если груз захвачен и крюк стоит ниже точки строповки (груз "вдавило" бы в землю), крюк сам плавно поднимается:
        // раньше длина троса менялась скачком, и контейнер подбрасывало вместе с кирпичами.
        float autoUp = 0f;
        if (held != null) {
            float deficit = pos.y + 0.05f - (HookTip().y - held.attachLocal.y);
            if (deficit > 0f) autoUp = Mathf.Min(1.5f, deficit * 3f);
        }
        vHoist = Mathf.MoveTowards(vHoist, (autoUp > 0f ? Mathf.Max(A("hoist") * hoistSpeed, autoUp) : A("hoist") * hoistSpeed), 4f * dt);
        slew = Mathf.Repeat(slew + vSlew * dt, 360f);
        trolley = Mathf.Clamp(trolley + vTrolley * dt, trolleyRange.x, trolleyRange.y);
        if (trolley <= trolleyRange.x || trolley >= trolleyRange.y) vTrolley = 0f;
        float maxLen = W(towerTop).y - trolleyDrop - pos.y - hookTipDrop - minHookY;
        cableLen = Mathf.Clamp(cableLen - vHoist * dt, 2f, maxLen);
        if (cableLen <= 2f || cableLen >= maxLen) vHoist = 0f;
        if (grabRequest) { grabRequest = false; ToggleGrab(); }
    }

    public void RequestGrab() { grabRequest = true; }

    void ToggleGrab() {
        if (held != null) {
            held.held = false;
            held.Body.isKinematic = false;
            held.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            // груз продолжает двигаться так, как двигался на крюке (раскачка, подъём), а не останавливается на месте
            held.Body.linearVelocity = heldVel;
            held.Body.angularVelocity = Vector3.zero;
            held.Body.WakeUp();
            held = null;
            return;
        }
        Vector3 tip = HookTip();
        CraneLoad best = null; float bd = 1e9f, nearest = 1e9f;
        foreach (var l in CraneLoad.All) {
            Vector3 a = l.AttachWorld;
            float dh = new Vector2(a.x - tip.x, a.z - tip.z).magnitude;
            float dv = Mathf.Abs(a.y - tip.y);
            // нельзя "притянуть" груз с другого конца площадки: крюк должен висеть прямо над проушиной и быть опущен к ней
            if (dh + dv < nearest) nearest = dh + dv;
            if (dh > 0.8f || dv > 0.9f) continue;
            if (dh + dv < bd) { bd = dh + dv; best = l; }
        }
        if (best == null) {
            grabHint = nearest < 1e8f ? "Груз не подцеплен: подведите крюк (A / D, W / S) прямо над грузом и опустите его (F) к проушине" : "Нет груза, который можно зацепить";
            grabHintUntil = Time.time + 3f;
            return;
        }
        held = best;
        held.held = true;
        held.Body.isKinematic = true;
        heldRel = Quaternion.Inverse(JibQ()) * held.Body.rotation;
        heldOffset = held.Body.position - (HookTip() - held.Body.rotation * held.attachLocal);
        heldOffsetVel = Vector3.zero; heldPrev = held.Body.position; heldVel = Vector3.zero;
        held.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    protected override void SaveJoints(System.Collections.Generic.List<float> s) { s.Add(slew); s.Add(trolley); s.Add(cableLen); s.Add(vSlew); s.Add(vTrolley); s.Add(vHoist); }
    protected override void LoadJoints(float[] s, int i) { slew = s[i]; trolley = s[i + 1]; cableLen = s[i + 2]; vSlew = s[i + 3]; vTrolley = s[i + 4]; vHoist = s[i + 5]; }

    protected override void ApplyPose(bool snap) {
        Quaternion jq = JibQ();
        Vector3 tp = TrolleyPos();
        Place(jibRb, W(towerTop), jq, snap);
        Place(trolleyRb, tp, jq, snap);
        Vector3 hp = tp + Vector3.down * cableLen;
        Place(hookRb, hp, jq, snap);
        if (held != null && !Probing) {
            Quaternion q = jq * heldRel;
            if (!snap) {
                // груз подтягивается к крюку с плавным разгоном и торможением (ускорение 1.5 м/с2, не быстрее 1.2 м/с)
                float dt = Time.fixedDeltaTime, dist = heldOffset.magnitude;
                if (dist < 0.005f) { heldOffset = Vector3.zero; heldOffsetVel = Vector3.zero; }
                else {
                    float want = Mathf.Min(1.2f, Mathf.Sqrt(2f * 1.5f * dist));
                    heldOffsetVel = Vector3.MoveTowards(heldOffsetVel, -heldOffset / dist * want, 1.5f * dt);
                    Vector3 step = heldOffsetVel * dt;
                    heldOffset = step.magnitude >= dist ? Vector3.zero : heldOffset + step;
                }
            }
            Vector3 p = HookTip() - q * held.attachLocal + heldOffset;
            if (snap) held.Body.transform.SetPositionAndRotation(p, q);
            else {
                heldVel = (p - heldPrev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f); heldPrev = p;
                held.Body.MovePosition(p); held.Body.MoveRotation(q);
            }
        }
    }

    // трос: растягиваем цилиндр между тележкой и крюком (по уже интерполированным позициям)
    void LateUpdate() {
        if (cable == null) return;
        Vector3 a = trolleyRb.transform.position + Vector3.down * 0.15f;
        Vector3 b = hookRb.transform.position + Vector3.up * 0.45f;
        cable.position = (a + b) * 0.5f;
        cable.rotation = Quaternion.identity;
        cable.localScale = new Vector3(cable.localScale.x, Mathf.Max(0.05f, (a - b).magnitude * 0.5f), cable.localScale.z);
    }
}
