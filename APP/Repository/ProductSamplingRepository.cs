using APP.Services.Authorization;
using APP.Utils;
using APP.IRepository;
using AutoMapper;
using DOMAIN.Entities.ProductsSampling;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class ProductSamplingRepository(ApplicationDbContext context, IMapper mapper) : IProductSamplingRepository
{
    public async Task<Result<Guid>> CreateProductSampling(CreateProductSamplingRequest productSampling)
    {
        var analyticalTestRequest = context.AnalyticalTestRequests.FirstOrDefault(atr =>
                atr.Id == productSampling.AnalyticalTestRequestId);

        if (analyticalTestRequest == null)
        {
            return Error.Validation("ATR.Invalid", "Invalid analytical test request");
        }

        var productSample = context.ProductSamplings
            .FirstOrDefault(ps => ps.AnalyticalTestRequestId == analyticalTestRequest.Id);

        if (productSample != null)
        {
            return Error.Validation("ProductSampling", "Product Sampling already exists");
        }

        var bmr = await context.BatchManufacturingRecords.FirstOrDefaultAsync(b => b.Id == analyticalTestRequest.BatchManufacturingRecordId);
        if (bmr == null) return Error.Validation("BatchManufacturingRecord", "BatchManufacturingRecord not found");

        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        var request = mapper.Map<ProductSampling>(productSampling);
        if (productSampling.SampleMeasurement != null)
        {
            var sample = await SampleMeasurements.ForProduct(context, analyticalTestRequest.ProductionScheduleProductId,
                productSampling.SampleMeasurement);
            if (sample.IsFailure) return sample.Errors;
            request.SampleQuantity = sample.Value.Quantity;
            request.SampleAsTaken = sample.Value.AsTaken;
        }
        if (!(await CurrentPermissionSet.Load(context, context.CurrentActorId ?? Guid.Empty)).Contains(PermissionKeys.CanTakeSamples))
            return Error.Forbidden("ProductSample.Permission", "Your current permissions do not allow taking samples.");
        bmr.SampledQuantity += request.SampleQuantity;
        context.BatchManufacturingRecords.Update(bmr);

        await context.ProductSamplings.AddAsync(request);
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();

        return request.Id;
    }

    public async Task<Result<ProductSamplingDto>> GetProductSamplingByBmrId(Guid batchManufacturingRecordId)
    {
        var productSampling = await context.ProductSamplings
            .AsSplitQuery()
            .Include(ps => ps.AnalyticalTestRequest)
            .Include(ps => ps.CreatedBy)
            .Include(ps => ps.IssuedBy)
            .FirstOrDefaultAsync(ps => ps.AnalyticalTestRequest.BatchManufacturingRecordId == batchManufacturingRecordId);

        return productSampling == null ?
            Error.Validation("ProductSampling", "Product Sampling not found")
            : Result.Success(mapper.Map<ProductSamplingDto>(productSampling));
    }

    public async Task<Result> AddIssueNumberToProductSample(Guid productSampleId, string issueNumber, Guid userId)
    {
        var productSampling = await context.ProductSamplings
            .FirstOrDefaultAsync(m => m.Id == productSampleId);

        if (productSampling == null)
            return Error.NotFound("ProductSampling.NotFound", "MaterialSampling not found");

        productSampling.IssueNumber = issueNumber;
        productSampling.IssuedById = userId;
        productSampling.IssuedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        return Result.Success();
    }
}