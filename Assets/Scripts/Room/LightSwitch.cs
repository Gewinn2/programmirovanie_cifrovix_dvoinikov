using UnityEngine;

// Выключатель: плавно гасит/включает группу ламп, свечение абажуров и поворачивает рычажок.
public class LightSwitch : Interactable {
    public string label = "свет";
    public Light[] lights;
    public Renderer[] glowRenderers;
    public Color glowColor = new Color(1f, 0.8f, 0.5f) * 1.6f;
    public Transform lever;
    public float leverAngleOn = -22f;
    public float leverAngleOff = 22f;
    public bool isOn = true;
    public float fadeTime = 0.25f;

    float[] baseIntensity;
    Material[] glowMats;
    float level;
    static AudioClip clickClip;

    public float Level { get { return level; } }

    void Awake() {
        baseIntensity = new float[lights != null ? lights.Length : 0];
        for (int i = 0; i < baseIntensity.Length; i++) baseIntensity[i] = lights[i].intensity;
        glowMats = new Material[glowRenderers != null ? glowRenderers.Length : 0];
        for (int i = 0; i < glowMats.Length; i++) {
            glowMats[i] = glowRenderers[i].material;
            glowMats[i].EnableKeyword("_EMISSION");
        }
        level = isOn ? 1f : 0f;
        Apply();
    }

    void Update() {
        float target = isOn ? 1f : 0f;
        if (Mathf.Approximately(level, target)) return;
        level = Mathf.MoveTowards(level, target, Time.deltaTime / Mathf.Max(0.01f, fadeTime));
        Apply();
    }

    void Apply() {
        for (int i = 0; i < baseIntensity.Length; i++) {
            lights[i].intensity = baseIntensity[i] * level;
            lights[i].enabled = level > 0.001f;
        }
        for (int i = 0; i < glowMats.Length; i++) glowMats[i].SetColor("_EmissionColor", glowColor * level);
        if (lever != null) lever.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(leverAngleOff, leverAngleOn, level));
    }

    public override string Prompt { get { return (isOn ? "E - выключить " : "E - включить ") + label; } }

    public override void Interact(PlayerInteractor who) {
        isOn = !isOn;
        AudioSource.PlayClipAtPoint(Click(), transform.position, 0.8f);
    }

    static AudioClip Click() {
        if (clickClip == null) {
            int n = (int)(44100 * 0.06f);
            var data = new float[n];
            var rnd = new System.Random(3);
            for (int i = 0; i < n; i++) data[i] = ((float)rnd.NextDouble() * 2f - 1f) * Mathf.Exp(-i / (44100f * 0.007f));
            clickClip = AudioClip.Create("switch_click", n, 1, 44100, false);
            clickClip.SetData(data, 0);
        }
        return clickClip;
    }
}
