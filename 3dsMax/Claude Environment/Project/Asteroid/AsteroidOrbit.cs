using System.Collections.Generic;
using UnityEngine;

// The way of every asteroid round the portal: the whole field turns slowly as one body about a vertical axis tilted by 45
// degrees (it leans sideways as seen along the line hangar - portal - hangar). Speed and tilt: the two numbers below.
// As one body the rocks can never meet each other. Only the two stations (big_ship with its hangar) and the ways out of
// the hangars stand in the way: a rock that would run into them rises over them or dives under them (along the axis) and
// comes back to its height behind them. The rocks it would meet on the way make room in the same manner.
// AsteroidSpin moves the rocks; Tools > Space of War > Check Asteroid Orbits follows them through a whole turn.
public class AsteroidOrbit
{
    public const float DegreesPerSecond = 0.8f;          // the whole field: 0.8 = one turn in 7.5 minutes; minus = the other way, 0 = it stands still
    public const float Tilt = 45f;                       // degrees from the vertical

    const float StationRoom = 40f, LaneRoom = 60f, LaneLength = 510f, RockGap = 6f;      // m kept free
    const float Ease = 240f;                             // m: so gently a rock leaves its height and returns to it
    const float Spread = 2.2f;                           // the rocks within so many heights of a station are moved, those near its middle most

    struct Rock { public float reach, angle, height, radius; public float to0, to1, wide0, wide1; public bool bend0, bend1; }     // 0, 1: at the blue, the red station
    struct Box { public float from, to, up, side; }      // along the line, half height along the axis, half width
    Rock[] rocks;
    Vector3 centre, axis, line, across;
    readonly Box[] station = new Box[2], lane = new Box[2];

    public int Count => rocks.Length;
    public float Radius(int i) => rocks[i].radius;
    public int Bent { get; private set; }
    public Vector3 Axis => axis;
    public Vector3 Tilted(float degrees) => Quaternion.AngleAxis(degrees, line) * Vector3.up;      // the vertical, leaning to the same side as the axis of the field

