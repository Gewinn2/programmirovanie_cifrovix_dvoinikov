using UnityEngine;

// Предмет, который можно взять в руки (E), переносить и бросить (ЛКМ). Тяжёлая мебель сюда не относится: её двигают, толкая.
[RequireComponent(typeof(Rigidbody))]
public class Pickable : Interactable {
    public string displayName = "предмет";
    // если предмет лежит в шкафу за дверцей, взять его можно только при открытой дверце
    public DoorOpenable gate;

    public Rigidbody Body { get; private set; }

    void Awake() { Body = GetComponent<Rigidbody>(); }

    public bool Reachable { get { return gate == null || gate.IsOpenEnough; } }

    public override string Prompt {
        get { return Reachable ? "E - взять: " + displayName : "Сначала откройте дверцу"; }
    }

    public override void Interact(PlayerInteractor who) {
        if (!Reachable) { who.Say("Сначала откройте дверцу"); return; }
        who.PickUp(this);
    }
}
