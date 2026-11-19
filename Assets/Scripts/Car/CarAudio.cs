using UnityEngine;

// Процедурный звук седана (файлов не требует — клипы синтезируются в коде):
//  - двигатель: закольцованная петля с гармониками, высота тона растёт с оборотами, громкость — когда заведён;
//  - дорога: низкочастотный рокот, громкость растёт со скоростью;
//  - хлопок двери/капота/багажника: короткий глухой "тук".
public class CarAudio : MonoBehaviour {
    public float rpm;          // задаёт SedanCar
    public bool engineOn;      // задаёт SedanCar (сырой флаг: звук слышен и во время прокрутки стартёром)
    public float speed;        // м/с

    public AudioSource engine, road, fx;
    AudioClip engineClip, roadClip, doorClip;
    float engineVol, roadVol;

    void Awake() {
        if (engine == null) engine = gameObject.AddComponent<AudioSource>();
        if (road == null) road = gameObject.AddComponent<AudioSource>();
        if (fx == null) fx = gameObject.AddComponent<AudioSource>();

        engine.loop = true; engine.playOnAwake = false; engine.spatialBlend = 1f;
        engine.minDistance = 3f; engine.maxDistance = 80f; engine.rolloffMode = AudioRolloffMode.Logarithmic;
        road.loop = true; road.playOnAwake = false; road.spatialBlend = 1f;
        road.minDistance = 3f; road.maxDistance = 60f; road.rolloffMode = AudioRolloffMode.Logarithmic;
        fx.loop = false; fx.playOnAwake = false; fx.spatialBlend = 1f;
        fx.minDistance = 2f; fx.maxDistance = 40f;

        engineClip = MakeEngineClip();
        roadClip = MakeRoadClip();
        doorClip = MakeDoorClip();
        engine.clip = engineClip;
        road.clip = roadClip;
        if (Application.isPlaying) { engine.Play(); road.Play(); }
        engineVol = roadVol = 0f;
    }

    void Update() { Tick(Time.deltaTime); }

    // отдельно от Update, чтобы автотесты могли крутить время вручную
    public void Tick(float dt) {
        float targetEngine = engineOn ? 0.5f + Mathf.Clamp01(rpm / 6200f) * 0.3f : 0f;
        engineVol = Mathf.MoveTowards(engineVol, targetEngine, dt * 2.5f);
        engine.volume = engineVol;
        // высота растёт с оборотами (сжато: холостой ~0.8, максимум ~2.6)
        engine.pitch = Mathf.Clamp(0.8f + Mathf.Max(0f, rpm - 800f) / 2200f, 0.8f, 2.6f);

        float targetRoad = Mathf.Clamp01(Mathf.Abs(speed) / 28f) * 0.45f;
        roadVol = Mathf.MoveTowards(roadVol, targetRoad, dt * 3f);
        road.volume = roadVol;
        road.pitch = 0.85f + Mathf.Clamp01(Mathf.Abs(speed) / 28f) * 0.45f;
    }

    public void PlayDoor() {
        if (fx != null && doorClip != null) fx.PlayOneShot(doorClip, 1f);
    }

    // ---- синтез клипов (частоты подобраны делителями 44100, чтобы петля была бесшовной)

    AudioClip MakeEngineClip() {
        int rate = 44100, n = rate; // 1 с
        var d = new float[n];
        var r = new System.Random(1234);
        float[] f = { 35f, 70f, 105f, 140f, 175f };   // гармоники "вспышек" (35 Гц * 30 = ~1050 об/мин базово)
        float[] a = { 0.55f, 0.30f, 0.20f, 0.13f, 0.08f };
        for (int i = 0; i < n; i++) {
            float t = i / (float)rate;
            float s = 0f;
            for (int k = 0; k < f.Length; k++) s += a[k] * Mathf.Sin(Mathf.PI * 2f * f[k] * t);
            s += 0.30f * Mathf.Sin(Mathf.PI * 2f * 7f * t);    // низкий гул
            s += 0.12f * Mathf.Sin(Mathf.PI * 2f * 14f * t);
            s += (float)(r.NextDouble() * 2.0 - 1.0) * 0.02f;  // лёгкий шум
            d[i] = Mathf.Clamp(s, -1f, 1f) * 0.55f;
        }
        CrossfadeLoop(d);
        return MakeClip("engine", d, rate);
    }

    AudioClip MakeRoadClip() {
        int rate = 44100, n = rate;
        var d = new float[n];
        var r = new System.Random(99);
        for (int i = 0; i < n; i++) {
            float t = i / (float)rate;
            float s = 0.4f * Mathf.Sin(Mathf.PI * 2f * 20f * t)
                    + 0.25f * Mathf.Sin(Mathf.PI * 2f * 30f * t)
                    + 0.15f * Mathf.Sin(Mathf.PI * 2f * 42f * t);
            s += (float)(r.NextDouble() * 2.0 - 1.0) * 0.05f;
            d[i] = s;
        }
        CrossfadeLoop(d);
        return MakeClip("road", d, rate);
    }

    AudioClip MakeDoorClip() {
        int rate = 44100, dur = (int)(rate * 0.3f);
        var d = new float[dur];
        var r = new System.Random(7);
        for (int i = 0; i < dur; i++) {
            float t = i / (float)rate;
            float env = Mathf.Exp(-t * 22f);
            float s = 0.6f * Mathf.Sin(Mathf.PI * 2f * 80f * t)
                    + 0.35f * Mathf.Sin(Mathf.PI * 2f * 150f * t)
                    + (float)(r.NextDouble() * 2.0 - 1.0) * 0.25f;
            d[i] = s * env;
        }
        return MakeClip("door", d, rate);
    }

    // сгладить стык петли, чтобы шумовая составляющая не щёлкала на границе
    static void CrossfadeLoop(float[] d) {
        int x = 1024, n = d.Length;
        for (int i = 0; i < x; i++) {
            float k = i / (float)x;
            d[n - x + i] = d[n - x + i] * (1f - k) + d[i] * k;
        }
    }

    static AudioClip MakeClip(string name, float[] data, int rate) {
        var c = AudioClip.Create(name, data.Length, 1, rate, false);
        c.SetData(data, 0);
        return c;
    }
}
