using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.ProductSpecifications;
using DOMAIN.Entities.QualityRoutines;

namespace DOMAIN.Entities.Forms;

/// <summary>
/// A product specification's override of a template field's "Report on COA" choice.
/// No row means the template's choice applies. Rows sharing a specification number are saved together.
/// </summary>
public class SpecificationCoaReporting : BaseEntity
{
    /// <summary>The product specification the override belongs to; exactly one of this and <see cref="MaterialSpecificationId"/> is set.</summary>
    public Guid? ProductSpecificationId { get; set; }
    public ProductSpecification ProductSpecification { get; set; }
    public Guid? MaterialSpecificationId { get; set; }
    public DOMAIN.Entities.MaterialSpecifications.MaterialSpecification MaterialSpecification { get; set; }
    public Guid FormFieldId { get; set; }
    public FormField FormField { get; set; }
    public bool ReportOnCoa { get; set; }
    /// <summary>The reason given when this set of overrides was saved.</summary>
    [StringLength(1000)] public string Reason { get; set; }
    public Guid SavedById { get; set; }
    public DateTime SavedAt { get; set; }
}

/// <summary>How a compared formula output is converted to the specification's unit before it is shown and checked.</summary>
public enum CoaUnitConversion { AsRecorded = 0, GramsToMilligrams = 1, MilligramsToGrams = 2 }

/// <summary>
/// A product or material specification's choice of which outputs of a formula test print on the certificate, and which output
/// is compared with the specification. No row means every output prints and the usual result is compared.
/// </summary>
public class SpecificationCoaOutput : BaseEntity
{
    public Guid? ProductSpecificationId { get; set; }
    public ProductSpecification ProductSpecification { get; set; }
    public Guid? MaterialSpecificationId { get; set; }
    public DOMAIN.Entities.MaterialSpecifications.MaterialSpecification MaterialSpecification { get; set; }
    public Guid FormFieldId { get; set; }
    public FormField FormField { get; set; }
    /// <summary>The formula result keys that print, as a JSON array; null prints every output.</summary>
    [StringLength(4000)] public string ReportedOutputKeysJson { get; set; }
    /// <summary>The result key compared with the specification; null keeps the usual comparison.</summary>
    [StringLength(100)] public string ComparedOutputKey { get; set; }
    public CoaUnitConversion ComparedUnit { get; set; }
    [StringLength(1000)] public string Reason { get; set; }
    public Guid SavedById { get; set; }
    public DateTime SavedAt { get; set; }
}

public class CoaOutputChoiceRequest
{
    [Required] public Guid FormFieldId { get; set; }
    /// <summary>The outputs that print; null or empty prints every output.</summary>
    public List<string> ReportedOutputKeys { get; set; }
    /// <summary>The output compared with the specification; it must be one that prints.</summary>
    [StringLength(100)] public string ComparedOutputKey { get; set; }
    public CoaUnitConversion ComparedUnit { get; set; }
}

/// <summary>What a certificate does with one formula test's outputs.</summary>
public class CoaOutputChoiceDto
{
    /// <summary>The outputs that print; null prints every output.</summary>
    public List<string> ReportedOutputKeys { get; set; }
    public string ComparedOutputKey { get; set; }
    public CoaUnitConversion ComparedUnit { get; set; }
}

public class CoaOutputOptionDto
{
    public string Key { get; set; }
    public string Label { get; set; }
    public string Unit { get; set; }
}

public class CoaReportingOverrideRequest
{
    [Required] public Guid FormFieldId { get; set; }
    public bool ReportOnCoa { get; set; }
}

public class SaveCoaReportingRequest
{
    /// <summary>Why the reported tests changed; recorded and required (at least 10 characters).</summary>
    [Required, StringLength(1000)] public string Reason { get; set; }
    /// <summary>Only fields whose choice differs from the template. A field left out follows the template.</summary>
    public List<CoaReportingOverrideRequest> Overrides { get; set; } = [];
    /// <summary>Output choices for formula tests. A formula test left out prints every output and keeps the usual comparison.</summary>
    public List<CoaOutputChoiceRequest> Outputs { get; set; } = [];
}

public class CoaReportingFieldDto
{
    public Guid FormFieldId { get; set; }
    public Guid FormSectionId { get; set; }
    public string SectionName { get; set; }
    public string QuestionLabel { get; set; }
    public QuestionType QuestionType { get; set; }
    /// <summary>The template's choice.</summary>
    public bool TemplateReportOnCoa { get; set; }
    /// <summary>The specification's override, or null when it follows the template.</summary>
    public bool? Override { get; set; }
    /// <summary>What the certificate uses: the override when set, else the template's choice.</summary>
    public bool ReportOnCoa { get; set; }
    /// <summary>The formula's outputs, in formula order; empty for a test that is not a formula.</summary>
    public List<CoaOutputOptionDto> Outputs { get; set; } = [];
    /// <summary>Why a formula test's outputs cannot be listed, such as a formula awaiting approval.</summary>
    public string OutputsError { get; set; }
    /// <summary>The specification's output choice, or null when every output prints and the usual result is compared.</summary>
    public CoaOutputChoiceDto OutputChoice { get; set; }
    /// <summary>The approved formula revision the outputs come from; null for a test that is not a governed formula.</summary>
    public int? OutputsRevision { get; set; }
    /// <summary>A newer revision of the test's formula that is not approved yet, so its outputs are not listed; null when there is none.</summary>
    public CoaPendingFormulaRevisionDto PendingRevision { get; set; }
}

public class CoaPendingFormulaRevisionDto
{
    public int Revision { get; set; }
    /// <summary>Draft or in review.</summary>
    public DOMAIN.Entities.Formulas.FormulaRevisionStatus Status { get; set; }
}

public class SpecificationCoaReportingDto
{
    public Guid SpecificationId { get; set; }
    public AnalysisType AnalysisType { get; set; }
    /// <summary>The specification's template for this analysis type; null when none is set.</summary>
    public Guid? FormId { get; set; }
    public List<CoaReportingFieldDto> Fields { get; set; } = [];
    public string Reason { get; set; }
    public DateTime? SavedAt { get; set; }
}
