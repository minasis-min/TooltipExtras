using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace TooltipExtras;

internal enum DailyContextRole { None, NpcVendor, Market, Dye, RollCandidate }

internal static class DailyContextRegistration
{
    private const BindingFlags DeclaredFields = BindingFlags.DeclaredOnly | BindingFlags.Public
        | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    internal static bool IsModule(string? name) =>
        name is "DailyRoutines.ModulesPublic" or "DailyRoutines.Modules";

    internal const string LegacyAdapter = "OmenTools.OmenService.Adapters.ItemTooltipAdapter";
    internal const string MovedAdapter = "OmenTools.Tooltip.Adapters.ItemTooltipAdapter";
    internal static bool IsAdapter(string? name) => name is LegacyAdapter or MovedAdapter;

    // Normalize only the reviewed namespace move, not method bodies or signatures.
    internal static string MovedName(string name) => name
        .Replace("OmenTools.OmenService.Adapters.", "OmenTools.Tooltip.Adapters.", StringComparison.Ordinal)
        .Replace("OmenTools.OmenService.Contexts.", "OmenTools.Tooltip.Contexts.", StringComparison.Ordinal)
        .Replace("OmenTools.OmenService.Core.", "OmenTools.Tooltip.Core.", StringComparison.Ordinal)
        .Replace("OmenTools.OmenService.TooltipItemField", "OmenTools.Tooltip.Enums.TooltipItemField", StringComparison.Ordinal)
        .Replace("OmenTools.OmenService.TooltipItemGroupFlags", "OmenTools.Tooltip.Enums.TooltipItemGroupFlags", StringComparison.Ordinal);

    internal static string CanonicalName(string name) => name
        .Replace("OmenTools.Tooltip.Adapters.", "OmenTools.OmenService.Adapters.", StringComparison.Ordinal)
        .Replace("OmenTools.Tooltip.Contexts.", "OmenTools.OmenService.Contexts.", StringComparison.Ordinal)
        .Replace("OmenTools.Tooltip.Core.", "OmenTools.OmenService.Core.", StringComparison.Ordinal)
        .Replace("OmenTools.Tooltip.Enums.TooltipItemField", "OmenTools.OmenService.TooltipItemField", StringComparison.Ordinal)
        .Replace("OmenTools.Tooltip.Enums.TooltipItemGroupFlags", "OmenTools.OmenService.TooltipItemGroupFlags", StringComparison.Ordinal);

    internal static string NameForAdapter(Type adapter, string legacy) => adapter.FullName switch
    {
        LegacyAdapter => legacy,
        MovedAdapter => MovedName(legacy),
        _ => throw new NotSupportedException("DR item adapter family")
    };

    internal static DailyContextRole Identify(MethodInfo method, Type parameter)
    {
        var owner = method.DeclaringType;
        if (owner == null || !IsModule(owner.Assembly.GetName().Name)
            || owner.BaseType?.FullName != "DailyRoutines.Module.Abstractions.ModuleBase"
            || method.ReturnType != typeof(void) || method.IsGenericMethod
            || method.GetParameters() is not [{ ParameterType: var actual }] || actual != parameter
            || parameter.Assembly.GetName().Name != "OmenTools"
            || CanonicalName(parameter.FullName ?? "") is not ("OmenTools.OmenService.Contexts.ItemTooltipContext"
                or "OmenTools.OmenService.Contexts.ItemTooltipSnapshot"))
            return DailyContextRole.None;

        // Small, role-specific metadata contracts verified against 2.3.1.1 and
        // 2.3.1.2 / 2.3.2.0. Erase only this module's own and immediate nested type names.
        // Unrelated names, full assembly versions and metadata tokens are not keys.
        var fields = owner.GetFields(DeclaredFields)
            .Select(f => f.IsStatic + ":" + FieldShape(f.FieldType, owner))
            .Order(StringComparer.Ordinal);
        var shape = method.IsStatic + ":" + parameter.Name + ":" + string.Join("|", fields);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(shape))) switch
        {
            "3CDD438DFD8F1BA7013E7C3865E2C7DA8B61FAD4E798277C55A38E45DD949F98" => DailyContextRole.NpcVendor,
            "869CFB23747AE6008C9E4CEF7F60683DDF447CC236BAC83F24664B18CB569C26" or
            "21AA26D2B46CCEFB04C69A8365DA6A5ECF6688417B5BE6D767E870F629565B5D" => DailyContextRole.Market,
            "33725A351C8C1683D6DC008F3F9ED015F707FD4E3C68DD31A6B30026A4542B7F" => DailyContextRole.Dye,
            // The dictionary structure alone does not establish the role.
            // Require the localized roll listing on every actual edit as well.
            "9AD247517AB3D2F277F866DF9412CB114A0E63F36E40D5400A20DF46958FD55B" => DailyContextRole.RollCandidate,
            _ => DailyContextRole.None
        };
    }

    private static string FieldShape(Type type, Type owner)
    {
        if (type == owner) return "@self";
        if (type.IsSZArray) return FieldShape(type.GetElementType()!, owner) + "[]";
        if (type.IsGenericType) return type.GetGenericTypeDefinition().FullName + "["
            + string.Join(",", type.GetGenericArguments().Select(t => FieldShape(t, owner))) + "]";
        if (type.DeclaringType == owner) return "@nested";
        return type.FullName ?? throw new NotSupportedException("DR field shape");
    }
}
