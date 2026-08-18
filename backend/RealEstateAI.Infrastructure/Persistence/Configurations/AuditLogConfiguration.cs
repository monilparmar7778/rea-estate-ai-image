using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RealEstateAI.Domain.Entities;

namespace RealEstateAI.Infrastructure.Persistence.Configurations;

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("AuditLogs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ActorEmail).IsRequired().HasMaxLength(320);
        builder.Property(x => x.Action).IsRequired().HasMaxLength(100);
        builder.Property(x => x.TargetType).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Detail).HasMaxLength(2000);

        // Deliberately no FK to Users - see AuditLog's doc comment.
        builder.HasIndex(x => x.ActorUserId);
        builder.HasIndex(x => new { x.TargetType, x.TargetId });
        builder.HasIndex(x => x.CreatedAt);
    }
}
