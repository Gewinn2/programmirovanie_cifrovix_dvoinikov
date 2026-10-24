using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Экскаватор: гусеничный ход + поворотная платформа + стрела, рукоять и ковш.
// Каждое звено - отдельное кинематическое тело; позы считаются цепочкой от ходовой части, поэтому ковш с коллайдерами
// реально черпает сыпучие тела и может высыпать их в кузов самосвала.
// Углы: boom - подъём стрелы вверх, stick - сгиб рукояти к машине, bucket - подвёрт ковша к машине (все положительные = "к себе").
public class Excavator : Machine {
    public Vector3 turntable = new Vector3(0f, 1.0f, 0f);       // ось поворота платформы (в системе ходовой части)
    public Vector3 boomPivot = new Vector3(0f, 1.0f, 1.1f);     // шарнир стрелы (в системе платформы)
    public float boomLength = 5.0f;
    public float stickLength = 2.6f;
    public float maxSpeed = 2.5f;
    public float turnRate = 40f;
    public float swing;               // поворот платформы относительно ходовой части, градусы
    public float boom = 22f, stick = 80f, bucket = 30f;
    public Vector2 boomLimits = new Vector2(-30f, 50f);
    public Vector2 stickLimits = new Vector2(20f, 150f);
    public Vector2 bucketLimits = new Vector2(-40f, 115f);
    public float minGroundY = -0.3f;                           // ниже этого ковш в землю не пускаем

    Rigidbody trackRb, cabinRb, boomRb, stickRb, bucketRb;

    public override string Help {
        get { return "W / S - вперёд / назад      A / D - поворот\nF / H - повернуть платформу влево / вправо\n↑ / ↓ - поднять / опустить стрелу\nT / G - рукоять: вытянуть / подтянуть\n← / → - ковш: высыпать / зачерпнуть (подвернуть)"; }
    }

    public override void ReadKeys(Keyboard kb) {
        Set("drive", K(kb.wKey, kb.sKey));
        Set("steer", K(kb.dKey, kb.aKey));
        Set("swing", K(kb.hKey, kb.fKey));
        Set("boom", K(kb.upArrowKey, kb.downArrowKey));
        Set("stick", K(kb.gKey, kb.tKey));
        Set("bucket", K(kb.rightArrowKey, kb.leftArrowKey));
    }

    protected override void Awake() {
        base.Awake();
        trackRb = transform.Find("Tracks").GetComponent<Rigidbody>();
        cabinRb = transform.Find("Cabin").GetComponent<Rigidbody>();
        boomRb = transform.Find("Boom").GetComponent<Rigidbody>();
        stickRb = transform.Find("Stick").GetComponent<Rigidbody>();
        bucketRb = transform.Find("Bucket").GetComponent<Rigidbody>();
    }

    public override float CameraYaw() { return yaw + swing; }
    public override Vector3 CameraTarget() { return W(turntable) + Quaternion.Euler(0f, yaw + swing, 0f) * new Vector3(0f, 0.5f, 3.2f); }

    protected override void Step(float dt) {
        DriveGround(A("drive"), A("steer"), dt, true, maxSpeed, 2f, turnRate);
        swing = Mathf.Repeat(swing + A("swing") * 45f * dt, 360f);
        // каждое звено двигаем отдельно; движение, после которого ковш ушёл бы глубже допустимого, отменяем (как упор в землю)
        float low = Lowest();
        float v = boom; boom = Mathf.Clamp(boom + A("boom") * 25f * dt, boomLimits.x, boomLimits.y);
        float l = Lowest(); if (l < minGroundY && l < low) boom = v; else low = l;
        v = stick; stick = Mathf.Clamp(stick + A("stick") * 35f * dt, stickLimits.x, stickLimits.y);
        l = Lowest(); if (l < minGroundY && l < low) stick = v; else low = l;
        v = bucket; bucket = Mathf.Clamp(bucket + A("bucket") * 60f * dt, bucketLimits.x, bucketLimits.y);
        l = Lowest(); if (l < minGroundY && l < low) bucket = v;
    }

