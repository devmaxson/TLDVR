// Generated from Scale-Verified-Groups.json and Index.json by Generate-PaperGripSources.py.
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static StockBook StockPaperSource(string gear) => gear switch
    {
        // GEAR_AirfieldCargomasterNote: original cover dimensions and stock scale.
        "GEAR_AirfieldCargomasterNote" or "GEAR_AirfieldGeologistNote1" or "GEAR_AirfieldHangarNote" or
            "GEAR_AirfieldJunkerNote" or "GEAR_AirfieldSecChiefNote1" or "GEAR_BackerNote1A" or
            "GEAR_BackerNote1B" or "GEAR_BackerNote1C" or "GEAR_BackerNote2A" or "GEAR_BackerNote2B" or
            "GEAR_BackerNote2C" or "GEAR_BackerNote3A" or "GEAR_BackerNote3B" or "GEAR_BackerNote3C" or
            "GEAR_BackerNote4A" or "GEAR_BackerNote4B" or "GEAR_BackerNote4C" or "GEAR_BlackrockAdminNote" or
            "GEAR_BlackrockAmmoRoomNote" or "GEAR_BlueprintCard_BushcraftBow" or
            "GEAR_BlueprintCard_WolfSkinHat" or "GEAR_BlueprintCard_WolfSkinPants" or "GEAR_DarkwalkerDiary1"
            or "GEAR_DarkwalkerDiary10" or "GEAR_DarkwalkerDiary11" or "GEAR_DarkwalkerDiary2" or
            "GEAR_DarkwalkerDiary3" or "GEAR_DarkwalkerDiary4" or "GEAR_DarkwalkerDiary5" or
            "GEAR_DarkwalkerDiary6" or "GEAR_DarkwalkerDiary7" or "GEAR_DarkwalkerDiary8" or
            "GEAR_DarkwalkerDiary9" or "GEAR_DeadmanNote1" or "GEAR_DeadmanNote2" or "GEAR_DeadmanNote3" or
            "GEAR_DeadmanNote4" or "GEAR_DeadmanNote5" or "GEAR_MineRegionBunkhouseNote" or
            "GEAR_MineRegionPumphouseNote" or "GEAR_MountainPassAvalancheNote" or "GEAR_Tale1ChiefNote1" or
            "GEAR_Tale1ChiefNote2" or "GEAR_Tale1ChiefNote3" or "GEAR_Tale1ChiefNote4" or
            "GEAR_Tale1ChiefNote5" or "GEAR_TalesTestNote1"
            => new StockBook(false, "OBJ_CollectibleNoteMedium", new Vector3(0.15803f, 0.01728f, 0.27567f), 1f),
        // GEAR_AirfieldCargomasterNote: original cover dimensions and stock scale.
        "GEAR_VisorNoteAC1" or "GEAR_VisorNoteBR3" or "GEAR_VisorNoteBlackrock1" or "GEAR_VisorNoteDP1" or
            "GEAR_VisorNoteHRV1" or "GEAR_VisorNoteML2" or "GEAR_VisorNoteML3" or "GEAR_VisorNoteMT1" or
            "GEAR_VisorNoteTWM1" or "GEAR_VisorNoteTWM2"
            => new StockBook(false, "OBJ_CollectibleNoteSmall", new Vector3(0.15803f, 0.01728f, 0.27567f), 1f),
        // GEAR_AirfieldCabinNote: original cover dimensions and stock scale.
        "GEAR_AirfieldCabinNote" or "GEAR_AirfieldControlNote" or "GEAR_AirfieldTowerNote" or
            "GEAR_BlackrockCodeNote" or "GEAR_BlackrockSecurityNote" or "GEAR_BlackrockTowerNote" or
            "GEAR_BunkerPapers1" or "GEAR_BunkerPapers2" or "GEAR_BunkerPapers3" or "GEAR_BunkerPapers4" or
            "GEAR_CanneryCodeNote" or "GEAR_CanneryMemo" or "GEAR_CannerySurvivalPath" or
            "GEAR_CanyonClimbersCaveNote" or "GEAR_CanyonDeadClimberNote" or "GEAR_CanyonFishingHutJournal" or
            "GEAR_CanyonMinersNote" or "GEAR_MountainPassWeatherStationNote" or "GEAR_NaturalistNote1" or
            "GEAR_NaturalistNote2" or "GEAR_Tale1Transcript1" or "GEAR_Tale1Transcript2" or
            "GEAR_Tale1Transcript3" or "GEAR_Tale1Transcript4" or "GEAR_Tale2GeologistNote1" or
            "GEAR_Tale2RudigerNote1" or "GEAR_Trader_Pamphlet"
            => new StockBook(false, "OBJ_CollectibleNoteMedium", new Vector3(0.15803f, 0.01728f, 0.27567f), 1.25f),
        // GEAR_PostCard_AF_Cabin: original cover dimensions and stock scale.
        "GEAR_PostCard_AF_Cabin" or "GEAR_PostCard_AF_Plateau" or "GEAR_PostCard_MP_BrokenRoad" or
            "GEAR_PostCard_MP_OgresTeardrop" or "GEAR_PostCard_MR_Settlement" or "GEAR_PostCard_MR_Window"
            => new StockBook(false, "OBJ_Postcard_01", new Vector3(0.15950f, 0.01047f, 0.16633f), 1f),
        // GEAR_PostCard_AF_Cabin: original cover dimensions and stock scale.
        "GEAR_PostCard_MP1_ForwardCamp" or "GEAR_Tale_03_PostCard_01"
            => new StockBook(false, "OBJ_Postcard_04", new Vector3(0.15950f, 0.01047f, 0.16633f), 1f),
        // GEAR_PostCard_AF_Cabin: original cover dimensions and stock scale.
        "GEAR_PostCard_MP2_Basement" or "GEAR_Tale_03_PostCard_02"
            => new StockBook(false, "OBJ_Postcard_05", new Vector3(0.15950f, 0.01047f, 0.16633f), 1f),
        // GEAR_PostCard_AF_Cabin: original cover dimensions and stock scale.
        "GEAR_PostCard_MP3_HighPeak" or "GEAR_Tale_03_PostCard_03"
            => new StockBook(false, "OBJ_Postcard_06", new Vector3(0.15950f, 0.01047f, 0.16633f), 1f),
        // GEAR_PostCard_AF_Cabin: original cover dimensions and stock scale.
        "GEAR_PostCard_MP4_Bunker" or "GEAR_Tale_03_PostCard_04"
            => new StockBook(false, "OBJ_Postcard_07", new Vector3(0.15950f, 0.01047f, 0.16633f), 1f),
        // GEAR_PostCard_AF_Cabin: original cover dimensions and stock scale.
        "GEAR_Tale_03_PostCard_05"
            => new StockBook(false, "OBJ_Postcard_08", new Vector3(0.15950f, 0.01047f, 0.16633f), 1f),
        // GEAR_VisorNoteAC3: original cover dimensions and stock scale.
        "GEAR_VisorNoteAC3" or "GEAR_VisorNoteBI2" or "GEAR_VisorNoteBI3" or "GEAR_VisorNoteBR2" or
            "GEAR_VisorNoteBlackrock3" or "GEAR_VisorNoteCH2" or "GEAR_VisorNoteDP3" or "GEAR_VisorNoteFM2" or
            "GEAR_VisorNoteFM3" or "GEAR_VisorNoteHRV3" or "GEAR_VisorNoteML1" or "GEAR_VisorNoteMT3" or
            "GEAR_VisorNotePV3"
            => new StockBook(false, "OBJ_CollectibleNoteMediumFlat1", new Vector3(0.10430f, 0.00364f, 0.18194f), 1f),
        // GEAR_VisorNoteAC2: original cover dimensions and stock scale.
        "GEAR_VisorNoteAC2" or "GEAR_VisorNoteBI1" or "GEAR_VisorNoteBR1" or "GEAR_VisorNoteBlackrock2" or
            "GEAR_VisorNoteCH1" or "GEAR_VisorNoteDP2" or "GEAR_VisorNoteFM1" or "GEAR_VisorNoteHRV2" or
            "GEAR_VisorNoteMT2" or "GEAR_VisorNotePV1" or "GEAR_VisorNotePV2"
            => new StockBook(false, "OBJ_CollectibleNoteMediumFlatWide", new Vector3(0.18194f, 0.00364f, 0.10430f), 1f),
        // GEAR_PostCard_BR_Canyon: original cover dimensions and stock scale.
        "GEAR_PostCard_BR_Canyon" or "GEAR_PostCard_BR_Prison" or "GEAR_PostCard_FM_ShortwaveTower" or
            "GEAR_PostCard_ML_ForestryLookout" or "GEAR_PostCard_ML_LakeOverlook" or
            "GEAR_PostCard_MT_RadioTower" or "GEAR_PostCard_PV_SignalHill" or "GEAR_PostCard_RV_Pensive" or
            "GEAR_PostCard_TM_AndresPeak" or "GEAR_PostCard_TM_TailSection"
            => new StockBook(false, "OBJ_Postcard_01", new Vector3(0.15960f, 0.00816f, 0.16633f), 1f),
        // GEAR_BunkerClue1a: original cover dimensions and stock scale.
        "GEAR_BunkerClue1a" or "GEAR_BunkerClue1b" or "GEAR_BunkerClue1c" or "GEAR_BunkerClue1d" or
            "GEAR_ClimbersJournal"
            => new StockBook(false, "OBJ_ClimbersJournalPage", new Vector3(0.18316f, 0.02171f, 0.27505f), 1f),
        // GEAR_RecipeCardFishcakes: original cover dimensions and stock scale.
        "GEAR_RecipeCardFishcakes"
            => new StockBook(false, "OBJ_RecipeCard_Fishcakes", new Vector3(0.10409f, 0.00963f, 0.13708f), 1f),
        // GEAR_RecipeCardFishcakes: original cover dimensions and stock scale.
        "GEAR_RecipeCardPieFishermans"
            => new StockBook(false, "OBJ_RecipeCard_PieFishermans", new Vector3(0.10409f, 0.00963f, 0.13708f), 1f),
        // GEAR_RecipeCardFishcakes: original cover dimensions and stock scale.
        "GEAR_RecipeCardPieMeat"
            => new StockBook(false, "OBJ_RecipeCard_PieMeat", new Vector3(0.10409f, 0.00963f, 0.13708f), 1f),
        // GEAR_RecipeCardFishcakes: original cover dimensions and stock scale.
        "GEAR_RecipeCardPiePredator"
            => new StockBook(false, "OBJ_RecipeCard_PiePredator", new Vector3(0.10409f, 0.00963f, 0.13708f), 1f),
        // GEAR_RecipeCardFishcakes: original cover dimensions and stock scale.
        "GEAR_RecipeCardSoupPtarmigan"
            => new StockBook(false, "OBJ_RecipeCard_SoupPtarmigan", new Vector3(0.10409f, 0.00963f, 0.13708f), 1f),
        // GEAR_Tale3RudigerNote1: original cover dimensions and stock scale.
        "GEAR_Tale3RudigerNote1" or "GEAR_Tale3RudigerNote2" or "GEAR_Tale3RudigerNote3"
            => new StockBook(false, "OBJ_CollectibleNoteTale3_open", new Vector3(0.19532f, 0.01749f, 0.30063f), 1f),
        // GEAR_PostCard_AC_TopShelf: original cover dimensions and stock scale.
        "GEAR_PostCard_AC_TopShelf"
            => new StockBook(false, "OBJ_Postcard_02", new Vector3(0.15961f, 0.00805f, 0.16633f), 1f),
        // GEAR_PostCard_AC_TopShelf: original cover dimensions and stock scale.
        "GEAR_PostCard_CR_AbandonedLookout"
            => new StockBook(false, "OBJ_Postcard_01", new Vector3(0.15961f, 0.00805f, 0.16633f), 1f),
        // GEAR_CougarPoster1: original cover dimensions and stock scale.
        "GEAR_CougarPoster1"
            => new StockBook(false, "OBJ_PosterCougar_A3_LOD0", new Vector3(0.48740f, 0.78233f, 0.01921f), 1f),
        // GEAR_CougarPoster1: original cover dimensions and stock scale.
        "GEAR_CougarPoster2"
            => new StockBook(false, "OBJ_PosterCougar_A4_LOD0", new Vector3(0.48740f, 0.78233f, 0.01921f), 1f),
        // GEAR_RecipeCardBarPemmican: original cover dimensions and stock scale.
        "GEAR_RecipeCardBarPemmican"
            => new StockBook(false, "OBJ_RecipeCard_BarPemmican", new Vector3(0.10409f, 0.00958f, 0.13708f), 1f),
        // GEAR_RecipeCardBarPemmican: original cover dimensions and stock scale.
        "GEAR_RecipeCardPieForagers"
            => new StockBook(false, "OBJ_RecipeCard_PieForagers", new Vector3(0.10409f, 0.00958f, 0.13708f), 1f),
        // GEAR_RecipeCardPorridgeFruit: original cover dimensions and stock scale.
        "GEAR_RecipeCardPorridgeFruit"
            => new StockBook(false, "OBJ_RecipeCard_PorridgeFruit", new Vector3(0.10409f, 0.00734f, 0.13708f), 1f),
        // GEAR_RecipeCardPorridgeFruit: original cover dimensions and stock scale.
        "GEAR_RecipeCardSoupRabbit"
            => new StockBook(false, "OBJ_RecipeCard_SoupRabbit", new Vector3(0.10409f, 0.00734f, 0.13708f), 1f),
        // GEAR_RecipeCardSoupPotato: original cover dimensions and stock scale.
        "GEAR_RecipeCardSoupPotato"
            => new StockBook(false, "OBJ_RecipeCard_SoupPotato", new Vector3(0.10409f, 0.00940f, 0.13708f), 1f),
        // GEAR_RecipeCardSoupPotato: original cover dimensions and stock scale.
        "GEAR_RecipeCardStewMeat"
            => new StockBook(false, "OBJ_RecipeCard_StewMeat", new Vector3(0.10409f, 0.00940f, 0.13708f), 1f),
        // GEAR_PostCard_AC_CentralSpire: original cover dimensions and stock scale.
        "GEAR_PostCard_AC_CentralSpire"
            => new StockBook(false, "OBJ_Postcard_02", new Vector3(0.15961f, 0.00805f, 0.16633f), 1f),
        // GEAR_PostCard_BI_EchoOne-RadioTower: original cover dimensions and stock scale.
        "GEAR_PostCard_BI_EchoOne-RadioTower"
            => new StockBook(false, "OBJ_Postcard_01", new Vector3(0.15961f, 0.00793f, 0.16633f), 1f),
        // GEAR_PostCard_FM_MuskegOverlook: original cover dimensions and stock scale.
        "GEAR_PostCard_FM_MuskegOverlook"
            => new StockBook(false, "OBJ_Postcard_01", new Vector3(0.15960f, 0.00823f, 0.16633f), 1f),
        // GEAR_PostCard_Tale02: original cover dimensions and stock scale.
        "GEAR_PostCard_Tale02"
            => new StockBook(false, "OBJ_Postcard_01", new Vector3(0.15950f, 0.01047f, 0.16633f), 1f),
        // GEAR_RecipeCardPancakePeach: original cover dimensions and stock scale.
        "GEAR_RecipeCardPancakePeach"
            => new StockBook(false, "OBJ_RecipeCard_PancakePeach", new Vector3(0.10409f, 0.00963f, 0.13708f), 1f),
        // GEAR_RecipeCardStewVegetables: original cover dimensions and stock scale.
        "GEAR_RecipeCardStewVegetables"
            => new StockBook(false, "OBJ_RecipeCard_StewVegetables", new Vector3(0.10409f, 0.00849f, 0.13708f), 1f),
        _ => default,
    };
}