    // null = the scene has no portal or no hangars
    public static AsteroidOrbit Create(IList<Transform> field)
    {
        var portal = GameObject.Find("portal"); var battle = Object.FindAnyObjectByType<TeamBattle>();
        if (portal == null || battle == null || !battle.BlueFrame.valid || !battle.RedFrame.valid) return null;
        var o = new AsteroidOrbit { centre = portal.transform.position };
        Vector3 blue = battle.BlueFrame.exitPoint, red = battle.RedFrame.exitPoint;
        o.line = Vector3.ProjectOnPlane(blue - red, Vector3.up).normalized;
        o.axis = Quaternion.AngleAxis(Tilt, o.line) * Vector3.up;
        o.across = Vector3.Cross(o.axis, o.line);
        for (int i = 0; i < 2; i++)
        {
            float sign = i == 0 ? 1f : -1f, exit = Vector3.Dot((i == 0 ? blue : red) - o.centre, o.line) * sign;
            o.lane[i] = new Box { from = exit - LaneLength, to = exit + 20f };
            o.station[i] = new Box { from = 1e9f, to = -1e9f };
        }
        foreach (var g in portal.scene.GetRootGameObjects())
        {
            if (!g.name.StartsWith("big_ship") && !g.name.StartsWith("Angar")) continue;
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 p = mf.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1))) - o.centre;
                    float s = Vector3.Dot(p, o.line); int i = s > 0f ? 0 : 1; s = Mathf.Abs(s); ref Box x = ref o.station[i];
                    x.from = Mathf.Min(x.from, s); x.to = Mathf.Max(x.to, s);
                    x.up = Mathf.Max(x.up, Mathf.Abs(Vector3.Dot(p, o.axis))); x.side = Mathf.Max(x.side, Mathf.Abs(Vector3.Dot(p, o.across)));
                }
            }
        }
        o.rocks = new Rock[field.Count];
        for (int i = 0; i < field.Count; i++)
        {
            Vector3 p = field[i].position - o.centre; float x = Vector3.Dot(p, o.line), y = Vector3.Dot(p, o.across);
            var r = new Rock { reach = Mathf.Sqrt(x * x + y * y), angle = Mathf.Atan2(y, x), height = Vector3.Dot(p, o.axis), radius = RadiusOf(field[i]) };
            r.to0 = r.to1 = r.height;
            o.Bend(ref r, 0); o.Bend(ref r, 1);
            o.rocks[i] = r;
        }
        o.MakeRoom();
        foreach (var r in o.rocks) if (r.bend0 || r.bend1) o.Bent++;
        return o;
    }

    static readonly Dictionary<Mesh, float> radii = new Dictionary<Mesh, float>();
    static float RadiusOf(Transform t)
    {
        var c = t.GetComponent<MeshCollider>(); var m = c != null ? c.sharedMesh : null; if (m == null) return 20f;
        if (!radii.TryGetValue(m, out float r))
        {
            if (m.isReadable) { foreach (var v in m.vertices) r = Mathf.Max(r, v.sqrMagnitude); r = Mathf.Sqrt(r); } else r = m.bounds.center.magnitude + m.bounds.extents.magnitude;
            radii[m] = r;
        }
        return r * t.lossyScale.x;
    }

    // must the rock leave its height at this station, and how far
    void Bend(ref Rock r, int i)
    {
        float need = 0f, wide = 0f; Box s = station[i], l = lane[i];
        if (r.reach > l.from - r.radius && r.reach < l.to + r.radius) { need = LaneRoom + r.radius; wide = need; }
        float room = StationRoom + r.radius;
        if (r.reach > s.from - room && r.reach < s.to + room + 30f) { need = Mathf.Max(need, s.up + room); wide = Mathf.Max(wide, s.side + room); }
        float h = Mathf.Abs(r.height);
        if (need <= 0f || h >= need * Spread) return;
        Set(ref r, i, (r.height < 0f ? -1f : 1f) * (need + h * (1f - 1f / Spread)), wide);
    }

    static float To(in Rock r, int i) => i == 0 ? r.to0 : r.to1;
    static float Wide(in Rock r, int i) => i == 0 ? r.wide0 : r.wide1;
    static bool Bends(in Rock r, int i) => i == 0 ? r.bend0 : r.bend1;
    static void Set(ref Rock r, int i, float to, float wide) { if (i == 0) { r.to0 = to; r.wide0 = wide; r.bend0 = true; } else { r.to1 = to; r.wide1 = wide; r.bend1 = true; } }

    // Seen along the axis two rocks always keep their distance. Those that lie one above the other must not close up in
    // height: the outer one moves out first, comes back last and stays far enough outside of the inner one.
    void MakeRoom()
    {
        var pairs = new List<(int inner, int outer, float flat, float gap)>();
        for (int a = 0; a < rocks.Length; a++) for (int b = a + 1; b < rocks.Length; b++)
        {
            Rock p = rocks[a], q = rocks[b]; if (p.height * q.height < 0f) continue;
            float sum = p.radius + q.radius + RockGap; if (Mathf.Abs(p.reach - q.reach) >= sum) continue;
            float sq = p.reach * p.reach + q.reach * q.reach - 2f * p.reach * q.reach * Mathf.Cos(p.angle - q.angle); if (sq >= sum * sum) continue;
            bool pIn = Mathf.Abs(p.height) < Mathf.Abs(q.height);
            pairs.Add((pIn ? a : b, pIn ? b : a, Mathf.Sqrt(Mathf.Max(0f, sq)), Mathf.Min(Mathf.Sqrt(sum * sum - sq), Mathf.Abs(p.height - q.height))));
        }
        for (int round = 0; round < 40; round++)
        {
            bool moved = false;
            foreach (var (inner, outer, flat, gap) in pairs) for (int i = 0; i < 2; i++)
            {
                Rock p = rocks[inner]; if (!Bends(p, i)) continue;
                ref Rock q = ref rocks[outer];
                float to = Mathf.Max(Mathf.Abs(To(q, i)), Mathf.Abs(To(p, i)) + gap), wide = Mathf.Max(Wide(q, i), Wide(p, i) + flat);
                if (Bends(q, i) && to <= Mathf.Abs(To(q, i)) + 0.01f && wide <= Wide(q, i) + 0.01f) continue;
                Set(ref q, i, (p.height < 0f ? -1f : 1f) * to, wide); moved = true;
            }
            if (!moved) break;
        }
    }

    // turned: degrees the field has turned since the start
    public Vector3 Place(int n, float turned)
    {
        ref Rock r = ref rocks[n];
        float a = r.angle + turned * Mathf.Deg2Rad, x = Mathf.Cos(a) * r.reach, y = Mathf.Sin(a) * r.reach, h = r.height; int i = x > 0f ? 0 : 1;
        if (Bends(r, i))
        {
            float k = Mathf.Clamp01((Mathf.Abs(y) - Wide(r, i)) / Ease);
            if (k < 1f) h = Mathf.Lerp(To(r, i), h, k * k * k * (k * (k * 6f - 15f) + 10f));
        }
        return centre + line * x + across * y + axis * h;
    }

    // how far a rock's surface is from the nearest station box and from the way out of a hangar (for the check)
    public (float station, float lane) Clear(int n, Vector3 at)
    {
        Vector3 p = at - centre; float s = Vector3.Dot(p, line), u = Mathf.Abs(Vector3.Dot(p, axis)), w = Mathf.Abs(Vector3.Dot(p, across)); int i = s > 0f ? 0 : 1; s = Mathf.Abs(s);
        Box b = station[i], l = lane[i];
        float along = Mathf.Max(0f, Mathf.Max(b.from - s, s - b.to)), st = new Vector3(along, Mathf.Max(0f, u - b.up), Mathf.Max(0f, w - b.side)).magnitude;
        along = Mathf.Max(0f, Mathf.Max(l.from - s, s - l.to));
        return (st - rocks[n].radius, new Vector3(along, u, w).magnitude - rocks[n].radius);
    }

    public string Sizes() => $"blue station {station[0].from:F0}-{station[0].to:F0} m from the portal, half height {station[0].up:F0}, half width {station[0].side:F0}; red {station[1].from:F0}-{station[1].to:F0}, {station[1].up:F0}, {station[1].side:F0}; lanes from {lane[0].from:F0} and {lane[1].from:F0} m";
}
