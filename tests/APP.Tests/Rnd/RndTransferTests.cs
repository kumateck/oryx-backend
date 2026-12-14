using APP.Repository;
using APP.Services.Rnd;
using DOMAIN.Entities.BillOfMaterials;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;
using static APP.Tests.Rnd.RndTrialDatabase;

namespace APP.Tests.Rnd;

/// <summary>The whole way from development to a bill of materials Production can use. Has its own database, because the project moves on.</summary>
public class RndTransferTests(RndTrialDatabase lab) : IClassFixture<RndTrialDatabase>
{
    private static SignRndRequest Signed => new() { Password = "right" };
    private static RndTrialReasonRequest Because(string reason) => new() { Reason = reason };

    private Task<Result> Move(RndProjectStatus status, string comments = null!) =>
        lab.Projects(projects => projects.UpdateStatus(lab.Project, new UpdateRndProjectStatusRequest { Status = status, Comments = comments }, lab.Scientist));

    private Task<Result<Guid>> Open(Guid formula, Guid procedure) => lab.Transfers(service =>
        service.Create(new CreateRndTechnologyTransferRequest { RndFormulationId = formula, ProcedureId = procedure }, lab.Scientist));

    private async Task<Guid> Approved(RndDocumentKind kind, Guid? transfer, RndDocumentContent content)
    {
        var created = await lab.Documents(service => service.Create(new CreateRndDocumentRequest
            { RndProjectId = lab.Project, Kind = kind, Title = kind.ToString(), RndTechnologyTransferId = transfer, Content = content }, lab.Scientist));
        Ok(created);
        Ok(await lab.Documents(service => service.Submit(created.Value, lab.Scientist)));
        Ok(await lab.Documents(service => service.Review(created.Value, Signed, lab.Reviewer)));
        Ok(await lab.Documents(service => service.Approve(created.Value, Signed, lab.Quality)));
        return created.Value;
    }

    private static RndTransferProtocolContent Protocol() => new()
    {
        Objective = "Move the tablet to Production", Scope = "Granulation to compression", SendingUnit = "R&D", ReceivingUnit = "Tablets", BatchesRequired = 1,
        Gaps = [.. Enum.GetValues<RndTransferArea>().Select(area => new RndTransferGap { Area = area, Finding = "No gap.", Risk = RndRiskLevel.Low })],
        Comparisons = [new RndTransferComparison { Item = "Blender", Sending = "10 L", Receiving = "200 L", IsEquivalent = true }],
        Responsibilities = [.. Enum.GetValues<RndUnitRole>().Select(unit => new RndTransferResponsibility { Unit = unit, Responsibility = "Own part" })],
        Criteria = [new RndTransferCriterion { Key = "assay", Name = "Assay", Requirement = "95 to 105%" }],
    };

    private async Task<Guid> GoodBatch(Guid trial)
    {
        Ok(await lab.Complete(trial, await lab.Begin(trial, "Blending")));
        Ok(await lab.End(trial, end => end.Outcome = RndTrialOutcome.MetObjective));
        Ok(await lab.Trial(service => service.ReviewRecord(trial, new ReviewRndTrialRecordRequest { Password = "right" }, lab.Reviewer)));
        return trial;
    }

