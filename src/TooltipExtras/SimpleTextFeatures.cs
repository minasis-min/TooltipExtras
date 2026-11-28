namespace TooltipExtras;

// One ordering shared by capture, compatibility checks, settings and diagnostics.
internal sealed record SimpleTextFeature(string Name,string Group,int[] Fields,string LabelKey,string OptionId,string OptionLabelKey,Func<Settings,bool> Selected,Action<Settings,bool>? Change)
{
    public string Label => PluginText.Get(LabelKey);
    public string OptionLabel => PluginText.Get(OptionLabelKey);
    public string Source {get;}="Simple Tweaks / "+Name;
}
internal static class SimpleTextFeatures
{
    public static readonly IReadOnlyList<SimpleTextFeature> All=Array.AsReadOnly<SimpleTextFeature>([
        new("FoodStats","SimpleFood",[16],"FoodAndMedicine","simple-food","DetailedFoodAndMedicineStats",s=>s.SimpleFood,(s,v)=>s.SimpleFood=v),
        new("MateriaStats","SimpleMateriaStats",[37,38,39,40,41,42,43,44],"MateriaStats","simple-materia-stats","MateriaTotalsAndBonuses",s=>s.SimpleMateriaStats,(s,v)=>s.SimpleMateriaStats=v),
        new("DesynthesisSkill","SimpleDesynth",[13,35],"DesynthesisSkill","simple-desynth","DesynthesisSkill",s=>s.SimpleDesynth,(s,v)=>s.SimpleDesynth=v),
        new("CollectableRewards","SimpleCollectables",[13],"CollectableRewards","simple-collectables","CollectableTurnInRewards",s=>s.SimpleCollectables,(s,v)=>s.SimpleCollectables=v),
        new("LogosTooltip","SimpleLogos",[13],"LogosActions","simple-logos","LogosActionSources",s=>s.SimpleLogos,(s,v)=>s.SimpleLogos=v),
        new("TrackFadedRolls","SimpleFadedRolls",[13],"OrchestrionRollRecipeAndAcquisitionStatus","simple-faded-rolls","OrchestrionRollRecipeAndAcquisitionStatus",s=>s.SimpleFadedRolls,(s,v)=>s.SimpleFadedRolls=v),
        new("TrackGachaItems","SimpleGacha",[13],"RandomRewardItems","simple-gacha","RandomRewardItemAcquisitionStatus",s=>s.SimpleGacha,(s,v)=>s.SimpleGacha=v),
        new("TrackOutfits","SimpleOutfits",[13],"OutfitSetAcquisitionStatus","simple-outfits","OutfitSetAcquisitionStatus",s=>s.SimpleOutfits,(s,v)=>s.SimpleOutfits=v),
        new("GlamItemNames","SimpleGlamourName",[],"ItemAndGlamourNames","simple-glamour-name","ItemAndGlamourNames",s=>s.SimpleGlamourName,(s,v)=>s.SimpleGlamourName=v),
        new("ShowItemID","SimpleItemIdText",[2],"ItemID","simple-item-id","ItemID",s=>true,null),
        new("ItemHotkeys","SimpleHotkeys",[64],"ItemHotkeyHints","simple-hotkeys","ItemHotkeyHints",s=>s.SimpleHotkeys,(s,v)=>s.SimpleHotkeys=v)
    ]);
    public static int IndexOf(string name)
    {
        for(var i=0;i<All.Count;i++)if(All[i].Name==name)return i;
        return -1;
    }
}
