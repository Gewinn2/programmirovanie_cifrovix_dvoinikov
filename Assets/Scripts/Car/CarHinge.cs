using UnityEngine;

// Откидная часть кузова на петле: капот, багажник, дверь. Скрипт висит на петле, сама панель (с коллайдером) - дочерний объект.
// E по панели - открыть/закрыть. Открывается плавно (пружина), поэтому не дёргается, если нажать E снова на полпути.
public class CarHinge : Interactable {
    public string label = "капот";
    public Vector3 axis = Vector3.right;     // ось поворота в системе петли
    public float openAngle = -62f;
    public float openTime = 0.7f;
    public bool isOpen;
    public bool interactive = true;           // у двери водителя E - это "сесть", поэтому там интерактивность у машины

    Quaternion closedRot;
    float t, vel;
    float autoCloseAt = -1f;
    bool ready;

    public float OpenAmount { get { return t; } }
    public bool IsOpenEnough { get { return t > 0.5f; } }

    void Awake() { Init(); }

    void Init() {
        if (ready) return;
        closedRot = transform.localRotation;
        t = isOpen ? 1f : 0f;
        ready = true;
        Apply();
    }

    void Update() { Tick(Time.deltaTime); }

    // отдельно от Update, чтобы автотесты могли крутить время вручную
    public void Tick(float dt) {
        Init();
        if (autoCloseAt >= 0f) {
            autoCloseAt -= dt;
            if (autoCloseAt < 0f) { isOpen = false; autoCloseAt = -1f; }
        }
        float target = isOpen ? 1f : 0f;
        if (Mathf.Abs(t - target) < 0.0005f && Mathf.Abs(vel) < 0.001f) { t = target; Apply(); return; }
        t = Mathf.SmoothDamp(t, target, ref vel, openTime * 0.5f, Mathf.Infinity, dt);
        t = Mathf.Clamp01(t);
        Apply();
    }

    void Apply() { transform.localRotation = closedRot * Quaternion.AngleAxis(openAngle * t, axis); }

    public void Toggle() {
        isOpen = !isOpen; autoCloseAt = -1f;
        var a = GetComponentInParent<CarAudio>();
        if (a != null) a.PlayDoor();
    }

    // открыть на время (дверь при посадке и высадке)
    public void Pulse(float seconds) {
        isOpen = true; autoCloseAt = seconds;
        var a = GetComponentInParent<CarAudio>();
        if (a != null) a.PlayDoor();
    }

    // у неинтерактивной панели (дверь водителя) E делает то же, что на всей машине: садится за руль
    Interactable Owner { get { return transform.parent != null ? transform.parent.GetComponentInParent<Interactable>() : null; } }

    public override string Prompt {
        get {
            if (interactive) return (isOpen ? "E - закрыть " : "E - открыть ") + label;
            var o = Owner; return o != null ? o.Prompt : "";
        }
    }

    public override void Interact(PlayerInteractor who) {
        if (interactive) { Toggle(); return; }
        var o = Owner; if (o != null) o.Interact(who);
    }
}
