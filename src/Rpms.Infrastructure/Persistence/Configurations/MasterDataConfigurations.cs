using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rpms.Domain.Organisations;
using Rpms.Domain.Researchers;
using Rpms.Infrastructure.Identity;

namespace Rpms.Infrastructure.Persistence.Configurations;

// SRS 5.1 #03, #04, #05. Column names become snake_case through the convention in RpmsDbContext.

public class OrganisationConfiguration : IEntityTypeConfiguration<Organisation>
{
    public void Configure(EntityTypeBuilder<Organisation> b)
    {
        b.ToTable("Organisation");
        b.HasKey(x => x.OrgId);
        b.Property(x => x.Code).HasMaxLength(50).IsUnicode(false);
        b.Property(x => x.Name).HasMaxLength(200);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentOrgId);
    }
}

public class ResearcherConfiguration : IEntityTypeConfiguration<Researcher>
{
    public void Configure(EntityTypeBuilder<Researcher> b)
    {
        b.ToTable("Researcher");
        b.HasKey(x => x.ResearcherId);
        b.Property(x => x.FullName).HasMaxLength(200);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.AcademicTitle).HasMaxLength(50);
        b.Property(x => x.Orcid).HasMaxLength(19).IsUnicode(false);
        b.HasIndex(x => x.Email).IsUnique();
        b.HasIndex(x => x.UserId).IsUnique().HasFilter("[user_id] IS NOT NULL");
        b.HasOne(x => x.Organisation).WithMany().HasForeignKey(x => x.OrgId);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
    }
}

public class ReviewerConfiguration : IEntityTypeConfiguration<Reviewer>
{
    public void Configure(EntityTypeBuilder<Reviewer> b)
    {
        b.ToTable("Reviewer");
        b.HasKey(x => x.ReviewerId);
        b.Property(x => x.ExpertiseAreas).HasMaxLength(500);
        b.HasIndex(x => x.ResearcherId).IsUnique();
        b.HasOne(x => x.Researcher).WithOne(x => x.Reviewer).HasForeignKey<Reviewer>(x => x.ResearcherId);
    }
}
