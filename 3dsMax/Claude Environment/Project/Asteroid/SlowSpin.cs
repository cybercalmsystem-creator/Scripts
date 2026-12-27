using UnityEngine;

// Turns its object slowly about the vertical axis of the world while the game runs. Used by the hexagon sphere (hex_sphere.prefab).
[DisallowMultipleComponent]
public class SlowSpin : MonoBehaviour
{
    [Tooltip("Degrees per second about the vertical. Minus = the other way.")]
    public float degreesPerSecond = 4f;

    void Update() => transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.World);
}
