using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.Approvals;

/// <summary>
/// A stage of a document that has no stage table of its own, such as a shift roster or a stock transfer. The rows are written with
/// the first decision of a round. Until then the stages are read from the workflow in Settings.
/// </summary>
public class DocumentApproval : ResponsibleApprovalStage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [Required, StringLength(100)] public string ModelType { get; set; }
    public Guid ModelId { get; set; }
    /// <summary>Goes up when a document that was decided is sent for approval again.</summary>
    public int Round { get; set; }
    public Guid ApprovalId { get; set; }
    public Approval Approval { get; set; }
}
