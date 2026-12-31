using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace TooltipExtras;

internal sealed record CompatibilityEntry(string Group, string Assembly, string Type, string Kind, string Member, string Expected, string? Alternative = null);
internal sealed record CompatibilityResult(bool Allowed, string Reason)
{
    public static CompatibilityResult Success => new(true, "互換性あり");
}
internal static class CompatibilityContract
{
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    public static string Value(Type type, string kind, string member) => kind switch
    {
        "field" => Field(type, member),
        "property" => Property(type, member),
        "methods" => Methods(type, member, false),
        "body" => Methods(type, member, true),
        "daily-context-body" => DailyContextRegistration.CanonicalName(Methods(type, member, true, DailyContextRegistration.CanonicalName)),
        "listener-release" => Methods(type, member, true, NormalizeListenerRelease),
        "daily-dispatch" => DailyDispatch(type, member),
        "operation" => Operation(type, member),
        "operation-overload" => OperationOverload(type, member),
        "allagan-dispatch" => AllaganDispatch(type, member),
        "enum" => Convert.ToInt64(Enum.Parse(type, member)).ToString(System.Globalization.CultureInfo.InvariantCulture),
        "layout" => type.StructLayoutAttribute is { Value: LayoutKind.Explicit } layout ? "explicit:" + layout.Pack : throw new NotSupportedException(type.FullName + ": 明示的な構造配置がありません"),
        _ => throw new NotSupportedException(kind)
    };
    static string Field(Type type, string name)
    {
        var field = type.GetField(name, Flags) ?? throw new MissingFieldException(type.FullName, name);
        var offset = field.GetCustomAttribute<FieldOffsetAttribute>() ?? throw new NotSupportedException(type.FullName + "." + name + ": フィールド位置が取得できません");
        return offset.Value + ":" + MethodCompatibility.Member(field);
    }
    static string Property(Type type, string name)
    {
        var p = type.GetProperty(name, Flags) ?? throw new MissingMemberException(type.FullName, name);
        return MethodCompatibility.Member(p.PropertyType) + ":" + p.CanRead + ":" + p.CanWrite;
    }
    static string Methods(Type type, string name, bool body, Func<string,string>? normalize = null)
    {
        var methods = (name==".ctor"?type.GetConstructors(Flags).Cast<MethodBase>():type.GetMethods(Flags).Where(m => m.Name == name).Cast<MethodBase>()).OrderBy(MethodCompatibility.Member, StringComparer.Ordinal).ToArray();
        if (methods.Length == 0) throw new MissingMethodException(type.FullName, name);
        return string.Join(";", methods.Select(m => MethodCompatibility.Member(m) + (body ? ":" + MethodCompatibility.Fingerprint(m, normalize) : "")));
    }
    // A null registration cannot own our proxy. Normalize only the early return
    // for that case, preserving the exact mark, scheduler and removal paths.
    internal static string NormalizeListenerRelease(string text)
    {
        const string host = "Dalamud.Game.Addon.Lifecycle.AddonLifecycle";
        const string read = "|ldloc.0:|ldfld:" + host + "+<>c__DisplayClass18_0.listener:" + host + "EventListener";
        const string guard = read + "|brtrue::12|ret:" + read + "|ldc.i4.1:";
        var closure = Regex.Match(text, @"\+<>c__DisplayClass\d+_0(?=:False\|)");
        if (closure.Success)
            text = text.Replace(host + closure.Value, host + "+<>c__DisplayClass18_0", StringComparison.Ordinal);
        if (!text.Contains(guard, StringComparison.Ordinal) ||
            !text.Contains("|brfalse::34|", StringComparison.Ordinal)) return text;
        return text.Replace(guard, read + "|ldc.i4.1:", StringComparison.Ordinal)
            .Replace("|brfalse::34|", "|brfalse::30|", StringComparison.Ordinal);
    }

    private static string DailyDispatch(Type type, string name)
    {
        var method = type.GetMethods(Flags).Single(m => m.Name == name);
        var body = Methods(type, name, true);
        var helper = MethodCompatibility.Calls(method).OfType<MethodInfo>().Distinct().SingleOrDefault(m =>
            m.DeclaringType?.FullName == "OmenTools.Extensions.SeStringBuilderExtension" && m.Name == "Rent");
        return helper == null ? body : body + ":" + MethodCompatibility.Fingerprint(helper);
    }
    // TE relays the tweaks, not this detour or its native original. Compare the
    // dispatch control flow and array arguments, allowing the reviewed null guard,
    // unused addon argument/return type and changes to exception log messages.
    static string AllaganDispatch(Type type, string name)
    {
        var method = type.GetMethods(Flags).Single(m => m.Name == name);
        return MethodCompatibility.Fingerprint(method, text =>
        {
            var instructions = text[text.IndexOf('|')..];
            instructions = Regex.Replace(instructions,
                @"(\|callvirt:instance CriticalCommonLib\.Services\.TooltipService\+GenerateItemTooltip\.Invoke\()[^,|]+(,FFXIVClientStructs\.FFXIV\.Component\.GUI\.NumberArrayData\*,FFXIVClientStructs\.FFXIV\.Component\.GUI\.StringArrayData\*\):)[^|]+",
                "${1}addon${2}result", RegexOptions.CultureInvariant);
            instructions = instructions.Replace(
                "|dup:|brtrue::47|pop:|ret:|callvirt:instance Dalamud.Hooking.Hook",
                "|callvirt:instance Dalamud.Hooking.Hook", StringComparison.Ordinal);
            return Regex.Replace(instructions, @"\|ldstr:[0-9A-F]+", "|ldstr:message", RegexOptions.CultureInvariant);
        });
    }

