using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Автопроверка техники на стройплощадке без Play Mode: физика шагается вручную (Physics.Simulate), машины получают ввод через axes.
// Запуск (Unity CLI, на копии проекта или с закрытым редактором):
//   CT_SCENARIO=dig unity run <project> -- -executeMethod ConstructionTester.RunBatch
// Сценарии: dig (копание), dump (разгрузка самосвала), collide (столкновения техники). Результат - Logs/ct.txt.
public static class ConstructionTester {
    const float Dt = 0.02f;
    static float T;
    static readonly string LogPath = "Logs/ct.txt";

    public static void RunBatch() {
        string sc = Environment.GetEnvironmentVariable("CT_SCENARIO") ?? "dig";
        try { Run(sc); } catch (Exception e) { Log("ОШИБКА " + e); }
        EditorApplication.Exit(0);
    }

    // пакетное обновление сцены (грунт и щебень): открыть сцену, вызвать билдер, сохранить
    public static void RunUpgrade() {
        try {
            EditorSceneManager.OpenScene("Assets/Scenes/City_Backup.unity");
            ConstructionSiteBuilder.UpgradeGranules();
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
        } catch (Exception e) { Debug.LogError("UPGRADE " + e); }
        EditorApplication.Exit(0);
    }

    // сколько сыпучих тел потеряли меш или материал (проверка ссылок после обновления сцены)
    public static void RunCheckRefs() {
        EditorSceneManager.OpenScene("Assets/Scenes/City_Backup.unity");
        int bad = 0, total = 0;
        foreach (var g in Object.FindObjectsByType<Granule>(FindObjectsInactive.Include)) {
            var f = g.GetComponent<MeshFilter>(); var r = g.GetComponent<MeshRenderer>();
            total++;
            if (f == null || f.sharedMesh == null || r == null || r.sharedMaterial == null) bad++;
        }
        Debug.Log("[CT] CHECKREFS granules=" + total + " bad=" + bad);
        EditorApplication.Exit(0);
    }

    static void Log(string s) { File.AppendAllText(LogPath, "t=" + T.ToString("F1") + " " + s + "\n"); Debug.Log("[CT] " + s); }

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

    // метрика "подпрыгивания": комки выкопанного грунта (DugSoil) - максимум скорости вверх и сколько разных комков хоть раз взлетело быстрее 2.5 м/с
    static bool bounceOn;
    static float bounceMaxUp, bounceMaxSpeed;
    static readonly HashSet<Rigidbody> bounced = new HashSet<Rigidbody>();
    static readonly List<float> devs = new List<float>();
    static readonly List<Vector3> vel = new List<Vector3>();
    // "дрожь" груза: разброс скоростей комков в ковше вокруг их средней скорости (сам ковш и поворот платформы в среднее не входят)
    static void SampleBounce() {
        var e = Find<Excavator>("Excavator");
        var bt = e.transform.Find("Bucket");
        bool old = Environment.GetEnvironmentVariable("CT_OLD") != null;
        vel.Clear();
        foreach (var g in Object.FindObjectsByType<Granule>(FindObjectsInactive.Exclude)) {
            if (g.transform.parent == null || g.transform.parent.name != "DugSoil") continue;
            var rb = g.GetComponent<Rigidbody>();
            if (old) { rb.linearDamping = 0.1f; rb.angularDamping = 3f; rb.maxDepenetrationVelocity = 2.5f; rb.solverIterations = 6; rb.solverVelocityIterations = 1; }
            Vector3 l = bt.InverseTransformPoint(rb.position);
            if (Mathf.Abs(l.x) > 0.9f || Mathf.Abs(l.y) > 0.6f || l.z < 0f || l.z > 1.2f) continue;
            vel.Add(rb.linearVelocity);
        }
        if (vel.Count < 5) return;
        Vector3 mean = Vector3.zero; foreach (var v in vel) mean += v; mean /= vel.Count;
        float sum = 0f; foreach (var v in vel) { float d = (v - mean).magnitude; sum += d * d; if (d > bounceMaxSpeed) bounceMaxSpeed = d; }
        devs.Add(Mathf.Sqrt(sum / vel.Count));
    }

