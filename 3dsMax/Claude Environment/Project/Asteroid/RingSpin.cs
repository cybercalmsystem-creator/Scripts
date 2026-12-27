using UnityEngine;

// The stone ring round the portal turns while the game runs: about the axis of the asteroid field (the vertical, tilted by 45 degrees,
// AsteroidOrbit.Tilt), as fast as the portal (PortalSpin.degreesPerSecond). The axis lies in the plane of the ring, so it tumbles round
// the portal like the ring of a gyroscope; together with the portal it makes a cross
// (see PortalSpin). It can also turn about a second axis across the first one, which goes round with it (CrossSpeed, off: with it the cross is lost).
// The portal has room inside it, whatever way it is turned. Added at start to the scene object "asteroid_ring"
// (the scene file is not changed). Its rim moves at about 38 m/s: the NPCs ask Threat where it will be.
[DisallowMultipleComponent]
public class RingSpin : MonoBehaviour
{
    const float Speed = 1f;                      // 1 = as fast as the portal, 2 = twice as fast, minus = the other way

    const float CrossSpeed = 0f;                 // the same for the axis across; 0 = without it

    public static RingSpin Instance { get; private set; }
    public Vector3 Axis { get; private set; }
    public Vector3 Cross { get; private set; }        // the axis across, as it lay at the start
    public Vector3 Centre { get; private set; }
    public float DegreesPerSecond => (portal != null ? portal.degreesPerSecond : 10f) * Speed;
    public float CrossDegreesPerSecond => (portal != null ? portal.degreesPerSecond : 10f) * CrossSpeed;
    public Vector3 Spin => Axis * DegreesPerSecond + Quaternion.AngleAxis(Angle(clock, DegreesPerSecond), Axis) * Cross * CrossDegreesPerSecond;      // deg/s, now

    PortalSpin portal; Collider body; Vector3 at0; Quaternion rot0; double clock; float hole, outer, z0, z1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Clear() { Instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        var g = GameObject.Find("asteroid_ring"); var p = GameObject.Find("portal"); if (g == null || p == null || g.GetComponent<RingSpin>() != null) return;
        var orbit = AsteroidOrbit.Create(new Transform[0]); if (orbit == null) return;
        var s = g.AddComponent<RingSpin>(); s.portal = p.GetComponent<PortalSpin>(); s.Axis = orbit.Axis; s.Centre = p.transform.position; s.at0 = g.transform.position - s.Centre; s.rot0 = g.transform.rotation; s.Cross = Vector3.Cross(s.Axis, g.transform.forward).normalized;
        var mc = g.GetComponent<MeshCollider>(); s.body = mc; Measure(mc.sharedMesh, out s.hole, out s.outer, out s.z0, out s.z1); float k = g.transform.lossyScale.x; s.hole *= k; s.outer *= k; s.z0 *= k; s.z1 *= k;
        var rb = g.GetComponent<Rigidbody>(); if (rb == null) rb = g.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;      // a moving collider needs a kinematic body
        Instance = s; Debug.Log($"[RingSpin] the stone ring turns round the portal, {s.DegreesPerSecond} deg/s about {s.Axis} and {s.CrossDegreesPerSecond} deg/s about {s.Cross} across it; {Vector3.Angle(s.Axis, Vector3.up):F0} degrees from the vertical, {Vector3.Angle(s.Axis, g.transform.forward):F0} from the axis of the ring; hole {s.hole:F0} m, outer {s.outer:F0} m.");
    }

    // of the mesh: radius of the hole and of the rim, from where to where it reaches along its Z axis
    public static void Measure(Mesh mesh, out float hole, out float outer, out float z0, out float z1)
    {
        var vs = mesh.vertices; var tr = mesh.triangles; hole = 1e9f; outer = 0f; z0 = 1e9f; z1 = -1e9f;
        foreach (var v in vs) { outer = Mathf.Max(outer, new Vector2(v.x, v.y).magnitude); z0 = Mathf.Min(z0, v.z); z1 = Mathf.Max(z1, v.z); }
        for (int i = 0; i < tr.Length; i++) { Vector2 a = vs[tr[i]], b = vs[tr[i % 3 == 2 ? i - 2 : i + 1]], d = b - a; hole = Mathf.Min(hole, (a + d * Mathf.Clamp01(-Vector2.Dot(a, d) / Mathf.Max(1e-6f, d.sqrMagnitude))).magnitude); }
    }

    void Update()
    {
        if (Time.deltaTime <= 0f) return;
        clock += Time.deltaTime;
        var net = Unity.Netcode.NetworkManager.Singleton;      // multiplayer: the same place for all players
        if (net != null && net.IsListening) clock = net.ServerTime.Time;
        var q = Turned(clock); transform.SetPositionAndRotation(Centre + q * at0, q * rot0);
    }
    static float Angle(double t, float speed) => (float)(t * speed % 360.0);
    Quaternion Turned(double t) => Quaternion.AngleAxis(Angle(t, DegreesPerSecond), Axis) * Quaternion.AngleAxis(Angle(t, CrossDegreesPerSecond), Cross);
    Quaternion Ahead(float seconds) => Turned(clock + seconds) * Quaternion.Inverse(Turned(clock));      // how it turns from now on
    public Vector3 Where(Vector3 p, float seconds) => Centre + Ahead(seconds) * (p - Centre);             // where this place of the ring will be
    void OnDestroy() { if (Instance == this) Instance = null; }

    public static bool Is(Collider c) => Instance != null && c != null && c == Instance.body;
    public Vector3 VelocityAt(Vector3 p) => Vector3.Cross(Spin * Mathf.Deg2Rad, p - Centre);      // m/s

    // Will a ship that flies on like this be hit by the ring within the next few seconds? time: until then;
    // away: the shortest way out of its path, towards the hole or past the rim; room: so far, m
    public bool Threat(Vector3 pos, Vector3 vel, float margin, float seconds, out float time, out Vector3 away, out float room)
    {
        time = 0f; away = Vector3.zero; room = 0f; float far = outer + margin + 45f; if ((pos - Centre).magnitude > far + vel.magnitude * seconds) return false;
        Quaternion back = Quaternion.Inverse(Turned(clock)); Vector3 mid = transform.position - Centre, fwd = transform.forward;
        for (float t = 0f; t <= seconds; t += 0.2f)
        {
            var q = Turned(clock + t) * back; if (InBand(pos + vel * t - Centre - q * mid, q * fwd, margin, hole, outer, z0, z1, out away, out room)) { time = t; return true; }
        }
        return false;
    }

    // is a place (d: from the middle of a ring with the axis n) inside of its band
    public static bool InBand(Vector3 d, Vector3 n, float margin, float hole, float outer, float z0, float z1, out Vector3 away, out float room)
    {
        away = Vector3.zero; room = 0f; float z = Vector3.Dot(d, n); if (z < z0 - margin || z > z1 + margin) return false;
        Vector3 flat = d - n * z; float r = flat.magnitude; if (r < hole - margin || r > outer + margin) return false;
        float inside = r - (hole - margin), outside = outer + margin - r; bool goIn = inside < outside; room = Mathf.Min(inside, outside); away = (goIn ? -flat : flat).normalized; return true;
    }
}
