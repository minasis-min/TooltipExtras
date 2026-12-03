using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Lumina.Text;

namespace TooltipExtras;

// The DR colour window is not a text contribution. Build an independent
// swatch from the game's public sheet and keep it in the TE text panel.
internal sealed class DailyDyePreview(IDataManager data)
{
    private Dictionary<uint, byte[]>? previews;
    private bool english;

    public byte[]? Get(ulong item)
    {
        if (item is 0 or >= 2_000_000) return null;
        if (previews == null || english != PluginText.IsEnglish)
        {
            english = PluginText.IsEnglish;
            previews = Build();
        }
        return previews.GetValueOrDefault((uint)(item % 500_000));
    }

    private Dictionary<uint, byte[]> Build()
    {
        var sheet = data.GetExcelSheet<Stain>();
        var builders = new Dictionary<uint, (SeStringBuilder Text, int Count)>();
        foreach (var stain in sheet.OrderBy(row => row.Shade).ThenBy(row => row.SubOrder))
        {
            if (stain.RowId == 0 || stain.Name.IsEmpty) continue;
            var items = new HashSet<uint>();
            foreach (var item in stain.Item)
            {
                if (item.RowId == 0 || !items.Add(item.RowId)) continue;
                if (!builders.TryGetValue(item.RowId, out var entry)) entry = (new SeStringBuilder(), 0);
                if (entry.Count == 0)
                    entry.Text.Append(english ? "Dye colours" : "染料の色").AppendNewLine();
                else if (entry.Count % 8 == 0)
                    entry.Text.AppendNewLine();
                var rgb = stain.Color;
                entry.Text.PushColorRgba((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255).Append("■").PopColor();
                builders[item.RowId] = (entry.Text, entry.Count + 1);
            }
        }
        return builders.ToDictionary(pair => pair.Key, pair => pair.Value.Text.ToArray());
    }
}
