using UnityEngine;

// Switches the light of the hexagon sphere (hex_sphere.prefab) on when the game starts: seams, cells and the glow around it.
// In the editor, before and after the game, the sphere is dark. The shaders read the global _HexPower (HexSphere.hlsl).
[DisallowMultipleComponent]
public class HexSphereLight : MonoBehaviour
{
    static readonly int Power = Shader.PropertyToID("_HexPower");

    [Tooltip("Seconds in which the light comes up after the start of the game. 0 = at once.")]
    [Min(0f)] public float fadeIn = 3f;

    float lit;

    void OnEnable() { lit = 0f; Shader.SetGlobalFloat(Power, 0f); }
    void OnDisable() => Shader.SetGlobalFloat(Power, 0f);

    void Update()
    {
        if (lit >= 1f) return;
        lit = fadeIn > 0.01f ? Mathf.Min(1f, lit + Mathf.Min(Time.deltaTime, 0.05f) / fadeIn) : 1f;      // a long first frame does not skip the start
        Shader.SetGlobalFloat(Power, Mathf.SmoothStep(0f, 1f, lit));
    }
}
