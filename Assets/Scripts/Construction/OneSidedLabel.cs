using UnityEngine;
using UnityEngine.Rendering;

// TextMesh рисуется без отсечения обратной стороны и без проверки глубины, поэтому надпись просвечивала бы сквозь табличку
// и читалась зеркально с обратной стороны. Прячем её для камер, которые смотрят на табличку сзади, издалека и из-за препятствий (иначе видна через всю карту).
[ExecuteAlways]
[RequireComponent(typeof(MeshRenderer))]
public class OneSidedLabel : MonoBehaviour {
    public float maxDistance = 60f;   // дальше надпись не рисуется
    MeshRenderer mr;

    void OnEnable() { mr = GetComponent<MeshRenderer>(); RenderPipelineManager.beginCameraRendering += OnBegin; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= OnBegin; if (mr != null) mr.enabled = true; }

    // текст читается правильно, если смотреть вдоль +Z объекта (камера находится со стороны -Z)
    void OnBegin(ScriptableRenderContext ctx, Camera cam) {
        if (mr == null) return;
        Vector3 to = cam.transform.position - transform.position;
        bool visible = Vector3.Dot(to, transform.forward) < 0f && to.magnitude <= maxDistance;
        // загорожена зданием/забором: луч от камеры к надписи (конец чуть ближе к камере, чтобы не упереться в саму табличку)
        if (visible && Physics.Linecast(cam.transform.position, transform.position + to.normalized * 0.3f, ~0, QueryTriggerInteraction.Ignore)) visible = false;
        mr.enabled = visible;
    }
}
