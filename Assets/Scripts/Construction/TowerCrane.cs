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
    Vector3 heldOffset;   // насколько груз был смещён от точки подвеса при захвате; плавно сводим к нулю, чтобы не было рывка
    bool grabRequest;
    float vSlew, vTrolley, vHoist;

    public override string Help { get { return "A / D - повернуть стрелу      W / S - тележка вперёд / назад\nR / F - поднять / опустить крюк\nПРОБЕЛ - зацепить груз под крюком / отпустить"; } }
    public override string Status() { return "Груз: " + (held != null ? held.displayName : "нет") + "      Высота крюка: " + HookTip().y.ToString("F1") + " м"; }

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
        vHoist = Mathf.MoveTowards(vHoist, A("hoist") * hoistSpeed, 4f * dt);
        slew = Mathf.Repeat(slew + vSlew * dt, 360f);
        trolley = Mathf.Clamp(trolley + vTrolley * dt, trolleyRange.x, trolleyRange.y);
        if (trolley <= trolleyRange.x || trolley >= trolleyRange.y) vTrolley = 0f;
        float maxLen = W(towerTop).y - trolleyDrop - pos.y - hookTipDrop - minHookY;
        cableLen = Mathf.Clamp(cableLen - vHoist * dt, 2f, maxLen);
        if (cableLen <= 2f || cableLen >= maxLen) vHoist = 0f;
        if (held != null) {
            // нижняя точка груза = зев крюка - (attach.y) ; не опускаем ниже земли
            float tipY = HookTip().y - held.attachLocal.y;
            if (tipY < pos.y + 0.05f) cableLen = Mathf.Max(2f, cableLen - (pos.y + 0.05f - tipY));
        }
        if (grabRequest) { grabRequest = false; ToggleGrab(); }
    }

    public void RequestGrab() { grabRequest = true; }

    void ToggleGrab() {
        if (held != null) {
            held.held = false;
            held.Body.isKinematic = false;
            held.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            held.Body.linearVelocity = Vector3.zero;
            held.Body.angularVelocity = Vector3.zero;
            held.Body.WakeUp();
            held = null;
            return;
        }
        Vector3 tip = HookTip();
        CraneLoad best = null; float bd = 1e9f;
        foreach (var l in CraneLoad.All) {
            Vector3 a = l.AttachWorld;
            float dh = new Vector2(a.x - tip.x, a.z - tip.z).magnitude;
            float dv = Mathf.Abs(a.y - tip.y);
            if (dh > 2.4f || dv > 2.2f) continue;
            if (dh + dv < bd) { bd = dh + dv; best = l; }
        }
        if (best == null) return;
        held = best;
        held.held = true;
        held.Body.isKinematic = true;
        heldRel = Quaternion.Inverse(JibQ()) * held.Body.rotation;
        heldOffset = held.Body.position - (HookTip() - held.Body.rotation * held.attachLocal);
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
            heldOffset = Vector3.MoveTowards(heldOffset, Vector3.zero, 1.2f * Time.fixedDeltaTime);
            Vector3 p = HookTip() - q * held.attachLocal + heldOffset;
            if (snap) held.Body.transform.SetPositionAndRotation(p, q);
            else { held.Body.MovePosition(p); held.Body.MoveRotation(q); }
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
