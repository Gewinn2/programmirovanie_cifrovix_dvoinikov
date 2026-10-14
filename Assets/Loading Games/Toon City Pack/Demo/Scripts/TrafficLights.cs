using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum LightColor { Red, Yellow, Green, None }
public class TrafficLights : MonoBehaviour {

    public LightColor activeLight;
    private Material[] materials;

    private void Start() {
        materials = GetComponent<MeshRenderer>().materials;
        SetLight(activeLight);
    }

    public void SetLight(LightColor color) {
        // mat 1 : green, mat 2 : yellow, mat 3 : red
        int activeIndex = 0;
        switch (color) {
            case LightColor.Green:
                activeIndex = 1;
                break;

            case LightColor.Yellow:
                activeIndex = 2;
                break;

            case LightColor.Red:
                activeIndex = 3;
                break;
        }

        for(int i = 1; i < 4; i++) {
            EmissiveMaterial.Set(materials[i], activeIndex == i, materials[i].color);
        }
    }

}
