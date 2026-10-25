using UnityEngine;
using UnityEngine.InputSystem;

// Бульдозер: гусеничный ход (W/S - вперёд/назад, A/D - поворот) и отвал (R - поднять, F - опустить).
// Отвал - отдельное кинематическое тело с коллайдерами (щит + боковые щёчки), он сдвигает камни, кирпичи и грунт, лежащие на земле.
public class Bulldozer : Machine {
    public Vector3 bladePivot = new Vector3(0f, 0.75f, 0.9f);
    public float maxSpeed = 3.5f;
    public float turnRate = 50f;
    public float bladeMax = 24f;      // на сколько градусов можно поднять отвал
    public float bladeSpeed = 22f;
    Rigidbody bodyRb, bladeRb;
    Transform[] tracks;
    float bladeAng;                    // 0 - отвал лежит на земле

    public override string Help { get { return "W / S - вперёд / назад      A / D - поворот\nR - поднять отвал      F - опустить отвал"; } }
    public override string Status() { return "Отвал: " + Mathf.RoundToInt(100f * bladeAng / bladeMax) + "% поднят"; }

    public override void ReadKeys(Keyboard kb) {
        Set("drive", K(kb.wKey, kb.sKey));
        Set("steer", K(kb.dKey, kb.aKey));
        Set("blade", K(kb.rKey, kb.fKey));
    }

    protected override void Awake() {
        base.Awake();
        bodyRb = transform.Find("Body").GetComponent<Rigidbody>();
        bladeRb = transform.Find("Blade").GetComponent<Rigidbody>();
    }

    protected override void Step(float dt) {
        DriveGround(A("drive"), A("steer"), dt, true, maxSpeed, 3f, turnRate);
        bladeAng = Mathf.Clamp(bladeAng + A("blade") * bladeSpeed * dt, 0f, bladeMax);
    }

    protected override Vector3[] GroundContacts() { return new[] { new Vector3(-1.05f, 0f, 0f), new Vector3(1.05f, 0f, 0f) }; }
    protected override float MarkWidth { get { return 0.85f; } }

    protected override void SaveJoints(System.Collections.Generic.List<float> s) { s.Add(bladeAng); }
    protected override void LoadJoints(float[] s, int i) { bladeAng = s[i]; }

    protected override void ApplyPose(bool snap) {
        Place(bodyRb, W(Vector3.zero), FQ, snap);
        Place(bladeRb, W(bladePivot), FQ * Quaternion.Euler(-bladeAng, 0f, 0f), snap);
    }
}
