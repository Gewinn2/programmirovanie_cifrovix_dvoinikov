using UnityEngine;

// Всё, с чем игрок взаимодействует кнопкой E (смотрит на объект на расстоянии вытянутой руки).
public abstract class Interactable : MonoBehaviour {
    public abstract string Prompt { get; }
    public abstract void Interact(PlayerInteractor who);
}
