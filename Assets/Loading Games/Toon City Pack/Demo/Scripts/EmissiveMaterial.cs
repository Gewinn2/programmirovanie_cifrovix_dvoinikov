using UnityEngine;

// URP replacement for swapping to the Built-in "Unlit/Color" / "Standard" shaders (they render magenta in URP).
public static class EmissiveMaterial {

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    public static void Set(Material material, bool on, Color color) {
        material.SetColor(EmissionColorId, on ? color : Color.black);
        if (on) {
            material.EnableKeyword("_EMISSION");
        } else {
            material.DisableKeyword("_EMISSION");
        }
    }
}
