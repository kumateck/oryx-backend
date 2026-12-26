using DOMAIN.Entities.Base;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.MaterialARD;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.MaterialSpecifications;

public class MaterialSpecificationDto : BaseDto
{
    public string SpecificationNumber { get; set; }
    public string RevisionNumber { get; set; }
    /// <summary>The reason stated for the latest revision; null before the first revision.</summary>
    public string RevisionReason { get; set; }
    public string SupersedesNumber { get; set; }
    public DateTime EffectiveDate { get; set; }
    public DateTime ReviewDate { get; set; }
    public FormDto Form { get; set; }
    public Guid? MicrobialFormId { get; set; }
    public FormDto MicrobialForm { get; set; }
    public DateTime DueDate { get; set; }
    public string Description { get; set; }
    public string Reference { get; set; }
    public Guid UserId { get; set; }
    public UserDto User { get; set; }
    public MaterialAnalyticalRawDataDto MaterialAnalyticalRawData { get; set; }
    public MaterialDto Material { get; set; }
    public List<FormSectionDto> FormSections { get; set; } = [];
    /// <summary>The limits this specification sets for itself, printed for the tests they replace the template's wording of. Filled when one specification is read.</summary>
    public List<OwnLimitTextDto> OwnLimits { get; set; } = [];
    public bool IsVerified { get; set; }
}

public class MaterialSpecificationReducedDto
{
    public Guid Id { get; set; }
    public string SpecificationNumber { get; set; }
}