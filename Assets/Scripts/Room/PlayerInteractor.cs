using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Взаимодействие игрока с комнатой:
//  - E по предмету - взять в руки, E ещё раз - положить, ЛКМ - бросить;
//  - E по выключателю / дверце - использовать;
//  - мебель (столы, стулья) сдвигается, если в неё упереться (CharacterController сам не двигает Rigidbody).
[RequireComponent(typeof(CharacterController))]
public class PlayerInteractor : MonoBehaviour {
    public Camera cam;
    public float reach = 3f;
    public float holdDistance = 0.7f;      // как далеко от камеры держим мелкий предмет (крупные - чуть дальше)
    public Vector2 handOffset = new Vector2(0.22f, -0.2f); // вправо и вниз от центра взгляда: "в руке", а не посреди экрана
    public float throwSpeed = 7f;
    public float maxPickMass = 6f;
    public float pushAccel = 6f;

    CharacterController cc;
    Rigidbody held;
    Collider[] heldCols;
    bool heldGravity;
    float heldDist;
    float heldYaw;     // поворот предмета относительно взгляда игрока в момент, когда его взяли
    Interactable target;
    string hint = "";
    string message = "";
    float messageUntil;
    float flash;
    Color flashColor = Color.white;
    GUIStyle style;
    readonly Dictionary<Rigidbody, Vector3> pushes = new Dictionary<Rigidbody, Vector3>();

    public bool IsHolding { get { return held != null; } }
    public Rigidbody Held { get { return held; } }
    public Interactable Target { get { return target; } }

    void Awake() {
        cc = GetComponent<CharacterController>();
        if (cam == null) cam = GetComponentInChildren<Camera>();
    }

    void Update() {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || cam == null) return;
        bool active = Cursor.lockState == CursorLockMode.Locked;

