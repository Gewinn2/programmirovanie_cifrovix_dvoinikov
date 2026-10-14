using System.Collections.Generic;
using UnityEngine;

// Полоса движения: ломаная в мировых координатах + скоростные ограничения по точкам.
public class LaneSegment {
    public int id;
    public string label;
    public Vector3[] pts;
    public float[] cum;      // накопленная длина в каждой точке
    public float[] cap;      // допустимая скорость в точке (кривизна + ограничение дороги)
    public float length;
    public readonly List<LaneSegment> next = new List<LaneSegment>();
    public TrafficSignal signal;   // если не null - перед въездом на сегмент стоит светофор
    public int group;
    public bool isSource, isSink, isJunction, internalEnd;
    public RoadPiece piece;

    public void Init(List<Vector3> points, float roadLimit, float lateralAccel) {
        pts = points.ToArray();
        cum = new float[pts.Length];
        cap = new float[pts.Length];
        for (int i = 1; i < pts.Length; i++) cum[i] = cum[i - 1] + Vector3.Distance(pts[i - 1], pts[i]);
        length = cum[pts.Length - 1];
        for (int i = 0; i < pts.Length; i++) cap[i] = roadLimit;
        if (pts.Length > 2) {
            for (int i = 1; i < pts.Length - 1; i++) {
                Vector3 a = pts[i] - pts[i - 1]; a.y = 0;
                Vector3 b = pts[i + 1] - pts[i]; b.y = 0;
                float la = a.magnitude, lb = b.magnitude;
                if (la < 1e-4f || lb < 1e-4f) continue;
                float ang = Vector3.Angle(a, b) * Mathf.Deg2Rad;
                float k = ang / (0.5f * (la + lb));
                cap[i] = Mathf.Clamp(Mathf.Sqrt(lateralAccel / Mathf.Max(k, 1e-4f)), 2.2f, roadLimit);
            }
            cap[0] = Mathf.Min(cap[0], cap[1]);
            cap[pts.Length - 1] = Mathf.Min(cap[pts.Length - 1], cap[pts.Length - 2]);
            float[] sm = (float[])cap.Clone();
            for (int i = 1; i < pts.Length - 1; i++) sm[i] = Mathf.Min(cap[i - 1], Mathf.Min(cap[i], cap[i + 1]));
            cap = sm;
        }
    }

    int IndexAt(float s) {
        int i = 0;
        while (i < pts.Length - 2 && cum[i + 1] < s) i++;
        return i;
    }

    public void Sample(float s, out Vector3 p, out Vector3 dir) {
        s = Mathf.Clamp(s, 0f, length);
        int i = IndexAt(s);
        float seg = cum[i + 1] - cum[i];
        float t = seg > 1e-5f ? (s - cum[i]) / seg : 0f;
        p = Vector3.Lerp(pts[i], pts[i + 1], t);
        dir = pts[i + 1] - pts[i];
        dir.y = 0;
        dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : Vector3.forward;
    }

    public float CapAt(float s) {
        s = Mathf.Clamp(s, 0f, length);
        int i = IndexAt(s);
        float seg = cum[i + 1] - cum[i];
        float t = seg > 1e-5f ? (s - cum[i]) / seg : 0f;
        return Mathf.Lerp(cap[i], cap[i + 1], t);
    }
}

public enum SignalColor { Green, Yellow, Red }

// Светофор перекрёстка: две фазы (группа 0 - оси X, группа 1 - оси Z), жёлтый и "всё красное".
public class TrafficSignal {
    public const float GreenTime = 9f, YellowTime = 2f, ClearTime = 1.5f;
    public const float Cycle = 2f * (GreenTime + YellowTime + ClearTime);

    public Vector3 center;
    public float timer;
    public readonly List<TrafficLights>[] lights = { new List<TrafficLights>(), new List<TrafficLights>() };
    SignalColor[] shown = { SignalColor.Red, SignalColor.Red };
    bool first = true;

    float PhaseTime(int group) {
        float t = Mathf.Repeat(timer - group * (GreenTime + YellowTime + ClearTime), Cycle);
        return t;
    }

    public SignalColor GetColor(int group) {
        float t = PhaseTime(group);
        if (t < GreenTime) return SignalColor.Green;
        if (t < GreenTime + YellowTime) return SignalColor.Yellow;
        return SignalColor.Red;
    }

    public float TimeToGreen(int group) {
        float t = PhaseTime(group);
        return t < GreenTime ? 0f : Cycle - t;
    }

