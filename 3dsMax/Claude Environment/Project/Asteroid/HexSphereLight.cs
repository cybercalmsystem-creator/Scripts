using UnityEngine;

// Switches the light of the hexagon sphere (hex_sphere.prefab) on when the player starts the game from the menu: seams, cells and
// the glow around it. In the editor, in the start menu and after the return to it the sphere is dark.
// The shaders read the global _HexPower (HexSphere.hlsl).
[DisallowMultipleComponent]
public class HexSphereLight : MonoBehaviour
{
    static readonly int Power = Shader.PropertyToID("_HexPower");

    [Tooltip("Seconds in which the light comes up after the start of the game. 0 = at once.")]
    [Min(0f)] public float fadeIn = 3f;

    float lit;

    void OnEnable() => Set(0f);
    void OnDisable() => Set(0f);

    void Update()
    {
        if (!NetGameUI.InGame) { if (lit > 0f) Set(0f); return; }
        if (lit < 1f) Set(fadeIn > 0.01f ? lit + Mathf.Min(Time.deltaTime, 0.05f) / fadeIn : 1f);      // a long first frame does not skip the start
    }

    void Set(float value) { lit = Mathf.Min(1f, value); Shader.SetGlobalFloat(Power, Mathf.SmoothStep(0f, 1f, lit)); }
}
