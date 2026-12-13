using DOMAIN.Entities.Approvals;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace INFRASTRUCTURE.ApprovalConfiguration;

public sealed class DocumentApprovalConfiguration : IEntityTypeConfiguration<DocumentApproval>
{
    public void Configure(EntityTypeBuilder<DocumentApproval> builder)
    {
        builder.HasIndex(item => new { item.ModelType, item.ModelId, item.Round, item.Order }).IsUnique();
        // Two people signing one stage at the same moment: the second is refused.
        builder.Property(item => item.Status).IsConcurrencyToken();
        builder.HasOne(item => item.Approval).WithMany().HasForeignKey(item => item.ApprovalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(item => item.Role).WithMany().HasForeignKey(item => item.RoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(item => item.ApprovedBy).WithMany().HasForeignKey(item => item.ApprovedById).OnDelete(DeleteBehavior.Restrict);
    }
}
