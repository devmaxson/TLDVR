using System;
using UnityEditor;
using UnityEngine;
using System.IO;
public static class RoomLightBuild
{
    public static void Build()
    {
        const string asset="Assets/WindowLight.shader";
        var shader=AssetDatabase.LoadAssetAtPath<Shader>(asset);
        if(!shader || ShaderUtil.ShaderHasError(shader)) throw new Exception("Cabin lighting import failed");
        Directory.CreateDirectory("Light");
        var entry=new AssetBundleBuild{assetBundleName="cabinlight",assetNames=new[]{asset}};
        var result=BuildPipeline.BuildAssetBundles("Light",new[]{entry},
            BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.AssetBundleStripUnityVersion,BuildTarget.StandaloneWindows64);
        if(!result || ShaderUtil.ShaderHasError(shader)) throw new Exception("Cabin lighting compile failed");
        Debug.Log("Cabin light built, shader errors=0");
    }
}
