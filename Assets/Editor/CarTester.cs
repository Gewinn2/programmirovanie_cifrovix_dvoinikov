using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Автопроверка седана без Play Mode (физика шагается вручную, анимации - вызовом Tick).
//   CAR_SCENARIO=build|parts|engine|drive  Unity -batchmode -executeMethod CarTester.RunBatch
// Результат - Logs/car.txt.
public static class CarTester {
    const float Dt = 0.02f;
    static float T;
    static readonly string LogPath = "Logs/car.txt";

    static void Log(string s) { File.AppendAllText(LogPath, "t=" + T.ToString("F1") + " " + s + "\n"); Debug.Log("[CAR] " + s); }

    static void Shot(string name, Vector3 pos, Vector3 look, float fov = 45f, bool ortho = false, float orthoSize = 100f) {
        var go = new GameObject("ShotCam");
        var cam = go.AddComponent<Camera>();
        cam.transform.position = pos; cam.transform.LookAt(look);
        cam.fieldOfView = fov; cam.orthographic = ortho; cam.orthographicSize = orthoSize;
        cam.nearClipPlane = 0.1f; cam.farClipPlane = 2000f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.6f, 0.75f, 0.9f);
        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
        File.WriteAllBytes("Logs/" + name + ".png", tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null;
        Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
    }