        target = null;
        hint = "";
        if (held != null) {
            hint = "E - положить      ЛКМ - бросить";
            if (active) {
                if (kb.eKey.wasPressedThisFrame) Drop(Vector3.zero);
                else if (mouse != null && mouse.leftButton.wasPressedThisFrame) Drop(cam.transform.forward * throwSpeed);
            }
        } else {
            if (Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, reach, ~0, QueryTriggerInteraction.Ignore)) {
                target = hit.collider.GetComponentInParent<Interactable>();
                if (target != null) hint = target.Prompt;
            }
            if (active && target != null && kb.eKey.wasPressedThisFrame) target.Interact(this);
        }
        if (flash > 0f) flash = Mathf.Max(0f, flash - Time.unscaledDeltaTime * 2.2f);
    }

    void FixedUpdate() {
        // толкание мебели: скорость тела плавно тянется к скорости толчка (раз за физический шаг)
        foreach (var kv in pushes) {
            var b = kv.Key;
            if (b == null || b.isKinematic) continue;
            Vector3 v = b.linearVelocity;
            Vector3 hv = Vector3.MoveTowards(new Vector3(v.x, 0f, v.z), kv.Value, pushAccel * Time.fixedDeltaTime);
            b.linearVelocity = new Vector3(hv.x, v.y, hv.z);
        }
        pushes.Clear();

        if (held == null) return;
        Vector3 toTarget = HoldPoint() - held.position;
        if (toTarget.magnitude > 3f) { Drop(Vector3.zero); return; }
        held.linearVelocity = Vector3.ClampMagnitude(toTarget * 14f, 14f);
        // предмет в руке держится прямо (не кувыркается), сохраняя взятую сторону к игроку
        held.angularVelocity = Vector3.zero;
        held.MoveRotation(Quaternion.Slerp(held.rotation, Quaternion.Euler(0f, cam.transform.eulerAngles.y + heldYaw, 0f), 0.25f));
    }

    // точка у "правой руки": чуть правее и ниже линии взгляда; если впереди стена - предмет подтягивается ближе
    Vector3 HoldPoint() {
        Transform c = cam.transform;
        float dist = heldDist;
        var hits = Physics.RaycastAll(c.position, c.forward, heldDist + 0.3f, ~0, QueryTriggerInteraction.Ignore);
        foreach (var h in hits) {
            if (h.collider.attachedRigidbody == held) continue;
            dist = Mathf.Min(dist, h.distance - 0.25f);
        }
        dist = Mathf.Max(dist, 0.45f);
        float k = dist / heldDist;
        return c.position + c.forward * dist + c.right * (handOffset.x * k) + c.up * (handOffset.y * k);
    }

    public void PickUp(Pickable p) {
        if (held != null) return;
        if (p.Body.mass > maxPickMass) { Say("Слишком тяжело"); return; }
        if (p.Body.isKinematic) {
            // предмет был закреплён (например, запаска в багажнике машины): отцепляем от машины и делаем динамическим
            p.Body.transform.SetParent(null, true);
            p.Body.isKinematic = false;
            p.Body.useGravity = true;
            p.Body.linearVelocity = Vector3.zero;
            p.Body.angularVelocity = Vector3.zero;
        }
        held = p.Body;
        heldGravity = held.useGravity;
        held.useGravity = false;
        held.WakeUp();
        heldCols = held.GetComponentsInChildren<Collider>();
        foreach (var c in heldCols) Physics.IgnoreCollision(c, cc, true);
        // крупный предмет держим чуть дальше, чтобы он не лез в камеру
        float size = 0f;
        foreach (var r in held.GetComponentsInChildren<Renderer>()) size = Mathf.Max(size, r.bounds.extents.magnitude);
        heldYaw = Mathf.DeltaAngle(cam.transform.eulerAngles.y, held.rotation.eulerAngles.y);
        heldDist = Mathf.Clamp(holdDistance + size * 0.8f, holdDistance, 1.2f);
    }

    public void Drop(Vector3 velocity) {
        if (held == null) return;
        held.useGravity = heldGravity;
        foreach (var c in heldCols) if (c != null) Physics.IgnoreCollision(c, cc, false);
        held.linearVelocity = velocity;
        held.WakeUp();
        held = null;
        heldCols = null;
    }

    // Портал перенёс игрока: предмет в руках переносим вместе с ним
    public void OnTeleported(Color c) {
        flash = 1f;
        flashColor = c;
        if (held != null) {
            held.position = HoldPoint();
            held.linearVelocity = Vector3.zero;
            held.angularVelocity = Vector3.zero;
        }
    }

    public void Say(string s) { message = s; messageUntil = Time.unscaledTime + 1.5f; }

    // Толкаем мебель: скорость зависит от массы (стол ~20 кг едет медленно, лёгкие предметы - почти как идёт игрок)
    void OnControllerColliderHit(ControllerColliderHit hit) {
        var body = hit.collider.attachedRigidbody;
        if (body == null || body.isKinematic || body == held) return;
        if (hit.moveDirection.y < -0.3f) return;
        Vector3 dir = hit.moveDirection; dir.y = 0f;
        if (dir.sqrMagnitude < 1e-4f) return;
        dir.Normalize();
        float speed = Mathf.Clamp(40f / (body.mass + 6f), 0.8f, 3.5f);
        pushes[body] = dir * speed;
    }

    void OnGUI() {
        if (cam == null) return;
        int w = Screen.width, h = Screen.height;
        if (flash > 0f) {
            var c = flashColor; c.a = flash * 0.85f;
            GUI.color = c;
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
        }
        float s = Mathf.Max(4f, h * 0.007f);
        GUI.color = (target != null || held != null) ? new Color(1f, 0.85f, 0.3f, 0.95f) : new Color(1f, 1f, 1f, 0.65f);
        GUI.DrawTexture(new Rect(w * 0.5f - s * 0.5f, h * 0.5f - s * 0.5f, s, s), Texture2D.whiteTexture);
        GUI.color = Color.white;

        if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
        style.fontSize = Mathf.Max(14, h / 36);
        if (RoomZone.Contains(transform.position + Vector3.up)) {
            var hs = new GUIStyle(style) { alignment = TextAnchor.UpperLeft, fontSize = Mathf.Max(12, h / 45) };
            string help = "E (смотря на предмет) - взять, открыть дверь или дверцу,\nвключить свет и вентилятор, поднять или опустить жалюзи\nЛКМ - бросить предмет в руках";
            hs.normal.textColor = Color.black;
            GUI.Label(new Rect(w * 0.012f + 2, h * 0.02f + 2, w * 0.5f, h * 0.2f), help, hs);
            hs.normal.textColor = new Color(1f, 1f, 1f, 0.9f);
            GUI.Label(new Rect(w * 0.012f, h * 0.02f, w * 0.5f, h * 0.2f), help, hs);
        }
        string text = Time.unscaledTime < messageUntil ? message : hint;
        if (!string.IsNullOrEmpty(text)) {
            var r = new Rect(0, h * 0.56f, w, h * 0.06f);
            style.normal.textColor = Color.black;
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
            style.normal.textColor = Color.white;
            GUI.Label(r, text, style);
        }
    }
}
