using UnityEngine;

public enum GranuleKind { Sand, Stone, Brick }

// Метка на сыпучем теле (комок грунта, камень, кирпич): по ней зоны считают, сколько чего в них лежит.
public class Granule : MonoBehaviour {
    public GranuleKind kind;
}
