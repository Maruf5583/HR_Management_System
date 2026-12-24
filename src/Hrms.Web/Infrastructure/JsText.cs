using System.Globalization;
using System.Text.Encodings.Web;

namespace Hrms.Web.Infrastructure;

/// <summary>
/// Encodes a value for use inside a quoted JavaScript string in a view,
/// for example onclick="open('@Js(item.Name)')".
/// Razor's HTML encoding alone is not enough there: the browser decodes the
/// entities before it runs the script, so a quote in the value ends the string.
/// </summary>
public static class JsText
{
    public static string Js(object? value)
        => JavaScriptEncoder.Default.Encode(Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty);
}
