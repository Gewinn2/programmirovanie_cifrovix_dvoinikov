using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Задние фонари машин Toon City тёмно-красные и на улице выглядят грязно-фиолетовыми (нет ambient-света, тень + туман).
// Заменяем материалы "rear-lights*" на яркий красный с собственным свечением.
public static class CarLightsFix {
    [MenuItem("Tools/City/Practice 12-16/Fix Car Rear Lights")]
    public static void Apply() {
        const string dir = "Assets/Materials/Traffic";
        Directory.CreateDirectory(dir);
        string path = dir + "/rear_lights_red.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        var red = new Color(0.92f, 0.06f, 0.04f);
        m.SetColor("_BaseColor", red);
        m.SetFloat("_Smoothness", 0.5f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", new Color(1.6f, 0.06f, 0.03f));
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(m);

        int n = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include)) {
            var mats = r.sharedMaterials;
            bool ch = false;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && mats[i].name.StartsWith("rear-lights")) { mats[i] = m; ch = true; n++; }
            if (ch) { r.sharedMaterials = mats; EditorUtility.SetDirty(r); }
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkAllScenesDirty();
        Debug.Log("Задние фонари заменены у " + n + " материалов");
    }
}
