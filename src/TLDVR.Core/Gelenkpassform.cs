using System.Collections.Generic;
using UnityEngine;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private const float ElbowBefore=.103f;
    private const float ElbowAfter=.112f;
    private bool HasMedialGuides => bones.Length==rest.Length+6*GuideCount;
    private int ElbowGuide(int side,int station,bool inner=false) => rest.Length+(2+side+(inner?2:0))*GuideCount+station;

    private Vector3 ElbowUpper(int side) => (rest[3+3*side]-rest[2+3*side]).normalized;
    private Vector3 ElbowLower(int side) => RestAxis(side);

    private Vector3 ElbowCentre(int side,int station,Vector3 joint,Quaternion upper,Quaternion lower)
    {
        float t=station/(float)(GuideCount-1);
        float u=1-t;
        return joint-ElbowBefore*u*u*(upper*ElbowUpper(side))+ElbowAfter*t*t*(lower*ElbowLower(side));
    }

    private void AddElbowGuides(int side)
    {
        for(int j=0;j<GuideCount;j++) {
            var restCentre=ElbowCentre(side,j,rest[3+3*side],Quaternion.identity,Quaternion.identity);
            var guide=MeshValues.Child("Ellbogen "+side+"/"+j,bones[3+3*side],layer).transform;
            guide.position=restCentre;
            bones[ElbowGuide(side,j)]=guide;
            if(HasMedialGuides) {
                var inner=MeshValues.Child("Ellbogen innen "+side+"/"+j,bones[3+3*side],layer).transform;
                inner.position=restCentre;
                bones[ElbowGuide(side,j,true)]=inner;
            }
        }
    }

    private void SetElbowBindPoses(Matrix4x4[] matrix)
    {
        for(int side=0;side<2;side++) for(int j=0;j<GuideCount;j++) {
            var bind=Matrix4x4.Translate(-ElbowCentre(side,j,rest[3+3*side],Quaternion.identity,Quaternion.identity));
            matrix[ElbowGuide(side,j)]=bind;
            if(HasMedialGuides) matrix[ElbowGuide(side,j,true)]=bind;
        }
    }

    private void PoseElbowGuides(int side,bool preserveTightBend=false,bool distributeTwist=false)
    {
        if(wardrobe==null) return;
        var upper=bones[2+3*side].rotation;
        var fore=bones[3+3*side];
        float straightness=Vector3.Dot(upper*ElbowUpper(side),fore.rotation*ElbowLower(side));
        float tight=preserveTightBend
            ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(.20f,-.34f,straightness))*.78f : 0;
        for(int j=0;j<GuideCount;j++) {
            float t=j/(float)(GuideCount-1);
            float rotation=t;
            if(distributeTwist||HasMedialGuides) {
                float distance=2*t-1;
                // Keep the central rings nearly parallel in acute flexion.
                // This stops the inner fabric folding through itself.
                rotation=Mathf.Lerp(t,.5f+.5f*distance*distance*distance,tight);
            }
            var q=Quaternion.Slerp(upper,fore.rotation,HasMedialGuides?t:rotation);
            var centre=ElbowCentre(side,j,fore.position,upper,fore.rotation);
            if(tight>0) {
                // At tight flexion the smooth path cuts across the inside of
                // the elbow. Retain the articulated centre to preserve volume.
                var bind=ElbowCentre(side,j,Vector3.zero,Quaternion.identity,Quaternion.identity);
                var anatomical=fore.position+Vector3.Lerp(upper*bind,fore.rotation*bind,t);
                centre=Vector3.Lerp(centre,anatomical,tight);
            }
            bones[ElbowGuide(side,j)].SetPositionAndRotation(centre,q);
            if(HasMedialGuides)
                bones[ElbowGuide(side,j,true)].SetPositionAndRotation(centre,Quaternion.Slerp(upper,fore.rotation,rotation));
        }
    }

    private static BoneWeight WriteWeights(Dictionary<int,float> values)
    {
        var ranked=new List<KeyValuePair<int,float>>(values);
        ranked.Sort((a,b)=>b.Value.CompareTo(a.Value));
        var ids=new int[4];
        var w=new float[4];
        float total=0;
        for(int i=0;i<4&&i<ranked.Count;i++) {
            ids[i]=ranked[i].Key;
            w[i]=ranked[i].Value;
            total+=w[i];
        }
        return new BoneWeight {
            boneIndex0=ids[0],boneIndex1=ids[1],boneIndex2=ids[2],boneIndex3=ids[3],
            weight0=w[0]/total,weight1=w[1]/total,weight2=w[2]/total,weight3=w[3]/total
        };
    }

    private static void MergeWeight(Dictionary<int,float> values,int id,float weight)
    {
        if(weight<=.000001f) return;
        values.TryGetValue(id,out float previous);
        values[id]=previous+weight;
    }

    private void RefitElbows(Surface surface,BoneWeight[] weights,bool thickCape)
    {
        var values=new Dictionary<int,float>();
        for(int i=0;i<weights.Length;i++) {
            var p=MeshValues.At(surface.v,i);
            for(int side=0;side<2;side++) {
                int upper=2+side*3, fore=upper+1;
                var offset=p-rest[fore];
                float radius=thickCape?.165f:.143f;
                if(offset.sqrMagnitude>radius*radius) continue;
                var axis=(ElbowUpper(side)+ElbowLower(side)).normalized;
                float along=Vector3.Dot(offset,axis);
                if(along<=-ElbowBefore || along>=ElbowAfter) continue;
                float strength=Mathf.SmoothStep(0,1,Mathf.Min((along+ElbowBefore)/.041f,(ElbowAfter-along)/.041f));
                // Adjacent vertices on the bulky pelt straddle the old 143 mm limit.
                // Blend articulated guides back into the original upper/forearm rig.
                if(thickCape) strength*=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.165f,.096f,offset.magnitude));
                float station=Mathf.InverseLerp(-ElbowBefore,ElbowAfter,along)*(GuideCount-1);
                int first=Mathf.Min(GuideCount-2,Mathf.FloorToInt(station));
                values.Clear();
                float shared=0;
                for(int j=0;j<4;j++) {
                    int id=surface.ids[4*i+j];
                    float value=surface.weights[4*i+j];
                    if(id==upper||id==fore) { shared+=value; value*=1-strength; }
                    MergeWeight(values,id,value);
                }
                if(shared<.30f) continue;
                float inside=0;
                if(HasMedialGuides) {
                    var inward=Vector3.ProjectOnPlane(new Vector3(side==0?1:-1,0,1),axis).normalized;
                    inside=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.038f,.077f,Vector3.Dot(offset,inward)));
                }
                float start=shared*strength*(1-station+first);
                float end=shared*strength*(station-first);
                MergeWeight(values,ElbowGuide(side,first),start*(1-inside));
                MergeWeight(values,ElbowGuide(side,first+1),end*(1-inside));
                if(HasMedialGuides) {
                    MergeWeight(values,ElbowGuide(side,first,true),start*inside);
                    MergeWeight(values,ElbowGuide(side,first+1,true),end*inside);
                }
                weights[i]=WriteWeights(values);
                break;
            }
        }
    }

    private void RefitMitten(Surface surface)
    {
        var values=new Dictionary<int,float>();
        for(int side=0;side<2;side++) {
            int wrist=data.hands[side].wrist, fore=3+3*side;
            var axis=RestAxis(side);
            for(int i=0;i<surface.v.Length/3;i++) {
                var offset=MeshValues.At(surface.v,i)-rest[wrist];
                float along=Vector3.Dot(offset,axis);
                if(along>=.047f || offset.sqrMagnitude>.128f*.128f) continue;
                // The closed cuff follows the same guide as the cloth sleeve.
                // The thumb and fingers keep their original influence beyond the cuff.
                float shared=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.015f,.047f,along));
                values.Clear();
                for(int j=0;j<4;j++)
                    MergeWeight(values,surface.ids[4*i+j],(1-shared)*surface.weights[4*i+j]);
                MergeWeight(values,along<BendStart ? fore : wrist,shared);
                var w=WriteWeights(values);
                int k=4*i;
                surface.ids[k]=w.boneIndex0; surface.weights[k]=w.weight0;
                surface.ids[k+1]=w.boneIndex1; surface.weights[k+1]=w.weight1;
                surface.ids[k+2]=w.boneIndex2; surface.weights[k+2]=w.weight2;
                surface.ids[k+3]=w.boneIndex3; surface.weights[k+3]=w.weight3;
            }
        }
    }

    private void KeepFleeceAtNeck(Surface surface,bool separateShoulder=false)
    {
        int chest=System.Array.IndexOf(data.names,"Spine3_jnt");
        if(chest<0) return;
        int neck=System.Array.IndexOf(data.names,"Neck_jnt");
        for(int i=0;i<surface.v.Length/3;i++) {
            int point=i*3;
            float x=surface.v[point];
            if(separateShoulder&&neck>=0) {
                float shoulder=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.037f,.078f,Mathf.Abs(x)));
                float below=Mathf.SmoothStep(0,1,Mathf.InverseLerp(rest[neck].y-.017f,rest[neck].y-.067f,surface.v[point+1]));
                float front=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.008f,.049f,surface.v[point+2]));
                surface.v[point+2]-=.059f*shoulder*below*front;
            }
            float edge=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.058f,.105f,Mathf.Abs(x)));
            surface.v[point]*=1-.29f*edge;
            surface.v[point+2]*=1-.10f*edge;
            for(int j=0;j<4;j++) {
                surface.ids[4*i+j]=j==0?chest:0;
                surface.weights[4*i+j]=j==0?1:0;
            }
        }
    }
}
