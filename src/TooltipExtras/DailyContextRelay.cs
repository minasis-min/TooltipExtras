using System.Collections;
using System.Collections.Immutable;
using System.Linq.Expressions;
using System.Reflection;
using Lumina.Text.ReadOnly;

namespace TooltipExtras;

// OmenTools' context API accumulates modifications before applying them. Run
// reviewed text handlers with an independent context and leave the live editor
// untouched. The registry snapshot is swapped only during its own dispatch.
internal sealed class DailyContextRelay
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly bool hasShopInfo;
    private readonly Registry edits;
    private readonly Registry shown;
    private readonly ConstructorInfo createContext;
    private readonly PropertyInfo snapshot, flags, editors, modified, rawItem, snapshotItem;
    private readonly FieldInfo originals;
    private readonly MethodInfo buildText;
    private readonly Func<ulong, byte[]?>? dye;
    private readonly List<byte[]> output = [];
    private ulong expected;
    private bool observed;
    private string? lastEditStatus, lastShownStatus;
    internal string RegistrationStatus { get; private set; } = "";

    public DailyContextRelay(object adapter, Func<ulong, byte[]?>? dye)
    {
        var type = adapter.GetType();
        var assembly = type.Assembly;
        var context = assembly.GetType(DailyContextRegistration.NameForAdapter(type, "OmenTools.OmenService.Contexts.ItemTooltipContext"), true)!;
        var snapshotType = assembly.GetType(DailyContextRegistration.NameForAdapter(type, "OmenTools.OmenService.Contexts.ItemTooltipSnapshot"), true)!;
        var fieldType = assembly.GetType(DailyContextRegistration.NameForAdapter(type, "OmenTools.OmenService.TooltipItemField"), true)!;
        var groupType = assembly.GetType(DailyContextRegistration.NameForAdapter(type, "OmenTools.OmenService.TooltipItemGroupFlags"), true)!;
        var editorType = assembly.GetType(DailyContextRegistration.NameForAdapter(type, "OmenTools.OmenService.Core.TooltipFieldEditor"), true)!;
        if (Convert.ToInt32(Enum.Parse(fieldType, "Description")) != 13)
            throw new NotSupportedException("DR description field");
        hasShopInfo = Enum.GetName(fieldType, Enum.ToObject(fieldType, 63)) == "ShopInfo";
        createContext = context.GetConstructor(Flags, null, [snapshotType, groupType, typeof(ReadOnlySeString[])], null)
            ?? throw new NotSupportedException("DR context constructor");
        snapshot = RequireProperty(context, "Snapshot", snapshotType);
        flags = RequireProperty(context, "OriginalFlags", groupType);
        rawItem = RequireProperty(context, "RawItemID", typeof(uint));
        snapshotItem = RequireProperty(snapshotType, "RawItemID", typeof(uint));
        originals = context.GetField("originalTexts", Flags)!;
        if (originals?.FieldType != typeof(ReadOnlySeString[])) throw new NotSupportedException("DR original texts");
        editors = RequireProperty(context, "Editors", typeof(IReadOnlyDictionary<,>).MakeGenericType(fieldType, editorType));
        modified = RequireProperty(editorType, "IsModified", typeof(bool));
        buildText = editorType.GetMethod("BuildReadOnlySeString", Flags, null, [], null)!;
        if (buildText?.ReturnType != typeof(ReadOnlySeString)) throw new NotSupportedException("DR text builder");
        this.dye = dye;
        edits = new(type.GetField("<itemRegistry>P", Flags)!.GetValue(adapter)!, context, ReplaceEdit);
        shown = new(type.GetField("<shownRegistry>P", Flags)!.GetValue(adapter)!, snapshotType, ReplaceShown);
    }

    public bool HasSource => edits.HasSource || shown.HasSource;
    internal string? FailureStage { get; private set; }
    public bool Failed { get; private set; }
    public object Identity => (edits.Identity, shown.Identity);

    public byte[]? Capture(ulong item, bool exclusive, Action dispatch, out bool updated)
    {
        output.Clear();
        expected = item;
        observed = Failed = false;
        FailureStage = null;
        try
        {
            edits.Around(exclusive ? () => shown.Around(dispatch) : dispatch);
            if (lastEditStatus != edits.Status || lastShownStatus != shown.Status)
            {
                lastEditStatus = edits.Status;
                lastShownStatus = shown.Status;
                RegistrationStatus = "Item: " + lastEditStatus + " / Shown: " + lastShownStatus;
            }
            updated = observed;
            return output.Count == 0 ? null : CapturedText.Rows(output);
        }
        finally { expected = 0; output.Clear(); }
    }

    private static PropertyInfo RequireProperty(Type type, string name, Type valueType)
        => type.GetProperty(name, Flags) is { } property && property.PropertyType == valueType
            ? property : throw new NotSupportedException("DR context property: " + name);

    private static bool IsSource(Delegate callback) =>
        DailyContextRegistration.IsModule(callback.Method.DeclaringType?.Assembly.GetName().Name)
        && callback.GetInvocationList().Length == 1;

    private Action<object>? ReplaceEdit(Delegate callback, DailyContextRole role)
    {
        if (role is not (DailyContextRole.NpcVendor or DailyContextRole.Market or DailyContextRole.RollCandidate)) return null;
        return context =>
        {
            if (expected == 0 || (uint)rawItem.GetValue(context)! != expected)
            { callback.DynamicInvoke(context); return; }
            observed = true;
            var stage = "baseline";
            var index = -1;
            try
            {
                var baseline = (ReadOnlySeString[])originals.GetValue(context)!;
                if (baseline.Length is <= 13 or > 256 || baseline[13].Data.Length > 32768)
                    throw new NotSupportedException("DR original description");
                var isolated = createContext.Invoke([snapshot.GetValue(context), flags.GetValue(context), baseline.Clone()]);
                stage = "callback";
                callback.DynamicInvoke(isolated);
                stage = "editors";
                byte[]? pending = null, shop = null;
                foreach (DictionaryEntry field in (IDictionary)editors.GetValue(isolated)!)
                {
                    index = Convert.ToInt32(field.Key);
                    // Field() also creates editors for reads. Only edits affect the live tooltip.
                    if (!(bool)modified.GetValue(field.Value)!) continue;
                    stage = "field";
                    if (index != 13 && !(index == 63 && hasShopInfo && role == DailyContextRole.NpcVendor))
                        throw new NotSupportedException("DR extra field");
                    if (index >= baseline.Length || baseline[index].Data.Length > 32768)
                        throw new NotSupportedException("DR baseline length");
                    stage = "build";
                    var generated = (ReadOnlySeString)buildText.Invoke(field.Value, null)!;
                    if (generated.Data.Length > 32768) throw new NotSupportedException("DR text length");
                    stage = "prefix";
                    var original = baseline[index].Data;
                    if (generated.Data.Span.SequenceEqual(original.Span)) continue;
                    // The reviewed NPC callback can clear the native shop field
                    // while adding its own NPC information to Description.
                    // This isolated clear contributes no extra text; keep the live
                    // native field intact and validate every other edit normally.
                    if (index == 63 && role == DailyContextRole.NpcVendor && generated.Data.IsEmpty) continue;
                    var beforeBytes = original.ToArray();
                    var afterBytes = generated.Data.ToArray();
                    var extra = DailyRoutineText.Extract(index, beforeBytes, afterBytes);
                    if (extra == null)
                    {
                        stage = "prefix:" + DailyRoutineText.DescribeShop(beforeBytes, afterBytes);
                        throw new NotSupportedException("DR changed original text");
                    }
                    if (role == DailyContextRole.RollCandidate && !DailyRoutineText.IsRollListing(extra))
                    {
                        stage = "unrecognized roll listing";
                        throw new NotSupportedException("DR roll content");
                    }
                    if (index == 63) shop = extra;
                    else pending = extra;
                }
                // Commit only after every changed field passed validation.
                if (pending != null) output.Add(pending);
                if (shop != null && !shop.AsSpan().SequenceEqual(pending)) output.Add(shop);
            }
            catch (Exception error)
            {
                FailureStage = $"{role}/{stage}/{index}/{error.GetBaseException().GetType().Name}";
                // Nothing from this handler has been published to TE. Let DR
                // write to the real context once; other handlers stay independent.
                Failed = true;
                callback.DynamicInvoke(context);
            }
        };
    }

    private Action<object>? ReplaceShown(Delegate callback, DailyContextRole role)
    {
        if (role != DailyContextRole.Dye || dye == null) return null;
        return value =>
        {
            if (expected == 0 || (uint)snapshotItem.GetValue(value)! != expected)
            { callback.DynamicInvoke(value); return; }
            observed = true;
            try
            {
                if (dye(expected) is {Length:>0 and <=32768} bytes) { output.Add(bytes); return; }
            }
            catch { Failed = true; }
            // No swatch for this item. DR also owns hiding its previous preview.
            callback.DynamicInvoke(value);
        };
    }

    private sealed class Registry
    {
        private readonly object owner;
        private readonly Lock gate;
        private readonly FieldInfo cached;
        private readonly Type handler, parameter;
        private readonly Func<Delegate, DailyContextRole, Action<object>?> replace;
        private readonly MethodInfo pack;
        private object? previous, proxy;
        public string Status { get; private set; } = "not evaluated";

        public Registry(object owner, Type parameter, Func<Delegate, DailyContextRole, Action<object>?> replace)
        {
            this.owner = owner;
            this.parameter = parameter;
            this.replace = replace;
            handler = typeof(Action<>).MakeGenericType(parameter);
            var type = owner.GetType();
            if (!type.IsGenericType || DailyContextRegistration.CanonicalName(type.GetGenericTypeDefinition().FullName ?? "") != "OmenTools.OmenService.Core.TooltipHandlerRegistry`1"
                || type.GenericTypeArguments[0] != handler)
                throw new NotSupportedException("DR registry type");
            gate = (Lock)type.GetField("gate", Flags)!.GetValue(owner)!;
            cached = type.GetField("cachedHandlers", Flags)!;
            if (cached.FieldType != typeof(ImmutableArray<>).MakeGenericType(handler))
                throw new NotSupportedException("DR registry snapshot type");
            pack = typeof(Registry).GetMethod(nameof(Pack), BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(handler);
        }

        public object Identity { get { lock (gate) return cached.GetValue(owner)!; } }
        public bool HasSource { get { lock (gate) return ((IEnumerable)cached.GetValue(owner)!).Cast<Delegate>().Any(IsSource); } }
        private static object Pack<T>(Delegate[] values) => values.Cast<T>().ToImmutableArray();

        private DailyContextRole GetRole(Delegate callback)
        {
            if (!IsSource(callback)) return DailyContextRole.None;
            try
            {
                var method = callback.Method;
                if (method.IsStatic ? callback.Target != null : callback.Target?.GetType() != method.DeclaringType)
                    return DailyContextRole.None;
                return DailyContextRegistration.Identify(method, parameter);
            }
            catch (Exception)
            {
                // A missing dependency or unreadable metadata is not a match.
                return DailyContextRole.None;
            }
        }

        public void Around(Action dispatch)
        {
            lock (gate)
            {
                var current = cached.GetValue(owner)!;
                if (!Equals(previous, current))
                {
                    var delegates = ((IEnumerable)current).Cast<Delegate>().ToArray();
                    if (delegates.Length > 256) throw new NotSupportedException("DR registration count");
                    // Classify only when the registry snapshot changes. If two entries
                    // match one role, keep both original handlers for that role.
                    var roles = delegates.Select(GetRole).ToArray();
                    var counts = roles.Where(r => r != DailyContextRole.None)
                        .GroupBy(r => r).ToDictionary(g => g.Key, g => g.Count());
                    var roleStates = counts.OrderBy(x => x.Key).Select(x =>
                        x.Key + (x.Value == 1 ? " matched" : " ambiguous; native unchanged"));
                    var unmatched = delegates.Where((d, i) => roles[i] == DailyContextRole.None && IsSource(d)).Count();
                    Status = string.Join(", ", roleStates.Append("unmatched DR handlers passed through: " + unmatched));
                    var changed = false;
                    for (var i = 0; i < delegates.Length; i++)
                    {
                        var role = roles[i];
                        if (role == DailyContextRole.None || counts[role] != 1
                            || replace(delegates[i], role) is not { } call) continue;
                        var value = Expression.Parameter(parameter);
                        delegates[i] = Expression.Lambda(handler, Expression.Invoke(Expression.Constant(call),
                            Expression.Convert(value, typeof(object))), value).Compile();
                        changed = true;
                    }
                    proxy = changed ? pack.Invoke(null, [delegates]) : null;
                    previous = current;
                }
                if (proxy == null) { dispatch(); return; }
                cached.SetValue(owner, proxy);
                try { dispatch(); }
                finally
                {
                    if (Equals(cached.GetValue(owner), proxy)) cached.SetValue(owner, current);
                }
            }
        }
    }
}
