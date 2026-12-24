using System;
using System.Collections.Generic;
using System.IO;

namespace TLDVR.FullBodyTrial;

[Serializable]
public sealed class FittedPiece
{
    public string gear, region, group;
    public int[] slots;
    public int bodyBit, variant;
    public bool workBootsOnly, supportsCrampons;
    public FittedLayer[] surfaces;
    public FittedCut[] cutFaces;
    public FittedInset[] insets;
    public FittedCut[] openSleeves, openNeck;
}

[Serializable]
public sealed class FittedCut
{
    public string body;
    public int[] faces;
}

[Serializable]
public sealed class FittedInset
{
    public string mesh;
    public int[] vertices;
    public float[] delta, fittedNormals;
}

[Serializable]
public sealed class FittedCatalogue
{
    public string actor;
    public FittedPiece[] pieces;
}

public readonly struct NativeWear
{
    public readonly string Gear, Region;
    public readonly int Layer;

    public NativeWear(string gear, string region, int layer)
    {
        Gear = gear;
        Region = region;
        Layer = layer;
    }
}

public sealed class FittedSelection
{
    public int Outfit, Variant;
    public bool ClothedHands, UsesBareInput, OriginalWinterCoat, HasMatchingGloves = true;
    public bool DrivingGloves;
    public string Key;
    public FittedPiece[] Overlays;
    public FittedPiece[] Coverage;
    public CurrentFitSelection Current;

    public bool Covers(string mesh, bool independentSleeve)
    {
        foreach (var item in Coverage ?? Overlays) {
            if (independentSleeve && item.region == "Hands") continue;
            foreach (var section in item.cutFaces)
                if (section.body == mesh) return true;
            if (item.insets != null)
                foreach (var inset in item.insets)
                    if (inset.mesh == mesh) return true;
        }
        return false;
    }

    public string CoverageKey(string mesh, bool independentSleeve)
    {
        var modifiers = new List<string>();
        foreach (var item in Coverage ?? Overlays)
        {
            if (independentSleeve && item.region == "Hands") continue;
            if (Array.Exists(item.cutFaces, cut => cut.body == mesh)
                || (item.openSleeves != null && Array.Exists(item.openSleeves, cut => cut.body == mesh))
                || (item.openNeck != null && Array.Exists(item.openNeck, cut => cut.body == mesh))
                || (item.insets != null && Array.Exists(item.insets, inset => inset.mesh == mesh)))
                modifiers.Add(item.gear);
        }
        return string.Join(",", modifiers);
    }

    public void ApplyCoverage(Surface skin, string original, bool independentSleeve)
    {
        var excluded = new HashSet<int>();
        HashSet<int> openings = null;
        foreach (var coat in Coverage ?? Overlays) {
            if (independentSleeve && coat.region == "Hands") continue;
            Include(coat.openSleeves);
            Include(coat.openNeck);
        }
        void Include(FittedCut[] group)
        {
            if (group == null) return;
            foreach (var opening in group) {
                if (opening.body != original) continue;
                openings ??= new HashSet<int>();
                openings.UnionWith(opening.faces);
            }
        }
        foreach (var item in Coverage ?? Overlays) {
            if (independentSleeve && item.region == "Hands") continue;
            foreach (var section in item.cutFaces)
                if (section.body == original) {
                    if (openings == null || item.region != "Chest") excluded.UnionWith(section.faces);
                    else foreach (int face in section.faces)
                        if (!openings.Contains(face)) excluded.Add(face);
                }
            if (item.insets == null) continue;
            foreach (var inset in item.insets) {
                if (inset.mesh != original) continue;
                for (int i=0; i<inset.vertices.Length; i++) {
                    int vertex=inset.vertices[i]*3;
                    int delta=i*3;
                    skin.v[vertex]+=inset.delta[delta];
                    skin.v[vertex+1]+=inset.delta[delta+1];
                    skin.v[vertex+2]+=inset.delta[delta+2];
                    if (inset.fittedNormals != null && skin.normals != null)
                        Array.Copy(inset.fittedNormals,delta,skin.normals,vertex,3);
                }
            }
        }
        if (excluded.Count == 0) return;
        var triangles = new List<int>(skin.tri.Length);
        var hidden = new HashSet<(int,int,int)>();
        for (int i=0; i<skin.tri.Length; i+=3) {
            int a=skin.tri[i], b=skin.tri[i+1], c=skin.tri[i+2];
            if (excluded.Contains(i/3)) hidden.Add((a,b,c));
            else { triangles.Add(a); triangles.Add(b); triangles.Add(c); }
        }
        skin.tri = triangles.ToArray();
        if (skin.handTriangles == null) return;
        triangles.Clear();
        for (int i=0; i<skin.handTriangles.Length; i+=3) {
            int a=skin.handTriangles[i], b=skin.handTriangles[i+1], c=skin.handTriangles[i+2];
            if (hidden.Contains((a,b,c))) continue;
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }
        skin.handTriangles = triangles.ToArray();
    }
}

