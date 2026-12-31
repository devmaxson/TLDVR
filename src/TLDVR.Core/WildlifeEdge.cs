namespace TLDVR.Core;

// Test a body envelope against the four side planes of an asymmetric
// projection. Normals are unnormalised. No near/far or terrain overrides.
internal static class WildlifeEdge
{
    internal static bool Touches(float distance,float a,float b,float c,float radius)
        =>distance>=0 || (radius>0 && distance*distance<=radius*radius*(a*a+b*b+c*c));
}
