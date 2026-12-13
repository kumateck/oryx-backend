using DOMAIN.Entities.RndDocuments;
using SHARED;

namespace APP.IRepository;

/// <summary>Gathers a project's whole development record in the order of CTD section 3.2.P.2.</summary>
public interface IRndDossierService
{
    Task<Result<RndDossierDto>> Compile(Guid projectId);
}
