using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using MinasisUI;
using MinasisUI.Workspace;
namespace TooltipExtras;

public sealed unsafe partial class Plugin
{
    private readonly WindowSystem settingsWindows = new("TooltipExtras.Settings");
    private readonly WorkspaceUi settingsWorkspace;
    private readonly WorkspaceWindow settingsWindow;
    private readonly WorkspaceFonts settingsFonts;
    private readonly WorkspaceUi[] settingsSurfaces;
    private readonly Action settingsDrawWindows,settingsDetail,settingsScroll,settingsRejected,settingsRetrySave,settingsStandardDetail;
    private readonly Action settingsTargets,settingsSeparation,settingsSelectors,settingsTypography,settingsPlacement;
    private int settingsPage;
    private bool drawingMinasis,settingsChanged;
    private long nextDiagnosticRows,nextRejectedRows;
    private string cardPage="",cardTab="",cardId="",cardTitle="";
    private readonly List<string> diagnosticRows=[];
    private RejectedTextLog.Entry[] rejectedRows=[];
    private readonly List<string[]> rejectedDisplay=[];
    private bool resetStandardScroll;
    private long? pendingUiRevision;
    private long uiSaveTicket;
    private static readonly SoftCharcoalFlowUiKit.UiChoice[] LanguageOptions = [new("en", "English"), new("ja", "日本語")];
    private static readonly SoftCharcoalFlowUiKit.UiChoice[] EnglishUiStyles = [new("minasis", "MinasisUI"), new("dalamud", "Dalamud Default UI")];
    private static readonly SoftCharcoalFlowUiKit.UiChoice[] JapaneseUiStyles = [new("minasis", "MinasisUI"), new("dalamud", "Dalamud標準UI")];
    private static readonly string[] LanguageChoices = ["English", "日本語"];
    private static readonly SoftCharcoalFlowUiKit.UiChoice[] JapanesePanelSides = [new("below", "下"), new("above", "上")];
    private static readonly SoftCharcoalFlowUiKit.UiChoice[] EnglishPanelSides = [new("below", "Below"), new("above", "Above")];
    private static SoftCharcoalFlowUiKit.UiChoice[] PanelSides => PluginText.IsEnglish ? EnglishPanelSides : JapanesePanelSides;
    private string[] settingsPageLabels = [];
    private string[][] settingsTabLabels = [];
    private bool? settingsUiEnglish;

    private void UpdateSettingsLanguage()
    {
        if (settingsUiEnglish == PluginText.IsEnglish) return;
        settingsUiEnglish = PluginText.IsEnglish;
        var definition = SettingsNavigation.Definition(PluginVersion);
        settingsWorkspace.UpdateLabels(definition);
        settingsWorkspace.UseEnglish = PluginText.IsEnglish;
        settingsPageLabels = definition.Pages.Select(page => page.Label).ToArray();
        settingsTabLabels = definition.Pages.Select(page => page.Tabs.Select(tab => tab.Label).ToArray()).ToArray();
        cardPage = "";
        nextDiagnosticRows = nextRejectedRows = 0;
    }

