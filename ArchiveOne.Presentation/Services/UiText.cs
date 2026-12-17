using System.Globalization;
using System.Xml.Linq;

namespace ArchiveOne.Presentation.Services;

public static class UiText
{
    private static readonly Lazy<Dictionary<string, string>> Fallback = new(() =>
    {
        using var stream = typeof(UiText).Assembly.GetManifestResourceStream("ArchiveOne.Strings")!;
        return XDocument.Load(stream).Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!);
    });

    public static string Get(string key, params object[] arguments)
    {
        string? value = null;
#if WINDOWS
        try { value = new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader().GetString(key); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        { /* Tests and early startup may not have the application's PRI context. */ }
#endif
        if (string.IsNullOrEmpty(value)) value = Fallback.Value.GetValueOrDefault(key, key);
        return arguments.Length == 0 ? value : string.Format(CultureInfo.CurrentCulture, value, arguments);
    }
}
