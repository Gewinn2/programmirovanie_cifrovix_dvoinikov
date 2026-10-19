using System.Collections.Generic;
using UnityEngine;

// Объём комнаты (триггер): по нему понимаем, что игрок находится внутри (подсказки клавиш, кнопка жалюзи).
[RequireComponent(typeof(BoxCollider))]
public class RoomZone : MonoBehaviour {
    static readonly List<BoxCollider> zones = new List<BoxCollider>();
    BoxCollider box;

    void OnEnable() { box = GetComponent<BoxCollider>(); zones.Add(box); }
    void OnDisable() { zones.Remove(box); }

    public static bool Contains(Vector3 p) {
        foreach (var z in zones) if (z != null && z.bounds.Contains(p)) return true;
        return false;
    }
}