    static float MagentaFraction(Vector3 pos, Vector3 look) {
        var go = new GameObject("MCam"); var cam = go.AddComponent<Camera>();
        cam.transform.position = pos; cam.transform.LookAt(look); cam.fieldOfView = 45f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 2000f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.6f, 0.75f, 0.9f);
        var rt = new RenderTexture(320, 180, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt; var tex = new Texture2D(320, 180, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 320, 180), 0, 0); tex.Apply();
        int m = 0; foreach (var c in tex.GetPixels()) if (c.r > 0.9f && c.g < 0.1f && c.b > 0.9f) m++;
        RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
        return m / (320f * 180f);
    }

    static void LightTest() {
        bool noAsync = Environment.GetEnvironmentVariable("NOASYNC") != null;
        if (noAsync) ShaderUtil.allowAsyncCompilation = false;
        var car = FindCar(); Vector3 c = car.transform.position;
        Vector3 cam = c + Vector3.up * 3f + Vector3.right * 6f, look = c + Vector3.up * 0.7f;
        Log("без фар (1-й кадр, noAsync=" + noAsync + "): розового " + MagentaFraction(cam, look).ToString("P1"));
        for (int k = 0; k < 1; k++) { System.Threading.Thread.Sleep(1000); Log("через паузу " + k + ": розового " + MagentaFraction(cam, look).ToString("P1")); }
        foreach (var l in car.headLights) l.enabled = true;
        Log("обе фары (spot, intensity " + car.headLights[0].intensity + ", range " + car.headLights[0].range + "): розового " + MagentaFraction(cam, look).ToString("P1"));
        foreach (var l in car.headLights) { l.type = LightType.Point; }
        Log("те же как point: розового " + MagentaFraction(cam, look).ToString("P1"));
        foreach (var l in car.headLights) { l.type = LightType.Spot; l.intensity = 2f; l.range = 10f; }
        Log("spot intensity 2 range 10: розового " + MagentaFraction(cam, look).ToString("P1"));
        foreach (var l in car.headLights) { l.enabled = false; }
        // любая новая лампа в сцене
        var g = new GameObject("TestLight"); var tl = g.AddComponent<Light>(); tl.type = LightType.Spot; tl.range = 20; tl.intensity = 5; tl.spotAngle = 60; g.transform.position = c + Vector3.up * 3; g.transform.rotation = Quaternion.Euler(90, 0, 0);
        Log("одна отдельная spot-лампа: розового " + MagentaFraction(cam, look).ToString("P1"));
        tl.type = LightType.Point;
        Log("одна point-лампа: розового " + MagentaFraction(cam, look).ToString("P1"));
        Log("активных ламп в сцене: " + Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Length + "; pipeline " + (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.name : "none"));
    }

    static SedanCar FindCar() { return Object.FindFirstObjectByType<SedanCar>(); }

    static void Shots() {
        var car = FindCar();
        Vector3 c = car.transform.position;
        // трасса сверху без тумана
        RenderSettings.fog = false;
        Shot("track_top", CarTrackBuilder.Origin + new Vector3(0f, 300f, 0f), CarTrackBuilder.Origin, 40f, true, 90f);
        RenderSettings.fog = true;
        // общий вид снаружи
        Shot("car_ext", c + new Vector3(-3.5f, 2.2f, -5.5f), c + Vector3.up * 0.7f);
        // открыть капот и багажник, завести двигатель
        car.hood.isOpen = true; car.trunk.isOpen = true;
        for (int i = 0; i < 150; i++) { car.hood.Tick(Dt); car.trunk.Tick(Dt); }
        car.SetEngine(true);
        car.engine.rpm = 900f;
        for (int i = 0; i < 40; i++) car.engine.Tick(Dt);
        Shot("car_hood", c + new Vector3(0f, 2.4f, 5.0f), c + new Vector3(0f, 0.6f, 0.6f), 40f);
        // двигатель крупно: сверху спереди (машина смотрит вдоль +x при yaw 90, поэтому берём точку впереди по её оси)
        Vector3 fwd = car.transform.forward, right = car.transform.right;
        Vector3 eng = c + fwd * 1.55f + Vector3.up * 0.65f;
        Shot("engine_close", eng + fwd * 1.3f + Vector3.up * 0.9f, eng, 35f);
        for (int i = 0; i < 9; i++) car.engine.Tick(Dt);
        Shot("engine_close2", eng + fwd * 1.3f + Vector3.up * 0.9f, eng, 35f);
        // взгляд игрока: стоит перед бампером и смотрит на открытый капот
        Shot("view_user", c + fwd * 4.0f + Vector3.up * 1.7f, c + fwd * 1.6f + Vector3.up * 0.55f, 60f);
        Shot("view_close", c + fwd * 3.0f + Vector3.up * 1.7f, c + fwd * 1.6f + Vector3.up * 0.5f, 55f);
        for (int i = 0; i < 7; i++) car.engine.Tick(Dt);
        Shot("view_close2", c + fwd * 3.0f + Vector3.up * 1.7f, c + fwd * 1.6f + Vector3.up * 0.5f, 55f);
        Shot("view_user_low", c + fwd * 3.2f + Vector3.up * 1.15f, c + fwd * 1.6f + Vector3.up * 0.55f, 50f);
        Shot("car_trunk", c - fwd * 4.5f + Vector3.up * 2.2f + right * 1.5f, c - fwd * 1.5f + Vector3.up * 0.7f, 40f);
        // фары и стопы
        car.hood.isOpen = false; car.trunk.isOpen = false;
        for (int i = 0; i < 150; i++) { car.hood.Tick(Dt); car.trunk.Tick(Dt); }
        car.SetLights(true);
        typeof(SedanCar).GetField("brakeLamp", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(car, true);
        typeof(SedanCar).GetMethod("UpdateLights", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(car, null);
        Shot("car_lights_rear", c - fwd * 5f + Vector3.up * 1.3f + right * 1.5f, c - fwd * 2f + Vector3.up * 0.7f, 45f);
        Shot("car_lights_front", c + fwd * 5f + Vector3.up * 1.3f + right * 1.5f, c + fwd * 2f + Vector3.up * 0.7f, 45f);
        Shot("car_side_open", c + right * 5f + Vector3.up * 1.8f - fwd * 1.0f, c + Vector3.up * 0.8f, 45f);
    }

    // ---------------------------------------------------------------- общий каркас шага
    static void CallAll(Type t, params string[] methods) {
        foreach (var o in Object.FindObjectsByType(t, FindObjectsInactive.Include)) {
            foreach (var name in methods) {
                for (var ty = o.GetType(); ty != null; ty = ty.BaseType) {
                    var m = ty.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                    if (m != null) { m.Invoke(o, null); break; }
                }
            }
        }
    }

    static MethodInfo machineFixed;
    static void Step() {
        if (machineFixed == null) machineFixed = typeof(Machine).GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var m in Object.FindObjectsByType<Machine>(FindObjectsInactive.Exclude)) machineFixed.Invoke(m, null);
        foreach (var h in Object.FindObjectsByType<CarHinge>(FindObjectsInactive.Exclude)) h.Tick(Dt);
        foreach (var e in Object.FindObjectsByType<EngineAnimator>(FindObjectsInactive.Exclude)) e.Tick(Dt);
        Physics.Simulate(Dt);
        T += Dt;
    }

    static void Run(float seconds, Action each = null) {
        float end = T + seconds;
        while (T < end) { Step(); if (each != null) each(); }
    }

    static void Init() {
        Physics.simulationMode = SimulationMode.Script;
        Physics.SyncTransforms();
        CallAll(typeof(Machine), "Awake", "OnEnable", "Start");
        Physics.SyncTransforms();
        T = 0f;
    }

    static void Axes(Machine m, params object[] kv) {
        m.testInput = true;
        var keys = new List<string>(m.axes.Keys);
        foreach (var k in keys) m.axes[k] = 0f;
        for (int i = 0; i < kv.Length; i += 2) m.axes[(string)kv[i]] = Convert.ToSingle(kv[i + 1]);
    }

    // ---------------------------------------------------------------- детали: подсказки при наведении и открывание
    static void Drive() {
        Init();
        var car = FindCar();
        float length;
        var cl = CarTrackBuilder.Centerline(1.5f, out length);
        int n = cl.Count;
        for (int i = 0; i < n; i++) cl[i] = CarTrackBuilder.Origin + cl[i] * CarTrackBuilder.TrackScale;
        // допустимая скорость по кривизне и торможение перед поворотами
        var vt = new float[n];
        for (int i = 0; i < n; i++) {
            Vector3 a = cl[(i + n - 8) % n], b = cl[i], c = cl[(i + 8) % n];
            float ang = Vector3.Angle(b - a, c - b) * Mathf.Deg2Rad;
            float R = ang > 1e-3f ? ((b - a).magnitude + (c - b).magnitude) * 0.5f / ang : 1e4f;
            vt[i] = Mathf.Clamp(Mathf.Sqrt(4.5f * R), 7f, 26f);
        }
        var plan = new float[n];
        for (int i = 0; i < n; i++) {
            float best = vt[i];
            for (int k = 1; k < 40; k++) { int j = (i + k) % n; float d = k * 1.5f; best = Mathf.Min(best, Mathf.Sqrt(vt[j] * vt[j] + 2f * 5f * d)); }
            plan[i] = best;
        }
        car.SetEngine(true);
        Run(1.5f);
        // ехать с парковки: ближайшая точка трассы впереди по ходу
        int idx = 0; float bd = 1e9f;
        for (int i = 0; i < n; i++) { float d = Vector3.Distance(cl[i], car.Position); if (d < bd) { bd = d; idx = i; } }
        Log("старт с парковки (" + car.Position.ToString("F0") + "), ближайшая точка трассы в " + bd.ToString("F1") + " м; длина круга " + (length * CarTrackBuilder.TrackScale).ToString("F0") + " м");
        float t0 = T; float trav = 0f; Vector3 prev = car.Position;
        float maxOff = 0f, sumV = 0f, maxV = 0f; int steps = 0; int blockedEv = 0; float lastSpeed = 0f;
        int startIdx = idx; int progress = 0; bool done = false;
        float maxLat = 0f, maxRollSeen = 0f;
        while (T - t0 < 160f && !done) {
            Vector3 p = car.Position;
            // ближайшая точка впереди
            int best = idx; float bdd = 1e9f;
            for (int k = 0; k < 40; k++) { int j = (idx + k) % n; float d = Vector3.Distance(cl[j], p); if (d < bdd) { bdd = d; best = j; } }
            int adv = (best - idx + n) % n; progress += adv; idx = best;
            maxOff = Mathf.Max(maxOff, bdd);
            float v = car.Kmh / 3.6f * Mathf.Sign(1f);
            float look = 5f + 0.7f * v;
            int tgt = idx; float acc = 0f;
            while (acc < look) { int nx = (tgt + 1) % n; acc += Vector3.Distance(cl[tgt], cl[nx]); tgt = nx; }
            Vector3 to = cl[tgt] - p; to.y = 0f;
            float ang = Vector3.SignedAngle((Quaternion.Euler(0f, car.Yaw, 0f) * Vector3.forward), to, Vector3.up);
            float steer = Mathf.Clamp(ang / 22f, -1f, 1f);
            float want = plan[idx] * 0.92f;
            float thr = v < want - 0.6f ? 1f : v > want + 1.2f ? -1f : 0f;
            // с места на парковке разгоняемся мягче
            Axes(car, "drive", thr, "steer", steer);
            Step();
            steps++; sumV += v; maxV = Mathf.Max(maxV, v);
            if (lastSpeed > 3f && car.Kmh / 3.6f < 0.3f) blockedEv++;
            lastSpeed = car.Kmh / 3.6f;
            trav += Vector3.Distance(prev, car.Position); prev = car.Position;
            if (progress >= n - 3) done = true;
        }
        Axes(car);
        Log("круг: " + (done ? "пройден" : "НЕ пройден") + " за " + (T - t0).ToString("F1") + " с, проехано " + trav.ToString("F0") + " м, средняя скорость " + (sumV / Mathf.Max(1, steps) * 3.6f).ToString("F0") + " км/ч, макс. " + (maxV * 3.6f).ToString("F0") + " км/ч, макс. отклонение от оси " + maxOff.ToString("F1") + " м (полуширина " + (CarTrackBuilder.TrackWidth / 2f * CarTrackBuilder.TrackScale).ToString("F0") + " м), остановок о препятствия " + blockedEv + ", передача " + car.Gear);
        // торможение до остановки и задний ход
        Axes(car, "drive", -1);
        Run(5f);
        Log("торможение/задний ход: скорость " + (car.Kmh).ToString("F1") + " км/ч, speed=" + car.Kmh.ToString("F1"));
        Axes(car);
        Run(2f);
    }

    static void Parts() {
        Init();
        var car = FindCar();
        Transform ct = car.transform;
        Func<Vector3, Vector3, string> look = (fromLocal, dirLocal) => {
            Vector3 o = ct.TransformPoint(fromLocal), d = ct.TransformDirection(dirLocal);
            RaycastHit hit;
            if (!Physics.Raycast(o, d, out hit, 6f, ~0, QueryTriggerInteraction.Ignore)) return "нет попадания";
            var it = hit.collider.GetComponentInParent<Interactable>();
            return hit.collider.name + " -> " + (it != null ? "\"" + it.Prompt + "\"" : "нет Interactable");
        };
        Log("капот сверху:        " + look(new Vector3(0f, 2.5f, 1.65f), Vector3.down));
        Log("багажник сверху:     " + look(new Vector3(0f, 2.5f, -1.65f), Vector3.down));
        Log("дверь водителя слева:" + look(new Vector3(-3f, 0.75f, 0.45f), Vector3.right));
        Log("дверь пассажира:     " + look(new Vector3(3f, 0.75f, 0.45f), Vector3.left));
        Log("задняя дверь:        " + look(new Vector3(-3f, 0.75f, -0.45f), Vector3.right));
        Log("бампер спереди:      " + look(new Vector3(0f, 0.5f, 4f), Vector3.back));
        // открыть капот и багажник через Interact, как делает игрок
        Func<CarHinge, string> state = h => "угол панели " + Quaternion.Angle(Quaternion.identity, h.transform.localRotation).ToString("F0") + "° (открыта на " + (h.OpenAmount * 100f).ToString("F0") + "%)";
        car.hood.Interact(null); car.trunk.Interact(null);
        Run(0.4f);
        Log("через 0.4 с: капот " + state(car.hood) + ", багажник " + state(car.trunk));
        Run(1.5f);
        Log("через 1.9 с: капот " + state(car.hood) + ", багажник " + state(car.trunk) + "; подсказка капота: " + car.hood.Prompt);
        car.hood.Interact(null); car.trunk.Interact(null);
        Run(2f);
        Log("закрыли: капот " + state(car.hood) + ", багажник " + state(car.trunk) + "; подсказка: " + car.hood.Prompt);
        // дверь водителя при посадке
        car.driverDoor.Pulse(1.6f);   // E по машине открывает дверь на время посадки (сам вход делает MachineOperator - в тесте его нет)
        Run(0.8f);
        Log("дверь водителя при посадке: " + state(car.driverDoor));
        Run(2f);
        Log("дверь водителя спустя 2.8 с: " + state(car.driverDoor));
        // запаска в багажнике: должна быть Pickable с Rigidbody и коллайдером
        var spare = car.transform.Find("Body/SpareWheel");
        if (spare != null) {
            var rb = spare.GetComponent<Rigidbody>();
            var pk = spare.GetComponent<Pickable>();
            var col = spare.GetComponent<Collider>();
            Log("запаска: Pickable=" + (pk != null) + (pk != null ? " (" + pk.displayName + ")" : "") + " Rigidbody=" + (rb != null) + " (kinematic=" + (rb != null && rb.isKinematic) + ", масса " + (rb != null ? rb.mass.ToString("F0") : "-") + ") Collider=" + (col != null));
        } else Log("запаска не найдена");
    }

    // ---------------------------------------------------------------- двигатель: кривошипно-шатунный механизм
    static void Engine() {
        Init();
        var car = FindCar();
        var en = car.engine;
        float r = en.crankRadius, l = en.rodLength;
        var crank = en.crank;
        // шатунные шейки и концы шатунов в мировых координатах
        var pins = new List<Transform>();
        foreach (Transform t in crank) if (t.name == "CrankPin") pins.Add(t);
        float maxRodErr = 0f, maxPinErr = 0f, minY = 99f, maxY = -99f, maxPhaseErr = 0f;
        for (int deg = 0; deg < 720; deg += 5) {
            en.crankAngle = deg % 360; en.Pose();
            Physics.SyncTransforms();
            for (int i = 0; i < 4; i++) {
                Vector3 pistonPin = en.pistons[i].position;
                Vector3 big = en.rods[i].Find("BigEnd").position, small = en.rods[i].Find("SmallEnd").position;
                maxRodErr = Mathf.Max(maxRodErr, Mathf.Abs((small - big).magnitude - l));
                maxPinErr = Mathf.Max(maxPinErr, Mathf.Max((big - pins[i].position).magnitude, (small - pistonPin).magnitude));
                if (i == 0) { minY = Mathf.Min(minY, pistonPin.y); maxY = Mathf.Max(maxY, pistonPin.y); }
            }
            // фазы: 1 и 4 одинаково, 2 и 3 в противофазе к ним
            float y1 = en.pistons[0].localPosition.y, y2 = en.pistons[1].localPosition.y, y3 = en.pistons[2].localPosition.y, y4 = en.pistons[3].localPosition.y;
            float mid = en.crankCenter.y + Mathf.Sqrt(l * l - 0f);
            maxPhaseErr = Mathf.Max(maxPhaseErr, Mathf.Abs(y1 - y4), Mathf.Abs(y2 - y3));
        }
        Log("КШМ: длина шатуна (ошибка макс.) " + maxRodErr.ToString("F5") + " м; совпадение концов шатуна с шейкой и пальцем (макс.) " + maxPinErr.ToString("F5") + " м; ход поршня " + (maxY - minY).ToString("F4") + " м (ожидается " + (2f * r).ToString("F4") + "); фазы поршней (ошибка) " + maxPhaseErr.ToString("F4"));
        // двигатель: запуск, обороты, поворот вала
        Log("до запуска: EngineOn=" + car.EngineOn + " rpm=" + car.rpm.ToString("F0"));
        car.SetEngine(true);
        float a0 = en.crankAngle, travelled = 0f, last = en.crankAngle;
        Run(0.5f);
        Log("через 0.5 с после запуска: EngineOn=" + car.EngineOn + " rpm=" + car.rpm.ToString("F0") + " (стартёр)");
        Run(2.5f, () => { float d = Mathf.DeltaAngle(last, en.crankAngle); travelled += Mathf.Abs(d); last = en.crankAngle; });
        Log("работает: EngineOn=" + car.EngineOn + " rpm=" + car.rpm.ToString("F0") + "; коленвал на экране повернулся на " + travelled.ToString("F0") + "° за 2.5 с (" + (travelled / 2.5f).ToString("F0") + "°/с; реально " + (car.rpm * 6f).ToString("F0") + "°/с, показываем в " + (1f / en.visualSlowdown).ToString("F1") + " раза медленнее)");
        // газ на месте
        Axes(car, "drive", 1);
        Run(1.5f);
        Log("газ на месте: rpm=" + car.rpm.ToString("F0") + " скорость " + car.Kmh.ToString("F1") + " км/ч (машина стоит? тормоза не нужны: газ - это разгон)");
        Axes(car);
        car.SetEngine(false);
        Run(2f);
        Log("заглушили: EngineOn=" + car.EngineOn + " rpm=" + car.rpm.ToString("F0"));
    }

    // ---------------------------------------------------------------- звук: двигатель, дорога, хлопки
    static void Audio() {
        Init();
        var car = FindCar();
        var a = car.audio;
        if (a == null) { Log("нет CarAudio на машине"); return; }
        CallAll(typeof(CarAudio), "Awake");
        Log("источники: engine=" + (a.engine != null) + " road=" + (a.road != null) + " fx=" + (a.fx != null));
        Log("клипы: engine=" + (a.engine != null && a.engine.clip != null ? a.engine.clip.length.ToString("F2") + " с / " + a.engine.clip.frequency + " Гц" : "NULL")
            + "; road=" + (a.road != null && a.road.clip != null ? a.road.clip.length.ToString("F2") + " с" : "NULL"));
        a.engineOn = true; a.rpm = 850f; a.speed = 0f;
        for (int i = 0; i < 60; i++) a.Tick(Dt);
        Log("холостой: engine.volume=" + a.engine.volume.ToString("F2") + " pitch=" + a.engine.pitch.ToString("F2") + " road.volume=" + a.road.volume.ToString("F2"));
        a.rpm = 4500f; a.speed = 25f;
        for (int i = 0; i < 60; i++) a.Tick(Dt);
        Log("газ/езда: engine.volume=" + a.engine.volume.ToString("F2") + " pitch=" + a.engine.pitch.ToString("F2") + " road.volume=" + a.road.volume.ToString("F2"));
        a.engineOn = false; a.speed = 0f;
        for (int i = 0; i < 120; i++) a.Tick(Dt);
        Log("заглушили: engine.volume=" + a.engine.volume.ToString("F2") + " road.volume=" + a.road.volume.ToString("F2"));
        a.PlayDoor();
        Log("PlayDoor вызван без исключения");
    }

    public static void RunBatch() {
        Directory.CreateDirectory("Logs");
        File.WriteAllText(LogPath, "");
        string sc = Environment.GetEnvironmentVariable("CAR_SCENARIO") ?? "build";
        try {
            EditorSceneManager.OpenScene("Assets/Scenes/City_Backup.unity");
            if (sc == "shots") Shots();
            if (sc == "lighttest") LightTest();
            if (sc == "parts") Parts();
            if (sc == "engine") Engine();
            if (sc == "drive") Drive();
            if (sc == "audio") Audio();
            if (sc == "build") {
                CarTrackBuilder.Build();
                EditorSceneManager.SaveOpenScenes();
                AssetDatabase.SaveAssets();
            }
        } catch (Exception e) { Log("ОШИБКА " + e); }
        EditorApplication.Exit(0);
    }
}
