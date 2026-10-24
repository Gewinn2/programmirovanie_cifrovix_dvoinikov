using UnityEngine;
using UnityEngine.InputSystem;

// Игрок садится в технику (E), камера уходит за машину, управление берёт на себя машина. Ещё раз E - выйти.
// Создаётся один раз при первой посадке.
public class MachineOperator : MonoBehaviour {
    static MachineOperator inst;
    public static Machine Current { get { return inst != null ? inst.cur : null; } }

    Machine cur;
    PlayerInteractor who;
    FirstPersonController fpc;
    CharacterController cc;
    Camera cam;
    Transform camPivot;
    float yawOff, pitch = 22f, zoom = 1f;
    GUIStyle style;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { inst = null; }

    public static void Enter(Machine m, PlayerInteractor player) {
        if (m.driven) return;
        if (inst == null) {
            var g = new GameObject("MachineOperator");
            inst = g.AddComponent<MachineOperator>();
        }
        inst.Begin(m, player);
    }

    void Begin(Machine m, PlayerInteractor player) {
        if (cur != null) return;
        who = player;
        if (who.IsHolding) who.Drop(Vector3.zero);
        fpc = who.GetComponent<FirstPersonController>();
        cc = who.GetComponent<CharacterController>();
        cam = who.cam;
        camPivot = cam.transform.parent;
        who.enabled = false;
        if (fpc != null) fpc.enabled = false;
        cc.enabled = false;
        cur = m;
        m.driven = true;
        yawOff = 0f; pitch = 22f; zoom = 1f;
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
    }

    void Leave() {
        if (cur == null) return;
        Vector3 exit = cur.ExitPoint();
        // ставим игрока на землю у машины
        exit.y = 0f;
        var hits = Physics.RaycastAll(exit + Vector3.up * 30f, Vector3.down, 60f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; float gy = cur.Position.y;
        foreach (var h in hits) {
            if (h.collider.GetComponentInParent<Machine>() != null) continue;
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue;
            if (h.distance < best) { best = h.distance; gy = h.point.y; }
        }
        var pt = who.transform;
        pt.position = new Vector3(exit.x, gy + 0.1f, exit.z);
        Vector3 look = cur.Position - pt.position; look.y = 0f;
        if (look.sqrMagnitude > 0.01f) pt.rotation = Quaternion.LookRotation(look);
        cam.transform.localPosition = Vector3.zero;
        cam.transform.localRotation = Quaternion.identity;
        cc.enabled = true;
        if (fpc != null) fpc.enabled = true;
        who.enabled = true;
        cur.driven = false;
        cur = null;
    }

    void Update() {
        if (cur == null) return;
        var kb = Keyboard.current; var mouse = Mouse.current;
        if (kb == null) return;
        if (kb.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) {
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        }
        bool active = Cursor.lockState == CursorLockMode.Locked;
        if (active && kb.eKey.wasPressedThisFrame) { Leave(); return; }
        if (active && mouse != null) {
            Vector2 d = mouse.delta.ReadValue() * 0.12f;
            yawOff += d.x;
            pitch = Mathf.Clamp(pitch - d.y, 3f, 80f);
            zoom = Mathf.Clamp(zoom - mouse.scroll.ReadValue().y * 0.0015f, 0.5f, 2.2f);
        }
        if (active && !cur.testInput) cur.ReadKeys(kb);
    }

    void LateUpdate() {
        if (cur == null) return;
        who.transform.position = cur.Position + Vector3.up * 0.5f; // игрок "внутри" машины, чтобы остальные скрипты видели его рядом
        Quaternion rot = Quaternion.Euler(pitch, cur.CameraYaw() + yawOff, 0f);
        Vector3 target = cur.CameraTarget();
        Vector3 p = target - rot * Vector3.forward * (cur.cameraDistance * zoom);
        if (p.y < 0.4f) p.y = 0.4f;
        cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(target - p, Vector3.up));
    }

    void OnGUI() {
        if (cur == null) return;
        int w = Screen.width, h = Screen.height;
        if (style == null) style = new GUIStyle(GUI.skin.label);
        style.fontSize = Mathf.Max(12, h / 45);
        style.alignment = TextAnchor.UpperLeft;
        string text = cur.machineName + "\n" + cur.Help + "\nE - выйти из техники    Мышь - осмотр, колесо - масштаб";
        string st = cur.Status();
        if (!string.IsNullOrEmpty(st)) text += "\n\n" + st;
        foreach (var z in ZoneCounter.All) if (z.showInHud) text += "\n" + z.label + ": " + z.Count;
        Draw(new Rect(w * 0.012f, h * 0.02f, w * 0.55f, h * 0.6f), text);
        float s = Mathf.Max(3f, h * 0.005f);
        GUI.color = new Color(1f, 1f, 1f, 0.5f);
        GUI.DrawTexture(new Rect(w * 0.5f - s * 0.5f, h * 0.5f - s * 0.5f, s, s), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void Draw(Rect r, string t) {
        style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), t, style);
        style.normal.textColor = Color.white;
        GUI.Label(r, t, style);
    }
}