public sealed class DraftWardrobe
{
    private readonly Dictionary<string,FittedPiece> pieces;

    public DraftWardrobe(string actor, FittedCatalogue catalogue)
    {
        if (catalogue == null || catalogue.actor != actor || catalogue.pieces?.Length != 99)
            throw new InvalidDataException("Unexpected original clothing catalogue");
        pieces = new Dictionary<string,FittedPiece>(StringComparer.Ordinal);
        foreach (var piece in catalogue.pieces) {
            if (piece.slots == null || piece.slots.Length == 0 || Array.Exists(piece.slots,slot=>slot<0 || slot>3) ||
                piece.surfaces == null || piece.cutFaces == null || !pieces.TryAdd(piece.gear,piece))
                throw new InvalidDataException(piece.gear);
        }
    }

    internal bool IsUpperGarment(string gear)
        => pieces.TryGetValue(gear, out var piece) && piece.region == "Chest";

    public FittedSelection Select(IEnumerable<NativeWear> worn)
    {
        var choices = new Dictionary<string,(FittedPiece Item,int Layer)>(StringComparer.Ordinal);
        var result = new FittedSelection();
        foreach (var current in worn) {
            bool hands=current.Region == "Hands";
            result.ClothedHands |= hands;
            result.OriginalWinterCoat |= current.Gear == "GEAR_BasicWinterCoat";
            if (!pieces.TryGetValue(current.Gear, out var fit) ||
                fit.region != current.Region || Array.IndexOf(fit.slots,current.Layer) < 0) {
                result.HasMatchingGloves &= !hands;
                continue;
            }
            if (hands && fit.gear == "GEAR_DeerSkinGloves") result.UsesBareInput = true;
            if (fit.group.Length == 0) continue;
            if (choices.TryGetValue(fit.group,out var previous) && previous.Layer >= current.Layer) continue;
            choices[fit.group] = (fit,current.Layer);
        }
        var overlays = new List<FittedPiece>();
        result.DrivingGloves = choices.TryGetValue("Hands", out var handsFit)
            && handsFit.Item.gear == "GEAR_BasicGloves";
        foreach (var choice in choices.Values) {
            result.Outfit |= choice.Item.bodyBit;
            result.Variant |= choice.Item.variant;
        }
        bool hasCramponMount = choices.TryGetValue("Feet",out var footwear)
            && (footwear.Item.supportsCrampons || (result.Variant&1)!=0);
        foreach (var choice in choices.Values) {
            var fit = choice.Item;
            if (fit.surfaces.Length > 0 && (!fit.workBootsOnly || hasCramponMount)) overlays.Add(fit);
        }
        overlays.Sort((left,right) => StringComparer.Ordinal.Compare(left.gear,right.gear));
        result.Overlays = overlays.ToArray();
        var coverage=new List<FittedPiece>(overlays);
        if(result.OriginalWinterCoat && choices.TryGetValue("torso-outer",out var coat)
            && coat.Item.gear=="GEAR_BasicWinterCoat") coverage.Add(coat.Item);
        foreach (var choice in choices.Values) {
            var item=choice.Item;
            if (item.surfaces.Length==0 && item.gear!="GEAR_BasicWinterCoat" &&
                (item.cutFaces.Length>0 || item.insets?.Length>0))
                coverage.Add(item);
        }
        coverage.Sort((left,right)=>StringComparer.Ordinal.Compare(left.gear,right.gear));
        result.Coverage=coverage.ToArray();
        result.Key = string.Join(",",Array.ConvertAll(result.Coverage,item=>item.gear));
        return result;
    }
}
