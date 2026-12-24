namespace Hrms.Payroll.Domain.Services;

public record PayslipAmounts(decimal PerDayRate, decimal LeaveCut, decimal NetPay);

public static class PayslipCalculator
{
    /// <summary>
    /// PerDayRate = BaseSalary / PerDayDivisor; LeaveCut = (unpaid leave + absent days) * rate;
    /// NetPay = BaseSalary - LeaveCut - other deductions, never below zero.
    /// </summary>
    public static PayslipAmounts Calculate(
        decimal baseSalary,
        int perDayDivisor,
        decimal unpaidLeaveDays,
        int absentDays,
        decimal otherDeductions)
    {
        if (perDayDivisor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(perDayDivisor), "The per-day divisor must be greater than zero.");
        }

        var rate = baseSalary / perDayDivisor;

        // Round the cut, not the rate, so a full month's absence does not drift by paisa.
        var cut = Math.Min(baseSalary, Math.Round((unpaidLeaveDays + absentDays) * rate, 2, MidpointRounding.AwayFromZero));
        var net = Math.Max(0m, baseSalary - cut - otherDeductions);

        return new PayslipAmounts(Math.Round(rate, 4, MidpointRounding.AwayFromZero), cut, net);
    }
}
