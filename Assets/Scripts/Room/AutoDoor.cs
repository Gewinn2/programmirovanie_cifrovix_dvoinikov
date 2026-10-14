using UnityEngine;

// Дверь, которая сама открывается, когда игрок подходит, и закрывается, когда он уходит.
// Скрипт висит на петле (hinge); center - точка в проёме, от которой считается расстояние до игрока.
public class AutoDoor : MonoBehaviour {
    public Transform center;
    public float openAngle = 90f;
    public float openDistance = 5f;
    public float closeDistance = 7f;
    public float openTime = 0.55f;

    Quaternion closedRot;
    Transform player;
    bool open;
    float t;

    public float OpenAmount { get { return t; } }

    void Awake() { closedRot = transform.localRotation; }

    void Update() {
        if (player == null) {
            var fp = Object.FindAnyObjectByType<FirstPersonController>();
            if (fp != null) player = fp.transform;
            else return;
        }
        Vector3 c = center != null ? center.position : transform.position;
        float d = Vector3.Distance(player.position, c);
        if (d < openDistance) open = true;
        else if (d > closeDistance) open = false;

        float target = open ? 1f : 0f;
        if (Mathf.Approximately(t, target)) return;
        t = Mathf.MoveTowards(t, target, Time.deltaTime / Mathf.Max(0.05f, openTime));
        transform.localRotation = closedRot * Quaternion.Euler(0f, openAngle * Mathf.SmoothStep(0f, 1f, t), 0f);
    }
}