    private void DrawSettings()
    {
        UpdateSettingsLanguage();
        drawingMinasis=settings.UseMinasisUI;settingsChanged=false;
        settingsWorkspace.Controls.Scale=settingsWorkspace.Flow.Scale=ImGuiHelpers.GlobalScale;
        try
        {
            if(drawingMinasis)
            {
                settingsWindow.IsOpen=true;
                settingsFonts.Draw(settingsSurfaces,settingsDrawWindows);
                open=settingsWindow.IsOpen;
            }
            else
            {
                ImGui.SetNextWindowSize(new Vector2(780,650)*ImGuiHelpers.GlobalScale,ImGuiCond.FirstUseEver);
                ImGui.SetNextWindowSizeConstraints(WorkspaceWindow.MinimumLogicalSize*ImGuiHelpers.GlobalScale,new(float.MaxValue));
                var visible=ImGui.Begin("Tooltip Extras###TooltipExtras.StandardSettings",ref open);
                try{if(visible)DrawStandardSettings();}finally{ImGui.End();}
            }
        }
        finally
        {
            if(!open)
            {
                settingsWorkspace.IsOpen=false;settingsWindow.IsOpen=false;
                diagnosticRows.Clear();rejectedRows=[];rejectedDisplay.Clear();nextDiagnosticRows=nextRejectedRows=0;
            }
            if(settingsChanged)
            {
                if (settings.DisplayLanguage is { } language)
                {
                    var wasEnglish = PluginText.IsEnglish;
                    PluginText.SetLanguage(language, japaneseClient: true);
                    if (wasEnglish != PluginText.IsEnglish) glamour.Clear();
                }
                QueueSettings();
            }
        }
    }
    private void DrawStandardSettings()
    {
        var page=settingsWorkspace.Page;
        ImGui.SetNextItemWidth(-1);
        if(ImGui.Combo("##category",ref page,settingsPageLabels))
        {settingsWorkspace.SelectPage(page);resetStandardScroll=true;}
        var tabs=settingsTabLabels[page];
        if(tabs.Length>1)
        {
            var tab=settingsWorkspace.Tab;ImGui.SetNextItemWidth(-1);
            if(ImGui.Combo("##section",ref tab,tabs)){settingsWorkspace.SelectPage(page,tab);resetStandardScroll=true;}
        }
        ImGui.Separator();
        var footerHeight = SettingsSaveFailureHeight(settingsWorkspace.AvailableWidth) * settingsWorkspace.Flow.Scale;
        if (footerHeight <= 0)
        {
            settingsWorkspace.PageScrollPane("standard-content", settingsStandardDetail);
            return;
        }
        var bodyVisible = ImGui.BeginChild("standard-content", new Vector2(0, -footerHeight), false);
        try { if (bodyVisible) settingsStandardDetail(); }
        finally { ImGui.EndChild(); }
        ImGui.Separator();
        DrawSettingsSaveFailure();
    }
    private void DrawStandardDetail()
    {
        if(resetStandardScroll){ImGui.SetScrollY(0);resetStandardScroll=false;}
        DrawSettingsDetail();
    }
    private void DrawSettingsSelectors()
    {
        if (drawingMinasis)
        {
            DrawUiSelector();
            DrawLanguageSelector();
            return;
        }
        ImGui.Separator();
        if (!ImGui.BeginTable("settings-selectors", 2, ImGuiTableFlags.SizingStretchSame)) return;
        try
        {
            ImGui.TableNextColumn();
            DrawUiSelector();
            ImGui.TableNextColumn();
            DrawLanguageSelector();
        }
        finally { ImGui.EndTable(); }
    }
    private void DrawLanguageSelector()
    {
        var language = PluginText.IsEnglish ? 0 : 1;
        bool selected;
        if (drawingMinasis) selected = settingsWorkspace.SettingsForm.Choice("display-language", PluginText.Get("Language"), "", ref language, LanguageOptions);
        else
        {
            ImGui.TextUnformatted(PluginText.Get("Language"));
            ImGui.SetNextItemWidth(-1);
            selected = ImGui.Combo("##display-language", ref language, LanguageChoices);
        }
        if (!selected) return;
        settings.DisplayLanguage = language == 0 ? "en" : "ja";
        settingsChanged = true;
    }
    private void DrawUiSelector()
    {
        var useMinasis=settings.UseMinasisUI;
        bool changed;
        if (drawingMinasis)
        {
            var style = useMinasis ? 0 : 1;
            changed = settingsWorkspace.SettingsForm.Choice("ui-style", "UI", "", ref style,
                PluginText.IsEnglish ? EnglishUiStyles : JapaneseUiStyles);
            useMinasis = style == 0;
        }
        else
        {
            var style=useMinasis?0:1;ImGui.TextUnformatted("UI");ImGui.SetNextItemWidth(-1);
            changed=ImGui.Combo("##ui-style",ref style,PluginText.IsEnglish ? "MinasisUI\0Dalamud Default UI\0" : "MinasisUI\0Dalamud標準UI\0");useMinasis=style==0;
        }
        if(changed){settings.UseMinasisUI=useMinasis;settingsChanged=true;}
    }
    private void DrawSettingsContent()=>settingsWorkspace.PageScrollPane("settings-content",settingsScroll);
    private string? SettingsSaveFailure()
    {
        if (!store.CanSave) return store.RecoveryBlocked ? PluginText.Get("SettingsRecoveryFilesRemain") : store.Message;
        if (settingsWorkspace.Persistence.SavePhase == UiSavePhase.Failed)
            return settingsWorkspace.Persistence.SaveError ?? autosave.Status;
        return autosave.Status.Contains("失敗", StringComparison.Ordinal) ? autosave.Status : null;
    }
    private float SettingsSaveFailureHeight(float width) => SettingsSaveFailure() is { } message
        ? settingsWorkspace.Controls.GetSaveFailureFooterHeight(width, message, store.CanSave)
        : 0;
    private void DrawSettingsSaveFailure()
    {
        if (SettingsSaveFailure() is { } message)
            settingsWorkspace.Controls.SaveStatus("settings-save", UiSavePhase.Failed, message,
                store.CanSave ? settingsRetrySave : null);
    }
    private void RetrySettingsSave()
    {
        if (settingsWorkspace.Persistence.SavePhase == UiSavePhase.Failed) settingsWorkspace.Persistence.RequestSave();
        else QueueSettings();
    }
    private void DrawSettingsCards()
    {
        if (settingsWorkspace.Page == 0)
        {
            settingsWorkspace.Card("targets", PluginText.Get("DisplayTargets"), 100, settingsTargets);
            settingsWorkspace.Card("separation", PluginText.Get("SeparationMethod"), 100, settingsSeparation);
            settingsWorkspace.Card("selectors", PluginText.Get("InterfaceAndLanguage"), 100, settingsSelectors);
            return;
        }
        if (settingsWorkspace.Page == 1)
        {
            settingsWorkspace.Card("typography", PluginText.Get("TextSizePx"), 100, settingsTypography);
            settingsWorkspace.Card("placement", PluginText.Get("PanelPlacement"), 100, settingsPlacement);
            return;
        }
        var state=settingsWorkspace.State;
        if(cardPage!=state.PageId||cardTab!=state.TabId)
        {cardPage=state.PageId;cardTab=state.TabId;cardId="settings-"+cardPage+"-"+cardTab;cardTitle=SettingsNavigation.Title(settingsWorkspace.Definition,state);}
        settingsWorkspace.Card(cardId,cardTitle,100,settingsDetail);
    }
    private void DrawSettingsDetail()
    {
        settingsPage=settingsWorkspace.Page;
        switch(settingsPage){case 0:DrawGeneralSettings();break;case 1:DrawDisplaySettings();break;case 2:DrawEnabledSettings();break;case 3:DrawDiagnosticSettings();break;}
    }
    private void QueueSettings()
    {
        var ticket=autosave.Queue(SerializeSettings(),Environment.TickCount64);
        if(pendingUiRevision!=null)uiSaveTicket=ticket;
    }
    private void RequestUiSave(WorkspaceSaveRequest request)
    {
        settings.UiPreferences=request.Preferences;pendingUiRevision=request.Revision;QueueSettings();
    }
    private void CompleteUiSave()
    {
        if(pendingUiRevision is not {} revision||autosave.CompletedRevision<uiSaveTicket)return;
        pendingUiRevision=null;
        if(store.CanSave&&autosave.Status.StartsWith("保存しました",StringComparison.Ordinal))settingsWorkspace.Persistence.AcknowledgeSaved(revision);
        else settingsWorkspace.Persistence.ReportSaveFailure(revision,autosave.Status);
    }
    private void DisposeSettingsUi()
    {
        var cleanup=new Cleanup();
        try
        {
            cleanup.Try("settings windows",settingsWindows.RemoveAllWindows);
            cleanup.Try("settings workspace",settingsWorkspace.Dispose);
        }
        finally
        {
            settingsWorkspace.Persistence.SaveRequested-=RequestUiSave;
            diagnosticRows.Clear();rejectedRows=[];rejectedDisplay.Clear();
        }
        cleanup.ThrowIfFailed();
    }
    private void DrawGeneralSettings()
    {
        DrawTargetSettings();
        SettingsGroupDivider();
        DrawSeparationSettings();
        DrawSettingsSelectors();
    }
    private void DrawTargetSettings()
    {
        if (drawingMinasis)
            settingsWorkspace.Badge(PluginText.Get(settings.Enabled ? "Enabled" : "Disabled"),
                settings.Enabled ? settingsWorkspace.Flow.Theme.Success : settingsWorkspace.Flow.Theme.Muted);
        var enabled = settings.Enabled;
        if (Checkbox("enabled", PluginText.Get("EnableTooltipExtras"), ref enabled, help: PluginText.Get("TurnsAllExtraInformationPanelsOn"))) { settings.Enabled = enabled; Restore(); bridge.Clear(); }
        SettingsGroupDivider();
        var items = settings.Items;
        if (Checkbox("items", PluginText.Get("ItemDetails"), ref items, help: PluginText.Get("ShowsExtraInformationWhenYouHover"))) { settings.Items = items; Restore(); bridge.Clear(TooltipKind.Item); }
        var actions = settings.Actions;
        if (Checkbox("actions", PluginText.Get("ActionDetails"), ref actions, help: PluginText.Get("IncludesMountsMinionsAndOtherActions"))) { settings.Actions = actions; bridge.Clear(TooltipKind.Action); }
        var names = settings.ShowSourceNames;
        if (Checkbox("source-names", PluginText.Get("ShowSourcePluginNames"), ref names, help: PluginText.Get("ShowsTheSourcePluginNameAbove"))) settings.ShowSourceNames = names;
    }
    private void DrawSeparationSettings()
    {
        var exclusive=settings.ExclusiveOutput;
        if(Checkbox("exclusive-output",PluginText.Get("ShowSupportedDetailsOnlyInTooltip"),ref exclusive,
            help: PluginText.Get("SupportedTextFromDailyRoutinesAllagan")))
        {Restore();settings.ExclusiveOutput=exclusive;refreshPending=true;}
        Help(PluginText.Get("ImagesDedicatedNodesAndOtherPlugins"));
    }

