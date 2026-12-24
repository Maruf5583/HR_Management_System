using System.Globalization;

namespace Hrms.Web.Infrastructure;

/// <summary>Money is always Bangladeshi Taka, whatever language the server itself runs in.</summary>
public static class BangladeshCurrency
{
    /// <summary>Makes every "C" format on every request print ৳ with lakh/crore grouping.</summary>
    public static void Apply()
    {
        var culture = (CultureInfo)CultureInfo.CurrentCulture.Clone();
        var numbers = culture.NumberFormat;
        numbers.CurrencySymbol = "৳";
        numbers.CurrencyGroupSizes = new[] { 3, 2 };   // 12,34,567
        numbers.CurrencyGroupSeparator = ",";
        numbers.CurrencyDecimalSeparator = ".";
        numbers.CurrencyDecimalDigits = 2;
        numbers.CurrencyPositivePattern = 0;           // ৳n
        numbers.CurrencyNegativePattern = 1;           // -৳n

        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.CurrentCulture = culture;
    }
}
