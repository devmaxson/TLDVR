using Il2Cpp;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One small visual copy, never a second GearItem. Reserve the geometry
    // while the native owner exists. Only display it after actual consumption.
    private GameObject mealRemnant;
    private Mesh mealFragments;
    private Material mealInk;
    private int[] mealTriangles;
    private float mealDissolveAt;
    private int mealFragmentCount;
    private bool mealDissolving;
    private Transform mealAnchor;
    private Transform mealSource;
    private Vector3 mealPose,mealScale;
    private Quaternion mealRotation;
    private bool mealRight;

    private void CacheMealPose()
    {
        if(!mealSource || !mealAnchor)return;
        mealPose=mealAnchor.InverseTransformPoint(mealSource.position);
        mealRotation=Quaternion.Inverse(mealAnchor.rotation)*mealSource.rotation;
        mealScale=mealSource.lossyScale;
    }

    private void ClearMealDissolve()
    {
        if(mealRemnant)Object.Destroy(mealRemnant);
        if(mealFragments)Object.Destroy(mealFragments);
        if(mealInk)Object.Destroy(mealInk);
        mealRemnant=null;
        mealFragments=null;
        mealInk=null;
        mealTriangles=null;
        mealDissolving=false;
        mealSource=mealAnchor=null;
        mealFragmentCount=0;
    }

    private void PrepareMealDissolve(GearItem gear)
    {
        try{
            ClearMealDissolve();
            if(!gear || !gear.m_FoodItem || gear.m_CookingPotItem || gear.m_LiquidItem ||
               gear.m_FirstAidItem || gear.m_WaterSupply)return;
            var shader=Shader.Find("UI/Default");
            if(!shader || !shader.isSupported)return;
            mealRight=_p5MouthHand.Right;
            mealAnchor=mealRight?_rightControllerAnchor:_leftControllerAnchor;
            var renderer=gear.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r=>r && r.enabled && r.sharedMaterial && r.GetComponent<MeshFilter>()?.sharedMesh)
                .OrderByDescending(r=>r.bounds.size.sqrMagnitude).FirstOrDefault();
            if(!renderer || !mealAnchor)return;
            var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
            mealSource=renderer.transform;
            CacheMealPose();
            var copy=mealRemnant=new GameObject("TLDVR-Meal-Remnant"){layer=MotionHandsLayer};
            copy.SetActive(false);
            var draw=copy.AddComponent<MeshRenderer>();
            draw.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            mealInk=new Material(shader){renderQueue=3100};
            draw.sharedMaterial=mealInk;
            mealFragments=Object.Instantiate(mesh);
            mealInk.mainTexture=renderer.sharedMaterial.mainTexture;
            copy.AddComponent<MeshFilter>().sharedMesh=mealFragments;
            // Keep the original silhouette and texture even for GPU-only meshes.
            // A readable single mesh also sheds triangles in a dispersed order.
            if(mesh.isReadable && mesh.subMeshCount==1 && mesh.vertexCount<=12000){
                var indices=mesh.GetTriangles(0);
                if(indices.Length>=3 && indices.Length<=36000){
                    mealTriangles=indices.ToArray();
                    mealFragmentCount=mealTriangles.Length/3;
                    var random=new System.Random(73);
                    for(int i=mealFragmentCount-1;i>0;i--){
                        int j=random.Next(i+1);
                        for(int k=0;k<3;k++){
                            int a=i*3+k,b=j*3+k;
                            (mealTriangles[a],mealTriangles[b])=(mealTriangles[b],mealTriangles[a]);
                        }
                    }
                    mealFragments.MarkDynamic();
                }
            }
        }catch{ClearMealDissolve();}
    }

    private void FinishMealDissolve(bool consumed)
    {
        try{
            if(!consumed || !mealRemnant || !mealFragments || !_xrWorldCamera ||
               !TryGetP5MouthPosition(out var mouth)){ClearMealDissolve();return;}
            // The final serving may have been destroyed by TLD before this
            // update. Move the copy with the last measured mouth contact.
            var anchor=_p5MouthHand.Right?_rightControllerAnchor:_leftControllerAnchor;
            if(!anchor){ClearMealDissolve();return;}
            var delta=anchor.TransformPoint(_p5MouthControllerContactLocal)-mouth;
            if(delta.sqrMagnitude>P5MouthGestureExitRadius*P5MouthGestureExitRadius){
                ClearMealDissolve();return;
            }
            mealSource=null;
            mealDissolveAt=Time.unscaledTime;
            mealDissolving=true;
            DrawMealDissolve();
            if(mealRemnant)mealRemnant.SetActive(true);
        }catch{ClearMealDissolve();}
    }

    private void DrawMealDissolve()
    {
        float t=DistanceReach.Blend(Time.unscaledTime-mealDissolveAt,1f);
        if(t>=1 || !mealRemnant || !mealAnchor || !_sessionFocused || _titleActive ||
            !(mealRight?_rightControllerTracked:_leftControllerTracked)){
            ClearMealDissolve();return;
        }
        var pose=mealRemnant.transform;
        pose.SetPositionAndRotation(mealAnchor.TransformPoint(mealPose),mealAnchor.rotation*mealRotation);
        pose.localScale=mealScale*(1f-.28f*t);
        int keep=mealTriangles==null?0:(int)(mealTriangles.Length/3*(1f-t));
        if(keep<mealFragmentCount){
            mealFragments.SetTriangles(new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>(
                mealTriangles.Take(keep*3).ToArray()),0,false);
            mealFragmentCount=keep;
        }
        mealInk.color=new Color(1f,1f,1f,1f-t);
    }
}
