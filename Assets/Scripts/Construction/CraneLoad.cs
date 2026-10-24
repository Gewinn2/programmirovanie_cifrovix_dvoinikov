using System.Collections.Generic;
using UnityEngine;

// Груз, который башенный кран может зацепить крюком: контейнер с кирпичом, бетонные блоки.
[RequireComponent(typeof(Rigidbody))]
public class CraneLoad : MonoBehaviour {
    public static readonly List<CraneLoad> All = new List<CraneLoad>();
    public string displayName = "груз";
    public Vector3 attachLocal = new Vector3(0f, 1f, 0f);   // точка строповки (в системе груза)
    [System.NonSerialized] public bool held;
    public Rigidbody Body { get; private set; }

    void Awake() { Body = GetComponent<Rigidbody>(); }
    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }
    public Vector3 AttachWorld { get { return transform.TransformPoint(attachLocal); } }
}
