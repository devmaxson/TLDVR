using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5LanternHandleFit
    {
        public Transform Visual,Hand;
        public Vector3 HandleLocal,PalmLocal,BarLocal;
        public float Grip=float.NaN,Thumb=float.NaN;
        public bool Attempted;

    }
    private readonly Dictionary<bool,P5LanternHandleFit> _p5LanternHandleFits=new();

    private void AlignP5LanternHandleGeometry(PhysicalHandGrabState h,ref Quaternion rotation,ref Vector3 position)
    {
        if(h?.NativeEquippedItem?.m_KeroseneLampItem==null)return;
        var visual=h.NativeWeaponTransform;
        var hv=_motionHandVisuals.FirstOrDefault(v=>v.Right==h.Right&&v.HandObject?.activeInHierarchy==true);
        if(visual==null||hv?.PoseRenderer==null)return;
        try
        {
            if(!_p5LanternHandleFits.TryGetValue(h.Right,out var fit)||fit.Visual!=visual || (fit.Hand!=null && fit.Hand!=hv.HandObject.transform))
            {fit=new P5LanternHandleFit{Visual=visual};_p5LanternHandleFits[h.Right]=fit;}
            if(fit.Hand==null)
            {
                if(fit.Attempted)return;
                var settled=hv.CurrentGrip>0 && hv.SmoothedGrip>.39f && fit.Grip==hv.CurrentGrip;
                fit.Grip=hv.CurrentGrip;fit.Thumb=hv.CurrentThumb;
                if(!settled)return;
                fit.Attempted=true;
                // Positive installed geometry: this sole body's authored origin is
                // below the top metal crossbar; only the crossbar lies above Y=0.
                // Glass, light/particles and lower body never define the grip.
                var meshes=visual.GetComponentsInChildren<MeshFilter>(true)
                    .Where(f=>f.name.EndsWith("-KeroseneLampBMesh",StringComparison.Ordinal)
                        &&f.sharedMesh?.isReadable==true).ToArray();
                if(meshes.Length!=1||!TryGetP5UtilityPalm(hv,out var palm))return;
                var vertices=meshes[0].sharedMesh.vertices.Where(v=>v.y>0).ToArray();
                if(vertices.Length<8)return;
                var lo=vertices.Aggregate(Vector3.positiveInfinity,Vector3.Min);
                var hi=vertices.Aggregate(Vector3.negativeInfinity,Vector3.Max);
                var extent=hi-lo;
                if(extent.z<=extent.y||extent.z<=extent.x)return;
                fit.HandleLocal=visual.InverseTransformPoint(meshes[0].transform.TransformPoint((lo+hi)*.5f));
                fit.BarLocal=visual.InverseTransformDirection(meshes[0].transform.forward);
                fit.Hand=hv.HandObject.transform;fit.PalmLocal=palm;
            }
            if(fit.Hand!=null)
            {
                // Fit the hanging crossbar to the knuckle line. The projected
                // line is unoriented; at a vertical fist or a perpendicular
                // approach fade to the established yaw, never flip the lamp.
                if(hv.HasNativePalmFrame)
                {
                    var across=Vector3.ProjectOnPlane(hv.PoseRenderer.transform.TransformDirection(hv.NativePalmAcross),Vector3.up);
                    var bar=Vector3.ProjectOnPlane(rotation*fit.BarLocal,Vector3.up);
                    if(across.sqrMagnitude>.04f && bar.sqrMagnitude>.5f)
                    {
                        if(Vector3.Dot(bar,across)<0)across=-across;
                        float delta=Vector3.SignedAngle(bar,across,Vector3.up);
                        float weight=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.2f,.62f,across.magnitude))
                            *Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(90f,48f,Mathf.Abs(delta)));
                        rotation=Quaternion.AngleAxis(Mathf.Clamp(delta,-38f,38f)*weight,Vector3.up)*rotation;
                    }
                }
                position+=fit.Hand.TransformPoint(fit.PalmLocal)
                    -(position+rotation*Vector3.Scale(fit.HandleLocal,visual.lossyScale));
            }
        }
        catch{/* Unknown geometry keeps the established native upright/side pose. */}
    }

    private static bool TryGetP5UtilityPalm(MotionHandVisual hv,out Vector3 palm)
    {
        palm=default;Mesh mesh=null;
        try
        {
            if(hv.OpenVertices==null||hv.FistFrames?.Length<2||hv.IndexFrames?.Length<2||hv.ThumbFrames?.Length<2)return false;
            mesh=new Mesh();hv.PoseRenderer.BakeMesh(mesh,false);var vv=mesh.vertices;
            if(vv.Length!=hv.OpenVertices.Length||vv.Length>20000)return false;
            var digits=new List<Vector3>();var thumbs=new List<Vector3>();
            var fist=hv.FistFrames[^1];var index=hv.IndexFrames[^1];var thumb=hv.ThumbFrames[^1];
            for(var i=0;i<vv.Length;i++)
            {
                var d=(fist[i]-hv.OpenVertices[i]).sqrMagnitude>.000025f;
                var ix=(index[i]-hv.OpenVertices[i]).sqrMagnitude>.000025f;
                var t=(thumb[i]-hv.OpenVertices[i]).sqrMagnitude>.000025f;
                if(d&&!ix&&!t)digits.Add(vv[i]);if(t)thumbs.Add(vv[i]);
            }
            if(digits.Count<16||thumbs.Count<16)return false;
            var minZ=digits.Min(v=>v.z);var cavity=new List<Vector3>();
            foreach(var d in digits)
            {
                var best=float.PositiveInfinity;var near=default(Vector3);
                foreach(var t in thumbs){if(t.z<minZ)continue;var distance=(d-t).sqrMagnitude;if(distance<best){best=distance;near=t;}}
                if(best>.0001f&&best<.0025f)cavity.Add((d+near)*.5f);
            }
            if(cavity.Count<16)return false;
            float Median(int a){var v=cavity.Select(p=>p[a]).OrderBy(p=>p).ToArray();return(v[(v.Length-1)/2]+v[v.Length/2])*.5f;}
            var point=new Vector3(Median(0),Median(1),Median(2));
            palm=hv.HandObject.transform.InverseTransformPoint(hv.PoseRenderer.transform.TransformPoint(point));
            return true;
        }
        catch{return false;}
        finally{if(mesh!=null)UnityEngine.Object.Destroy(mesh);}
    }
}
