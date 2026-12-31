using System.Numerics;

namespace TLDVR.MatchboxLab;

// 2.61 PackMatches LOD0, triangles 5/6/7 and 5/7/8. The stripe runs
// across Z. Its centre falls on row 36.5 of the 512-row printed cover.
internal static class PaperStriker
{
    internal const float Length=.06508f;
    internal const float Width=.0102f; // 6.2 mm print plus the finite match head
    internal const float Interpolation=((1f-37f/512f)-.86546f)/(.98054f-.86546f);
    internal const float CentreX=.02022f+.01978f*Interpolation;
    internal const float CentreY=.007257f-.004531f*Interpolation;
    internal const float Slope=-.004531f/.01978f;

    // Work on raw tracked tip positions. Never feed projected hand motion
    // back as strike travel. Contact hysteresis is restricted to the print.
    internal static Vector3 Sample(float along,float across,float distance,bool touching,
        out float displacement)
    {
        displacement=0;
        if(!float.IsFinite(along+across+distance) || Math.Abs(along)>Length*.5f+.002f ||
           Math.Abs(across)>Width*.5f+(touching?.001f:0) ||
           distance< (touching?-.005f:-.003f) || distance> (touching?.005f:.004f))
            return new Vector3(float.NaN);
        // Only relieve penetration. No magnetic pull towards the box or centreline.
        displacement=Math.Clamp(.0018f-distance,0f,.002f);
        return new Vector3(along,Math.Clamp(across,-.005f,.005f),Math.Clamp(distance,-.003f,.004f));
    }
}
