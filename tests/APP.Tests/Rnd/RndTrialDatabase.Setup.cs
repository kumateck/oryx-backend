using APP.Repository;
using APP.Services.Rnd;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED;
using Xunit;

namespace APP.Tests.Rnd;

/// <summary>One database for every test class that does not move the project to another status.</summary>
[CollectionDefinition(RndTrialDatabase.Shared)]
public sealed class RndDatabaseCollection : ICollectionFixture<RndTrialDatabase>;

/// <summary>Stock to draw on, approved procedures to follow, and one method per service so that each call uses its own connection.</summary>
public sealed partial class RndTrialDatabase
{
    public const string Shared = "R&D database";

    public Guid Shelf { get; } = Guid.NewGuid();
    public Guid Lot { get; } = Guid.NewGuid();
    public Guid Carton { get; } = Guid.NewGuid();
    public Guid CartonShelf { get; } = Guid.NewGuid();
    public Guid Product { get; } = Guid.NewGuid();

    private void Stock(ApplicationDbContext db, Department department)
    {
        db.Add(new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Milligram", Symbol = "mg" });
        db.Add(new Material { Id = Carton, Code = "PM-1", Name = "Carton", Kind = MaterialKind.Package });
        db.Add(new Product { Id = Product, Code = "FG-1", Name = "Test tablet", DepartmentId = department.Id, BaseQuantity = 1, FullBatchSize = 1000, BaseUomId = Unit });
        db.Add(new MaterialDepartment { MaterialId = Material, DepartmentId = department.Id, UoMId = Unit });
        db.Add(Shelved(Shelf, Lot, Material, WarehouseType.RawMaterialStorage, "Raw", department.Id));
        db.Add(Shelved(CartonShelf, Guid.NewGuid(), Carton, WarehouseType.PackagedStorage, "Packaging", department.Id));
    }

    private void Stock(ApplicationDbContext db, Department other, Guid lot) => db.Add(Shelved(OtherShelf, lot, Material, WarehouseType.RawMaterialStorage, "Other", other.Id));

    public Guid OtherShelf { get; } = Guid.NewGuid();

    private ShelfMaterialBatch Shelved(Guid shelf, Guid lot, Guid material, WarehouseType type, string name, Guid department) => new()
    {
        Id = shelf, Quantity = 100_000, UoMId = Unit, MaterialBatch = Batch(lot, material, $"{name}-LOT-1", 100_000, DateTime.UtcNow.AddYears(2)),
        WarehouseLocationShelf = new WarehouseLocationShelf
        {
            Id = Guid.NewGuid(), Code = name, Name = $"{name} shelf", WarehouseLocationRack = new WarehouseLocationRack
            {
                Id = Guid.NewGuid(), Name = $"{name} rack", WarehouseLocation = new WarehouseLocation
                    { Id = Guid.NewGuid(), Name = $"{name} location", Warehouse = new Warehouse { Id = Guid.NewGuid(), Name = $"{name} store", Type = type, DepartmentId = department } },
            },
        },
    };

    private MaterialBatch Batch(Guid lot, Guid material, string number, decimal quantity, DateTime expiry) => new()
    {
        Id = lot, MaterialId = material, BatchNumber = number, TotalQuantity = quantity, UoMId = Unit, Status = BatchStatus.Available, DateReceived = DateTime.UtcNow, ExpiryDate = expiry,
    };

    /// <summary>Puts another lot of the raw material on the same shelf.</summary>
    public async Task<(Guid Lot, Guid Shelf)> Received(string number, decimal quantity, DateTime expiry, DateTime? returned = null)
    {
        await using var db = Open();
        var place = await db.ShelfMaterialBatches.IgnoreQueryFilters().Where(item => item.Id == Shelf).Select(item => item.WarehouseLocationShelfId).SingleAsync();
        var batch = Batch(Guid.NewGuid(), Material, number, quantity, expiry);
        batch.ReturnDate = returned;
        var shelf = new ShelfMaterialBatch { Id = Guid.NewGuid(), Quantity = quantity, UoMId = Unit, MaterialBatch = batch, WarehouseLocationShelfId = place };
        db.Add(shelf);
        await db.SaveChangesAsync();
        return (batch.Id, shelf.Id);
    }

    public static RndProcedureStage Stage(string name) => new()
    {
        Name = name.TrimEnd('*'), Instructions = $"Carry out {name.TrimEnd('*').ToLowerInvariant()}.", NeedsRelease = name.EndsWith('*'),
        Tests = name.EndsWith('*') ? [new CreateRndTestRequestTest { Name = "Assay", Method = "USP <621>", LimitType = RndTestLimitType.Range, LowerLimit = 95, UpperLimit = 105, Unit = "%" }] : [],
    };

    /// <summary>An approved procedure, written straight to the table because the approval itself is tested elsewhere.</summary>
    public async Task<Guid> Procedure(Guid formula, params RndProcedureStage[] stages)
    {
        var json = RndJson.Write(new RndDocumentContent { Procedure = new RndProcedureContent { BatchSize = 10, BatchSizeUnit = "kg", Stages = [.. stages] } });
        return await Document(RndDocumentKind.Procedure, json, formula);
    }

    public async Task<Guid> Document(RndDocumentKind kind, string json, Guid? formula = null)
    {
        await using var db = Open();
        var document = new RndDocument
        {
            Id = Guid.NewGuid(), RndProjectId = Project, Kind = kind, Code = "T-" + Guid.NewGuid().ToString("N")[..12], Version = 1, Title = "Test document", AuthorId = Scientist,
            Status = RndDocumentStatus.Approved, ApprovedAt = DateTime.UtcNow, RndFormulationId = formula, ContentJson = json, ContentHash = RndJson.Hash(json),
        };
        db.Add(document);
        await db.SaveChangesAsync();
        return document.Id;
    }

    public Task<T> Materials<T>(Func<RndMaterialService, Task<T>> act) => On(db => act(new RndMaterialService(db, new RndTestSignatures(), Approvals(db))));
    public Task<T> Requisitions<T>(Func<RequisitionRepository, Task<T>> act) => On(db => act(new RequisitionRepository(db, RndTestMapper.Create(db), null!, null!, null!, null!, null!, Approvals(db), null!, null!)));
    public static ApprovalRepository Approvals(ApplicationDbContext db) =>
        new(db, RndTestMapper.Create(), null!, new MemoryCache(new MemoryCacheOptions()), NullLogger<ApprovalRepository>.Instance, null!, null!);
    public Task<T> Documents<T>(Func<RndDocumentService, Task<T>> act) => On(db => act(new RndDocumentService(db, new RndTestSignatures(), new RndDossierService(db))));
    public Task<T> Deviations<T>(Func<RndDeviationService, Task<T>> act) => On(db => act(new RndDeviationService(db, new RndTestSignatures())));
    public Task<T> Stability<T>(Func<RndStabilityService, Task<T>> act) => On(db => act(new RndStabilityService(db, RndTestMapper.Create(), new RndTestSignatures())));
    public Task<T> Transfers<T>(Func<RndTransferService, Task<T>> act) =>
        On(db => act(new RndTransferService(db, new RndTestSignatures(), new BoMRepository(db, RndTestMapper.Create()))));
    public Task<T> Dossier<T>(Func<RndDossierService, Task<T>> act) => On(db => act(new RndDossierService(db)));
    public Task<T> Projects<T>(Func<RndProjectRepository, Task<T>> act) => On(db => act(new RndProjectRepository(db, RndTestMapper.Create(), null!)));
    public Task<T> Methods<T>(Func<RndAnalyticalMethodRepository, Task<T>> act) => On(db => act(new RndAnalyticalMethodRepository(db, RndTestMapper.Create(), new RndTestSignatures())));

    public async Task<T> On<T>(Func<ApplicationDbContext, Task<T>> act)
    {
        await using var db = Open();
        return await act(db);
    }

    public Task<Result> Ask(Guid trial, decimal quantity, Guid? material = null) => Materials(service => service.Request(trial,
        new RequestRndMaterialsRequest { Items = [new RequestRndMaterial { MaterialId = material ?? Material, UoMId = Unit, Quantity = quantity }] }, Scientist));

    /// <summary>The trial's latest lot that the store has not answered.</summary>
    public async Task<RndMaterialLotDto> Waiting(Guid trial) => (await Record(trial)).Materials.Last(item => item.Status == RndMaterialLotStatus.Requested);

    public Task<Result> Issue(Guid requisition, Guid by) => Requisitions(service => service.IssueStockRequisition(requisition, by));

    /// <summary>Asks for the raw material and has the store issue it.</summary>
    public async Task<Guid> Issued(Guid trial, decimal quantity = 10)
    {
        Ok(await Ask(trial, quantity));
        var lot = await Waiting(trial);
        Ok(await Issue(lot.RequisitionId, Store));
        return lot.Id;
    }

    public Task<Result<Guid>> Weigh(Guid lot, decimal net, Guid? corrects = null, string reason = null!) => Materials(service => service.Weigh(lot, new WeighRndMaterialRequest
        { Gross = net + 1, Tare = 1, Balance = "BAL-1", CalibrationValidUntil = DateTime.UtcNow.AddMonths(1), CorrectsId = corrects, CorrectionReason = reason }, Scientist));

    public Task<Result> CheckWeight(Guid lot, Guid weighing, Guid? by = null) =>
        Materials(service => service.CheckWeighing(lot, weighing, new SignRndRequest { Password = "right" }, by ?? Reviewer));

    public Task<Result> Reconcile(Guid lot, decimal returned = 0, decimal destroyed = 0, string note = null!) => Materials(service => service.Reconcile(lot,
        new ReconcileRndMaterialRequest { ReturnedQuantity = returned, DestroyedQuantity = destroyed, Note = note }, Scientist));

    /// <summary>Issues, weighs, checks and accounts for one lot, which is what a strict batch needs before it can end.</summary>
    public async Task UseMaterial(Guid trial)
    {
        var lot = await Issued(trial);
        var weight = await Weigh(lot, 10);
        Ok(weight);
        Ok(await CheckWeight(lot, weight.Value));
        Ok(await Reconcile(lot));
    }
}
