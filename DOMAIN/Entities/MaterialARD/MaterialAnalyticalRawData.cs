using System.ComponentModel.DataAnnotations.Schema;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.MaterialSpecifications;
using DOMAIN.Entities.MaterialStandardTestProcedures;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.UniformityOfWeights;

namespace DOMAIN.Entities.MaterialARD;

public class MaterialAnalyticalRawData : BaseEntity, IVerifiable
{
    public DOMAIN.Entities.QualityRoutines.AnalysisType AnalysisType { get; set; }
    /// <summary>The specification this worksheet belongs to. Its number is always read from here.</summary>
    public Guid? MaterialSpecificationId { get; set; }
    public MaterialSpecification MaterialSpecification { get; set; }
    /// <summary>The number typed on records made before the link existed. Shown only while a record has no specification.</summary>
    [Column("SpecNumber")]
    public string LegacySpecNumber { get; set; }

    public string Description { get; set; }

    public Guid StpId { get; set; }

    [ForeignKey("StpId")]
    public MaterialStandardTestProcedure MaterialStandardTestProcedure { get; set; }
    public Guid FormId { get; set; }
    public Form Form { get; set; }
    public List<CommercialCoaItem> CoaItems { get; set; } = [];
    public Guid? UniformityOfWeightId { get; set; }
    public UniformityOfWeight UniformityOfWeight { get; set; }
    public bool IsVerified { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public Guid? VerifiedById { get; set; }
}