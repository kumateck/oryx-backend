using System.Reflection;
using API.Controllers;
using APP.Repository;
using APP.Services.Approvals;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.StockAdjustments;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Documents the system never approves say so when Settings names nobody to approve them.</summary>
public sealed class RequiredApprovalTests
{
    private sealed class Nobody : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    private static ApplicationDbContext Db() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Nobody());

    private static async Task<string[]> Missing(ApplicationDbContext db) =>
        (await RequiredApprovals.Status(db)).Where(item => !item.Configured).Select(item => item.ItemType).ToArray();

    [Fact]
    public async Task EveryDocumentIsMissingUntilSettingsNamesAnApprover()
    {
        await using var db = Db();
        Assert.Equal(RequiredApprovals.Labels.Keys, await Missing(db));

        await TestWorkflow.Set(db, nameof(PayrollRun), Guid.NewGuid());

        Assert.DoesNotContain(nameof(PayrollRun), await Missing(db));
        Assert.Null(await RequiredApprovals.Missing(db, nameof(PayrollRun)));
        Assert.Contains(nameof(StockDiscrepancy), await Missing(db));
    }

    [Fact]
    public async Task AWorkflowWithOnlyOptionalStagesOrNoStagesOrDeletedIsStillMissing()
    {
        await using var db = Db();
        var optional = await TestWorkflow.Set(db, nameof(PayrollRun), Guid.NewGuid());
        foreach (var stage in db.ApprovalStages) stage.Required = false;
        await TestWorkflow.Set(db, nameof(CostingPriceList));
        var deleted = await TestWorkflow.Set(db, nameof(ShipmentDiscrepancy), Guid.NewGuid());
        (await db.Approvals.SingleAsync(item => item.Id == deleted)).DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var status = (await RequiredApprovals.Status(db)).ToDictionary(item => item.ItemType);

        Assert.False(status[nameof(PayrollRun)].Configured);
        Assert.Equal(optional, status[nameof(PayrollRun)].ApprovalId);
        Assert.False(status[nameof(CostingPriceList)].Configured);
        Assert.False(status[nameof(ShipmentDiscrepancy)].Configured);
        Assert.Null(status[nameof(ShipmentDiscrepancy)].ApprovalId);
    }

    [Fact]
    public async Task TestResultsUseTheGeneralWorkflowWhenTheirOwnHasNoStages()
    {
        await using var db = Db();
        await TestWorkflow.Set(db, ResponseApprovalRoute.General, Guid.NewGuid());
        Assert.DoesNotContain(await Missing(db), type => type.StartsWith("Response"));

        // Its own stages are used once it has any, so optional ones alone leave it without an approver.
        var own = await TestWorkflow.Set(db, ResponseApprovalRoute.Material, Guid.NewGuid());
        (await db.ApprovalStages.SingleAsync(stage => stage.ApprovalId == own)).Required = false;
        await db.SaveChangesAsync();
        Assert.Equal(ResponseApprovalRoute.Material, Assert.Single(await Missing(db), type => type.StartsWith("Response")));
    }

    [Theory]
    [InlineData(nameof(PayrollRun), "payroll")]
    [InlineData(nameof(CostingPriceList), "price lists")]
    [InlineData(nameof(ShipmentDiscrepancy), "shipment discrepancies")]
    [InlineData(nameof(StockDiscrepancy), "stock discrepancies")]
    public async Task TheRefusalNamesTheDocumentAndWhereToSetItUp(string type, string label)
    {
        await using var db = Db();
        var error = await RequiredApprovals.Missing(db, type);
        Assert.Contains(label, error.Description);
        Assert.Contains("Settings, Approvals", error.Description);
        // Everything else is approved by the system, so it is never refused for this.
        Assert.Null(await RequiredApprovals.Missing(db, "PurchaseOrder"));
    }

    [Fact]
    public void AnyoneSignedInMayReadWhatIsMissing()
    {
        var method = typeof(ApprovalController).GetMethod(nameof(ApprovalController.GetRequiredDocuments))!;
        Assert.NotNull(method.GetCustomAttribute<AuthorizeAttribute>());
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.False(string.IsNullOrWhiteSpace(method.GetCustomAttribute<API.Authorization.SignedInUserAttribute>()?.Reason));
        Assert.DoesNotContain(typeof(RequiredApprovalDto).GetProperties(), item => item.Name.Contains("User") || item.Name.Contains("Role"));
    }
}
