using UnityEngine;
using UnityEngine.XR;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private const string P5WristHudStoreKey="vr-hud:left";
    // F8 development layout used in the paired Survival views. A saved
    // display entry replaces these defaults in full, including zero values.
    private static readonly Vector3 WristDefaultPosition=new(.02082241f,.0372547f,-.010764715f);
    private static readonly Vector3 WristDefaultEuler=new(16.20675f,21.710384f,15.276893f);
    private const string P5StandingHeightStoreKey="vr-height:standing";
    private bool _p5WristCalibrationActive => false;
    private GripCalibrationPose P5WristPose(bool create)
    {
        if(_gripCalibrationPoses.TryGetValue(P5WristHudStoreKey,out var pose))return pose;
        if(!create)return null;
        pose=new GripCalibrationPose{Position=WristDefaultPosition,Euler=WristDefaultEuler};_gripCalibrationPoses[P5WristHudStoreKey]=pose;return pose;
    }
    private bool TryP5StandingHeight(out float height)
    {
        height=0;
        if(!_gripCalibrationPoses.TryGetValue(P5StandingHeightStoreKey,out var pose))return false;
        height=pose.Position.y;
        return float.IsFinite(height)&&height>.1f&&height<3f;
    }
    private void ApplyP5WristDisplayCalibration(ref Vector3 p,ref Quaternion q)
    {

        var pose=P5WristPose(false);
        p+=q*(pose?.Position??WristDefaultPosition);
        q*=Quaternion.Euler(pose?.Euler??WristDefaultEuler);
    }
}
