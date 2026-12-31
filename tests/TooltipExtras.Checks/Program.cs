using System.Numerics;
using TooltipExtras;
var count = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception(name); Console.WriteLine("PASS " + name); count++; }
TooltipExtrasChecks.SettingsUiChecks.Run(Check);
TooltipExtrasChecks.ActionIdChecks.Run(Check);
TooltipExtrasChecks.ItemLayoutChecks.Run(Check);
var hookRetry = new HookConnectionRetry();
var allocationFailure = new InvalidOperationException("Unable to find memory location to fit MemoryBuffer of size 32");
Check(hookRetry.CanTry(1000) && hookRetry.Failed(allocationFailure,1000)
    && !hookRetry.CanTry(5999) && hookRetry.CanTry(6000),"フック確保失敗: 即時に繰り返さず最初の再試行まで待つ");
Check(hookRetry.Failed(allocationFailure,6000) && hookRetry.CanTry(21000)
    && hookRetry.Failed(allocationFailure,21000) && hookRetry.CanTry(66000)
    && !hookRetry.Failed(allocationFailure,66000) && !hookRetry.CanTry(120000),"フック確保失敗: 再試行回数の上限");
hookRetry.Reset();
Check(hookRetry.CanTry(1000) && hookRetry.Failures==0
    && !hookRetry.Failed(new NotSupportedException("ownership"),1000)
    && !hookRetry.CanTry(120000),"フック再接続: 明示的リセットを許可し非互換は再試行しない");
