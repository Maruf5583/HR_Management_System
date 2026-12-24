using System.Text.Json;

namespace Hrms.Web.Infrastructure;

/// <summary>Server side description of a chart. wwwroot/js/hrms-charts.js draws it.</summary>
public sealed record ChartSeries(string Name, decimal[] Data, string? Color = null);

/// <param name="Type">bar, stacked, hbar, area or donut.</param>
public sealed record ChartSpec(string Title, string Type, string[] Labels, ChartSeries[] Series)
{
    public string Width { get; init; } = "col-xl-6";
    public string? Note { get; init; }
    public bool Money { get; init; }
    public int Height { get; init; } = 300;
    /// <summary>One colour per bar, taken from Colors in the order of Labels.</summary>
    public bool Distributed { get; init; }
    public string[]? Colors { get; init; }

    public bool HasData => Series.Any(s => s.Data.Any(v => v != 0));

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ApexCharts puts labels into tooltip HTML, so markup characters are removed before they leave the server
    private static string Clean(string value) => string.Concat(value.Where(c => c is not ('<' or '>' or '"' or '&')));

    public string ToJson() => JsonSerializer.Serialize(this with
    {
        Labels = Labels.Select(Clean).ToArray(),
        Series = Series.Select(s => s with { Name = Clean(s.Name) }).ToArray()
    }, Json);
}
