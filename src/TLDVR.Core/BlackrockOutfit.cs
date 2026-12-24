using System.Collections.Generic;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private void DressBlackrockOnGreenCoat(List<FittedLayer> layers)
    {
        var vest = layers.FindIndex(layer => layer.gear == "GEAR_BallisticVest");
        var coat = layers.Find(layer => layer.gear == "GEAR_BasicWinterCoat");
        if (vest < 0 || coat == null)
            return;
        var prefix = wardrobe.Actor.actor + "-W001-";
        var previous = layers[vest];
        layers[vest] = new FittedLayer
        {
            gear = previous.gear, texture = previous.texture, mesh = prefix + "Westenform.mesh"
        };
        layers.Add(new FittedLayer
        {
            gear = coat.gear, texture = coat.texture, mesh = prefix + "Jackenkragen.mesh"
        });
    }
}
