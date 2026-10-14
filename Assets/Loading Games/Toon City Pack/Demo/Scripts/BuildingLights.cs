using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BuildingLights : MonoBehaviour {
    public int windowMaterialIndex;
    public Color lightColor;
    public bool areLightsOn;
    private Color defaultColor;
    private Material windowMaterial;

    private void Start() {
        windowMaterial = GetComponent<MeshRenderer>().materials[windowMaterialIndex];
        defaultColor = windowMaterial.color;
        SetLights(areLightsOn);
    }

    public void SetLights(bool isOn) {
        Color onColor = lightColor;
        onColor.a = defaultColor.a;

        windowMaterial.color = isOn ? onColor : defaultColor;
        EmissiveMaterial.Set(windowMaterial, isOn, onColor);
    }
}