    [RndDatabaseFact]
    public async Task Development_becomes_a_released_bill_of_materials_with_every_gate_in_between()
    {
        var earlier = await EarlierBillOfMaterials();
        Task<Result> Link() => lab.Projects(projects => projects.LinkProduct(lab.Project, new LinkRndProjectProductRequest { ProductId = lab.Product }, lab.Scientist));
        // The results decide whether a new idea becomes a product.
        Refused("RndProject.NotProven", await Link());
        var formula = await lab.Formula();

        // Development must have produced its evidence first.
        var early = await Move(RndProjectStatus.TechnologyTransfer);
        Refused("RndProject.NotReady", early);
        Assert.Contains("an approved product design", early.Errors[0].Description);
        await Approved(RndDocumentKind.ProductDesign, null, new RndDocumentContent { ProductDesign = RndDocumentRuleTests.Design() });
        var procedure = await lab.Procedure(formula, Stage("Blending"));
        var pilot = await lab.Planned(formula, RndTrialBatchScaleType.PilotScale, "Blending");
        Ok(await lab.Trial(service => service.Start(pilot, lab.Scientist)));
        await lab.UseMaterial(pilot);
        Refused("RndProject.NotReady", await Move(RndProjectStatus.TechnologyTransfer));
        await GoodBatch(pilot);
        Ok(await Link());
        Refused("Rnd.Project", await Open(formula, procedure));
        Ok(await Move(RndProjectStatus.TechnologyTransfer));

        var opened = await Open(formula, procedure);
        Ok(opened);
        var transfer = opened.Value;
        Refused("Rnd.TransferOpen", await Open(formula, procedure));
        Refused("Rnd.Outstanding", await lab.Transfers(service => service.Start(transfer, lab.Scientist)));
        await Approved(RndDocumentKind.TransferProtocol, transfer, new RndDocumentContent { TransferProtocol = Protocol() });
        Ok(await lab.Transfers(service => service.Start(transfer, lab.Scientist)));
        Refused("RndProject.TransferOpen", await Move(RndProjectStatus.Completed, "Finish"));

        var batch = await lab.On(db => new RndTrialBatchRepository(db, RndTestMapper.Create()).CreateTrialBatch(lab.Project, new CreateRndTrialBatchRequest
        {
            RndFormulationId = formula, BatchSize = 100, BatchSizeUoMId = lab.Unit, ScaleType = RndTrialBatchScaleType.PilotScale, Purpose = RndTrialPurpose.ScaleUp, RndTechnologyTransferId = transfer, DepartmentId = lab.Department,
        }, lab.Scientist));
        Ok(batch);
        var other = await lab.Procedure(formula, Stage("Blending"));
        Refused("RndTrial.ProcedureTransfer", await lab.Trial(service => service.ChooseProcedure(batch.Value, new ChooseRndTrialProcedureRequest { ProcedureId = other }, lab.Scientist)));
        Ok(await lab.Trial(service => service.ChooseProcedure(batch.Value, new ChooseRndTrialProcedureRequest { ProcedureId = procedure }, lab.Scientist)));
        Ok(await lab.Trial(service => service.Start(batch.Value, lab.Scientist)));
        await lab.UseMaterial(batch.Value);
        Refused("Rnd.Outstanding", await lab.Transfers(service => service.Complete(transfer, Signed, lab.Scientist)));
        await GoodBatch(batch.Value);

        var report = new RndTransferReportContent { Summary = "Done", Conclusion = "Transferred", DeviationSummary = "None", IsComplete = true };
        var draft = await lab.Documents(service => service.Create(new CreateRndDocumentRequest { RndProjectId = lab.Project, Kind = RndDocumentKind.TransferReport, Title = "Report",
            RndTechnologyTransferId = transfer, Content = new RndDocumentContent { TransferReport = report } }, lab.Scientist));
        Ok(draft);
        Refused("Rnd.Criteria", await lab.Documents(service => service.Submit(draft.Value, lab.Scientist)));
        Ok(await lab.Documents(service => service.Withdraw(draft.Value, Because("Start again"), lab.Scientist)));
        report.Results = [new RndTransferCriterionResult { Key = "assay", Result = "99%", Met = true, Evidence = "RATR" }];
        await Approved(RndDocumentKind.TransferReport, transfer, new RndDocumentContent { TransferReport = report });
        await lab.On(db => db.Products.IgnoreQueryFilters().Where(item => item.Id == lab.Product).ExecuteUpdateAsync(set => set.SetProperty(item => item.FullBatchSize, 0m)));
        Refused("Rnd.Outstanding", await lab.Transfers(service => service.Complete(transfer, Signed, lab.Scientist)));
        await lab.On(db => db.Products.IgnoreQueryFilters().Where(item => item.Id == lab.Product).ExecuteUpdateAsync(set => set.SetProperty(item => item.FullBatchSize, 1000m)));
        Ok(await lab.Transfers(service => service.Complete(transfer, Signed, lab.Scientist)));

        await Release(transfer, earlier);
        await CloseProject();
    }

    private async Task<Guid> EarlierBillOfMaterials()
    {
        await using var db = lab.Open();
        var bill = new BillOfMaterial { Id = Guid.NewGuid(), ProductId = lab.Product, Items = [new BillOfMaterialItem { Id = Guid.NewGuid(), MaterialId = lab.Material, BaseQuantity = 1, PrescribedQuantity = 1, BaseUoMId = lab.Unit }] };
        db.Add(bill);
        db.Add(new ProductBillOfMaterial { ProductId = lab.Product, BillOfMaterialId = bill.Id, Version = 1, IsActive = true, EffectiveDate = DateTime.UtcNow.AddYears(-1) });
        await db.SaveChangesAsync();
        return bill.Id;
    }

