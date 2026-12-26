using APP.Services.SpecificationLimits;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Forms;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.ProductSpecifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class ProductSpecificationRepository(ApplicationDbContext context, IMapper mapper)
    : IProductSpecificationRepository
{
    public async Task<Result<List<ProductSpecificationMappingDto>>> CreateProductSpecification(
        CreateProductSpecificationRequest request
    )
    {
        if (request.ProductIds == null || request.ProductIds.Count == 0)
            return Error.Validation("Invalid.Products", "At least one product is required.");

        var deletedProduct = await DeletedProductGuard.Refuse(context, request.ProductIds);
        if (deletedProduct is not null) return deletedProduct;

        var products = await context
            .Products.Where(p => request.ProductIds.Contains(p.Id))
            .ToListAsync();

        if (products.Count != request.ProductIds.Count)
            return Error.Validation("Invalid.Product", "One or more products are invalid.");

        if (request.DueDate < DateTime.UtcNow)
        {
            return Error.Validation(
                "ProductSpecification.DueDate",
                "Due date must be greater than current date"
            );
        }

        var slots = await SpecificationTemplateSlots.Validate(context, "ProductSpecification", request.FormId, request.MicrobialFormId);
        if (slots.IsFailure) return slots.Errors;

        // Fetch existing specifications for this spec number
        var existingSpecs = await context
            .ProductSpecifications.Where(ps =>
                ps.SpecificationNumber == request.SpecificationNumber
            )
            .ToListAsync();

        var mappings = new List<ProductSpecificationMappingDto>();
        var created = new List<ProductSpecification>();
        var taken = await StageTaken(request.ProductIds, request.TestStage);
        if (taken is not null) return taken;

        foreach (var product in products)
        {
            var alreadyExistsForProduct = existingSpecs.Any(ps => ps.ProductId == product.Id);

            if (alreadyExistsForProduct)
            {
                return Error.Validation(
                    "ProductSpecification.Exists",
                    $"Product '{product.Name}' already has this specification number."
                );
            }

            var productSpec = mapper.Map<ProductSpecification>(request);
            productSpec.Reference = SpecificationReferenceHelper.FormatReference(request.Reference);
            productSpec.ProductId = product.Id;
            await context.ProductSpecifications.AddAsync(productSpec);
            created.Add(productSpec);
            mappings.Add(
                new ProductSpecificationMappingDto
                {
                    ProductId = product.Id,
                    SpecificationId = productSpec.Id,
                }
            );
        }

        await ArdSpecificationLink.Adopt(context, created);
        await context.SaveChangesAsync();
        return mappings;
    }

    public async Task<
        Result<Paginateable<IEnumerable<ProductSpecificationDto>>>
    > GetProductSpecifications(int page, int pageSize, string searchQuery, bool? isVerified = null)
    {
        var query = context
            .ProductSpecifications.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(ps => ps.Form)
            .Include(ps => ps.MicrobialForm)
            .Include(ps => ps.Product)
            .Include(ps => ps.CreatedBy)
            .Where(ps => !ps.DeletedAt.HasValue)
            .AsQueryable();

        if (isVerified.HasValue)
        {
            query = query.Where(p => p.IsVerified == isVerified.Value);
        }

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, ps => ps.Product.Code, ps => ps.Product.Name);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<ProductSpecificationDto>
        );
    }

    public async Task<Result<ProductSpecificationDto>> GetProductSpecification(Guid id)
    {
        var productSpec = await context
            .ProductSpecifications.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(ps => ps.Product)
            .Include(ps => ps.Form)
            .Include(ps => ps.MicrobialForm)
                .ThenInclude(ps => ps.Sections.OrderBy(s => s.Order))
                    .ThenInclude(ps => ps.Fields)
                        .ThenInclude(ps => ps.Question)
            .Include(ps => ps.Form)
                .ThenInclude(ps => ps.Sections.OrderBy(s => s.Order))
                    .ThenInclude(ps => ps.Instrument)
            .Include(ps => ps.CreatedBy)
            .Include(m => m.Response)
                .ThenInclude(r => r.FormResponses)
                    .ThenInclude(r => r.FormField)
            .Include(ps => ps.FormSections)
            .Where(ps => !ps.DeletedAt.HasValue)
            .FirstOrDefaultAsync(ps => ps.Id == id);

        if (productSpec is null) return Error.NotFound("ProductSpecification.NotFound", "Product specification not found");
        var detail = mapper.Map<ProductSpecificationDto>(productSpec);
        detail.OwnLimits = await SpecificationLimitService.Texts(context, SpecificationLimitService.Subject.Product, id, productSpec.TestStage);
        return detail;
    }

    public async Task<
        Result<Paginateable<IEnumerable<ProductListDto>>>
    > GetProductsNotLinkedToSpecification(
        int page,
        int pageSize,
        string searchQuery,
        bool? isVerified = null
    )
    {
        var products = context
            .Products.IgnoreQueryFilters()
            .IgnoreAutoIncludes()
            .Where(p =>
                !p.DeletedAt.HasValue
                && (
                    !context.ProductSpecifications.Any(ps =>
                        ps.ProductId == p.Id && ps.TestStage == TestStage.Intermediate
                    )
                    || !context.ProductSpecifications.Any(ps =>
                        ps.ProductId == p.Id && ps.TestStage == TestStage.Bulk
                    )
                    || !context.ProductSpecifications.Any(ps =>
                        ps.ProductId == p.Id && ps.TestStage == TestStage.Finished
                    )
                )
            )
            .AsQueryable();

        if (isVerified.HasValue)
        {
            products = products.Where(ps => ps.IsVerified == isVerified.Value);
        }

        if (searchQuery != null)
        {
            products = products.WhereSearch(searchQuery, ps => ps.Name, ps => ps.Code);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            products,
            page,
            pageSize,
            mapper.Map<ProductListDto>
        );
    }

    public async Task<Result<ProductSpecificationDto>> GetProductSpecificationByProduct(
        Guid productId
    )
    {
        var productSpec = await context
            .ProductSpecifications.IgnoreQueryFilters()
            .Include(ps => ps.Product)
            .Include(ps => ps.Form)
            .Include(ps => ps.MicrobialForm)
            .Include(ps => ps.CreatedBy)
            .Include(ps => ps.FormSections)
            .Where(ps => !ps.DeletedAt.HasValue)
            .FirstOrDefaultAsync(ps => ps.ProductId == productId);

        return productSpec is null
            ? Error.NotFound("ProductSpecification.NotFound", "Product specification not found")
            : mapper.Map<ProductSpecificationDto>(productSpec);
    }

    public async Task<Result<List<ProductSpecificationDto>>> GetProductSpecificationByProductId(
        Guid productId
    )
    {
        var productSpec = await context
            .ProductSpecifications.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(ps => ps.Product)
            .Include(ps => ps.Form)
            .Include(ps => ps.MicrobialForm)
                .ThenInclude(ps => ps.Sections.OrderBy(s => s.Order))
                    .ThenInclude(ps => ps.Fields)
                        .ThenInclude(ps => ps.Question)
            .Include(ps => ps.Form)
                .ThenInclude(ps => ps.Sections.OrderBy(s => s.Order))
                    .ThenInclude(ps => ps.Instrument)
            .Include(ps => ps.CreatedBy)
            .Include(m => m.Response)
                .ThenInclude(r => r.FormResponses)
                    .ThenInclude(r => r.FormField)
            .Include(ps => ps.FormSections)
            .Where(ps => ps.ProductId == productId && !ps.DeletedAt.HasValue)
            .ToListAsync();

        return mapper.Map<List<ProductSpecificationDto>>(productSpec);
    }

    public async Task<
        Result<List<ProductSpecificationDto>>
    > GetProductSpecificationBySpecificationNumber(string specificationNumber)
    {
        if (string.IsNullOrWhiteSpace(specificationNumber))
            return Error.Validation("Invalid.SpecificationNumber", "Invalid specification number.");

        var specs = await context
            .ProductSpecifications.AsSplitQuery()
            .Include(ps => ps.Product)
            .Where(ps => ps.SpecificationNumber == specificationNumber)
            .ToListAsync();

        if (specs.Count == 0)
        {
            return Error.NotFound(
                "ProductSpecification.NotFound",
                "Product specification not found."
            );
        }

        return mapper.Map<List<ProductSpecificationDto>>(specs);
    }

    public async Task<Result<List<ProductSpecificationMappingDto>>> UpdateProductSpecification(
        Guid id,
        UpdateProductSpecificationRequest request
    )
    {
        var productSpec = await context.ProductSpecifications.FirstOrDefaultAsync(ps =>
            ps.Id == id
        );

        if (productSpec is null)
        {
            return Error.NotFound(
                "ProductSpecification.NotFound",
                "Product specification not found"
            );
        }

        var specificationNumber = productSpec.SpecificationNumber;
        // Every edit is a revision of the specification and must say why.
        if (string.IsNullOrWhiteSpace(request.RevisionReason) || request.RevisionReason.Trim().Length < 10)
            return Error.Validation("ProductSpecification.RevisionReason", "State the reason for this revision in at least 10 characters.");
        request.RevisionReason = request.RevisionReason.Trim();
        var slots = await SpecificationTemplateSlots.Validate(context, "ProductSpecification", request.FormId, request.MicrobialFormId);
        if (slots.IsFailure) return slots.Errors;
        if (productSpec.MicrobialFormId.HasValue && productSpec.MicrobialFormId != request.MicrobialFormId
            && await MicrobialArdUsesForm(productSpec.SpecificationNumber, productSpec.MicrobialFormId.Value))
            return Error.Conflict("ProductSpecification.MicrobialFormInUse",
                "A microbial ARD uses the current microbial template. Change that ARD first, then change the template.");
        // Products share a specification by number within one stage; the same number at another stage is a different one.
        var stage = productSpec.TestStage;
        var specsToUpdate = await context
            .ProductSpecifications.Where(ps => ps.SpecificationNumber == specificationNumber && ps.TestStage == stage)
            .ToListAsync();

        var restaged = specsToUpdate.Where(spec => spec.TestStage != request.TestStage).ToList();
        if (restaged.Count > 0)
        {
            var restagedIds = restaged.Select(spec => spec.Id).ToList();
            if (await context.ProductAnalyticalRawData.AnyAsync(ard => ard.ProductSpecificationId.HasValue && restagedIds.Contains(ard.ProductSpecificationId.Value)))
                return Error.Conflict("ProductSpecification.StageInUse",
                    "Analytical raw data uses this specification, so its test stage cannot change.");
            var taken = await StageTaken(restaged.Select(spec => spec.ProductId).ToList(), request.TestStage);
            if (taken is not null) return taken;
        }

        foreach (var spec in specsToUpdate)
        {
            mapper.Map(request, spec);
            spec.Reference = SpecificationReferenceHelper.FormatReference(request.Reference);
        }

        context.ProductSpecifications.UpdateRange(specsToUpdate);
        await context.SaveChangesAsync();

        return specsToUpdate
            .Select(s => new ProductSpecificationMappingDto
            {
                ProductId = s.ProductId,
                SpecificationId = s.Id,
            })
            .ToList();
    }

    public async Task<
        Result<List<ProductSpecificationMappingDto>>
    > AddRemoveProductsToSpecification(AddRemoveProductToSpecificationRequest request)
    {
        var existingSpecs = await context
            .ProductSpecifications.Include(ps => ps.Product)
            .Where(ps => ps.SpecificationNumber == request.SpecificationNumber)
            .ToListAsync();

        if (existingSpecs.Count == 0)
        {
            return Error.NotFound(
                "ProductSpecification.NotFound",
                $"No specification found with specification number '{request.SpecificationNumber}'."
            );
        }

        var templateSpec = existingSpecs[0];

        // Handle removals
        if (request.ProductIdsToRemove is { Count: > 0 })
        {
            var specsToRemove = existingSpecs
                .Where(ps => request.ProductIdsToRemove.Contains(ps.ProductId))
                .ToList();

            foreach (var spec in specsToRemove)
            {
                var linkedArd = await context.ProductAnalyticalRawData.AnyAsync(ard =>
                    ard.ProductSpecificationId == spec.Id
                );

                if (linkedArd)
                {
                    return Error.Conflict(
                        "ProductSpecification.LinkedToArd",
                        $"Cannot remove product '{spec.Product?.Name}' because it is linked to analytical raw data."
                    );
                }
            }

            context.ProductSpecifications.RemoveRange(specsToRemove);
            existingSpecs.RemoveAll(ps => request.ProductIdsToRemove.Contains(ps.ProductId));
        }

        // Handle additions
        if (request.ProductIdsToAdd is { Count: > 0 })
        {
            var deletedProduct = await DeletedProductGuard.Refuse(context, request.ProductIdsToAdd);
            if (deletedProduct is not null) return deletedProduct;
            var productsToAdd = await context
                .Products.Where(p => request.ProductIdsToAdd.Contains(p.Id))
                .ToListAsync();

            if (productsToAdd.Count != request.ProductIdsToAdd.Count)
                return Error.Validation("Invalid.Product", "One or more products are invalid.");

            var taken = await StageTaken(
                request.ProductIdsToAdd.Except(existingSpecs.Select(ps => ps.ProductId)).ToList(), templateSpec.TestStage);
            if (taken is not null) return taken;
            var added = new List<ProductSpecification>();
            foreach (
                var spec in from product in productsToAdd
                where existingSpecs.All(ps => ps.ProductId != product.Id)
                select new ProductSpecification
                {
                    SpecificationNumber = templateSpec.SpecificationNumber,
                    RevisionNumber = templateSpec.RevisionNumber,
                    SupersedesNumber = templateSpec.SupersedesNumber,
                    EffectiveDate = templateSpec.EffectiveDate,
                    ReviewDate = templateSpec.ReviewDate,
                    FormId = templateSpec.FormId,
                    MicrobialFormId = templateSpec.MicrobialFormId,
                    DueDate = templateSpec.DueDate,
                    Description = templateSpec.Description,
                    UserId = templateSpec.UserId,
                    ProductId = product.Id,
                    TestStage = templateSpec.TestStage,
                    ResponseId = null,
                }
            )
            {
                await context.ProductSpecifications.AddAsync(spec);
                existingSpecs.Add(spec);
                added.Add(spec);
            }
            await ArdSpecificationLink.Adopt(context, added);
        }

        await context.SaveChangesAsync();
        return existingSpecs
            .Select(s => new ProductSpecificationMappingDto
            {
                ProductId = s.ProductId,
                SpecificationId = s.Id,
            })
            .ToList();
    }

    public async Task<Result> DeleteProductSpecification(Guid id, Guid userId)
    {
        var productSpec = await context
            .ProductSpecifications.Include(productSpecification => productSpecification.Product)
            .FirstOrDefaultAsync(ps => ps.Id == id);

        if (productSpec is null)
        {
            return Error.NotFound(
                "ProductSpecification.NotFound",
                "Product specification not found"
            );
        }

        var linkedArd = await context
            .ProductAnalyticalRawData.Include(ard => ard.ProductStandardTestProcedure.Product)
            .FirstOrDefaultAsync(ard =>
                ard.ProductSpecificationId == productSpec.Id
            );

        if (linkedArd is not null)
        {
            return Error.Conflict(
                "ProductSpecification.LinkedToArd",
                $"Cannot delete specification '{productSpec.SpecificationNumber}' for '{linkedArd.ProductStandardTestProcedure.Product.Name}' as it is linked to an ARD."
            );
        }

        productSpec.LastDeletedById = userId;
        productSpec.DeletedAt = DateTime.UtcNow;

        context.ProductSpecifications.Update(productSpec);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    /// <summary>A product stage has one specification, so its worksheets always know which one they belong to.</summary>
    private async Task<Error> StageTaken(List<Guid> productIds, DOMAIN.Entities.AnalyticalTestRequests.TestStage stage)
    {
        var existing = await context.ProductSpecifications.AsNoTracking().Include(spec => spec.Product)
            .Where(spec => productIds.Contains(spec.ProductId) && spec.TestStage == stage).FirstOrDefaultAsync();
        return existing is null ? null : Error.Conflict("ProductSpecification.StageExists",
            $"Product '{existing.Product?.Name}' already has specification '{existing.SpecificationNumber}' for the {stage.ToString().ToLowerInvariant()} stage. Revise that one instead.");
    }

    private Task<bool> MicrobialArdUsesForm(string specificationNumber, Guid formId) =>
        context.ProductAnalyticalRawData.AnyAsync(ard => ard.DeletedAt == null
            && ard.AnalysisType == DOMAIN.Entities.QualityRoutines.AnalysisType.Microbial
            && ard.FormId == formId
            && ard.ProductSpecification.SpecificationNumber == specificationNumber);
}
