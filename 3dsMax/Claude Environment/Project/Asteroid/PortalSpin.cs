using UnityEngine;

// Turns the portal (Assets/Portal/portal.fbx) while the game runs: slowly round its own Z axis, like a wheel, and at the same time
// it tumbles about the vertical tilted by -45 degrees, against the stone ring round it (RingSpin tumbles about the vertical tilted by +45).
// The two axes stand at right angles and the portal is a quarter of a turn ahead: so the two always cross each other like the rings
// of a gyroscope, at 60 to 90 degrees, and never lie in one plane. This holds while both turn equally fast.
// Added at start to every scene object named "portal" (the scene file is not changed); put on any other object by hand
// it turns that object round its own Z axis only. Speed in degrees per second, minus = the other way.
[DisallowMultipleComponent]
public class PortalSpin : MonoBehaviour
{
    [Tooltip("Degrees per second around the object's own Z axis. Minus = the other way.")]
    public float degreesPerSecond = 10f;
    [Tooltip("Degrees per second of the tumble about the tilted vertical. Minus = against the stone ring, 0 = no tumble.")]
    public float tumblePerSecond = -10f;
    const float Tilt = -45f;                     // degrees from the vertical, leaning along the same side as the asteroid field and the ring

    const float Phase = 90f;                     // degrees of the tumble at the start of the game

    public static PortalSpin Instance { get; private set; }      // the portal of the scene, while it tumbles
    public Vector3 Axis { get; private set; }                    // of the tumble; zero = there is none
    public Vector3 Centre { get; private set; }
    public Vector3 Spin => Axis * tumblePerSecond + transform.forward * degreesPerSecond;      // deg/s, now

    Quaternion rot0; double clock; float hole, outer, z0, z1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Clear() { Instance = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.name == "portal" && t.GetComponent<PortalSpin>() == null)
            {
                var s = t.gameObject.AddComponent<PortalSpin>();
                // it has a collider (NPCs and the player go around it): a moving collider needs a kinematic body
                var rb = t.GetComponent<Rigidbody>();
                if (rb == null) rb = t.gameObject.AddComponent<Rigidbody>();
                rb.isKinematic = true; rb.useGravity = false;
                var orbit = Instance == null && t.gameObject.activeInHierarchy ? AsteroidOrbit.Create(new Transform[0]) : null;
                if (orbit != null) s.StartTumble(orbit.Tilted(Tilt));
                Debug.Log($"[PortalSpin] {t.name} at {t.position} spins {s.degreesPerSecond} deg/s around its Z axis" + (orbit == null ? "." : $" and {s.tumblePerSecond} deg/s about {s.Axis}, {Vector3.Angle(s.Axis, Vector3.up):F0} degrees from the vertical; hole {s.hole:F0} m, outer {s.outer:F0} m, {s.z0:F0} to {s.z1:F0} m along its axis."));
            }
    }

    // its size for the NPCs: from the bounds, the hole by rays (the mesh itself cannot be read in the game)
    void StartTumble(Vector3 axis)
    {
        Axis = axis; Centre = transform.position; rot0 = transform.rotation; Physics.SyncTransforms();
        z0 = 1e9f; z1 = -1e9f; hole = 1e9f;
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue; var b = mf.sharedMesh.bounds;
            for (int k = 0; k < 8; k++)
            {
                Vector3 p = Quaternion.Inverse(rot0) * (mf.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1))) - Centre);
                outer = Mathf.Max(outer, Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y))); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
            }
        }
        foreach (var c in GetComponentsInChildren<Collider>())
            for (int i = 0; i < 120; i++) for (int j = 0; j < 7; j++)
                if (c.Raycast(new Ray(Centre + rot0 * new Vector3(0f, 0f, Mathf.Lerp(z0, z1, (j + 0.5f) / 7f)), rot0 * Quaternion.Euler(0f, 0f, i * 3f) * Vector3.right), out var h, outer * 1.5f)) hole = Mathf.Min(hole, h.distance);
        if (hole > outer) hole = 0f;
        transform.rotation = Turned(0.0); Instance = this;
    }

    void Update()
    {
        if (Axis == Vector3.zero) { transform.Rotate(0f, 0f, degreesPerSecond * Time.deltaTime, Space.Self); return; }
        if (Time.deltaTime <= 0f) return;
        clock += Time.deltaTime;
        var net = Unity.Netcode.NetworkManager.Singleton;      // multiplayer: the same place for all players
        if (net != null && net.IsListening) clock = net.ServerTime.Time;
        transform.rotation = Turned(clock);
    }
    static float Angle(double t, float speed) => (float)(t * speed % 360.0);
    Quaternion Turned(double t) => Quaternion.AngleAxis(Phase + Angle(t, tumblePerSecond), Axis) * rot0 * Quaternion.AngleAxis(Angle(t, degreesPerSecond), Vector3.forward);
    Quaternion Ahead(float seconds) => Turned(clock + seconds) * Quaternion.Inverse(Turned(clock));
    public Vector3 Where(Vector3 p, float seconds) => Centre + Ahead(seconds) * (p - Centre);             // where this place of the portal will be
    void OnDestroy() { if (Instance == this) Instance = null; }

    public static bool Is(Collider c) => Instance != null && c != null && c.transform.IsChildOf(Instance.transform);
    public Vector3 VelocityAt(Vector3 p) => Vector3.Cross(Spin * Mathf.Deg2Rad, p - Centre);      // m/s

    // the same question as RingSpin.Threat
    public bool Threat(Vector3 pos, Vector3 vel, float margin, float seconds, out float time, out Vector3 away, out float room)
    {
        time = 0f; away = Vector3.zero; room = 0f; if ((pos - Centre).magnitude > outer + margin + vel.magnitude * seconds) return false;
        Vector3 fwd = transform.forward;
        for (float t = 0f; t <= seconds; t += 0.2f)
            if (RingSpin.InBand(pos + vel * t - Centre, Quaternion.AngleAxis(tumblePerSecond * t, Axis) * fwd, margin, hole, outer, z0, z1, out away, out room)) { time = t; return true; }
        return false;
    }
}