    struct Chain { public Vector3 cabinP, boomP, stickP, bucketP; public Quaternion cabinQ, boomQ, stickQ, bucketQ; }

    Chain Solve() {
        var c = new Chain();
        c.cabinP = W(turntable);
        c.cabinQ = Quaternion.Euler(0f, yaw + swing, 0f);
        c.boomP = c.cabinP + c.cabinQ * boomPivot;
        c.boomQ = c.cabinQ * Quaternion.Euler(-boom, 0f, 0f);
        c.stickP = c.boomP + c.boomQ * new Vector3(0f, 0f, boomLength);
        c.stickQ = c.boomQ * Quaternion.Euler(stick, 0f, 0f);
        c.bucketP = c.stickP + c.stickQ * new Vector3(0f, 0f, stickLength);
        c.bucketQ = c.stickQ * Quaternion.Euler(bucket, 0f, 0f);
        return c;
    }

    // самая низкая точка ковша над землёй (рядом с машиной земля на уровне pos.y)
    float Lowest() {
        var c = Solve();
        float m = float.MaxValue;
        foreach (var p in new[] { new Vector3(0f, 0f, 1.0f), new Vector3(0.8f, 0f, 1.0f), new Vector3(-0.8f, 0f, 1.0f), new Vector3(0f, 0.55f, 0.95f), new Vector3(0f, 0.55f, 0.1f) })
            { Vector3 w = c.bucketP + c.bucketQ * p; m = Mathf.Min(m, w.y - FloorAt(w)); }
        return m;
    }

    // высота земли под точкой: над котлованом - дно, иначе уровень площадки
    float FloorAt(Vector3 w) {
        foreach (var s in DiggableSoil.All) if (s.ContainsXZ(w)) return s.transform.position.y;
        return pos.y;
    }

    public Vector3 BucketTip() { var c = Solve(); return c.bucketP + c.bucketQ * new Vector3(0f, 0f, 1.0f); }
    public Vector3 BucketPivot() { return Solve().bucketP; }

    public int bucketCapacity = 45;   // сколько комков помещается в ковше; полный ковш больше не копает
    static readonly Vector3[] digPoints = MakeDigPoints();

    static Vector3[] MakeDigPoints() {
        var l = new List<Vector3>();
        foreach (float x in new[] { -0.7f, -0.35f, 0f, 0.35f, 0.7f })
            foreach (float y in new[] { -0.45f, 0f, 0.45f, 0.6f })
                foreach (float z in new[] { 0.2f, 0.55f, 0.9f, 1.1f }) l.Add(new Vector3(x, y, z));
        return l.ToArray();
    }

    // Всё, что оказалось внутри ковша, из грунтовой насыпи превращается в комки (они сразу лежат в ковше)
    void DigSoil(Chain c) {
        if (DiggableSoil.All.Count == 0) return;
        Vector3 tip = c.bucketP + c.bucketQ * new Vector3(0f, 0f, 1f);
        DiggableSoil soil = null;
        foreach (var s in DiggableSoil.All) if (s.Near(tip, 1.5f)) { soil = s; break; }
        if (soil == null) return;
        if (DiggableSoil.CountGranules(c.bucketP + c.bucketQ * new Vector3(0f, 0f, 0.55f), new Vector3(0.75f, 0.45f, 0.4f), c.bucketQ) >= bucketCapacity) return;
        int dug = 0;
        foreach (var p in digPoints) {
            if (dug >= 2) break;
            Vector3 spawn = c.bucketP + c.bucketQ * new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(-0.25f, 0.05f), Random.Range(0.35f, 0.8f));
            if (soil.Dig(c.bucketP + c.bucketQ * p, spawn)) dug++;
        }
    }

    protected override void ApplyPose(bool snap) {
        var c = Solve();
        Place(trackRb, W(Vector3.zero), FQ, snap);
        Place(cabinRb, c.cabinP, c.cabinQ, snap);
        Place(boomRb, c.boomP, c.boomQ, snap);
        Place(stickRb, c.stickP, c.stickQ, snap);
        Place(bucketRb, c.bucketP, c.bucketQ, snap);
        if (!snap) DigSoil(c);
    }
}
