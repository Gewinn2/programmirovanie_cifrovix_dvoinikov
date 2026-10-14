using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PoliceSiren : MonoBehaviour {

    public GameObject blueLight, redLight;
    public bool isSirenOn;
    public float colorInterval;
    private float timer;
    private Material[] materials;
    private bool isBlueLit;

    private void Start() {
        materials = GetComponent<MeshRenderer>().materials;
    }

    private void Update() {
        if (isSirenOn) {
            if(timer > colorInterval) {
                // index 3 : blue, index 4 : red
                bool wasBlueLit = isBlueLit;
                isBlueLit = !wasBlueLit;

                blueLight.SetActive(isBlueLit);
                redLight.SetActive(!isBlueLit);

                EmissiveMaterial.Set(materials[3], isBlueLit, materials[3].color);
                EmissiveMaterial.Set(materials[4], !isBlueLit, materials[4].color);

                timer = 0;
            }

            timer += Time.deltaTime;
        }
    }
}
