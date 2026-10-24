using UnityEngine;
using UnityEngine.Rendering;

// TextMesh рисуется без отсечения обратной стороны и без проверки глубины, поэтому надпись просвечивала бы сквозь табличку
// и читалась зеркально с обратной стороны. Прячем её для камер, которые смотрят на табличку сзади.
[ExecuteAlways]
[RequireComponent(typeof(MeshRenderer))]
public class OneSidedLabel : MonoBehaviour {
    MeshRenderer mr;

    void OnEnable() { mr = GetComponent<MeshRenderer>(); RenderPipelineManager.beginCameraRendering += OnBegin; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= OnBegin; if (mr != null) mr.enabled = true; }

    // текст читается правильно, если смотреть вдоль +Z объекта (камера находится со стороны -Z)
    void OnBegin(ScriptableRenderContext ctx, Camera cam) {
        if (mr == null) return;
        mr.enabled = Vector3.Dot(cam.transform.position - transform.position, transform.forward) < 0f;
    }
}
