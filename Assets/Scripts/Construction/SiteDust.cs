using UnityEngine;

// Пыль на стройплощадке: одна общая система частиц, в которую всё остальное "выплёвывает" облачка (SiteDust.Puff).
// Создаётся при первом облачке, ничего в сцене настраивать не нужно.
public static class SiteDust {
    static ParticleSystem ps;
    static float windowStart;
    static int windowCount;

    public static readonly Color Soil = new Color(0.55f, 0.43f, 0.28f, 0.30f);
    public static readonly Color Stone = new Color(0.62f, 0.62f, 0.60f, 0.26f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { ps = null; windowCount = 0; }

    // count - сколько частиц, size - размер облачка в метрах (начальный; оно растёт и тает)
    public static void Puff(Vector3 pos, int count, float size, Color tint) {
        if (!Application.isPlaying) return;
        // не больше ~60 облачков в секунду на всю сцену, иначе осыпающаяся куча превратится в туман
        if (Time.time - windowStart > 1f) { windowStart = Time.time; windowCount = 0; }
        if (windowCount >= 60) return;
        windowCount++;
        if (ps == null && !Create()) return;
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++) {
            ep.position = pos + Random.insideUnitSphere * size * 0.35f;
            ep.velocity = new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(0.25f, 0.8f), Random.Range(-0.35f, 0.35f));
            ep.startSize = size * Random.Range(0.7f, 1.3f);
            ep.startLifetime = Random.Range(1.6f, 2.8f);
            ep.startColor = tint;
            ep.rotation = Random.Range(0f, 360f);
            ps.Emit(ep, 1);
        }
    }

    static bool Create() {
        var go = new GameObject("SiteDust");
        ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 600; main.gravityModifier = -0.02f;
        var em = ps.emission; em.enabled = false;
        var sh = ps.shape; sh.enabled = false;
        // облачко растёт и растворяется
        var sol = ps.sizeOverLifetime; sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(1f, 1.6f)));
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        var sh2 = Shader.Find("Sprites/Default");
        if (sh2 == null) { Object.Destroy(go); ps = null; return false; }
        var mat = new Material(sh2) { mainTexture = SoftCircle() };
        r.sharedMaterial = mat;
        ps.Play();
        return true;
    }

    static Texture2D SoftCircle() {
        const int n = 64;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++) {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        t.Apply();
        return t;
    }

    public static int Alive { get { return ps != null ? ps.particleCount : 0; } }
}