    static string OperationOverload(Type type, string signature)
    {
        var method = type.GetMethods(Flags).SingleOrDefault(m =>
            m.Name + "(" + string.Join(",", m.GetParameters().Select(p => MethodCompatibility.Member(p.ParameterType))) + ")" == signature)
            ?? throw new MissingMethodException(type.FullName, signature);
        return MethodCompatibility.Member(method) + ":" + MethodCompatibility.CallTree(method);
    }

    static string Operation(Type type, string name)
    {
        var methods = type.GetMethods(Flags).Where(m => m.Name == name).OrderBy(MethodCompatibility.Member, StringComparer.Ordinal).ToArray();
        if (methods.Length == 0) throw new MissingMethodException(type.FullName, name);
        Func<string,string>? normalize = type.FullName == "FFXIVClientStructs.FFXIV.Component.GUI.StringArrayData" && name == "SetValue"
            ? NormalizeStringSetterDiagnostic : null;
        return string.Join(";", methods.Select(m => MethodCompatibility.Member(m) + ":" + MethodCompatibility.CallTree(m, normalize)));
    }

    // Only the scan-pattern argument of this generated null-address error is incidental.
    // Keep its method name, call target, control flow and native call signature significant.
    private static readonly Regex SetterDiagnostic = new(
        @"(\|ldstr:537472696E674172726179446174612E53657456616C7565\|ldstr:)([0-9A-F]+)(\|call:static InteropGenerator\.Runtime\.ThrowHelper\.ThrowNullAddress\(System\.String,System\.String\):System\.Void)(?=\||$)",
        RegexOptions.CultureInvariant);
    internal static string NormalizeStringSetterDiagnostic(string text) => SetterDiagnostic.Replace(text, match =>
    {
        var hex = match.Groups[2].Value;
        if (hex.Length % 2 != 0) return match.Value;
        var pattern = System.Text.Encoding.UTF8.GetString(Convert.FromHexString(hex));
        return Regex.IsMatch(pattern, @"^(?:[0-9A-F]{2}|\?\?)(?: (?:[0-9A-F]{2}|\?\?))+$", RegexOptions.CultureInvariant)
            ? match.Groups[1].Value + "scan-pattern" + match.Groups[3].Value : match.Value;
    });
    public static CompatibilityResult Check(IEnumerable<CompatibilityEntry> entries, string group, Func<string, string, Type?> resolve)
    {
        var selected = entries.Where(e => e.Group == group).ToArray();
        if (selected.Length == 0) return new(false, "互換性定義がありません: " + group);
        foreach (var entry in selected)
        {
            try
            {
                var type = resolve(entry.Assembly, entry.Type) ?? throw new TypeLoadException(entry.Type);
                var actual = entry.Kind=="signature"
                    ? (entry.Member==".ctor"?type.GetConstructors(Flags).Cast<MethodBase>():type.GetMethods(Flags).Where(m=>m.Name==entry.Member).Cast<MethodBase>())
                        .Select(MethodCompatibility.Member).Contains(entry.Expected,StringComparer.Ordinal)?entry.Expected:"必要な署名がありません"
                    : Value(type, entry.Kind, entry.Member);
                if (actual != entry.Expected && actual != entry.Alternative) return new(false, $"非互換: {entry.Type}.{entry.Member} ({entry.Kind}) / 期待={entry.Expected} / 実際={actual}");
            }
            catch (Exception ex) { return new(false, $"確認失敗: {entry.Type}.{entry.Member} / {ex.GetBaseException().GetType().Name}: {ex.GetBaseException().Message}"); }
        }
        return CompatibilityResult.Success;
    }
    internal static CompatibilityResult CheckDailyContext(IEnumerable<CompatibilityEntry> entries, string group,
        Func<string, string, Type?> resolve, Type adapter)
    {
        if (!DailyContextRegistration.IsAdapter(adapter.FullName)
            || adapter.Assembly.GetName().Name != "OmenTools")
            return new(false, "DR item adapter family unavailable");
        if (adapter.FullName == DailyContextRegistration.LegacyAdapter)
            return Check(entries, group, resolve);
        // One complete known profile in the moved namespace. Never mix families.
        var selected = entries.Where(e => e.Group == group).ToArray();
        if (selected.Length == 0 || selected.Any(e => e.Assembly != "OmenTools" || e.Kind != "body"
            || DailyContextRegistration.MovedName(e.Type) == e.Type))
            return new(false, "DR context profile unavailable");
        return Check(selected.Select(e => e with {
            Type = DailyContextRegistration.MovedName(e.Type), Kind = "daily-context-body"
        }), group, resolve);
    }

    public static Type? ResolveType(string assembly, string type, Assembly? exactHost, IEnumerable<Assembly> candidates)
    {
        if (exactHost != null) return exactHost.GetType(type, false);
        var matches = candidates.Where(a => a.GetName().Name == assembly).ToArray();
        return matches.Length == 1 ? matches[0].GetType(type, false) : null;
    }
    public static CompatibilityEntry[] Load() => JsonSerializer.Deserialize<CompatibilityEntry[]>(typeof(CompatibilityContract).Assembly.GetManifestResourceStream("TooltipExtras.CompatibilityContracts.json") ?? throw new InvalidOperationException("互換性定義がありません"))!;
}
