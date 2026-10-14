using UnityEngine;

// Дверца шкафа: E открывает/закрывает. Скрипт висит на петле (hinge), створка - её дочерний объект.
public class DoorOpenable : Interactable {
    public string label = "шкаф";
    public float openAngle = -100f;
    public float openTime = 0.6f;
    public bool isOpen;

    Quaternion closedRot;
    float t;

    void Awake() {
        closedRot = transform.localRotation;
        t = isOpen ? 1f : 0f;
        Apply();
    }

    void Update() {
        float target = isOpen ? 1f : 0f;
        if (Mathf.Approximately(t, target)) return;
        t = Mathf.MoveTowards(t, target, Time.deltaTime / Mathf.Max(0.05f, openTime));
        Apply();
    }

    void Apply() {
        transform.localRotation = closedRot * Quaternion.Euler(0f, openAngle * Mathf.SmoothStep(0f, 1f, t), 0f);
    }

    public override string Prompt { get { return (isOpen ? "E - закрыть " : "E - открыть ") + label; } }

    public override void Interact(PlayerInteractor who) { isOpen = !isOpen; }
}