    /// <summary>Production first, Quality second, two people, neither of them the one who completed the transfer.</summary>
    private async Task Release(Guid transfer, Guid earlier)
    {
        var drafts = (await lab.Transfers(service => service.GetDrafts(1, 10, null, null, null))).Value.Data.Where(item => item.RndTechnologyTransferId == transfer).ToList();
        Assert.Equal([RndProductionDraftKind.BillOfMaterials, RndProductionDraftKind.Procedure], drafts.Select(item => item.Kind).Order());
        var bill = drafts.Single(item => item.Kind == RndProductionDraftKind.BillOfMaterials).Id;
        var procedure = drafts.Single(item => item.Kind == RndProductionDraftKind.Procedure).Id;
        Refused("Rnd.DraftStatus", await lab.Transfers(service => service.Release(bill, Signed, lab.Quality)));
        Refused("Rnd.DraftOwn", await lab.Transfers(service => service.ApproveForProduction(bill, Signed, lab.Scientist)));
        Refused("RndTrial.Permission", await lab.Transfers(service => service.ApproveForProduction(bill, Signed, lab.Outsider)));
        Ok(await lab.Transfers(service => service.ApproveForProduction(bill, Signed, lab.Reviewer)));
        Refused("Rnd.DraftBoth", await lab.Transfers(service => service.Release(bill, Signed, lab.Reviewer)));
        Assert.Equal(1, await lab.On(db => db.ProductBillOfMaterials.IgnoreQueryFilters().CountAsync(item => item.ProductId == lab.Product)));
        await lab.On(db => db.Products.IgnoreQueryFilters().Where(item => item.Id == lab.Product).ExecuteUpdateAsync(set => set.SetProperty(item => item.FullBatchSize, 2000m)));
        Refused("Rnd.DraftBatchSize", await lab.Transfers(service => service.Release(bill, Signed, lab.Quality)));
        await lab.On(db => db.Products.IgnoreQueryFilters().Where(item => item.Id == lab.Product).ExecuteUpdateAsync(set => set.SetProperty(item => item.FullBatchSize, 1000m)));
        Ok(await lab.Transfers(service => service.Release(bill, Signed, lab.Quality)));

        await using (var db = lab.Open())
        {
            var versions = await db.ProductBillOfMaterials.IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.ProductId == lab.Product).OrderBy(item => item.Version).ToListAsync();
            Assert.Equal([(1, false), (2, true)], versions.Select(item => (item.Version, item.IsActive)));
            Assert.Equal(earlier, versions[0].BillOfMaterialId);
            Assert.True(await db.BillOfMaterials.IgnoreQueryFilters().AnyAsync(item => item.Id == earlier && item.DeletedAt == null));
            var line = await db.BillOfMaterialItems.IgnoreQueryFilters().SingleAsync(item => item.BillOfMaterialId == versions[1].BillOfMaterialId);
            Assert.Equal((lab.Material, line.BaseQuantity * 1000), (line.MaterialId, line.PrescribedQuantity));
            Assert.StartsWith("MF-RND-T-1-V", (await db.Products.IgnoreQueryFilters().SingleAsync(item => item.Id == lab.Product)).MasterFormulaNumber);
        }
        Refused("Rnd.Reason", await lab.Transfers(service => service.Reject(procedure, RndProductionDraftStatus.WaitingForProduction, new RejectRndProductionDraftRequest { Password = "right" }, lab.Reviewer)));
        Ok(await lab.Transfers(service => service.Reject(procedure, RndProductionDraftStatus.WaitingForProduction,
            new RejectRndProductionDraftRequest { Password = "right", Reason = "Blender speed is missing" }, lab.Reviewer)));
        Refused("Rnd.DraftStatus", await lab.Transfers(service => service.ApproveForProduction(procedure, Signed, lab.Reviewer)));
        var read = (await lab.Transfers(service => service.GetDraft(bill))).Value;
        Assert.Equal([RndSignatureMeaning.ProductionApproved, RndSignatureMeaning.QualityApproved], read.Signatures.Select(item => item.Meaning));
    }

    private async Task CloseProject()
    {
        var sections = new RndDevelopmentReportContent
        {
            ActiveIngredient = "a", Excipients = "b", FormulationDevelopment = "c", Overages = "None", PhysicochemicalAndBiological = "d", ProcessDevelopment = "e",
            ContainerClosure = "f", Microbiological = "Not applicable: dry tablet", Compatibility = "g", RecordJson = "made up by the caller",
        };
        var report = await Approved(RndDocumentKind.DevelopmentReport, null, new RndDocumentContent { DevelopmentReport = sections });
        var stored = await lab.On(db => db.RndDocuments.Where(item => item.Id == report).Select(item => item.ContentJson).SingleAsync());
        Assert.DoesNotContain("made up by the caller", stored);
        Assert.Contains("RND-T-1", stored);

        var dossier = (await lab.Dossier(service => service.Compile(lab.Project))).Value;
        Assert.Equal(["A validated analytical method", "A stability study"], dossier.Missing);
        Assert.Equal(2, dossier.Trials.Count);
        Assert.Single(dossier.Transfers);
        Ok(await Move(RndProjectStatus.Completed));
        Refused("RndProject.InvalidStatus", await Move(RndProjectStatus.InDevelopment, "Reopen"));
        Refused("Rnd.Project", await lab.Documents(service => service.Create(new CreateRndDocumentRequest
            { RndProjectId = lab.Project, Kind = RndDocumentKind.StabilityProtocol, Title = "Late", Content = new RndDocumentContent { StabilityProtocol = new() } }, lab.Scientist)));
    }
}