    public void Tick(float dt) {
        timer += dt;
        for (int g = 0; g < 2; g++) {
            SignalColor c = GetColor(g);
            if (!first && c == shown[g]) continue;
            shown[g] = c;
            LightColor lc = c == SignalColor.Green ? LightColor.Green : c == SignalColor.Yellow ? LightColor.Yellow : LightColor.Red;
            foreach (var l in lights[g]) if (l != null) l.SetLight(lc);
        }
        first = false;
    }
}

public enum PieceKind { Linear, Half, Curve, X, T, LJRight, LJLeft, End, Round }

public class RoadPiece {
    public PieceKind kind;
    public Transform tf;
    public Vector2[] portPos, portN;      // локальные координаты (x, z)
    public Vector3[] wPos, wN;            // мировые
    public RoadPiece[] matchPiece;
    public int[] matchIdx;
    public List<LaneSegment>[] entering, exiting;
    public TrafficSignal signal;
    public int component = -1;
    public Vector3 Center => tf.TransformPoint(new Vector3(portPos.Length > 0 ? CenterLocal.x : 0, 0, CenterLocal.y));
    public Vector2 CenterLocal;
}

// Строит граф полос и тротуаров из дорожных деталей сцены Toon City Pack (по имени меша).
public class RoadNetwork {
    public const float LaneOffset = 2.1f;      // смещение центра полосы от оси дороги
    public const float SidewalkOffset = 4.9f;  // центр тротуара
    public const float LaneY = -0.05f;
    public const float SidewalkY = 0.11f;
    public const float RoadLimit = 10f;
    public const float LateralAccel = 2.4f;

    const float ArmHalf = 8.41f, RoundPort = 19.7f, RoundLane = 16.05f;

    public readonly List<RoadPiece> pieces = new List<RoadPiece>();
    public readonly List<LaneSegment> segments = new List<LaneSegment>();
    public readonly List<LaneSegment> sources = new List<LaneSegment>();
    public readonly List<TrafficSignal> signals = new List<TrafficSignal>();
    public readonly List<RoadPiece> signalPieces = new List<RoadPiece>();

    public static bool TryKind(string meshName, out PieceKind kind) {
        switch (meshName) {
            case "two-lane-linear-road-piece": kind = PieceKind.Linear; return true;
            case "two-lane-linear-half": kind = PieceKind.Half; return true;
            case "two-lane-curved-road-piece": kind = PieceKind.Curve; return true;
            case "two-lane-intersaction": kind = PieceKind.X; return true;
            case "two-lane-T-junction": case "two-lane-T-junction-": kind = PieceKind.T; return true;
            case "two-lane-L-junction-right": kind = PieceKind.LJRight; return true;
            case "two-lane-L-junction-left": kind = PieceKind.LJLeft; return true;
            case "two-lane-linear-road-end-piece": kind = PieceKind.End; return true;
            case "two-lane-road-roundabout": kind = PieceKind.Round; return true;
        }
        kind = PieceKind.Linear;
        return false;
    }

    // ---------- геометрия ----------
    static Vector2 Right(Vector2 h) { return new Vector2(h.y, -h.x); }

    static List<Vector2> Bezier(Vector2 p0, Vector2 c1, Vector2 c2, Vector2 p3, int n) {
        var l = new List<Vector2>(n + 1);
        for (int i = 0; i <= n; i++) {
            float t = i / (float)n, u = 1 - t;
            l.Add(u * u * u * p0 + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * p3);
        }
        return l;
    }

    // Плавное соединение двух направленных точек
    static List<Vector2> Connect(Vector2 p0, Vector2 d0, Vector2 p1, Vector2 d1) {
        float chord = (p1 - p0).magnitude;
        float turn = Vector2.Angle(d0, d1);
        Vector2 off = p1 - p0;
        bool straight = turn < 1f && Mathf.Abs(off.x * d0.y - off.y * d0.x) < 0.05f;
        if (straight) return new List<Vector2> { p0, p1 };
        float k = Mathf.Lerp(0.3333f, 0.3905f, Mathf.Clamp01(turn / 90f));
        int n = Mathf.Clamp(Mathf.CeilToInt(chord * (turn > 5f ? 1.2f : 0.5f)), 3, 28);
        return Bezier(p0, p0 + d0 * chord * k, p1 - d1 * chord * k, p1, n);
    }

    static Vector2 Polar(float r, float deg) {
        float a = deg * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
    }

