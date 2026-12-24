// Rebuild with FishSections.py against TLD 2.61. Local centre and radii at 13 stations.
// Excludes disconnected fins, flippers and eyes. Only numbers, no mesh required at runtime.
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private readonly record struct FishSections(float First,float Last,Vector4[] Ring);
    private static FishSections SectionsForFish(string mesh)=>mesh switch
    {
        "OBJ_RawLakeBurbot"=>SectionsOBJ_RawLakeBurbot,
        "GEAR_RawCohoSalmon"=>SectionsGEAR_RawCohoSalmon,
        "OBJ_RawLakeGoldeye"=>SectionsOBJ_RawLakeGoldeye,
        "GEAR_RawLakeWhiteFish"=>SectionsGEAR_RawLakeWhiteFish,
        "GEAR_RawRainbowTrout"=>SectionsGEAR_RawRainbowTrout,
        "OBJ_RawRedIrishLord"=>SectionsOBJ_RawRedIrishLord,
        "OBJ_RawCopperFish"=>SectionsOBJ_RawCopperFish,
        "GEAR_RawSmallMouthBass"=>SectionsGEAR_RawSmallMouthBass,
        _=>default
    };
    private static readonly FishSections SectionsOBJ_RawLakeBurbot = new FishSections(-0.238376f,0.316286f,new Vector4[]{
            new(-0.00113f,0.04371f,0.02338f,0.02015f),
            new(-0.00114f,0.03944f,0.04023f,0.03107f),
            new(0.00008f,0.03775f,0.04903f,0.04219f),
            new(0.00033f,0.03473f,0.05075f,0.05592f),
            new(0.00011f,0.03010f,0.05664f,0.06282f),
            new(-0.00021f,0.03107f,0.05680f,0.06284f),
            new(0.00012f,0.03564f,0.04520f,0.05393f),
            new(-0.00022f,0.03983f,0.03368f,0.04269f),
            new(-0.00116f,0.04177f,0.02625f,0.03355f),
            new(-0.00090f,0.04138f,0.02036f,0.02648f),
            new(-0.00085f,0.03993f,0.01574f,0.02161f),
            new(-0.00076f,0.03815f,0.01165f,0.01899f),
            new(-0.00123f,0.03708f,0.00774f,0.01553f)});
    private static readonly FishSections SectionsGEAR_RawCohoSalmon = new FishSections(-0.633315f,0.821345f,new Vector4[]{
            new(-0.01879f,0.00000f,0.06044f,0.01186f),
            new(-0.01832f,0.00000f,0.05048f,0.01766f),
            new(-0.02491f,0.00000f,0.06840f,0.03246f),
            new(-0.03796f,-0.00000f,0.09859f,0.04807f),
            new(-0.05568f,0.00000f,0.13536f,0.06523f),
            new(-0.05643f,0.00000f,0.15777f,0.08929f),
            new(-0.06002f,0.00000f,0.17211f,0.10704f),
            new(-0.06176f,0.00000f,0.17796f,0.11472f),
            new(-0.06334f,0.00000f,0.17708f,0.11619f),
            new(-0.06336f,-0.00000f,0.16870f,0.10868f),
            new(-0.05964f,0.00000f,0.14320f,0.09461f),
            new(-0.05181f,0.00000f,0.10604f,0.07667f),
            new(-0.04811f,0.00000f,0.05918f,0.04155f)});
    private static readonly FishSections SectionsOBJ_RawLakeGoldeye = new FishSections(-0.169027f,0.132107f,new Vector4[]{
            new(-0.01014f,0.01880f,0.02264f,0.01096f),
            new(-0.00902f,0.01839f,0.03540f,0.02123f),
            new(-0.00702f,0.01910f,0.04508f,0.02561f),
            new(-0.00347f,0.01985f,0.04873f,0.02928f),
            new(-0.00247f,0.01998f,0.04976f,0.03252f),
            new(-0.00150f,0.01995f,0.05077f,0.03349f),
            new(-0.00088f,0.01972f,0.05141f,0.03319f),
            new(-0.00170f,0.01930f,0.05063f,0.03132f),
            new(-0.00337f,0.01892f,0.04719f,0.02661f),
            new(-0.01000f,0.01914f,0.03688f,0.02082f),
            new(-0.01031f,0.01967f,0.02538f,0.01425f),
            new(-0.01044f,0.01996f,0.02118f,0.00979f),
            new(-0.01216f,0.02068f,0.01895f,0.00512f)});
    private static readonly FishSections SectionsGEAR_RawLakeWhiteFish = new FishSections(-0.522882f,0.760462f,new Vector4[]{
            new(-0.00285f,0.00000f,0.06436f,0.00824f),
            new(-0.00337f,0.00000f,0.04498f,0.02355f),
            new(-0.00692f,0.00000f,0.05256f,0.03102f),
            new(-0.01491f,0.00000f,0.07716f,0.03895f),
            new(-0.02582f,0.00000f,0.10361f,0.05366f),
            new(-0.03417f,0.00000f,0.12588f,0.06798f),
            new(-0.03531f,-0.00000f,0.13837f,0.07836f),
            new(-0.03526f,-0.00000f,0.14597f,0.08724f),
            new(-0.03454f,0.00000f,0.14091f,0.09302f),
            new(-0.03269f,0.00000f,0.13102f,0.09439f),
            new(-0.03731f,0.00000f,0.10758f,0.08765f),
            new(-0.04944f,0.00000f,0.07839f,0.07124f),
            new(-0.06441f,-0.00000f,0.03692f,0.03961f)});
    private static readonly FishSections SectionsGEAR_RawRainbowTrout = new FishSections(-0.547683f,0.724753f,new Vector4[]{
            new(-0.02285f,-0.00000f,0.07117f,0.01571f),
            new(-0.02568f,-0.00000f,0.06948f,0.03125f),
            new(-0.03411f,-0.00000f,0.09314f,0.04968f),
            new(-0.04621f,-0.00000f,0.14454f,0.06474f),
            new(-0.04549f,-0.00000f,0.15617f,0.08840f),
            new(-0.04324f,-0.00000f,0.16296f,0.10893f),
            new(-0.04213f,-0.00000f,0.16720f,0.12036f),
            new(-0.04090f,-0.00000f,0.17054f,0.13180f),
            new(-0.04087f,-0.00000f,0.15744f,0.12345f),
            new(-0.04083f,-0.00000f,0.14434f,0.11121f),
            new(-0.04024f,-0.00000f,0.12533f,0.09507f),
            new(-0.03978f,-0.00000f,0.10267f,0.07696f),
            new(-0.02997f,-0.00000f,0.05528f,0.04484f)});
    private static readonly FishSections SectionsOBJ_RawRedIrishLord = new FishSections(-0.193168f,0.118578f,new Vector4[]{
            new(0.00019f,0.02849f,0.02752f,0.01624f),
            new(-0.00006f,0.03439f,0.04552f,0.03095f),
            new(-0.00048f,0.03824f,0.05606f,0.04159f),
            new(-0.00016f,0.04353f,0.05938f,0.05001f),
            new(-0.00007f,0.04739f,0.05771f,0.05561f),
            new(0.00010f,0.04808f,0.05356f,0.05579f),
            new(0.00010f,0.04732f,0.04794f,0.05170f),
            new(0.00009f,0.04429f,0.03993f,0.04438f),
            new(-0.00000f,0.04033f,0.03055f,0.03709f),
            new(-0.00000f,0.03515f,0.02203f,0.02980f),
            new(-0.00000f,0.03239f,0.01333f,0.01964f),
            new(-0.00000f,0.02928f,0.00668f,0.01341f),
            new(-0.00000f,0.02756f,0.00476f,0.01350f)});
    private static readonly FishSections SectionsOBJ_RawCopperFish = new FishSections(-0.197094f,0.133354f,new Vector4[]{
            new(0.02634f,0.03625f,0.02089f,0.01600f),
            new(0.02385f,0.03451f,0.03641f,0.03218f),
            new(0.02014f,0.03616f,0.04712f,0.04033f),
            new(0.01487f,0.03587f,0.05936f,0.04860f),
            new(0.01381f,0.03594f,0.06395f,0.05001f),
            new(0.01550f,0.03570f,0.06500f,0.04896f),
            new(0.01802f,0.03523f,0.06263f,0.04498f),
            new(0.02018f,0.03484f,0.05606f,0.03886f),
            new(0.02163f,0.03483f,0.04610f,0.03126f),
            new(0.02243f,0.03523f,0.03437f,0.02330f),
            new(0.02344f,0.03575f,0.02455f,0.01511f),
            new(0.02426f,0.03576f,0.02055f,0.00880f),
            new(0.02606f,0.03505f,0.02118f,0.00525f)});
    private static readonly FishSections SectionsGEAR_RawSmallMouthBass = new FishSections(-0.270326f,0.360066f,new Vector4[]{
            new(0.05244f,0.00053f,0.04791f,0.00743f),
            new(0.05029f,0.00053f,0.03490f,0.01209f),
            new(0.04633f,0.00053f,0.03607f,0.01988f),
            new(0.03859f,0.00053f,0.04929f,0.02881f),
            new(0.02889f,0.00053f,0.07377f,0.03704f),
            new(0.02239f,0.00053f,0.09493f,0.05248f),
            new(0.02287f,0.00053f,0.10119f,0.05681f),
            new(0.02235f,0.00053f,0.10644f,0.06097f),
            new(0.02314f,0.00053f,0.09930f,0.05998f),
            new(0.02395f,0.00053f,0.09212f,0.05898f),
            new(0.02287f,0.00053f,0.07744f,0.05184f),
            new(0.02176f,0.00053f,0.06037f,0.04263f),
            new(0.01739f,0.00053f,0.03262f,0.02129f)});
}
