using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TLDVR.Core;

internal sealed class HandRadialCompositor : IDisposable
{
    private const int Footprint = 0x04;
    private const int Hand = 0x08;
    private const int MaskBits = Footprint | Hand;
    private readonly Material _footprint;
    private readonly Material _hand;
    private readonly Material _radial;
    private readonly Material _clear;

    public HandRadialCompositor(Texture capture)
    {
        var shader = Shader.Find("UI/Default");
        if (shader == null || !shader.isSupported)
            throw new InvalidOperationException("Unity UI stencil shader unavailable");

        _footprint = CreateMaterial(shader, Footprint, CompareFunction.Always, MaskBits, MaskBits);
        _hand = CreateMaterial(shader, MaskBits, CompareFunction.Equal, Footprint, Hand);
        _hand.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
        _radial = CreateMaterial(shader, Footprint, CompareFunction.Equal, MaskBits, 0);
        _radial.mainTexture = capture;
        _radial.SetInt("_ColorMask", (int)ColorWriteMask.All);
        _clear = CreateMaterial(shader, 0, CompareFunction.Always, MaskBits, MaskBits);
    }

    private static Material CreateMaterial(Shader shader, int reference, CompareFunction stencil, int read, int write)
    {
        var material = new Material(shader);
        material.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
        material.SetInt("_Stencil", reference);
        material.SetInt("_StencilComp", (int)stencil);
        material.SetInt("_StencilOp", (int)StencilOp.Replace);
        material.SetInt("_StencilReadMask", read);
        material.SetInt("_StencilWriteMask", write);
        material.SetInt("_ColorMask", 0);
        return material;
    }

    internal void SetCapture(Texture capture)=>_radial.mainTexture=capture;

    public static Mesh CreateQuad(float aspect)
    {
        // Keep the native wheel at the existing physical scale. The full UV
        // range also preserves native labels and indicators outside the ring.
        float x = .5f * aspect;
        var mesh = new Mesh { name = "TLDVR native radial capture" };
        mesh.vertices = new[] { new Vector3(-x, -.5f), new Vector3(-x, .5f), new Vector3(x, .5f), new Vector3(x, -.5f) };
        mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        return mesh;
    }

    public void Begin(CommandBuffer draw, Mesh quad, Matrix4x4 transform) =>
        draw.DrawMesh(quad, transform, _footprint, 0, 0);

    // Use the glyph/atlas geometry itself for the notice stencil. UI/Default
    // has no alpha clip on these colourless passes. Both eyes see exactly
    // the same projected coverage as the matching colour pass.
    public void WriteNotice(CommandBuffer draw, Renderer renderer, bool clear) =>
        draw.DrawRenderer(renderer, clear ? _clear : _footprint, 0, 0);

    public void Mask(CommandBuffer draw, Renderer renderer, int subMeshCount)
    {
        for (int subMesh = 0; subMesh < subMeshCount; subMesh++)
            draw.DrawRenderer(renderer, _hand, subMesh, 0);
    }

    // A wrist label is meant to sit on the sleeve itself. Its protected
    // pixels are the intersection of the HUD and the visible garment.
    internal static void OnlyOnPlayer(Material material)
    {
        material.SetInt("_Stencil", MaskBits);
        material.SetInt("_StencilComp", (int)CompareFunction.Equal);
        material.SetInt("_StencilReadMask", MaskBits);
        material.SetInt("_StencilWriteMask", 0);
    }

    public static void ExcludePlayer(Material material)
    {
        material.SetInt("_Stencil", Footprint);
        material.SetInt("_StencilComp", (int)CompareFunction.Equal);
        material.SetInt("_StencilReadMask", MaskBits);
        material.SetInt("_StencilWriteMask", 0);
    }

    public void Clear(CommandBuffer draw, Mesh quad, Matrix4x4 transform) =>
        draw.DrawMesh(quad, transform, _clear, 0, 0);

    public void End(CommandBuffer draw, Mesh quad, Matrix4x4 transform)
    {
        draw.DrawMesh(quad, transform, _radial, 0, 0);
        draw.DrawMesh(quad, transform, _clear, 0, 0);
    }

    public void Dispose()
    {
        Object.Destroy(_footprint);
        Object.Destroy(_hand);
        Object.Destroy(_radial);
        Object.Destroy(_clear);
    }
}