var bounds = new Bounds(new(100, 900), new(300, 80));
Check(Placement.Position(bounds, new(300, 200), PanelSide.Below, 4, default) == new Vector2(100, 984), "下端でも下固定");
Check(Placement.Position(new(new(100, 20), new(300, 80)), new(300, 200), PanelSide.Above, 4, default).Y == -184, "上端でも上固定");
Check(Placement.Position(bounds, new(300, 200), PanelSide.Below, 4, new(0, -100)).Y == 980, "微調整で元へ重ならない");
var converted = Placement.ToViewport(new(new(100, 50), new(200, 100)), new(1000, 500), new(-1920, 100), new(2000, 1000));
Check(converted.Position == new Vector2(-1720, 200) && converted.Size == new Vector2(400, 200), "負のモニター座標・DPI変換");
var shape = new PriceGeometry(400, 96, 292, 380);
Check(shape.TryRemove(out var height, out var footer) && height == 300 && footer == 280, "価格行と余白の逆変換");
Check(!new PriceGeometry(400, 96, 280, 380).TryRemove(out _, out _), "別追記との配置干渉は拒否");
Check(!new PriceGeometry(50, 96, 292, 380).TryRemove(out _, out _), "高さunderflow拒否");
Check(!new PriceGeometry(400, 96, float.NaN, 380).TryRemove(out _, out _), "不正座標拒否");
var epoch = new ContextEpoch();
var first = new TooltipKey(TooltipKind.Item, 500123);
var token = epoch.Observe(first, 100, true);
Check(epoch.Matches(first, 100, token), "現在対象のみ許可");
Check(epoch.Observe(first, 100, true) == token, "同じ対象で不要な世代更新なし");
epoch.Observe(new(TooltipKind.Item, 500124), 100, true);
Check(!epoch.Matches(first, 100, token), "対象高速切替で旧スナップショット拒否");
epoch.Observe(first, 100, true);
Check(!epoch.Matches(first, 100, token), "A-B-Aの遅延結果拒否");
var next = epoch.Generation;
epoch.Observe(first, 100, false);
Check(!epoch.Matches(first, 100, next), "非表示で同フレーム失効");
var later = epoch.Observe(first, 100, true);
epoch.Observe(first, 200, true);
Check(!epoch.Matches(first, 100, later), "Addon再生成でポインタ失効");
var action = new TooltipKey(TooltipKind.Action, 123, 1);
var actionToken = epoch.Observe(action, 100, true);
epoch.Observe(action with { DetailKind = 2 }, 100, true);
Check(!epoch.Matches(action, 100, actionToken), "アクション種別を含む識別");
var settings = new Settings { FontSize = float.NaN, OffsetX = float.PositiveInfinity, Gap = -99, Side = (PanelSide)7 };
settings.Normalize();
Check(settings.FontSize == 16 && settings.OffsetX == 0 && settings.Gap == 0 && settings.Side == PanelSide.Below, "設定の不正値を正規化");
var cache = new CooperativeState();
var item = new TooltipKey(TooltipKind.Item, 1039675);
cache.Requested(item, 42);
var ticket = cache.Begin(item.Kind, item.Id);
Check(cache.Publish("Patch", item.Kind, item.Id, ticket, [65]), "IPC受理");
cache.EndRequested(item.Kind); cache.PreDraw(item, 42);
var saved = cache.Get(item, 42, true);
Check(saved is { Length: 1 } && saved[0] == 65, "初回表示");
cache.Requested(item, 42); cache.EndRequested(item.Kind); cache.PreDraw(item, 42);
Check(ReferenceEquals(saved, cache.Get(item, 42, true)), "診断再現: 同一対象の2回目更新で再送なしでも表示維持");
for (var i = 0; i < 100; i++) cache.Observe(item, 42, true);
Check(ReferenceEquals(saved, cache.Get(item, 42, true)), "Framework更新100回・PreDraw再発行なしでも同じ表示内容");
cache.Requested(item, 42);
Check(!cache.Publish("Patch", item.Kind, item.Id, ticket, [66]), "同一対象でも古い受付トークン拒否");
ticket = cache.Begin(item.Kind, item.Id);
Check(cache.Publish("Patch", item.Kind, item.Id, ticket, [66]) && cache.Get(item, 42, true)![0] == 66, "同じsourceは追記せず置換");
cache.Publish("Patch", item.Kind, item.Id, ticket, []);
Check(cache.Get(item, 42, true) == null, "明示的な空送信で削除");
cache.Publish("Patch", item.Kind, item.Id, ticket, [67]);
cache.EndRequested(item.Kind);
Check(!cache.Publish("Patch", item.Kind, item.Id, ticket, [68]), "受付終了後の送信拒否");
Check(cache.Get(item, 42, false) == null && cache.Get(item, 42, true) == null, "非表示で即時消去し同じID再表示でも復活しない");
cache.Requested(item, 42); ticket = cache.Begin(item.Kind, item.Id); cache.Publish("Patch", item.Kind, item.Id, ticket, [65]); cache.PreDraw(item, 42);
cache.Observe(item with { Id = 41759 }, 42, true);
Check(cache.Get(item, 42, true) == null, "再更新前の対象A-B-A切替でも古い内容を復活させない");
cache.Requested(item, 42); ticket = cache.Begin(item.Kind, item.Id); cache.Publish("Patch", item.Kind, item.Id, ticket, [65]); cache.PreDraw(item, 42);
Check(cache.Get(item, 43, true) == null, "Addon再生成で追記を消去");
cache.Requested(action, 42); ticket = cache.Begin(action.Kind, action.Id); cache.Publish("Patch", action.Kind, action.Id, ticket, [65]); cache.PreDraw(action, 42);
Check(cache.Get(action with { DetailKind = 2 }, 42, true) == null, "同じaction IDで種別変更を区別");
NativeLookupChecks.Run(Check);
var refresh = new RefreshCache();
Check(refresh.ShouldRefresh(42250, 100, 5000), "Glamour対象初回取得");
refresh.Set([65]); var glSaved = refresh.Content;
Check(!refresh.ShouldRefresh(42250, 100, 5500) && ReferenceEquals(glSaved, refresh.Content), "Glamour同一対象のIPCを間引く");
Check(refresh.ShouldRefresh(42251, 100, 5501) && refresh.Content == null, "Glamour対象切替で旧情報を即破棄");
refresh.Set(null);
Check(!refresh.ShouldRefresh(42251, 100, 5600), "IPC失敗も連打しない");
Check(refresh.ShouldRefresh(42251, 100, 6501), "表示中も収納状態を再取得");
refresh.Set([66]); var unchanged = refresh.Content;
refresh.Set([66]);
Check(ReferenceEquals(unchanged, refresh.Content), "Glamour同文は描画キャッシュを維持");
Check(refresh.ShouldRefresh(42251, 200, 6502) && refresh.Content == null, "GlamourAddon再生成で失効");
refresh.Set([67]); refresh.Clear();
Check(refresh.Content == null && refresh.ShouldRefresh(42251, 200, 6503), "Glamour非表示・アンロード後に再取得");
var calls = new List<string>();
Action firstHandler = () => calls.Add("firstHandler"), provider = () => calls.Add("provider"), last = () => calls.Add("last");
Action wrapped = () => { calls.Add("before"); provider(); calls.Add("after"); };
var chain = (Action)DelegateSlot.Replace(firstHandler + provider + last, provider, wrapped)!;
chain();
Check(string.Join(",", calls) == "firstHandler,before,provider,after,last", "専用境界は順序を維持し元処理を一度だけ呼ぶ");
calls.Clear();
Action laterHandler = () => calls.Add("laterHandler");
var restoredChain = (Action)DelegateSlot.Replace(chain + laterHandler, wrapped, provider)!;
restoredChain();
Check(string.Join(",", calls) == "firstHandler,provider,last,laterHandler", "解除は後から追加された購読を維持する");
calls.Clear();
((Action)DelegateSlot.Replace(firstHandler + last, wrapped, provider)!)();
Check(string.Join(",", calls) == "firstHandler,last", "外部で除去済みの購読を解除時に復活させない");
Check(PatchLookup.Item(47201) == "7.3", "内蔵パッチ: 画像の指輪47201は7.3");
Check(PatchLookup.Item(1047201) == PatchLookup.Item(47201), "HQアイテムIDを正規化");
Check(PatchLookup.Item(547201) == PatchLookup.Item(47201), "収集品IDを正規化");
Check(PatchLookup.Item(0) == null && PatchLookup.Item(ulong.MaxValue) == null, "未知アイテムのパッチを推測しない");
Check(PatchLookup.Action(1, PatchAction.Minion) == PatchLookup.Item(6003), "ミニオンを対応アイテムに変換");
Check(PatchLookup.Action(1, PatchAction.Other) == null, "通常アクションへアイテムパッチを誤表示しない");
Check(PatchLookup.Action(ulong.MaxValue, PatchAction.Mount) == null, "未知マウントのパッチを推測しない");
var savedSnapshots = new List<string>();
var auto = new SettingsAutosave(json => { savedSnapshots.Add(json); return "saved"; });
auto.Queue("old", 0); auto.Queue("latest", 100); auto.Tick(399);
Check(savedSnapshots.Count == 0, "自動保存は連続操作が落ち着くまで待つ");
auto.Flush();
Check(savedSnapshots.SequenceEqual(new[] { "latest" }), "終了時は最新の設定だけを保存");
using var saveStarted = new ManualResetEventSlim(); using var saveContinue = new ManualResetEventSlim();
var serialSnapshots = new List<string>();
var serialSave = new SettingsAutosave(json => {
    if (json == "first") { saveStarted.Set(); if (!saveContinue.Wait(5000)) throw new Exception("worker timeout"); }
    serialSnapshots.Add(json); return "saved";
});
serialSave.Queue("first", 0); serialSave.Tick(300);
Check(saveStarted.Wait(5000), "保存をバックグラウンドで実行");
serialSave.Queue("second", 301); serialSave.Queue("third", 302); serialSave.Tick(1000);
saveContinue.Set(); serialSave.Flush();
Check(serialSnapshots.SequenceEqual(new[] { "first", "third" }), "保存中の変更も直列化し最新値を最後に保存");
Check(new Settings().UseMinasisUI && System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"FontSize\":18}")!.FontSize == 18,
    "旧設定を維持し新UIモードはMinasisUIを既定にする");
