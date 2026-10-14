using UnityEngine;

// Предмет, который можно взять в руки (E), переносить и бросить (ЛКМ). Тяжёлая мебель сюда не относится: её двигают, толкая.
[RequireComponent(typeof(Rigidbody))]
public class Pickable : Interactable {
    public string displayName = "предмет";

    public Rigidbody Body { get; private set; }

    void Awake() { Body = GetComponent<Rigidbody>(); }

    public override string Prompt { get { return "E - взять: " + displayName; } }

    public override void Interact(PlayerInteractor who) { who.PickUp(this); }
}
