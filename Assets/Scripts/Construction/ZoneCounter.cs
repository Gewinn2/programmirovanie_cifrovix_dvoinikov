using System.Collections.Generic;
using UnityEngine;

// Считает сыпучие тела в коробке (кузов самосвала, площадка выгрузки, фундамент). Коробка задаётся самим объектом: центр, размер, поворот.
public class ZoneCounter : MonoBehaviour {
    public static readonly List<ZoneCounter> All = new List<ZoneCounter>();
    public string label = "Зона";
    public Vector3 centerLocal;
    public Vector3 halfSize = Vector3.one;
    public bool sand = true, stone = true, brick = true;
    public bool showInHud = true;
    [System.NonSerialized] public int Count;
    float next;
    static readonly Collider[] buf = new Collider[1024];

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Update() {
        if (Time.time < next) return;
        next = Time.time + 0.4f;
        int n = Physics.OverlapBoxNonAlloc(transform.TransformPoint(centerLocal), halfSize, buf, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        int c = 0;
        for (int i = 0; i < n; i++) {
            Granule g;
            if (!buf[i].TryGetComponent(out g)) continue;
            if ((g.kind == GranuleKind.Sand && sand) || (g.kind == GranuleKind.Stone && stone) || (g.kind == GranuleKind.Brick && brick)) c++;
        }
        Count = c;
    }

    void OnDrawGizmosSelected() {
        Gizmos.matrix = Matrix4x4.TRS(transform.TransformPoint(centerLocal), transform.rotation, Vector3.one);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(Vector3.zero, halfSize * 2f);
    }
}
