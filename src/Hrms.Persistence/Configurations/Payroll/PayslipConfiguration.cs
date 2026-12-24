using Hrms.Employees.Domain.Entities;
using Hrms.Payroll.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hrms.Persistence.Configurations.Payroll;

public class PayslipConfiguration : IEntityTypeConfiguration<Payslip>
{
    public void Configure(EntityTypeBuilder<Payslip> builder)
    {
        builder.ToTable("Payslips", t =>
        {
            t.HasCheckConstraint("CK_Payslips_Month", "DAY([Month]) = 1");
            t.HasCheckConstraint("CK_Payslips_Published", "[Status] <> 'Published' OR [PublishedAtUtc] IS NOT NULL");
            t.HasCheckConstraint("CK_Payslips_Amounts", "[NetPay] >= 0 AND [LeaveCut] >= 0 AND [OtherDeductions] >= 0");
        });

        builder.HasKey(p => p.PayslipId).HasName("PK_Payslips");

        builder.Property(p => p.Month).HasColumnType("date");
        builder.Property(p => p.BaseSalary).HasPrecision(18, 2);
        builder.Property(p => p.PerDayRate).HasPrecision(18, 4);
        builder.Property(p => p.PresentDays).HasPrecision(5, 1);
        builder.Property(p => p.UnpaidLeaveDays).HasPrecision(5, 1);
        builder.Property(p => p.LeaveCut).HasPrecision(18, 2);
        builder.Property(p => p.OtherDeductions).HasPrecision(18, 2);
        builder.Property(p => p.NetPay).HasPrecision(18, 2);
        builder.Property(p => p.DeductionNote).HasMaxLength(500);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.RowVersion).IsRowVersion();

        builder.HasIndex(p => new { p.EmployeeId, p.Month }).IsUnique().HasDatabaseName("UQ_Payslips_Employee_Month");

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(p => p.EmployeeId)
            .HasConstraintName("FK_Payslips_Employees")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
