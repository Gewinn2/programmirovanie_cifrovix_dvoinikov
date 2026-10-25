using UnityEngine;

public enum GranuleKind { Sand, Stone, Brick }

// Метка на сыпучем теле (комок грунта, камень, кирпич): по ней зоны считают, сколько чего в них лежит.
// Сильный удар о землю поднимает облачко пыли.
public class Granule : MonoBehaviour {
    public GranuleKind kind;

    void OnCollisionEnter(Collision c) {
        if (kind == GranuleKind.Brick || c.relativeVelocity.sqrMagnitude < 9f) return;   // слабее 3 м/с - без пыли
        if (c.collider.attachedRigidbody != null && !c.collider.attachedRigidbody.isKinematic) return; // только о землю и технику
        SiteDust.Puff(c.GetContact(0).point, 1, 0.45f + Mathf.Min(1f, c.relativeVelocity.magnitude * 0.05f), kind == GranuleKind.Stone ? SiteDust.Stone : SiteDust.Soil);
    }
}
