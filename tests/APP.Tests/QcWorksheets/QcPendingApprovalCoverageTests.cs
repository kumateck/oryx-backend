using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.QcWorksheets;
using Microsoft.AspNetCore.Identity;
using SHARED;
using Xunit;

namespace APP.Tests.QcWorksheets;

public class QcPendingApprovalCoverageTests
{
    [Fact]
    public async Task Only_the_shared_stage_of_the_current_QC_round_crosses_departments()
    {
        using var harness = new QcWorksheetTestContext();
        var approvalId = await harness.SeedApprovalChain(QcWorksheetModelTypes.WorksheetTemplate);
        var home = new DOMAIN.Entities.Departments.Department { Id = Guid.NewGuid(), Name = "Tablets", Type = DepartmentType.Production };
        harness.Approver.DepartmentId = home.Id;
        harness.ApproverRole.Type = DepartmentType.NonProduction;
        var link = new IdentityUserRole<Guid> { UserId = harness.Approver.Id, RoleId = harness.ApproverRole.Id };
        var template = new WorksheetTemplate { Id = Guid.NewGuid(), Name = "Test", Code = "QC/TMP/02" };
        QcApproval Stage(int round, int order, bool personal = false) => new()
        {
            Id = Guid.NewGuid(), EntityType = QcApprovalEntityTypes.WorksheetTemplate, EntityId = template.Id,
            ApprovalId = approvalId, ApprovalRound = round, Order = order, ActivatedAt = DateTime.UtcNow,
            UserId = personal ? harness.Approver.Id : null, RoleId = personal ? null : harness.ApproverRole.Id
        };
        harness.Db.AddRange(home, template, Stage(1, 1), Stage(2, 1, true), Stage(2, 2));
        await harness.Db.SaveChangesAsync();
        async Task<List<QcPendingApprovalDto>> Waiting() => (await harness.Approvals.GetPendingApprovals(
            harness.Approver.Id, [harness.ApproverRole.Id])).Value;
        Assert.Empty(await Waiting());
        harness.Db.Add(link);
        await harness.Db.SaveChangesAsync();
        var row = Assert.Single(await Waiting());
        Assert.Equal((2, 2), (row.ApprovalRound, row.Order));
        harness.Db.Remove(link);
        await harness.Db.SaveChangesAsync();
        Assert.Empty(await Waiting());
    }

    [Fact]
    public async Task Submitted_worksheet_and_oos_case_have_review_detail_routes()
    {
        using var harness = new QcWorksheetTestContext();
        var approvalId = await harness.SeedApprovalChain(QcWorksheetModelTypes.WorksheetInstance);
        var template = new WorksheetTemplate
        {
            Id = Guid.NewGuid(), Code = "QC/TMP/01", Name = "Assay", Version = 2,
        };
        var instance = new WorksheetInstance
        {
            Id = Guid.NewGuid(), WorksheetTemplateId = template.Id,
            WorksheetTemplate = template, WorksheetTemplateVersion = 2,
        };
        var oos = new OosCase
        {
            Id = Guid.NewGuid(), WorksheetInstanceId = instance.Id,
            WorksheetInstance = instance, FieldKey = "assay_result",
        };
        harness.Db.AddRange(template, instance, oos);
        harness.Db.QcApprovals.AddRange(
            new QcApproval
            {
                Id = Guid.NewGuid(), EntityType = QcApprovalEntityTypes.WorksheetInstance,
                EntityId = instance.Id, ApprovalId = approvalId,
                UserId = harness.Approver.Id, Order = 1,
                Status = ApprovalStatus.Pending, ActivatedAt = DateTime.UtcNow,
            },
            new QcApproval
            {
                Id = Guid.NewGuid(), EntityType = QcApprovalEntityTypes.OosCase,
                EntityId = oos.Id, ApprovalId = approvalId,
                UserId = harness.Approver.Id, Order = 1,
                Status = ApprovalStatus.Pending, ActivatedAt = DateTime.UtcNow,
            });
        await harness.Db.SaveChangesAsync();

        var pending = await harness.Approvals.GetPendingApprovals(harness.Approver.Id, []);

        Assert.True(pending.IsSuccess);
        Assert.Contains(pending.Value, item =>
            item.EntityId == instance.Id
            && item.ResourcePath == $"qc/worksheets/review/{instance.Id}");
        Assert.Contains(pending.Value, item =>
            item.EntityId == oos.Id
            && item.ResourcePath == $"qc/worksheets/oos-cases/{oos.Id}");
    }
}
