using AutoMapper;
using APP.Services.Materials;
using DOMAIN.Entities.MaterialSampling;
using INFRASTRUCTURE.Context;

namespace APP.Mapper.Resolvers.MaterialBatch;

public class MaterialBatchArNumberResolver(ApplicationDbContext dbContext)
    : IValueResolver<DOMAIN.Entities.Materials.Batch.MaterialBatch, object, string>
{
    public string Resolve(
        DOMAIN.Entities.Materials.Batch.MaterialBatch source,
        object destination,
        string destMember,
        ResolutionContext context
    )
    {
        var correction = MigrationBatchReferences.Corrections(dbContext, source.Id).FirstOrDefault();
        if (correction != null) return correction;
        if (
            context.TryGetItems(out var items)
            && items.TryGetValue("Samplings", out var samplingsObj)
            && samplingsObj is List<MaterialSampling> samplings
        )
        {
            return samplings.Where(s => s.MaterialBatchId == source.Id && s.DeletedAt == null && !string.IsNullOrWhiteSpace(s.ArNumber))
                .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).FirstOrDefault()?.ArNumber
                ?? string.Join(", ", MigrationBatchReferences.SourceReferences(dbContext, source.Id));
        }

        return MigrationBatchReferences.NumberedSamples(dbContext)
            .Where(s => s.MaterialBatchId == source.Id)
            .Select(s => s.ArNumber)
            .FirstOrDefault() ?? string.Join(", ", MigrationBatchReferences.SourceReferences(dbContext, source.Id));
    }
}
