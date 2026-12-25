using UnityEngine;
using UnityEngine.Rendering;

// Is something in front of the camera? Unity itself does not draw what is outside of the picture, but the scripts of the
// effects (flames, trails, lightning, turning rocks) would still work on it. They ask here and rest while nobody sees them.
// The view of the last drawn frame is used, a little wider than the picture, so that nothing appears late in a fast turn.
public static class CameraSight
{
    const float Margin = 8f, MarginPerMetre = 0.12f;      // m; and so much more per metre of distance
    static readonly Plane[] planes = new Plane[6];
    static bool known; static Camera cam; static int camFrame = -1; static Vector3 eye;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { known = false; cam = null; camFrame = -1; RenderPipelineManager.beginCameraRendering -= Drawn; RenderPipelineManager.beginCameraRendering += Drawn; }

    static void Drawn(ScriptableRenderContext _, Camera c)
    {
        if (c != Cam) return;
        GeometryUtility.CalculateFrustumPlanes(c, planes); eye = c.transform.position; known = true;
    }

    // textures by distance (mipmap streaming, see Tools > Space of War > Texture Quality By Distance): the large sizes are given
    // back as soon as an object is far away, not only when the memory is full
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void FarTexturesSmall() { Texture.streamingTextureDiscardUnusedMips = true; }

    // the camera of the picture, looked up once a frame
    public static Camera Cam
    {
        get
        {
            if (camFrame == Time.frameCount && cam != null) return cam;
            camFrame = Time.frameCount; cam = Camera.main;
#if UNITY_EDITOR
            if (HullDischarges.TestCamera != null) cam = HullDischarges.TestCamera;
#endif
            return cam;
        }
    }

    public static Vector3 Eye => eye;

    public static bool Sees(Vector3 centre, float radius)
    {
        if (!known) return true;
        float r = radius + Margin + MarginPerMetre * (centre - eye).magnitude;
        for (int i = 0; i < 6; i++) if (planes[i].GetDistanceToPoint(centre) < -r) return false;
        return true;
    }
}