var patchSource = CooperativePolicy.PatchSource;
Check(!CooperativePolicy.Accept(patchSource, false), "パッチOFFは新規協調IPCを拒否してネイティブへフォールバック");
Check(CooperativePolicy.Accept(patchSource, true) && CooperativePolicy.Accept("Other", false), "ON時の協調パッチと他ソースは受理");
var policyCache = new CooperativeState();
policyCache.Requested(item, 42);
var policyTicket = policyCache.Begin(item.Kind, item.Id);
policyCache.Publish(patchSource, item.Kind, item.Id, policyTicket, [80]);
policyCache.Publish("Other", item.Kind, item.Id, policyTicket, [79]);
policyCache.EndRequested(item.Kind); policyCache.PreDraw(item, 42);
byte[]? PolicyContent(bool enabled, bool builtIn)
{
    policyCache.InvalidatePresentation();
    return policyCache.Get(item, 42, true, (source, body) => CooperativePolicy.Display(source, enabled, builtIn) ? body : []);
}
Check(PolicyContent(false, false)!.SequenceEqual(new byte[] { 79 }), "OFF直後は受理済みパッチを非表示にし他ソースを維持");
Check(PolicyContent(true, true)!.SequenceEqual(new byte[] { 79 }), "内蔵表示との重複抑制は有効設定と独立");
Check(PolicyContent(true, false)!.Contains((byte)80), "内蔵表示なしの場合のみ協調パッチを表示");
var cleanup = new Cleanup();
var released = new List<int>();
cleanup.Try("vendor", () => { released.Add(1); throw new IOException("restore failed"); });
cleanup.Try("IPC", () => { released.Add(2); throw new InvalidOperationException("unregister failed"); });
cleanup.Try("UI", () => released.Add(3));
AggregateException? cleanupError = null;
try { cleanup.ThrowIfFailed(); } catch (AggregateException ex) { cleanupError = ex; }
Check(released.SequenceEqual(new[] { 1, 2, 3 }), "復元・IPC解除の例外後もUI解放まで継続");
Check(cleanupError?.InnerExceptions.Count == 2 && cleanupError.InnerExceptions[0].InnerException is IOException,
    "終了処理の全失敗を原因付きで報告");
