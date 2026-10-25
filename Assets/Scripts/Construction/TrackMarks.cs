using System.Collections.Generic;
using UnityEngine;

// Следы гусениц и колёс: через каждые ~0.6 м пути под каждой точкой опоры ставится тёмная плашка на землю.
// Хранится не больше maxMarks плашек на машину (кольцевой буфер), поэтому старые следы постепенно пропадают.
public class TrackMarks : MonoBehaviour {
    public Vector3[] contacts;           // точки опоры в системе машины (x, z); y игнорируется
    public float width = 0.8f;
    public float spacing = 0.6f;
    public int maxMarks = 140;

    Machine machine;
    Transform[] marks;
    Vector3[] last;
    int next;
    static Mesh quad;
    static Material mat;
    Transform root;

    void Start() { machine = GetComponent<Machine>(); }

    static void Prepare() {
        if (quad == null) {
            quad = new Mesh { name = "track_quad" };
            quad.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) };
            quad.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quad.RecalculateNormals(); quad.hideFlags = HideFlags.HideAndDontSave;
        }
        if (mat == null) {
            var sh = Shader.Find("Sprites/Default");
            if (sh == null) return;
            mat = new Material(sh) { color = new Color(0.16f, 0.12f, 0.08f, 0.5f), hideFlags = HideFlags.HideAndDontSave };
            // мягкие края: тот же круг, что и у пыли, но вытянутый
            var t = new Texture2D(16, 16, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) {
                float ex = Mathf.Abs(x - 7.5f) / 8f, ez = Mathf.Abs(y - 7.5f) / 8f;
                float a = Mathf.Clamp01(1.4f - Mathf.Max(ex * 1.2f, ez * 1.6f) * 1.4f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            t.Apply(); mat.mainTexture = t;
        }
    }

    float dustNext;

    void FixedUpdate() {
        if (machine == null || contacts == null || contacts.Length == 0) return;
        if (Mathf.Abs(machine.Speed) < 0.15f && !machine.Turning) return;
        // пыль из-под хода: чем быстрее, тем гуще
        if (Time.time >= dustNext && Mathf.Abs(machine.Speed) > 0.8f) {
            dustNext = Time.time + Mathf.Lerp(0.5f, 0.15f, Mathf.Clamp01(Mathf.Abs(machine.Speed) / 8f));
            Quaternion yq = Quaternion.Euler(0f, machine.Yaw, 0f);
            Vector3 c = contacts[Random.Range(0, contacts.Length)];
            SiteDust.Puff(machine.Position + yq * new Vector3(c.x, 0.2f, c.z - Mathf.Sign(machine.Speed) * 0.8f), 1, 0.8f + Mathf.Abs(machine.Speed) * 0.12f, SiteDust.Soil);
        }
        if (marks == null) {
            Prepare();
            if (mat == null) { enabled = false; return; }
            marks = new Transform[maxMarks];
            last = new Vector3[contacts.Length];
            var r = new GameObject("TrackMarks_" + name); root = r.transform;
            for (int i = 0; i < last.Length; i++) last[i] = new Vector3(float.NaN, 0, 0);
        }
        Quaternion q = Quaternion.Euler(0f, machine.Yaw, 0f);
        for (int i = 0; i < contacts.Length; i++) {
            Vector3 p = machine.Position + q * new Vector3(contacts[i].x, 0f, contacts[i].z);
            if (!float.IsNaN(last[i].x) && (p - last[i]).sqrMagnitude < spacing * spacing) continue;
            last[i] = p;
            var t = marks[next];
            if (t == null) {
                var g = new GameObject("mark");
                g.transform.SetParent(root, false);
                g.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                marks[next] = t = g.transform;
            }
            t.position = new Vector3(p.x, machine.Position.y + 0.025f, p.z);
            t.rotation = q;
            t.localScale = new Vector3(width, 1f, spacing * 1.25f);
            next = (next + 1) % maxMarks;
        }
    }

    void OnDestroy() { if (root != null) Destroy(root.gameObject); }
}
