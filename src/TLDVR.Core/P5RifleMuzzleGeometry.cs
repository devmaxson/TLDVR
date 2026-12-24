using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private Transform _p5RifleMuzzleVisual;
    private Vector3 _p5RifleMuzzleLocal;
    private bool _p5RifleMuzzleValid;
    private bool TryP5RifleVisibleMuzzle(PhysicalHandGrabState hand,out Vector3 position)
    {
        position=default;var visual=hand.NativeWeaponTransform;if(visual==null)return false;
        if(_p5RifleMuzzleVisual!=visual){
            _p5RifleMuzzleVisual=visual;_p5RifleMuzzleValid=false;
            var body=visual.GetComponentsInChildren<MeshFilter>(true).SingleOrDefault(f=>f.name.EndsWith("-mesh_rifle",StringComparison.Ordinal));
            var mesh=body?.sharedMesh;
            // Same installed5032-vertex body as the HUMAN-positive real sights.
            if(mesh?.isReadable!=true||mesh.vertexCount!=5032)return false;
            var vv=mesh.vertices;var hi=vv.Max(v=>v.z);var lo=vv.Min(v=>v.z);
            var cap=vv.Where(v=>v.z>=hi-(hi-lo)*.001f).ToArray();
            if(cap.Length<16)return false;
            var min=cap.Aggregate(Vector3.positiveInfinity,Vector3.Min);var max=cap.Aggregate(Vector3.negativeInfinity,Vector3.Max);
            var size=max-min;if(size.x<.005f||size.y<.005f||Mathf.Max(size.x,size.y)>Mathf.Min(size.x,size.y)*1.5f)return false;
            var point=(min+max)*.5f;point.z=hi;
            _p5RifleMuzzleLocal=visual.InverseTransformPoint(body.transform.TransformPoint(point));_p5RifleMuzzleValid=true;
            LoggerInstance.Msg($"P5-RIFLE actual-visible-muzzle local={_p5RifleMuzzleLocal.ToString("F7")} capVertices={cap.Length} nativeSpreadAndRotationUnchanged=True");
        }
        if(!_p5RifleMuzzleValid)return false;
        position=visual.TransformPoint(_p5RifleMuzzleLocal);return true;
    }
}