    static string BounceReport() {
        if (devs.Count == 0) return "нет данных";
        devs.Sort();
        float mean = 0f; foreach (var d in devs) mean += d; mean /= devs.Count;
        string r = "дрожь груза в ковше: средняя " + mean.ToString("F2") + " м/с, 95% " + devs[(int)(devs.Count * 0.95f)].ToString("F2") + " м/с, макс. отклонение одного комка " + bounceMaxSpeed.ToString("F1") + " м/с";
        devs.Clear(); bounceMaxSpeed = 0f; bounceMaxUp = 0f; bounced.Clear();
        return r;
    }

    static void Step() {
        var fu = typeof(Machine).GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var m in Object.FindObjectsByType<Machine>(FindObjectsInactive.Exclude)) fu.Invoke(m, null);
        var cfu = typeof(CraneLoad).GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var l in Object.FindObjectsByType<CraneLoad>(FindObjectsInactive.Exclude)) cfu.Invoke(l, null);
        Physics.Simulate(Dt);
        T += Dt;
        if (bounceOn) SampleBounce();
    }

    static void Run(string name) {
        File.WriteAllText(LogPath, "");
        EditorSceneManager.OpenScene("Assets/Scenes/City_Backup.unity");
        Physics.simulationMode = SimulationMode.Script;
        Physics.SyncTransforms();
        CallAll(typeof(DiggableSoil), "Awake", "OnEnable");
        CallAll(typeof(CraneLoad), "Awake", "OnEnable");
        CallAll(typeof(Machine), "Awake", "OnEnable", "Start");
        Physics.SyncTransforms();
        T = 0f;
        if (Environment.GetEnvironmentVariable("CT_NOCHECK") != null) Machine.CheckMachineContacts = false;
        IEnumerator<float> routine;
        switch (name) {
            case "dig": routine = Dig(); break;
            case "dump": routine = Dump(); break;
            case "collide": routine = Collide(); break;
            case "load": routine = Load(); break;
            case "crane": routine = Crane(); break;
            default: Log("неизвестный сценарий " + name); return;
        }
        // кучи уже запечены физикой в сцене, но на всякий случай даём 1 с успокоиться
        for (int i = 0; i < 50; i++) Step();
        while (routine.MoveNext()) {
            float end = T + routine.Current;
            do { Step(); } while (T < end);
        }
        Log("КОНЕЦ");
    }

    static T Find<T>(string name) where T : Component {
        foreach (var o in Object.FindObjectsByType<T>(FindObjectsInactive.Include)) if (o.name == name) return o;
        return null;
    }

    static void Axes(Machine m, params object[] kv) {
        m.testInput = true;
        var keys = new List<string>(m.axes.Keys);
        foreach (var k in keys) m.axes[k] = 0f;
        for (int i = 0; i < kv.Length; i += 2) m.axes[(string)kv[i]] = Convert.ToSingle(kv[i + 1]);
    }

    static V Get<V>(object o, string field) {
        var f = o.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return (V)f.GetValue(o);
    }

    // сколько сыпучих тел сейчас внутри ковша экскаватора; near - комки, висящие рядом с ковшом выше земли (то, что вот-вот упадёт)
    static int InBucket(Excavator e, out int near) {
        var bt = e.transform.Find("Bucket");
        int n = 0; near = 0;
        foreach (var g in Object.FindObjectsByType<Granule>(FindObjectsInactive.Exclude)) {
            Vector3 l = bt.InverseTransformPoint(g.transform.position);
            if (Mathf.Abs(l.x) < 0.95f && Mathf.Abs(l.y) < 0.65f && l.z > -0.1f && l.z < 1.25f) n++;
            else if (g.transform.parent != null && g.transform.parent.name == "DugSoil" && (g.transform.position - bt.position).magnitude < 4f && g.transform.position.y > e.Position.y + 0.8f) near++;
        }
        return n;
    }

    static float ExternalPenetration(Machine a) {
        float worst = 0f;
        foreach (var c in a.GetComponentsInChildren<Collider>()) {
            if (c.isTrigger) continue;
            foreach (var m in Object.FindObjectsByType<Machine>(FindObjectsInactive.Exclude)) {
                if (m == a) continue;
                foreach (var oc in m.GetComponentsInChildren<Collider>()) {
                    if (oc.isTrigger || !c.bounds.Intersects(oc.bounds)) continue;
                    Vector3 d; float dist;
                    if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, oc, oc.transform.position, oc.transform.rotation, out d, out dist)) worst = Mathf.Max(worst, dist);
                }
            }
        }
        return worst;
    }

    // ---------------------------------------------------------------- копание: ковш набирает грунт, поднимается и поворачивается
    static IEnumerator<float> Dig() {
        var e = Find<Excavator>("Excavator");
        var soil = Object.FindFirstObjectByType<DiggableSoil>();
        e.testInput = true;
        e.swing = 0f;
        while (e.swing < 88f) { Axes(e, "swing", 1); yield return 0f; }
        Axes(e); yield return 0.5f;
        for (int i = 0; i < 600 && (e.stick > 45f || e.BucketTip().y > 0.15f); i++) {
            Axes(e, "stick", e.stick > 45f ? -1 : 0, "boom", e.BucketTip().y > 0.15f ? -1 : 0, "bucket", e.bucket > 5f ? -1 : 0);
            yield return 0f;
        }
        Axes(e); yield return 0.5f;
        bounceOn = true;
        Log("начало копания: tip=" + e.BucketTip() + " boom=" + e.boom.ToString("F0") + " stick=" + e.stick.ToString("F0") + " bucket=" + e.bucket.ToString("F0"));
        float t0 = T; int near;
        while (T - t0 < 7f && e.stick < 120f) {
            Axes(e, "stick", 1, "bucket", e.bucket < 90f ? 1 : 0, "boom", e.BucketTip().y < -0.1f ? 1 : 0);
            yield return 0f;
        }
        Axes(e);
        int inB = InBucket(e, out near);
        Log("после копания: выкопано ячеек=" + soil.Removed + " в ковше=" + inB + " (рядом с ковшом выше земли " + near + ") stick=" + e.stick.ToString("F0") + " bucket=" + e.bucket.ToString("F0"));
        Log("копание: " + BounceReport());
        t0 = T;
        while (T - t0 < 3f) { Axes(e, "bucket", e.bucket < 110f ? 1 : 0, "boom", 1); yield return 0f; }
        Axes(e);
        Log("подъём: " + BounceReport());
        for (int i = 0; i < 4; i++) { yield return 0.5f; inB = InBucket(e, out near); Log("подъём: в ковше=" + inB + " рядом=" + near); }
        float s0 = e.swing; t0 = T;
        while (e.swing > s0 - 90f && T - t0 < 20f) { Axes(e, "swing", -1); yield return 0f; }
        Axes(e);
        Log("поворот: " + BounceReport());
        for (int i = 0; i < 4; i++) { yield return 0.5f; inB = InBucket(e, out near); Log("после поворота: в ковше=" + inB + " рядом=" + near); }
        int total = 0, onGround = 0;
        foreach (var g in Object.FindObjectsByType<Granule>(FindObjectsInactive.Exclude)) if (g.transform.parent != null && g.transform.parent.name == "DugSoil") { total++; if (g.transform.position.y < 0.5f) onGround++; }
        Log("всего выкопанных комков=" + total + " из них на земле/в яме=" + onGround + "  (потеряно " + (total - inB) + ")");
    }

    // ---------------------------------------------------------------- кран: зацепить контейнер с кирпичами, поднять, уронить
    static IEnumerator<float> Crane() {
        var c = Find<TowerCrane>("TowerCrane");
        c.testInput = true;
        CraneLoad bin = null;
        foreach (var l in CraneLoad.All) if (l.name == "BrickBin") bin = l;
        var bt = bin.transform;
        var bricks = new List<Rigidbody>();
        foreach (var g in Object.FindObjectsByType<Granule>(FindObjectsInactive.Exclude))
            if (g.kind == GranuleKind.Brick && bt.InverseTransformPoint(g.transform.position).magnitude < 1.5f) bricks.Add(g.GetComponent<Rigidbody>());
        Log("кирпичей в контейнере: " + bricks.Count + ", контейнер на " + bt.position);
        // вывести крюк над контейнером: стрела на контейнер, тележка на расстояние до него, крюк вниз
        Vector3 d = bt.position - c.Position;
        c.slew = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg - c.Yaw, 360f);
        c.trolley = new Vector2(d.x, d.z).magnitude;
        yield return 1f;
        // пока крюк высоко (на ~20 м выше груза), пробел груз не цепляет
        c.RequestGrab(); yield return 0.2f;
        Log("захват с высоты: груз подцеплен = " + c.HasLoad + " (должно быть False), контейнер на " + bt.position.y.ToString("F2"));
        float guard = T;
        while (T - guard < 20f && c.HookTip().y > bin.AttachWorld.y + 0.3f) { Axes(c, "hoist", -1); yield return 0f; }
        Axes(c); yield return 1f;
        Log("крюк на " + c.HookTip() + ", точка строповки " + bin.AttachWorld);
        c.RequestGrab(); yield return 0.5f;
        // подъём на 12 м
        float y0 = bt.position.y; float maxRel = 0f; int escaped = 0;
        guard = T; var prevBin = bt.position; float maxBinAcc = 0f; Vector3 prevV = Vector3.zero;
        while (T - guard < 8f && bt.position.y - y0 < 12f) {
            Axes(c, "hoist", 1);
            yield return 0f;
            Vector3 v = (bt.position - prevBin) / Dt; prevBin = bt.position;
            float acc = (v - prevV).magnitude / Dt;
            if (acc > 8f && T - guard < 6f) Log("  всплеск: v=" + v + " ускорение " + acc.ToString("F0") + " hoist=" + Get<float>(c, "vHoist").ToString("F2") + " cable=" + c.cableLen.ToString("F2"));
            maxBinAcc = Mathf.Max(maxBinAcc, acc); prevV = v;
            foreach (var b in bricks) { float rel = (b.linearVelocity - v).magnitude; if (rel > maxRel) maxRel = rel; }
        }
        Axes(c);
        foreach (var b in bricks) if (bt.InverseTransformPoint(b.position).magnitude > 1.5f) escaped++;
        Log("ПОДЪЁМ: контейнер на высоте +" + (bt.position.y - y0).ToString("F1") + " м; макс. ускорение контейнера " + maxBinAcc.ToString("F1") + " м/с2; макс. скорость кирпича относительно контейнера " + maxRel.ToString("F1") + " м/с; вылетело кирпичей " + escaped + " из " + bricks.Count);
        yield return 1f;
        // отпустить и уронить
        var before = new Dictionary<Rigidbody, Vector3>();
        foreach (var b in bricks) before[b] = b.position - bt.position;
        c.RequestGrab(); yield return 0.1f;
        float hit = 0f;
        guard = T;
        while (T - guard < 6f) { yield return 0f; if (bt.position.y < 1.0f && hit == 0f) { hit = T; break; } }
        yield return 4f;
        int moved = 0, outside = 0; float maxFar = 0f;
        foreach (var b in bricks) {
            Vector3 rel = b.position - bt.position;
            float dd = (rel - before[b]).magnitude; if (dd > maxFar) maxFar = dd;
            if (dd > 0.5f) moved++;
            if (bt.InverseTransformPoint(b.position).magnitude > 1.6f) outside++;
        }
        Log("ПАДЕНИЕ: контейнер на " + bt.position + "; кирпичей сместилось относительно контейнера >0.5 м: " + moved + " из " + bricks.Count + ", лежит вне контейнера: " + outside + ", макс. смещение " + maxFar.ToString("F1") + " м");
    }

    // ---------------------------------------------------------------- погрузка: накопать, довезти до самосвала и высыпать в кузов
    static IEnumerator<float> Load() {
        var e = Find<Excavator>("Excavator");
        var t = Find<DumpTruck>("DumpTruck");
        var bed = t.transform.Find("Bed");
        e.testInput = true;
        e.swing = 0f;
        while (e.swing < 88f) { Axes(e, "swing", 1); yield return 0f; }
        Axes(e); yield return 0.5f;
        for (int i = 0; i < 600 && (e.stick > 45f || e.BucketTip().y > 0.15f); i++) {
            Axes(e, "stick", e.stick > 45f ? -1 : 0, "boom", e.BucketTip().y > 0.15f ? -1 : 0, "bucket", e.bucket > 5f ? -1 : 0);
            yield return 0f;
        }
        float t0 = T;
        while (T - t0 < 7f && e.stick < 120f) { Axes(e, "stick", 1, "bucket", e.bucket < 90f ? 1 : 0, "boom", e.BucketTip().y < -0.1f ? 1 : 0); yield return 0f; }
        t0 = T;
        while (T - t0 < 3f) { Axes(e, "bucket", e.bucket < 110f ? 1 : 0, "boom", 1); yield return 0f; }
        Axes(e);
        int near; int inB = InBucket(e, out near);
        Log("набрано в ковше " + inB);
        // поворот к самосвалу (swing 270 = на запад), ковш при этом поднят
        t0 = T;
        while (T - t0 < 40f && Mathf.Abs(Mathf.DeltaAngle(e.swing, 270f)) > 2f) { Axes(e, "swing", Mathf.DeltaAngle(e.swing, 270f) > 0 ? 1 : -1, "boom", e.boom < 35f ? 1 : 0); yield return 0f; }
        Axes(e);
        Log("повернули платформу: swing=" + e.swing.ToString("F0") + " boom=" + e.boom.ToString("F0") + " stick=" + e.stick.ToString("F0") + " bucket=" + e.bucket.ToString("F0") + " ковш на " + e.BucketTip() + " (кузов в " + bed.position + ") в ковше " + InBucket(e, out near));
        // вытянуть рукоять к самосвалу и высыпать
        t0 = T;
        while (T - t0 < 6f && e.stick > 45f) { Axes(e, "stick", -1); yield return 0f; }
        Axes(e);
        Log("рукоять вытянута: stick=" + e.stick.ToString("F0") + " ковш на " + e.BucketTip());
        t0 = T;
        while (T - t0 < 6f && e.bucket > -35f) { Axes(e, "bucket", -1); yield return 0f; }
        Axes(e);
        yield return 3f;
        var zone = bed.GetComponent<ZoneCounter>();
        int inBed = 0;
        foreach (var g in Object.FindObjectsByType<Granule>(FindObjectsInactive.Exclude)) {
            Vector3 l = bed.InverseTransformPoint(g.transform.position);
            if (Mathf.Abs(l.x) < 1.3f && l.z > -0.2f && l.z < 5.3f && l.y > -0.3f && l.y < 2.5f) inBed++;
        }
        Log("после высыпания: в ковше " + InBucket(e, out near) + ", в кузове самосвала " + inBed + " (bucket=" + e.bucket.ToString("F0") + ")");
    }

    // ---------------------------------------------------------------- разгрузка: при каком угле кузова груз начинает уходить
    static IEnumerator<float> Dump() {
        var t = Find<DumpTruck>("DumpTruck");
        t.testInput = true;
        t.tiltSpeed = 3f;   // медленно, чтобы видеть угол
        var bed = t.transform.Find("Bed");
        Granule proto = null;
        foreach (var g in Object.FindObjectsByType<Granule>(FindObjectsInactive.Exclude)) if (g.kind == GranuleKind.Sand && g.name == "Soil") { proto = g; break; }
        var spawned = new List<Rigidbody>();
        var pc = proto.GetComponent<Collider>();
        var bc0 = bed.Find("Floor").GetComponent<Collider>();
        Log("proto " + proto.name + " scale=" + proto.transform.localScale + " mass=" + proto.GetComponent<Rigidbody>().mass + " mat=" + (pc.sharedMaterial != null ? pc.sharedMaterial.name + " s=" + pc.sharedMaterial.staticFriction + " combine=" + pc.sharedMaterial.frictionCombine : "null")
            + " | пол кузова mat=" + (bc0.sharedMaterial != null ? bc0.sharedMaterial.name + " s=" + bc0.sharedMaterial.staticFriction + " combine=" + bc0.sharedMaterial.frictionCombine : "null"));
        for (int i = 0; i < 6; i++) for (int j = 0; j < 15; j++) for (int k = 0; k < 3; k++) {
            Vector3 l = new Vector3(-0.9f + i * 0.36f, 0.45f + k * 0.34f, 0.5f + j * 0.33f);
            var c = Object.Instantiate(proto.gameObject, bed.TransformPoint(l), UnityEngine.Random.rotationUniform);
            c.name = "TestSoil";
            spawned.Add(c.GetComponent<Rigidbody>());
        }
        Physics.SyncTransforms();
        yield return 3f;
        Log("в кузове после засыпки: " + CountInBed(bed, spawned) + " из " + spawned.Count);
        Axes(t, "tilt", 1);
        float last = -10f;
        for (int i = 0; i < 6000; i++) {
            float tiltNow = Get<float>(t, "tilt");
            if (tiltNow >= last + 3f) { last = tiltNow; Log("угол " + tiltNow.ToString("F0") + "°: в кузове " + CountInBed(bed, spawned) + " из " + spawned.Count); }
            if (tiltNow >= t.tiltMax - 0.01f) break;
            yield return 0f;
        }
        yield return 3f;
        Log("итог: в кузове " + CountInBed(bed, spawned) + " из " + spawned.Count);
    }

    static int CountInBed(Transform bed, List<Rigidbody> list) {
        int n = 0;
        foreach (var r in list) {
            if (r == null) continue;
            Vector3 l = bed.InverseTransformPoint(r.position);
            if (Mathf.Abs(l.x) < 1.3f && l.z > -0.2f && l.z < 5.3f && l.y > -0.3f && l.y < 2.5f) n++;
        }
        return n;
    }

    // ---------------------------------------------------------------- столкновения: экскаватор машет стрелой в самосвал, самосвал и бульдозер едут на экскаватор
    static IEnumerator<float> Collide() {
        var e = Find<Excavator>("Excavator");
        var t = Find<DumpTruck>("DumpTruck");
        var d = Find<Bulldozer>("Bulldozer");
        e.testInput = true; t.testInput = true; d.testInput = true;
        float worst = 0f;
        float t0 = T;
        while (T - t0 < 14f) {
            float sw = Mathf.DeltaAngle(e.swing, 270f);
            Axes(e, "swing", Mathf.Abs(sw) > 2f ? -1 : 0, "boom", -1, "stick", e.stick > 25f ? -1 : 0);
            worst = Mathf.Max(worst, ExternalPenetration(e));
            yield return 0f;
        }
        Axes(e);
        Log("1) стрела экскаватора: swing=" + e.swing.ToString("F0") + " boom=" + e.boom.ToString("F0") + " stick=" + e.stick.ToString("F0") + " макс. проникновение=" + worst.ToString("F3"));
        worst = 0f; t0 = T;
        Vector3 p0 = t.Position;
        while (T - t0 < 12f) { Axes(t, "drive", 1); worst = Mathf.Max(worst, ExternalPenetration(t)); yield return 0f; }
        Axes(t);
        Log("2) самосвал: проехал " + (t.Position - p0).magnitude.ToString("F1") + " м, макс. проникновение=" + worst.ToString("F3"));
        worst = 0f; t0 = T; p0 = d.Position;
        while (T - t0 < 10f) { Axes(d, "drive", 1, "steer", T - t0 < 3f ? -1 : 0); worst = Mathf.Max(worst, ExternalPenetration(d)); yield return 0f; }
        Axes(d);
        Log("3) бульдозер: проехал " + (d.Position - p0).magnitude.ToString("F1") + " м, макс. проникновение=" + worst.ToString("F3") + " позиция " + d.Position);
    }
}
