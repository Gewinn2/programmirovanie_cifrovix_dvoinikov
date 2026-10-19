using UnityEngine;

// Дверь / дверца шкафа на петле. Открывается и закрывается кнопкой E (нужно смотреть на неё).
// Скрипт висит на петле (hinge), створка - её дочерний объект с коллайдером: пока дверца закрыта, она физически не пускает ни игрока, ни руку к предметам внутри.
public class DoorOpenable : Interactable {
    public string label = "дверь";
    public float openAngle = -100f;
    public float openTime = 0.6f;
    public bool isOpen;

    Quaternion closedRot;
    float t;

    public float OpenAmount { get { return t; } }
    // дверцу считаем открытой, когда она отошла достаточно, чтобы пролезла рука
    public bool IsOpenEnough { get { return t > 0.5f; } }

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

    public void Toggle() { isOpen = !isOpen; }

    public override string Prompt { get { return (isOpen ? "E - закрыть " : "E - открыть ") + label; } }

    public override void Interact(PlayerInteractor who) { Toggle(); }
}
