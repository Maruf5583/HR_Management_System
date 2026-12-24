using Hrms.Assets.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hrms.Persistence.Configurations.Assets;

public class AssetCategoryConfiguration : IEntityTypeConfiguration<AssetCategory>
{
    public void Configure(EntityTypeBuilder<AssetCategory> builder)
    {
        builder.ToTable("AssetCategories");

        builder.HasKey(c => c.AssetCategoryId)
            .HasName("PK_AssetCategories");

        builder.Property(c => c.AssetCategoryId)
            .HasDefaultValueSql("NEWSEQUENTIALID()");

        builder.Property(c => c.Name)
            .HasMaxLength(30)
            .IsRequired();

        builder.HasIndex(c => c.Name)
            .IsUnique()
            .HasDatabaseName("UQ_AssetCategories_Name");

        builder.Property(c => c.CreatedAtUtc)
            .HasColumnType("datetime2(3)")
            .HasDefaultValueSql("SYSUTCDATETIME()");

        builder.Property(c => c.UpdatedAtUtc)
            .HasColumnType("datetime2(3)");

        // FK_Assets_AssetCategories (Assets.Category -> Name, ON UPDATE CASCADE) is created in the
        // migration: EF does not allow a key it knows about to be renamed.
    }
}