    static Vector2 Tangent(float deg) {
        float a = deg * Mathf.Deg2Rad;
        return new Vector2(-Mathf.Sin(a), Mathf.Cos(a));
    }

    static void DefinePorts(RoadPiece p) {
        switch (p.kind) {
            case PieceKind.Linear:
                p.portPos = new[] { new Vector2(0, 0), new Vector2(0, 11.2f) };
                p.portN = new[] { new Vector2(0, -1), new Vector2(0, 1) };
                p.CenterLocal = new Vector2(0, 5.6f);
                break;
            case PieceKind.Half:
                p.portPos = new[] { new Vector2(0, 0), new Vector2(0, 5.6f) };
                p.portN = new[] { new Vector2(0, -1), new Vector2(0, 1) };
                p.CenterLocal = new Vector2(0, 2.8f);
                break;
            case PieceKind.Curve:
                p.portPos = new[] { new Vector2(0, 0), new Vector2(16.8f, 16.8f) };
                p.portN = new[] { new Vector2(0, -1), new Vector2(1, 0) };
                p.CenterLocal = new Vector2(6f, 10f);
                break;
            case PieceKind.X:
                p.portPos = new[] { new Vector2(0, 0), new Vector2(0, 16.82f), new Vector2(-ArmHalf, ArmHalf), new Vector2(ArmHalf, ArmHalf) };
                p.portN = new[] { new Vector2(0, -1), new Vector2(0, 1), new Vector2(-1, 0), new Vector2(1, 0) };
                p.CenterLocal = new Vector2(0, ArmHalf);
                break;
            case PieceKind.T:
                p.portPos = new[] { new Vector2(0, 0), new Vector2(-ArmHalf, ArmHalf), new Vector2(ArmHalf, ArmHalf) };
                p.portN = new[] { new Vector2(0, -1), new Vector2(-1, 0), new Vector2(1, 0) };
                p.CenterLocal = new Vector2(0, ArmHalf);
                break;
            case PieceKind.LJRight:
                p.portPos = new[] { new Vector2(0, 0), new Vector2(ArmHalf, ArmHalf) };
                p.portN = new[] { new Vector2(0, -1), new Vector2(1, 0) };
                p.CenterLocal = new Vector2(3f, 5f);
                break;
            case PieceKind.LJLeft:
                p.portPos = new[] { new Vector2(0, 0), new Vector2(-ArmHalf, ArmHalf) };
                p.portN = new[] { new Vector2(0, -1), new Vector2(-1, 0) };
                p.CenterLocal = new Vector2(-3f, 5f);
                break;
            case PieceKind.End:
                p.portPos = new[] { new Vector2(0, 0) };
                p.portN = new[] { new Vector2(0, -1) };
                p.CenterLocal = new Vector2(0, 7f);
                break;
            case PieceKind.Round:
                p.portPos = new Vector2[4]; p.portN = new Vector2[4];
                for (int i = 0; i < 4; i++) { p.portN[i] = Polar(1, i * 90f); p.portPos[i] = p.portN[i] * RoundPort; }
                p.CenterLocal = Vector2.zero;
                break;
        }
    }

    Vector3 ToWorld(RoadPiece p, Vector2 l, float y) { return p.tf.TransformPoint(new Vector3(l.x, y, l.y)); }

    LaneSegment AddSegment(RoadPiece p, List<Vector2> local, int inPort, int outPort, string label, bool junction) {
        var pts = new List<Vector3>(local.Count);
        foreach (var l in local) pts.Add(ToWorld(p, l, LaneY));
        var seg = new LaneSegment { id = segments.Count, label = label, piece = p, isJunction = junction };
        seg.Init(pts, RoadLimit, LateralAccel);
        segments.Add(seg);
        if (inPort >= 0) p.entering[inPort].Add(seg);
        if (outPort >= 0) p.exiting[outPort].Add(seg);
        return seg;
    }

    Vector2 EntryPt(RoadPiece p, int i) { return p.portPos[i] + Right(-p.portN[i]) * LaneOffset; }
    Vector2 ExitPt(RoadPiece p, int i) { return p.portPos[i] + Right(p.portN[i]) * LaneOffset; }