var testRoot = System.IO.Path.Combine(Environment.CurrentDirectory, ".work", "settings-checks-" + Guid.NewGuid().ToString("N"));
try
{
var legacyDirectory = System.IO.Path.Combine(testRoot, "legacy");
var configDirectory = System.IO.Path.Combine(testRoot, "config");
Directory.CreateDirectory(System.IO.Path.Combine(legacyDirectory, "data"));
var legacyFile = System.IO.Path.Combine(legacyDirectory, "data", "settings.json");
File.WriteAllText(legacyFile, "{\"FontSize\":22,\"PatchInfo\":false}");
var legacyHash = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(legacyFile));
var portableStore = new SettingsStore(configDirectory, legacyDirectory);
var migrated = portableStore.Load();
Check(migrated.FontSize == 22 && !migrated.PatchInfo && portableStore.NeedsMigration, "旧DLL配下の設定を標準設定へ引き継ぐ");
Check(!File.Exists(portableStore.Path), "設定読み込みでは移行先へ同期書き込みしない");
portableStore.Save(System.Text.Json.JsonSerializer.Serialize(migrated));
Check(File.Exists(portableStore.Path) && System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(legacyFile)).SequenceEqual(legacyHash), "新設定フォルダへ保存し旧設定は変更しない");
File.WriteAllText(portableStore.Path, "{\"FontSize\":18}");
Check(portableStore.Load().FontSize == 18 && !portableStore.NeedsMigration, "新設定がある場合は旧設定より優先");
File.WriteAllText(portableStore.Path, "invalid json");
portableStore.Load(); portableStore.Save("{}");
Check(!portableStore.CanSave && File.ReadAllText(portableStore.Path) == "invalid json", "壊れた新設定を既定値で上書きしない");
var corruptLegacy = new SettingsStore(System.IO.Path.Combine(testRoot, "other-config"), legacyDirectory);
File.WriteAllText(legacyFile, "invalid legacy");
corruptLegacy.Load(); corruptLegacy.Save("{}");
Check(!corruptLegacy.CanSave && !File.Exists(corruptLegacy.Path), "旧設定の読み込み失敗時も移行先へ上書きしない");
// Missing primary settings must not trigger migration/defaults over newer recovery data.
var recoveryLegacyDirectory=System.IO.Path.Combine(testRoot,"recovery-legacy");
var recoveryLegacyData=System.IO.Path.Combine(recoveryLegacyDirectory,"data");
Directory.CreateDirectory(recoveryLegacyData);
var recoveryLegacyPath=System.IO.Path.Combine(recoveryLegacyData,"settings.json");
File.WriteAllText(recoveryLegacyPath,"{\"Version\":1,\"FontSize\":22}");
foreach(var name in new[]{"settings.json.bak","settings.json.tmp","settings-"+Guid.NewGuid().ToString("N")+".tmp"})
{
    var destination=System.IO.Path.Combine(testRoot,"recovery-"+Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(destination);
    var recovery=System.IO.Path.Combine(destination,name);
    File.WriteAllText(recovery,"{\"Version\":1,\"FontSize\":33}");
    var before=File.ReadAllBytes(recovery);
    var recovering=new SettingsStore(destination,recoveryLegacyDirectory);
    recovering.Load();
    Check(!recovering.CanSave&&!recovering.NeedsMigration,"Recovery file blocks default and older legacy migration: "+name);
    recovering.Save("{}");
    Check(!File.Exists(recovering.Path)&&before.SequenceEqual(File.ReadAllBytes(recovery)),"Recovery data remains untouched: "+name);
    Check(recovering.Save("{}",true).StartsWith("診断保存:"),"Diagnostics remain available with settings protected");
}
var recoveryDir=System.IO.Path.Combine(testRoot,"recovery-invalid-primary");
Directory.CreateDirectory(System.IO.Path.Combine(recoveryDir,"settings.json"));
var invalidPrimary=new SettingsStore(recoveryDir,recoveryLegacyDirectory);
invalidPrimary.Load();
Check(!invalidPrimary.CanSave&&!invalidPrimary.NeedsMigration,"Directory at primary path blocks fallback");
var recoveryMissingLegacy=System.IO.Path.Combine(testRoot,"recovery-missing-legacy");
Directory.CreateDirectory(System.IO.Path.Combine(recoveryMissingLegacy,"data"));
var legacyBackup=System.IO.Path.Combine(recoveryMissingLegacy,"data","settings.json.bak");
File.WriteAllText(legacyBackup,"{\"Version\":1}");
var orphanLegacy=new SettingsStore(System.IO.Path.Combine(testRoot,"missing-primary-legacy-backup"),recoveryMissingLegacy);
orphanLegacy.Load();
Check(!orphanLegacy.CanSave&&!orphanLegacy.NeedsMigration,"Legacy recovery file blocks default first launch");
var newConfig=System.IO.Path.Combine(testRoot,"genuine-new-config");
Directory.CreateDirectory(newConfig);
File.WriteAllText(System.IO.Path.Combine(newConfig,"settings-unrelated.tmp"),"unrelated");
var newSettingsStore=new SettingsStore(newConfig,System.IO.Path.Combine(testRoot,"genuine-new-legacy"));
var newSettings=newSettingsStore.Load();
Check(newSettingsStore.CanSave&&!newSettingsStore.NeedsMigration&&newSettingsStore.Save(System.Text.Json.JsonSerializer.Serialize(newSettings)).StartsWith("保存しました"),"Genuine first launch ignores unrelated temporary file");
var failedDirectory=System.IO.Path.Combine(testRoot,"failed-save");
var failedStore=new SettingsStore(failedDirectory,legacyDirectory);
failedStore.Save("{\"Version\":1}");
Directory.CreateDirectory(failedStore.Path+".bak");
for(var attempt=0;attempt<3;attempt++)Check(failedStore.Save("{}").StartsWith("保存失敗:"),"保存エラーを報告");
Check(File.ReadAllText(failedStore.Path)=="{\"Version\":1}"&&Directory.GetFiles(failedDirectory,"settings-*.tmp").Length==0,"保存失敗でも既存設定を保持し、この保存の一時ファイルだけ削除");
var cDrivePath = new SettingsStore(@"C:\PluginConfig\TooltipExtras", legacyDirectory).Path;
Check(cDrivePath == @"C:\PluginConfig\TooltipExtras\settings.json", "C上の設定パスも構築可能（読み書きは実施しない）");
TooltipExtrasChecks.CompatibilityChecks.Run(Check);
TooltipExtrasChecks.AllaganChecks.Run(Check);
TooltipExtrasChecks.SimpleChecks.Run(Check);
TooltipExtrasChecks.CapturedTextChecks.Run(Check);
TooltipExtrasChecks.ExpansionChecks.Run(Check);
TooltipExtrasChecks.PreviewWaitChecks.Run(Check);
TooltipExtrasChecks.BodyBoundsChecks.Run(Check);
TooltipExtrasChecks.SeparationRestoreChecks.Run(Check);
TooltipExtrasChecks.PriceFooterChecks.Run(Check);
TooltipExtrasChecks.ReviewRegressionChecks.Run(Check);
TooltipExtrasChecks.DailyRoutineChecks.Run(Check);
TooltipExtrasChecks.ExclusiveChecks.Run(Check);
TooltipExtrasChecks.RejectedTextChecks.Run(Check,testRoot);
Console.WriteLine($"{count} checks passed.");

}
finally
{
    var owned=System.IO.Path.GetFullPath(testRoot);
    var parent=System.IO.Path.GetFullPath(System.IO.Path.Combine(Environment.CurrentDirectory,".work"));
    if(!string.Equals(System.IO.Path.GetDirectoryName(owned),parent,StringComparison.OrdinalIgnoreCase)
        ||!System.Text.RegularExpressions.Regex.IsMatch(System.IO.Path.GetFileName(owned),@"^settings-checks-[0-9a-f]{32}$"))
        throw new IOException("Test workspace cleanup boundary mismatch");
    if(Directory.Exists(owned))
    {
        if((File.GetAttributes(owned)&FileAttributes.ReparsePoint)!=0
            ||Directory.EnumerateFileSystemEntries(owned,"*",SearchOption.AllDirectories).Any(path=>(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0))
            throw new IOException("Refusing linked test workspace cleanup");
        Directory.Delete(owned,true);
    }
}
