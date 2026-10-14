using UnityEngine;

// Портал: игрок, коснувшийся его объёма, переносится в точку exitPoint.
// Ось forward портала смотрит в сторону, откуда к нему подходят; exitPoint ставят перед парным порталом
// (его forward = направление взгляда игрока после перемещения).
[RequireComponent(typeof(BoxCollider))]
public class Portal : MonoBehaviour {
    public Transform exitPoint;
    public Color flashColor = new Color(1f, 0.6f, 0.2f);
    public float cooldown = 1.0f;

    static float lastUse = -100f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { lastUse = -100f; }

    void Reset() { GetComponent<BoxCollider>().isTrigger = true; }

    void OnTriggerEnter(Collider other) {
        if (exitPoint == null) return;
        var cc = other.GetComponent<CharacterController>();
        if (cc == null) return;
        if (Time.unscaledTime - lastUse < cooldown) return;
        lastUse = Time.unscaledTime;

        cc.enabled = false;
        cc.transform.SetPositionAndRotation(exitPoint.position + Vector3.up * 0.05f, Quaternion.Euler(0f, exitPoint.eulerAngles.y, 0f));
        cc.enabled = true;
        Physics.SyncTransforms();

        var pi = cc.GetComponent<PlayerInteractor>();
        if (pi != null) pi.OnTeleported(flashColor);
    }
}