    private void SettingsGroupDivider()
    {
        if (drawingMinasis) settingsWorkspace.SettingsForm.CardDivider();
        else ImGui.Separator();
    }

    private void DrawDisplaySettings()
    {
        DrawTypographySettings();
        SettingsGroupDivider();
        DrawPlacementSettings();
    }
    private void DrawTypographySettings()
    {
        var font = settings.FontSize;
        if (InputFloat("font-size", PluginText.Get("TextSizePx"), ref font, 1, 10, 40)) settings.FontSize = font;
    }
    private void DrawPlacementSettings()
    {
        var side = (int)settings.Side;
        if (Dropdown("panel-side", PluginText.Get("PanelSide"), ref side, PanelSides)) settings.Side = (PanelSide)side;
        var gap = settings.Gap;
        if (InputFloat("gap", PluginText.Get("GapFromOriginalTooltipPx"), ref gap, 1, 0, 80)) settings.Gap = gap;
        var x = settings.OffsetX;
        if (InputFloat("offset-x", PluginText.Get("HorizontalOffsetPx"), ref x, 1, -1000, 1000)) settings.OffsetX = x;
        var y = settings.OffsetY;
        if (InputFloat("offset-y", PluginText.Get("OutwardOffsetPx"), ref y, 1, -80, 1000)) settings.OffsetY = y;
    }
    private void DrawEnabledSettings()
    {
        if (settingsWorkspace.State.TabId == "details") { DrawSimpleOptions(); return; }
        var priceEnabled = settings.PriceInsight;
        if (Checkbox("price-insight", "Price Insight", ref priceEnabled, help: PluginText.Get("PriceProviderHelp"))) { RestorePriceOnly(); settings.PriceInsight = priceEnabled; }
        var glamourEnabled = settings.GlamourLog;
        if (Checkbox("glamour-log", "Glamour Log", ref glamourEnabled, help: PluginText.Get("GlamourProviderHelp"))) { settings.GlamourLog = glamourEnabled; glamour.Clear(); }
        var vendorEnabled = settings.VendorLocation;
        if (Checkbox("vendor-location", "Item Vendor Location", ref vendorEnabled, help: PluginText.Get("VendorProviderHelp"))) { settings.VendorLocation = vendorEnabled; TryVendor(vendor.Dispose); }
        var simpleEnabled = settings.SimpleExtras;
        if (Checkbox("simple-extras", "Simple Tweaks", ref simpleEnabled, help: PluginText.Get("SimpleProviderHelp"))) { Restore(); settings.SimpleExtras = simpleEnabled; TrySimple(simple.Reconnect); TrySimple(simpleId.Reconnect); TrySimple(simpleActionId.Reconnect); }
        var atEnabled = settings.AllaganTools;
        if (Checkbox("allagan-tools", "Allagan Tools", ref atEnabled, help: PluginText.Get("AllaganProviderHelp"))) { settings.AllaganTools = atEnabled; TryAllagan(allagan.Reconnect); }
        var dailyEnabled=settings.DailyRoutines;
        if(Checkbox("daily-routines", "Daily Routines", ref dailyEnabled, help: PluginText.Get("DailyProviderHelp"))){settings.DailyRoutines=dailyEnabled;daily.Reconnect();dailyActions.Reconnect();}
        Help(PluginText.Get("ShowsVendorMarketDesynthesisAndID"));
        var patchEnabled = settings.PatchInfo;
        if (Checkbox("patch", "Which Patch Was That?", ref patchEnabled, help: PluginText.Get("PatchProviderHelp"))) settings.PatchInfo = patchEnabled;
    }
    private void DrawSimpleOptions()
    {
        foreach(var feature in SimpleTextFeatures.All) if(feature.Change!=null)
            SimpleOption(feature.OptionId,feature.OptionLabel,feature.Selected(settings),feature.Change!);
        SimpleOption("simple-unlock-image",PluginText.Get("UnlockableItemPreviews"),settings.SimpleUnlockPreview,static(s,v)=>s.SimpleUnlockPreview=v);
        SimpleOption("simple-painting-image",PluginText.Get("PaintingPreviews"),settings.SimplePaintingPreview,static(s,v)=>s.SimplePaintingPreview=v);
    }
    private void SimpleOption(string id,string label,bool value,Action<Settings,bool> change)
    {
        if(Checkbox(id,label,ref value)){Restore();change(settings,value);simpleText.Clear();}
    }
    private void DrawDiagnosticSettings()
    {
        switch(settingsWorkspace.State.TabId)
        {
            case "rejected": settingsWorkspace.Controls.Collapsing("rejected-text",PluginText.Get("TextThatCouldNotBeSeparated"),settingsRejected); break;
            case "files": DrawDiagnosticFiles(); break;
            default:
                RefreshDiagnosticRows();
                foreach(var row in diagnosticRows) Text(row);
                if(faulted) Notice(PluginText.Get("PausedAfterAnErrorReloadThe") + failure, NoticeKind.Error);
                break;
        }
    }
    private void RefreshDiagnosticRows()
    {
        var now=Environment.TickCount64;
        if(now<nextDiagnosticRows)return;
        nextDiagnosticRows=now+250;diagnosticRows.Clear();
        foreach (var row in compatibility.Rows) diagnosticRows.Add(row);
        diagnosticRows.Add("Price Insight DLL: " + PluginText.Get(compatibility.PriceProviderDetected ? "Loaded" : "NotLoadedLabel"));
        diagnosticRows.Add("Price Insight: " + PriceDisplayStatus());
        diagnosticRows.Add("Item Vendor Location DLL: " + PluginText.Get(compatibility.VendorProviderDetected ? "Loaded" : "NotLoadedLabel"));
        diagnosticRows.Add("Item Vendor Location: " + VendorDisplayStatus());
        diagnosticRows.Add("Glamour Log: " + (compatibility.GlamourLogAvailable ? PluginText.Get("Loaded2") : PluginText.Get("NotLoaded")) + glamour.Status);
        diagnosticRows.Add("Allagan Tools: " + allagan.Status);
        diagnosticRows.Add("Daily Routines: "+daily.Status);
        diagnosticRows.Add(PluginText.Get("DailyRoutinesFeatures")+daily.FeatureStatus);
        diagnosticRows.Add(PluginText.Get("DailyRoutinesTextFields")+daily.FieldStatus);
        diagnosticRows.Add(PluginText.Get("TooltipExtrasOnlyOutput") + PluginText.Get(settings.ExclusiveOutput ? "Enabled" : "Disabled") + " / " + presentationStatus);
        diagnosticRows.Add(PluginText.Format("SuppressedBeforeWritingDailyRoutinesAllagan", daily.WithheldOperations, allagan.WithheldWrites, simpleText.WithheldWrites));
        diagnosticRows.Add(PluginText.Get("DailyRoutinesActions")+dailyActions.Status);
        diagnosticRows.Add(PluginText.Get("DailyRoutinesActionFeatures")+dailyActions.FeatureStatus);
        if (allaganFailure.Length > 0) diagnosticRows.Add(PluginText.Get("AllaganToolsText2") + allaganFailure);
        diagnosticRows.Add("Simple Tweaks: " + simple.Status);
        diagnosticRows.Add(PluginText.Get("SimpleTweaksItemID") + simpleId.Status);
        diagnosticRows.Add(PluginText.Get("SharedTextCapture")+stringSink.Status);
        diagnosticRows.Add(PluginText.Get("SimpleTweaksText")+simpleText.Status);
        if(simpleText.LastRegistrationFailure.Length>0)diagnosticRows.Add(PluginText.Get("SimpleTweaksRegistration")+simpleText.LastRegistrationFailure);
        diagnosticRows.Add(PluginText.Get("GlamourName")+glamourNames.Status);
        diagnosticRows.Add(PluginText.Get("NameColor")+compatibility.State("NameColorNative").Reason+" / "+compatibility.State("NameColorApi").Reason);
        foreach(var feature in SimpleTextFeatures.All)diagnosticRows.Add(feature.Group+": "+compatibility.State(feature.Group).Reason);
        diagnosticRows.Add(PluginText.Get("UnlockPreview")+unlockPreview.Status);
        diagnosticRows.Add(PluginText.Get("PaintingPreview")+paintingPreview.Status);
        diagnosticRows.Add(PluginText.Get("SimpleTweaksActionID")+simpleActionId.Status);
        diagnosticRows.Add(PluginText.Get("SharedPanel") + compatibility.State("Panel").Reason);
    }
    private void DrawDiagnosticFiles()
    {
        var collect = settings.Diagnostics;
        if (Checkbox("diagnostics-enabled", PluginText.Get("CollectDiagnostics"), ref collect, help: PluginText.Get("LeaveOffForNormalUse"))) { settings.Diagnostics = collect; if (!collect) diagnostics.Clear(); }
        if (drawingMinasis
            ? settingsWorkspace.Flow.Command("save-diagnostics", PluginText.Get("SaveDiagnostics"),
                SoftCharcoalFlowUiKit.CommandRole.Primary, enabled: saveTask == null, glyph: FontAwesomeIcon.Save.ToIconString())
            : Button("save-diagnostics", PluginText.Get("SaveDiagnostics"), saveTask == null))
        {
            SaveDiagnostics();
        }
        Help(PluginText.Get("TheMostRecentDiagnosticJSONFiles"));
        Text(PluginText.Get("SettingsPath") + store.Path);
        if (saveStatus.Length > 0) Text(saveStatus);
        if (!store.CanSave) Notice(store.Message, NoticeKind.Warning);
    }
    private string PriceDisplayStatus()
    {
        if (!settings.Enabled || !settings.Items || !settings.PriceInsight) return PluginText.Get("DisabledLastOperation") + price.Status;
        if (priceFailure.Length > 0) return PluginText.Get("PriceSeparationSuspended") + priceFailure;
        if (!compatibility.PriceAllowed) return PluginText.Get("SeparationSuspended") + compatibility.PriceReason;
        if (!Available) return PluginText.Get("WaitingForTheGameUI");
        var addon = Addon(TooltipKind.Item);
        if (addon == null || !addon->IsVisible) return PluginText.Get("NoTooltipVisibleLastOperation") + price.Status;
        return TryPricePanel(addon, Key(TooltipKind.Item), frame, out _, out _)
            ? PluginText.Get("CurrentTooltipSeparatedAtTheTime")
            : PluginText.Get("CurrentTooltipSeparationNotConfirmedLast") + price.Status;
    }
    private void DrawRejectedText()
    {
        var enabled=rejectedText.Enabled;
        if(Checkbox("rejected-text-enabled",PluginText.Get("RecordTextThatCouldNotBe"),ref enabled,persist:false,
            help: PluginText.Get("EnableThisSettingAndReproduceThe"))){rejectedText.Enabled=enabled;rejectedRows=[];rejectedDisplay.Clear();nextRejectedRows=0;}
        Help(PluginText.Get("EntriesMayIncludeNamesFromTooltips"));
        Help(PluginText.Get("IfProcessingStoppedBeforeTheText"));
        var now=Environment.TickCount64;
        if(now>=nextRejectedRows)
        {
            rejectedRows=rejectedText.Snapshot();nextRejectedRows=now+250;rejectedDisplay.Clear();
            foreach(var entry in rejectedRows)rejectedDisplay.Add([
                entry.Source+(entry.Field is {} field?PluginText.Format("Field", field):"")+PluginText.Format("Occurrences", entry.Count),
                PluginText.Get("Reason")+entry.Reason,entry.Text??PluginText.Get("TextUnavailable")]);
        }
        var entries=rejectedRows;
        if(settingsWorkspace.Flow.GuardedAction("clear-rejected-text",PluginText.Get("ClearRecords"),entries.Length>0)){rejectedText.Clear();rejectedRows=entries=[];rejectedDisplay.Clear();nextRejectedRows=0;}
        if(entries.Length==0){Text(PluginText.Get("NoRecords"));return;}
        foreach(var row in rejectedDisplay)
        {
            if(drawingMinasis)settingsWorkspace.SeparatorLine();else ImGui.Separator();
            foreach(var line in row)Text(line);
        }
    }
    private string VendorDisplayStatus()
    {
        if (!settings.Enabled || !settings.Items || !settings.VendorLocation) return PluginText.Get("DisabledLastOperation") + vendor.Status;
        if (vendorFailure.Length > 0) return PluginText.Get("VendorInformationSuspended") + vendorFailure;
        if (!compatibility.VendorAllowed) return PluginText.Get("SeparationSuspended") + compatibility.VendorReason + " / " + vendor.Status;
        if (!compatibility.VendorProviderDetected) return PluginText.Get("SeparationSuspendedNotLoaded") + vendor.Status;
        var addon = Addon(TooltipKind.Item);
        var captured = Available && addon != null && addon->IsVisible && vendor.HasContent(Key(TooltipKind.Item).Id, (nint)addon);
        return (captured ? PluginText.Get("CurrentTooltipCapturedAndRestoredDuring") : PluginText.Get("CurrentTooltipSeparationUnconfirmed")) + vendor.Status;
    }
    private bool Checkbox(string id,string label,ref bool value,bool persist=true,string help="")
    {
        bool changed;
        if(drawingMinasis)changed=settingsWorkspace.SettingsForm.Checkbox(id,label,ref value,help);
        else
        {
            changed=ImGui.Checkbox("##"+id,ref value);ImGui.SameLine();ImGui.TextWrapped(label);
            if(ImGui.IsItemClicked()){value=!value;changed=true;}
            if(help.Length>0)Help(help);
        }
        settingsChanged|=changed&&persist;return changed;
    }
    private bool InputFloat(string id,string label,ref float value,float step,float min,float max)
    {
        bool changed;
        if(drawingMinasis)changed=settingsWorkspace.SettingsForm.Decimal(id,label,ref value,step:step,min:min,max:max);
        else
        {
            ImGui.TextWrapped(label);ImGui.SetNextItemWidth(-1);
            changed=ImGui.InputFloat("##"+id,ref value,step,step*10);
            if(changed)value=float.IsFinite(value)?Math.Clamp(value,min,max):min;
        }
        settingsChanged|=changed;return changed;
    }
    private bool Dropdown(string id,string label,ref int value,IReadOnlyList<SoftCharcoalFlowUiKit.UiChoice> choices)
    {
        bool changed;
        if(drawingMinasis)changed=settingsWorkspace.SettingsForm.Choice(id,label,"",ref value,choices);
        else {ImGui.TextWrapped(label);ImGui.SetNextItemWidth(-1);changed=ImGui.Combo("##"+id,ref value,PluginText.IsEnglish ? "Below\0Above\0" : "下\0上\0");}
        settingsChanged|=changed;return changed;
    }
    private void Text(string text){if(drawingMinasis)settingsWorkspace.Flow.Text(text);else ImGui.TextWrapped(text);}
    private void Notice(string text,NoticeKind kind){if(drawingMinasis)settingsWorkspace.Controls.Notice(text,kind);else ImGui.TextWrapped(text);}
    private bool Button(string id,string label,bool enabled)
    {
        if(drawingMinasis)return settingsWorkspace.Flow.Command(id,label,enabled:enabled);
        ImGui.BeginDisabled(!enabled);try{return ImGui.Button(label+"###"+id);}finally{ImGui.EndDisabled();}
    }
    private void Help(string text){if(drawingMinasis)settingsWorkspace.Flow.Muted(text);else {ImGui.PushStyleColor(ImGuiCol.Text,ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);try{ImGui.TextWrapped(text);}finally{ImGui.PopStyleColor();}}}
}