    void BuildLanes(RoadPiece p) {
        int n = p.portPos.Length;
        p.entering = new List<LaneSegment>[n]; p.exiting = new List<LaneSegment>[n];
        for (int i = 0; i < n; i++) { p.entering[i] = new List<LaneSegment>(); p.exiting[i] = new List<LaneSegment>(); }
        string nm = p.tf.name;
        switch (p.kind) {
            case PieceKind.End: {
                // тупик: въезжающая полоса заканчивается (машина исчезает, когда её не видно),
                // выезжающая начинается (новые машины появляются там же, когда игрок не смотрит)
                Vector2 a = EntryPt(p, 0), b = ExitPt(p, 0);
                var inSeg = AddSegment(p, new List<Vector2> { a, a + new Vector2(0, 12f) }, 0, -1, nm + " dead-end in", false);
                var outSeg = AddSegment(p, new List<Vector2> { b + new Vector2(0, 12f), b }, -1, 0, nm + " dead-end out", false);
                inSeg.isSink = true; inSeg.internalEnd = true;
                outSeg.isSource = true; outSeg.internalEnd = true;
                break;
            }
            case PieceKind.Round: {
                for (int i = 0; i < 4; i++) {
                    for (int j = 0; j < 4; j++) {
                        if (i == j) continue;
                        float ai = i * 90f, aj = j * 90f;
                        float thIn = ai + 20f;
                        float span = Mathf.Repeat((aj - 20f) - thIn, 360f);
                        Vector2 pIn = EntryPt(p, i), pOut = ExitPt(p, j);
                        var pts = Connect(pIn, -p.portN[i], Polar(RoundLane, thIn), Tangent(thIn));
                        int steps = Mathf.Max(2, Mathf.CeilToInt(span * Mathf.Deg2Rad * RoundLane / 1.2f));
                        for (int k = 1; k <= steps; k++) pts.Add(Polar(RoundLane, thIn + span * k / steps));
                        var tail = Connect(Polar(RoundLane, aj - 20f), Tangent(aj - 20f), pOut, p.portN[j]);
                        for (int k = 1; k < tail.Count; k++) pts.Add(tail[k]);
                        AddSegment(p, pts, i, j, nm + " ring " + i + ">" + j, true);
                    }
                }
                break;
            }
            default: {
                bool junction = p.kind == PieceKind.X || p.kind == PieceKind.T || p.kind == PieceKind.LJRight || p.kind == PieceKind.LJLeft;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++) {
                        if (i == j) continue;
                        var pts = Connect(EntryPt(p, i), -p.portN[i], ExitPt(p, j), p.portN[j]);
                        AddSegment(p, pts, i, j, nm + " " + i + ">" + j, junction);
                    }
                break;
            }
        }
    }

    public int minComponentSize = 4;

    public void Build(float matchTolerance = 3.5f) {
        pieces.Clear(); segments.Clear(); sources.Clear(); signals.Clear(); signalPieces.Clear();
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude)) {
            if (mf.sharedMesh == null) continue;
            if (!TryKind(mf.sharedMesh.name, out PieceKind kind)) continue;
            // у "половинок" в FBX меш называется так же, как у полной плитки - различаем по длине меша
            if (kind == PieceKind.Linear && mf.sharedMesh.bounds.size.z < 8f) kind = PieceKind.Half;
            var p = new RoadPiece { kind = kind, tf = mf.transform };
            DefinePorts(p);
            int n = p.portPos.Length;
            p.wPos = new Vector3[n]; p.wN = new Vector3[n];
            for (int i = 0; i < n; i++) {
                p.wPos[i] = p.tf.TransformPoint(new Vector3(p.portPos[i].x, 0, p.portPos[i].y));
                p.wN[i] = p.tf.TransformDirection(new Vector3(p.portN[i].x, 0, p.portN[i].y)).normalized;
            }
            p.matchPiece = new RoadPiece[n]; p.matchIdx = new int[n];
            for (int i = 0; i < n; i++) p.matchIdx[i] = -1;
            BuildLanes(p);
            pieces.Add(p);
        }
        MatchPorts(matchTolerance);
        AssignComponents();
        LinkSegments();
        CreateSignals();
    }

    void MatchPorts(float tol) {
        // жадное сопоставление по расстоянию
        var cand = new List<(float d, RoadPiece a, int ia, RoadPiece b, int ib)>();
        for (int x = 0; x < pieces.Count; x++)
            for (int y = x + 1; y < pieces.Count; y++) {
                var a = pieces[x]; var b = pieces[y];
                for (int i = 0; i < a.wPos.Length; i++)
                    for (int j = 0; j < b.wPos.Length; j++) {
                        Vector3 d = a.wPos[i] - b.wPos[j]; d.y = 0;
                        if (d.magnitude > tol) continue;
                        if (Vector3.Dot(a.wN[i], b.wN[j]) > -0.8f) continue;
                        cand.Add((d.magnitude, a, i, b, j));
                    }
            }
        cand.Sort((u, v) => u.d.CompareTo(v.d));
        foreach (var c in cand) {
            if (c.a.matchPiece[c.ia] != null || c.b.matchPiece[c.ib] != null) continue;
            c.a.matchPiece[c.ia] = c.b; c.a.matchIdx[c.ia] = c.ib;
            c.b.matchPiece[c.ib] = c.a; c.b.matchIdx[c.ib] = c.ia;
        }
    }

    void AssignComponents() {
        int comp = 0;
        var sizes = new List<int>();
        foreach (var p in pieces) {
            if (p.component >= 0) continue;
            int count = 0;
            var stack = new Stack<RoadPiece>(); stack.Push(p); p.component = comp;
            while (stack.Count > 0) {
                var q = stack.Pop(); count++;
                foreach (var m in q.matchPiece) if (m != null && m.component < 0) { m.component = comp; stack.Push(m); }
            }
            sizes.Add(count); comp++;
        }
        // мелкие обособленные куски (одиночная плитка и т.п.) в трафике не участвуют
        for (int i = pieces.Count - 1; i >= 0; i--) {
            if (sizes[pieces[i].component] >= minComponentSize) continue;
            var dropped = pieces[i];
            segments.RemoveAll(sg => sg.piece == dropped);
            pieces.RemoveAt(i);
        }
        for (int i = 0; i < segments.Count; i++) segments[i].id = i;
    }

    void LinkSegments() {
        foreach (var sg in segments) if (sg.internalEnd && sg.isSource) sources.Add(sg);
        foreach (var p in pieces) {
            for (int i = 0; i < p.portPos.Length; i++) {
                var q = p.matchPiece[i];
                if (q != null && !pieces.Contains(q)) { p.matchPiece[i] = null; q = null; }
                if (q == null) {
                    foreach (var s in p.entering[i]) { s.isSource = true; sources.Add(s); }
                    foreach (var s in p.exiting[i]) s.isSink = true;
                    continue;
                }
                int j = p.matchIdx[i];
                foreach (var s in p.exiting[i]) foreach (var t in q.entering[j]) if (!s.next.Contains(t)) s.next.Add(t);
            }
        }
    }

    public static int AxisGroup(Vector3 n) { return Mathf.Abs(n.x) >= Mathf.Abs(n.z) ? 0 : 1; }

    void CreateSignals() {
        foreach (var p in pieces) {
            if (p.kind != PieceKind.X && p.kind != PieceKind.T) continue;
            var sig = new TrafficSignal { center = p.Center, timer = Random.Range(0f, TrafficSignal.Cycle) };
            p.signal = sig;
            signals.Add(sig); signalPieces.Add(p);
            for (int i = 0; i < p.portPos.Length; i++) {
                int g = AxisGroup(p.wN[i]);
                foreach (var s in p.entering[i]) { s.signal = sig; s.group = g; }
            }
        }
    }

    // Привязка существующих в сцене объектов TrafficLights к сигналам перекрёстков
    public int BindLights() {
        int bound = 0;
        foreach (var tl in Object.FindObjectsByType<TrafficLights>(FindObjectsInactive.Exclude)) {
            RoadPiece best = null; float bd = 20f;
            foreach (var sp in signalPieces) {
                float d = Vector3.Distance(sp.Center, tl.transform.position);
                if (d < bd) { bd = d; best = sp; }
            }
            if (best == null) continue;
            int bi = 0; float bdot = -2f;
            Vector3 f = tl.transform.forward; f.y = 0; f.Normalize();
            for (int i = 0; i < best.wN.Length; i++) {
                float dt = Vector3.Dot(f, best.wN[i]);
                if (dt > bdot) { bdot = dt; bi = i; }
            }
            best.signal.lights[AxisGroup(best.wN[bi])].Add(tl);
            bound++;
        }
        return bound;
    }

    // ---------- тротуары ----------
    public class WalkNode { public Vector3 pos; public readonly List<WalkLink> links = new List<WalkLink>(); }
    public class WalkLink {
        public Vector3[] pts; public float[] cum; public float length;
        public WalkNode a, b;
        public TrafficSignal signal; public int group; public bool crossing;
        public void Init(List<Vector3> p) {
            pts = p.ToArray(); cum = new float[pts.Length];
            for (int i = 1; i < pts.Length; i++) cum[i] = cum[i - 1] + Vector3.Distance(pts[i - 1], pts[i]);
            length = cum[pts.Length - 1];
        }
        public Vector3 Sample(float s) {
            s = Mathf.Clamp(s, 0f, length);
            int i = 0;
            while (i < pts.Length - 2 && cum[i + 1] < s) i++;
            float seg = cum[i + 1] - cum[i];
            return Vector3.Lerp(pts[i], pts[i + 1], seg > 1e-5f ? (s - cum[i]) / seg : 0f);
        }
    }

    public readonly List<WalkNode> walkNodes = new List<WalkNode>();
    public readonly List<WalkLink> walkLinks = new List<WalkLink>();

    WalkNode NodeAt(Vector3 pos) {
        foreach (var n in walkNodes) {
            Vector3 d = n.pos - pos; d.y = 0;
            if (d.sqrMagnitude < 1.0f) return n;
        }
        var nn = new WalkNode { pos = pos };
        walkNodes.Add(nn);
        return nn;
    }

    void AddWalk(RoadPiece p, List<Vector2> local, float yEnd, float yMid, TrafficSignal sig, int group, bool crossing) {
        var pts = new List<Vector3>(local.Count);
        for (int i = 0; i < local.Count; i++) pts.Add(ToWorld(p, local[i], (i == 0 || i == local.Count - 1) ? yEnd : yMid));
        var link = new WalkLink { signal = sig, group = group, crossing = crossing };
        link.Init(pts);
        if (link.length < 0.3f) return;
        link.a = NodeAt(pts[0]); link.b = NodeAt(pts[pts.Count - 1]);
        if (link.a == link.b) return;
        link.a.links.Add(link); link.b.links.Add(link);
        walkLinks.Add(link);
    }

    public void BuildSidewalks() {
        walkNodes.Clear(); walkLinks.Clear();
        foreach (var p in pieces) {
            int n = p.portPos.Length;
            // две точки тротуара на каждый порт
            var pts = new List<(Vector2 pos, int port, int side, float ang)>();
            for (int i = 0; i < n; i++) {
                Vector2 r = Right(p.portN[i]);
                for (int s = -1; s <= 1; s += 2) {
                    Vector2 pos = p.portPos[i] + r * (SidewalkOffset * s);
                    Vector2 d = pos - p.CenterLocal;
                    pts.Add((pos, i, s, Mathf.Atan2(d.y, d.x)));
                }
            }
            pts.Sort((u, v) => u.ang.CompareTo(v.ang));
            for (int k = 0; k < pts.Count; k++) {
                var u = pts[k]; var v = pts[(k + 1) % pts.Count];
                if (u.port == v.port) continue;
                List<Vector2> path;
                if (p.kind == PieceKind.Round) {
                    // дуга по внешнему краю кольца
                    float a0 = Mathf.Atan2(u.pos.y, u.pos.x) * Mathf.Rad2Deg, a1 = Mathf.Atan2(v.pos.y, v.pos.x) * Mathf.Rad2Deg;
                    float span = Mathf.Repeat(a1 - a0, 360f);
                    path = new List<Vector2> { u.pos };
                    int steps = Mathf.Max(2, Mathf.CeilToInt(span * Mathf.Deg2Rad * 21f / 1.5f));
                    for (int q = 1; q < steps; q++) path.Add(Polar(21f, a0 + span * q / steps));
                    path.Add(v.pos);
                } else if (p.kind == PieceKind.End) {
                    path = Bezier(u.pos, u.pos + new Vector2(0, 12f), v.pos + new Vector2(0, 12f), v.pos, 14);
                } else {
                    path = Connect(u.pos, -p.portN[u.port], v.pos, p.portN[v.port]);
                }
                AddWalk(p, path, SidewalkY, SidewalkY, null, 0, false);
            }
            // пешеходные переходы на сигнальных перекрёстках
            if (p.signal != null) {
                for (int i = 0; i < n; i++) {
                    Vector2 r = Right(p.portN[i]);
                    Vector2 inward = -p.portN[i] * 1.3f;
                    Vector2 a = p.portPos[i] - r * SidewalkOffset, b = p.portPos[i] + r * SidewalkOffset;
                    var path = new List<Vector2> { a, a + inward, b + inward, b };
                    AddWalk(p, path, SidewalkY, LaneY, p.signal, AxisGroup(p.wN[i]), true);
                }
            }
        }
    }
}
