using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private void RefreshPackPage(FieldPack pack)
    {
        var w=TrailText.For(Localization.Language);
        // Pages organize inventory entries. Native carry weight already includes
        // worn clothing, fatigue, buffs and the Technical Backpack.
        PackText(pack.Load,pack.Capacity??string.Empty);
        PackText(pack.Page,w[43]+" "+(pack.Index+1)+" / "+SatchelLayout.Pages(pack.Items.Count)+"\n"+
            w[44]+" "+pack.Items.Count(x=>x!=null)+" / "+(SatchelLayout.Cells*SatchelLayout.Pages(pack.Items.Count)));
    }

    private static string CarryLabel()
    {
        try{
            var encumber=GameManager.GetEncumberComponent();
            if(!encumber)return null;
            string label=NGUIText.StripSymbols(encumber.GetPlayerCarryCapacityString());
            return encumber.IsEncumbered() && !string.IsNullOrEmpty(label)?"[FFE1A8]"+label+"[-]":label;
        }catch{return null;}
    }
}
