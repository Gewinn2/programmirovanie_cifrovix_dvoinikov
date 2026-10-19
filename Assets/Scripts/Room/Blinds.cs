using UnityEngine;

// Жалюзи на окне. Механизм из двух движений: пластины поворачиваются (закрыто - почти вертикально и перекрывают друг друга)
// и вся стопка поднимается к верхней планке (открыто). Управляются кнопкой E (смотреть на жалюзи).
public class Blinds : Interactable {
    public Transform[] slats;
    public Transform bottomRail;
    public float top = 2.2f;
    public float spacing = 0.07f;
    public float closedTilt = 70f;
    public float compress = 0.12f;      // во сколько раз стопка сжата, когда жалюзи подняты
    public float travelTime = 1.3f;
    public bool startClosed;
    public Light[] lights;              // солнечный и небесный свет из окна слабеют, когда жалюзи закрыты
    public float closedLightFactor = 0.2f;

    float t;                            // 0 - открыто, 1 - закрыто
    bool wantClosed;
    float[] lightBase;

    public float Closed01 { get { return t; } }
    public bool WantClosed { get { return wantClosed; } }

    void Awake() {
        wantClosed = startClosed;
        t = startClosed ? 1f : 0f;
        lightBase = new float[lights != null ? lights.Length : 0];
        for (int i = 0; i < lightBase.Length; i++) lightBase[i] = lights[i].intensity;
        Apply();
    }

    void Update() {
        float target = wantClosed ? 1f : 0f;
        if (Mathf.Approximately(t, target)) return;
        t = Mathf.MoveTowards(t, target, Time.deltaTime / Mathf.Max(0.1f, travelTime));
        Apply();
    }

    void Apply() {
        float s = Mathf.SmoothStep(0f, 1f, t);
        float step = spacing * Mathf.Lerp(compress, 1f, s);
        Quaternion tilt = Quaternion.Euler(closedTilt * s, 0f, 0f);
        float lastY = top;
        for (int i = 0; i < slats.Length; i++) {
            lastY = top - i * step;
            slats[i].localPosition = new Vector3(0f, lastY, 0f);
            slats[i].localRotation = tilt;
        }
        if (bottomRail != null) bottomRail.localPosition = new Vector3(0f, lastY - 0.04f, 0f);
        for (int i = 0; i < lightBase.Length; i++) lights[i].intensity = lightBase[i] * Mathf.Lerp(1f, closedLightFactor, s);
    }

    public void Toggle() { wantClosed = !wantClosed; }

    public override string Prompt { get { return (wantClosed ? "E - открыть жалюзи" : "E - закрыть жалюзи"); } }

    public override void Interact(PlayerInteractor who) { Toggle(); }
}
