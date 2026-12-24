namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private int _p5AppSpaceGeneration;
    private void InvalidateP5TrackingSpaceBodyFrame()
    {
        // Actual Unity OpenXR application-space callback, including recenter.
        // Numeric origin poses can be identical across different spaces; do
        // not retain a torso/notification reference from the old coordinate
        // system merely because that position/quaternion compares equal.
        _p5AppSpaceGeneration++;
        _p5BodyHeadingReference=false;_p5BodyPhysicalYaw=0;_p5BodyCandidateAt=-1;_p5BodyHeadingFrame=-1;
        _p5BodyReferenceQuietSince=-1;
        _p5NoticeBodyFrameValid=false;_p5NoticeBodyFrameNumber=-1;
        // No player/hand/camera transform, calibration or native yaw writes.
        // Existing tracked-origin recapture owns the real new-space mapping.
    }
}
