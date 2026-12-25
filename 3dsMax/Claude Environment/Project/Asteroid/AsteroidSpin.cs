using UnityEngine;

// Slow tumbling of the asteroids while the game runs: every rock has its own axis and speed, big ones turn slower.
// Only the rocks in front of the camera turn, the far ones in every 4th frame: a moving rock costs time, and nobody sees the others.
// Added at start to every rock of the "Asteroid field" (the scene file is not changed). To change the speed of all: Speed.
[DisallowMultipleComponent]
public class AsteroidSpin : MonoBehaviour
{
    const float Speed = 1f;                      // all rocks: 2 = twice as fast, 0 = they stand still
    const float Small = 7f, Big = 1.8f;          // degrees per second of a rock of 10 m and of 100 m

    public Vector3 axis = Vector3.up;            // world, stays put
    public float degreesPerSecond;

    const float Near = 250f; const int FarEvery = 4;      // m from the camera; frames
    float radius; bool turns; int turn; static float[] owed = new float[FarEvery];
    static readonly System.Collections.Generic.List<AsteroidSpin> rocks = new System.Collections.Generic.List<AsteroidSpin>();

    public Vector3 Spin => turns ? axis * degreesPerSecond : Vector3.zero;      // deg/s, for the collisions

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        var field = GameObject.Find("Asteroid field"); if (field == null) return;
        rocks.Clear(); field.AddComponent<Turner>();
        int n = 0; float slow = 1e9f, fast = 0f;
        foreach (Transform t in field.transform)
        {
            var c = t.GetComponent<Collider>(); if (c == null || t.GetComponent<AsteroidSpin>() != null) continue;
            // the same axis and speed in every game and for every player: they follow from the place of the rock
            var p = t.position; var rnd = new System.Random(Mathf.RoundToInt(p.x * 7f) * 73856093 ^ Mathf.RoundToInt(p.y * 7f) * 19349663 ^ Mathf.RoundToInt(p.z * 7f) * 83492791);
            float R() => (float)rnd.NextDouble() * 2f - 1f;
            var s = t.gameObject.AddComponent<AsteroidSpin>(); var a = new Vector3(R(), R(), R()); s.axis = a.sqrMagnitude > 0.01f ? a.normalized : Vector3.up;
            float size = c.bounds.size.magnitude / 1.73f;
            s.degreesPerSecond = Speed * Mathf.Lerp(Small, Big, Mathf.InverseLerp(Mathf.Log(10f), Mathf.Log(100f), Mathf.Log(Mathf.Max(1f, size)))) * (1f + 0.3f * R());
            // a moving collider needs a kinematic body
            var rb = t.GetComponent<Rigidbody>(); if (rb == null) rb = t.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
            s.radius = c.bounds.extents.magnitude; s.turn = n % FarEvery; rocks.Add(s);
            n++; slow = Mathf.Min(slow, s.degreesPerSecond); fast = Mathf.Max(fast, s.degreesPerSecond);
        }
        Debug.Log($"[AsteroidSpin] {n} asteroids turn, {slow:F1} to {fast:F1} deg/s.");
    }

    // one script for all rocks
    class Turner : MonoBehaviour
    {
        void Update()
        {
            int now = Time.frameCount % FarEvery; float dt = Time.deltaTime;
            for (int i = 0; i < FarEvery; i++) owed[i] += dt;
            float far = owed[now]; owed[now] = 0f;
            foreach (var r in rocks)
            {
                if (r == null) continue;
                var t = r.transform; Vector3 p = t.position;
                r.turns = CameraSight.Sees(p, r.radius); if (!r.turns) continue;
                bool near = (p - CameraSight.Eye).sqrMagnitude < (Near + r.radius) * (Near + r.radius);
                if (near) t.Rotate(r.axis, r.degreesPerSecond * dt, Space.World);
                else if (r.turn == now) t.Rotate(r.axis, r.degreesPerSecond * far, Space.World);
            }
        }
    }
}
