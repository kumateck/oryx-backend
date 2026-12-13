using APP.Services.Materials;
using DOMAIN.Entities.Procurement.Suppliers;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>What an approved supplier price agreement does to the agreements already in use.</summary>
internal static class SupplierPricingActivation
{
    internal static async Task<Result> ActivateAsync(ApplicationDbContext context,
        SupplierPricingAgreement proposal, Guid? userId)
    {
        if (proposal.Status != SupplierPricingAgreementStatus.Pending)
            return Error.Conflict("SupplierPricingAgreement.Status", "Agreement proposal is not pending.");
        if (proposal.ChangeKind != SupplierPricingAgreementChangeKind.Archive
            && !await context.SupplierManufacturers.AnyAsync(item =>
                item.SupplierId == proposal.SupplierId && item.MaterialId == proposal.MaterialId
                && item.UoMId == proposal.UoMId))
            return Error.Conflict("SupplierPricingAgreement.Association",
                "Material and unit are no longer associated with this supplier.");
        SupplierPricingAgreement target = null;
        if (proposal.ReplacesAgreementId.HasValue)
        {
            target = await context.SupplierPricingAgreements.FirstOrDefaultAsync(item =>
                item.Id == proposal.ReplacesAgreementId.Value && item.SupplierId == proposal.SupplierId
                && item.Status == SupplierPricingAgreementStatus.Approved);
            if (target is null || target.MaterialId != proposal.MaterialId || target.UoMId != proposal.UoMId)
                return Error.Conflict("SupplierPricingAgreement.Target", "The agreement being changed is no longer active.");
        }
        if (proposal.ChangeKind != SupplierPricingAgreementChangeKind.Archive)
        {
            var overlap = await context.SupplierPricingAgreements.AnyAsync(item =>
                item.Id != proposal.Id && item.Id != proposal.ReplacesAgreementId
                && item.Status == SupplierPricingAgreementStatus.Approved
                && item.ChangeKind != SupplierPricingAgreementChangeKind.Archive
                && item.SupplierId == proposal.SupplierId && item.MaterialId == proposal.MaterialId
                && item.UoMId == proposal.UoMId
                && (!item.EffectiveTo.HasValue || item.EffectiveTo.Value.Date >= proposal.EffectiveFrom.Date)
                && (!proposal.EffectiveTo.HasValue || item.EffectiveFrom.Date <= proposal.EffectiveTo.Value.Date));
            if (overlap)
                return Error.Conflict("SupplierPricingAgreement.Overlap", "Another approved agreement now overlaps this proposal.");
        }
        if (proposal.ChangeKind == SupplierPricingAgreementChangeKind.Archive)
        {
            if (target is null)
                return Error.Conflict("SupplierPricingAgreement.Target", "Archive target is missing.");
            target.DeletedAt = DateTime.UtcNow;
            target.LastDeletedById = userId;
        }
        else if (target is not null)
        {
            if (proposal.EffectiveFrom.Date < target.EffectiveFrom.Date)
                return Error.Conflict("SupplierPricingAgreement.Dates", "Revision starts before the current agreement.");
            if (proposal.EffectiveFrom.Date == target.EffectiveFrom.Date)
            {
                target.DeletedAt = DateTime.UtcNow;
                target.LastDeletedById = userId;
            }
            else
            {
                var previousDayEnd = proposal.EffectiveFrom.Date.AddMilliseconds(-1);
                if (!target.EffectiveTo.HasValue || target.EffectiveTo.Value > previousDayEnd)
                    target.EffectiveTo = previousDayEnd;
                target.UpdatedAt = DateTime.UtcNow;
                target.LastUpdatedById = userId;
            }
        }
        await SupplierPurchaseUnitSync.ApplyApproved(context, proposal, userId);
        proposal.Status = SupplierPricingAgreementStatus.Approved;
        return Result.Success();
    }
}
