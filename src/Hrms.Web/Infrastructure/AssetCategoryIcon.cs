namespace Hrms.Web.Infrastructure;

/// <summary>Picks an icon for a category name. Categories added by users fall back to a box.</summary>
public static class AssetCategoryIcon
{
    public static string For(string? category) => (category ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "laptop" => "bi-laptop",
        "monitor" => "bi-display",
        "phone" => "bi-phone",
        "sim" => "bi-sim",
        "idcard" or "id card" => "bi-person-badge",
        "router" => "bi-router",
        "printer" => "bi-printer",
        "keyboard" => "bi-keyboard",
        "mouse" => "bi-mouse",
        "headset" or "headphone" => "bi-headset",
        "camera" => "bi-camera",
        "server" => "bi-hdd-rack",
        _ => "bi-box-seam"
    };
}
