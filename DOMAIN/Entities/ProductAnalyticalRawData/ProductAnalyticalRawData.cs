using System.ComponentModel.DataAnnotations.Schema;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.ProductSpecifications;
using DOMAIN.Entities.ProductStandardTestProcedures;
using DOMAIN.Entities.QualityRoutines;

namespace DOMAIN.Entities.ProductAnalyticalRawData;

public class ProductAnalyticalRawData : BaseEntity, IVerifiable
{
    public DOMAIN.Entities.QualityRoutines.AnalysisType AnalysisType { get; set; }
    /// <summary>The specification this worksheet belongs to. Its number is always read from here.</summary>
    public Guid? ProductSpecificationId { get; set; }
    public ProductSpecification ProductSpecification { get; set; }
    /// <summary>The number typed on records made before the link existed. Shown only while a record has no specification.</summary>
    [Column("SpecNumber")]
    public string LegacySpecNumber { get; set; }
    public string Description { get; set; }
    public TestStage Stage { get; set; }
    public Guid StpId { get; set; }
    [ForeignKey("StpId")]
    public ProductStandardTestProcedure ProductStandardTestProcedure { get; set; }
    public Guid FormId { get; set; }
    public Form Form { get; set; }
    public List<CommercialCoaItem> CoaItems { get; set; } = [];
    public bool IsVerified { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public Guid? VerifiedById { get; set; }
}