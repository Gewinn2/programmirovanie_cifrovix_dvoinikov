using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class StreetLight : MonoBehaviour {

    public Light[] lights;
    public bool isOn;

    private Material lampMaterial;

    private void Start() {
        SetLight(isOn);
    }

    private void OnDestroy() {
        if (lampMaterial != null) {
            Destroy(lampMaterial);
        }
    }

    public void SetLight(bool isOn) {
        this.isOn = isOn;

        if (lampMaterial == null) {
            lampMaterial = GetComponent<MeshRenderer>().materials[1];
        }

        Color color = lights[0].color;
        lampMaterial.color = color;
        EmissiveMaterial.Set(lampMaterial, isOn, color);

        foreach(Light l in lights) {
            l.gameObject.SetActive(isOn);
        }
    }
}
