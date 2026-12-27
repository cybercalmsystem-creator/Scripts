using UnityEngine;

// Slow tumbling of the asteroids while the game runs: every rock has its own axis and speed, big ones turn slower.
// The whole field also turns slowly round the portal (AsteroidOrbit).
// The rocks in front of the camera move in every frame, the others, for the ships and shots there, in every 4th and do not spin.
// Added at start to every rock of the "Asteroid field" (the scene file is not changed). To change the speed of all: Speed.
[DisallowMultipleComponent]
public class AsteroidSpin : MonoBehaviour
{
    const float Speed = 1f;                      // all rocks: 2 = twice as fast, 0 = they stand still
    const float Small = 7f, Big = 1.8f;          // degrees per second of a rock of 10 m and of 100 m

    public Vector3 axis = Vector3.up;            // world, stays put
    public float degreesPerSecond;

    const int FarEvery = 4;                      // frames
    float radius; bool turns; int turn;
    static readonly System.Collections.Generic.List<AsteroidSpin> rocks = new System.Collections.Generic.List<AsteroidSpin>();

    public Vector3 Spin => turns ? axis * degreesPerSecond : Vector3.zero;      // deg/s, for the collisions
    public Vector3 Velocity { get; private set; }      // m/s, the way round the portal
    static AsteroidOrbit orbit; int place;
    static readonly System.Collections.Generic.Dictionary<Collider, AsteroidSpin> byCollider = new System.Collections.Generic.Dictionary<Collider, AsteroidSpin>();
    public static Vector3 VelocityOf(Collider c, Vector3 at) => RingSpin.Is(c) ? RingSpin.Instance.VelocityAt(at) : PortalSpin.Is(c) ? PortalSpin.Instance.VelocityAt(at) : VelocityOf(c);      // the stone ring and the portal turn: every place of them has its own speed
    public static Vector3 VelocityOf(Collider c) => c != null && byCollider.TryGetValue(c, out var s) && s != null ? s.Velocity : Vector3.zero;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        var field = GameObject.Find("Asteroid field"); if (field == null) return;
        rocks.Clear(); byCollider.Clear(); orbit = null; field.AddComponent<Turner>();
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
            s.radius = c.bounds.extents.magnitude; s.turn = n % FarEvery; s.place = rocks.Count; rocks.Add(s); byCollider[c] = s;
            n++; slow = Mathf.Min(slow, s.degreesPerSecond); fast = Mathf.Max(fast, s.degreesPerSecond);
        }
        var all = new System.Collections.Generic.List<Transform>(); foreach (var r in rocks) all.Add(r.transform);
        if (AsteroidOrbit.DegreesPerSecond != 0f) orbit = AsteroidOrbit.Create(all);
        if (orbit != null) Debug.Log($"[AsteroidOrbit] the field turns round the portal, {AsteroidOrbit.DegreesPerSecond} deg/s about {orbit.Axis}; {orbit.Bent} rocks go round the stations.");
        Debug.Log($"[AsteroidSpin] {n} asteroids turn, {slow:F1} to {fast:F1} deg/s.");
    }

    // one script for all rocks
    class Turner : MonoBehaviour
    {
        double turned;                               // degrees the field has turned

        void Update()
        {
            int now = Time.frameCount % FarEvery; float dt = Time.deltaTime; if (dt <= 0f) return;
            turned += AsteroidOrbit.DegreesPerSecond * dt;
            var net = Unity.Netcode.NetworkManager.Singleton;      // multiplayer: the same places for all players
            if (net != null && net.IsListening) turned = net.ServerTime.Time * AsteroidOrbit.DegreesPerSecond;
            float angle = (float)(turned % 360.0);
            foreach (var r in rocks)
            {
                if (r == null) continue;
                var t = r.transform; Vector3 p = t.position;
                r.turns = CameraSight.Sees(p, r.radius); if (!r.turns && r.turn != now) continue;
                if (orbit != null)
                {
                    Vector3 to = orbit.Place(r.place, angle); r.Velocity = (orbit.Place(r.place, angle + AsteroidOrbit.DegreesPerSecond * 0.5f) - to) * 2f; p = to;
                }
                if (r.turns) t.SetPositionAndRotation(p, Quaternion.AngleAxis(r.degreesPerSecond * dt, r.axis) * t.rotation);
                else t.position = p;
            }
        }
    }
}
