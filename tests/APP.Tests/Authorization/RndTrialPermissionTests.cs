using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using API.Controllers;
using APP.Services.Rnd;
using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace APP.Tests.Authorization;

public class RndTrialPermissionTests
{
    [Theory]
    [InlineData(typeof(RndTrialController), "GetRndTrial", PermissionKeys.CanViewRndTrialBatches)]
    [InlineData(typeof(RndTrialController), "PlanRndTrial", PermissionKeys.CanEditRndTrialBatch)]
    [InlineData(typeof(RndTrialController), "StartRndTrial", PermissionKeys.CanStartRndTrial)]
    [InlineData(typeof(RndTrialController), "AddRndTrialStage", PermissionKeys.CanRecordRndTrialStage)]
    [InlineData(typeof(RndTrialController), "StartRndTrialStage", PermissionKeys.CanRecordRndTrialStage)]
    [InlineData(typeof(RndTrialController), "CompleteRndTrialStage", PermissionKeys.CanRecordRndTrialStage)]
    [InlineData(typeof(RndTrialController), "SkipRndTrialStage", PermissionKeys.CanRecordRndTrialStage)]
    [InlineData(typeof(RndTrialController), "HoldRndTrial", PermissionKeys.CanHoldRndTrial)]
    [InlineData(typeof(RndTrialController), "ResumeRndTrial", PermissionKeys.CanHoldRndTrial)]
    [InlineData(typeof(RndTrialController), "EndRndTrial", PermissionKeys.CanEndRndTrial)]
    [InlineData(typeof(RndTrialController), "AbortRndTrial", PermissionKeys.CanAbortRndTrial)]
    [InlineData(typeof(RndTrialController), "ReviewRndTrialRecord", PermissionKeys.CanReviewRndTrialRecord)]
    [InlineData(typeof(RndTrialController), "CreateRndTestRequest", PermissionKeys.CanRequestRndTest)]
    [InlineData(typeof(RndTestRequestController), "GetRndTestRequests", PermissionKeys.CanViewRndTestRequests)]
    [InlineData(typeof(RndTestRequestController), "GetRndTestRequest", PermissionKeys.CanViewRndTestRequests)]
    [InlineData(typeof(RndTestRequestController), "CancelRndTestRequest", PermissionKeys.CanCancelRndTest)]
    [InlineData(typeof(RndTestRequestController), "CollectRndTestSample", PermissionKeys.CanCollectRndTestSample)]
    [InlineData(typeof(RndTestRequestController), "ReceiveRndTestSample", PermissionKeys.CanReceiveRndTestSample)]
    [InlineData(typeof(RndTestRequestController), "RecordRndTestResult", PermissionKeys.CanRecordRndTestResult)]
    [InlineData(typeof(RndTestRequestController), "SubmitRndTestResults", PermissionKeys.CanRecordRndTestResult)]
    [InlineData(typeof(RndTestRequestController), "SendBackRndTestResults", PermissionKeys.CanDecideRndTestRequest)]
    [InlineData(typeof(RndTestRequestController), "DecideRndTestRequest", PermissionKeys.CanDecideRndTestRequest)]
    [InlineData(typeof(RndTrialController), "ChooseRndTrialProcedure", PermissionKeys.CanEditRndTrialBatch)]
    [InlineData(typeof(RndTrialController), "RecordRndStageEntry", PermissionKeys.CanRecordRndTrialStage)]
    [InlineData(typeof(RndTrialController), "CheckRndTrialStage", PermissionKeys.CanCheckRndTrialStage)]
    [InlineData(typeof(RndTrialController), "RequestRndTrialMaterials", PermissionKeys.CanRequestRndMaterial)]
    [InlineData(typeof(RndTrialController), "GetRndTrialStock", PermissionKeys.CanRequestRndMaterial)]
    [InlineData(typeof(RndTrialController), "CancelRndTrialRequisition", PermissionKeys.CanRequestRndMaterial)]
    [InlineData(typeof(RndTrialController), "ChangeRndTrialDepartment", PermissionKeys.CanEditRndTrialBatch)]
    [InlineData(typeof(RndTrialBatchController), "GetRndTrialDepartments", PermissionKeys.CanViewRndTrialBatches)]
    [InlineData(typeof(RndTrialBatchController), "CreateTrialBatch", PermissionKeys.CanCreateRndTrialBatch)]
    [InlineData(typeof(RndMaterialController), "WeighRndMaterial", PermissionKeys.CanWeighRndMaterial)]
    [InlineData(typeof(RndMaterialController), "CheckRndWeighing", PermissionKeys.CanCheckRndWeighing)]
    [InlineData(typeof(RndMaterialController), "ReconcileRndMaterial", PermissionKeys.CanReconcileRndMaterial)]
    [InlineData(typeof(RndDeviationController), "GetRndDeviations", PermissionKeys.CanViewRndDeviations)]
    [InlineData(typeof(RndDeviationController), "RaiseRndDeviation", PermissionKeys.CanRaiseRndDeviation)]
    [InlineData(typeof(RndDeviationController), "AssessRndDeviation", PermissionKeys.CanAssessRndDeviation)]
    [InlineData(typeof(RndDeviationController), "CloseRndDeviation", PermissionKeys.CanCloseRndDeviation)]
    [InlineData(typeof(RndAnalyticalMethodController), "RecordRndMethodResult", PermissionKeys.CanRecordRndMethodResult)]
    [InlineData(typeof(RndAnalyticalMethodController), "ValidateRndAnalyticalMethod", PermissionKeys.CanValidateRndAnalyticalMethod)]
    [InlineData(typeof(RndAnalyticalMethodController), "TransferToStp", PermissionKeys.CanTransferRndAnalyticalMethod)]
    [InlineData(typeof(RndStabilityController), "CreateRndStabilityChamber", PermissionKeys.CanManageRndStabilityChambers)]
    [InlineData(typeof(RndStabilityController), "UpdateRndStabilityChamber", PermissionKeys.CanManageRndStabilityChambers)]
    [InlineData(typeof(RndStabilityController), "CreateRndStabilityStudy", PermissionKeys.CanCreateRndStabilityStudy)]
    [InlineData(typeof(RndStabilityController), "PullRndStabilitySample", PermissionKeys.CanPullRndStabilitySample)]
    [InlineData(typeof(RndStabilityController), "MissRndStabilityPull", PermissionKeys.CanPullRndStabilitySample)]
    [InlineData(typeof(RndStabilityController), "CloseRndStabilityStudy", PermissionKeys.CanCloseRndStabilityStudy)]
    [InlineData(typeof(RndTransferController), "CreateRndTransfer", PermissionKeys.CanCreateRndTechnologyTransfer)]
    [InlineData(typeof(RndTransferController), "StartRndTransfer", PermissionKeys.CanStartRndTechnologyTransfer)]
    [InlineData(typeof(RndTransferController), "CompleteRndTransfer", PermissionKeys.CanCompleteRndTechnologyTransfer)]
    [InlineData(typeof(RndTransferController), "CancelRndTransfer", PermissionKeys.CanCancelRndTechnologyTransfer)]
    [InlineData(typeof(RndProductionDraftController), "GetRndProductionDrafts", PermissionKeys.CanViewRndProductionDrafts)]
    [InlineData(typeof(RndProductionDraftController), "ApproveRndProductionDraft", PermissionKeys.CanApproveRndProductionDraft)]
    [InlineData(typeof(RndProductionDraftController), "RejectRndProductionDraft", PermissionKeys.CanApproveRndProductionDraft)]
    [InlineData(typeof(RndProductionDraftController), "ReleaseRndProductionDraft", PermissionKeys.CanReleaseRndProductionDraft)]
    [InlineData(typeof(RndProductionDraftController), "RejectRndProductionDraftRelease", PermissionKeys.CanReleaseRndProductionDraft)]
    [InlineData(typeof(RndProjectController), "LinkRndProjectProduct", PermissionKeys.CanLinkRndProjectProduct)]
    [InlineData(typeof(RndProjectController), "GetRndDossier", PermissionKeys.CanViewRndDossier)]
    public void Every_action_names_its_own_permission(Type controller, string action, string permission)
    {
        var method = controller.GetMethod(action)!;
        Assert.Equal(permission, method.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Fact]
    public void Every_rnd_key_is_registered_once()
    {
        var keys = typeof(PermissionKeys).GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (string)field.GetRawConstantValue()).Where(key => key.Contains("Rnd")).ToList();
        Assert.All(keys, key => Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key));
    }

    /// <summary>One address serves every kind of document, so the service picks the key. Each kind and task must have its own.</summary>
    [Fact]
    public void Every_kind_of_document_has_its_own_key_for_every_task()
    {
        var keys = (from kind in Enum.GetValues<RndDocumentKind>() from task in Enum.GetValues<RndDocumentTask>() select RndDocumentKinds.Key(kind, task)).ToList();
        Assert.Equal(30, keys.Distinct().Count());
        Assert.All(keys, key => Assert.Contains(PermissionUtils.GeneratePermissions(), item => item.Key == key));
        Assert.NotNull(typeof(RndDocumentController).GetCustomAttribute<AuthorizeAttribute>());
    }

    /// <summary>The R&D dialogs choose from these lists, so the keys that open the dialogs must reach them.</summary>
    [Theory]
    [InlineData(typeof(ProductController), "GetProducts", PermissionKeys.CanCreateRndProject, PermissionKeys.CanEditRndProject, PermissionKeys.CanLinkRndProjectProduct, PermissionKeys.CanCreateRndAnalyticalMethod, PermissionKeys.CanEditRndAnalyticalMethod)]
    [InlineData(typeof(MaterialController), "GetMaterials", PermissionKeys.CanCreateRndFormulation, PermissionKeys.CanEditRndFormulation, PermissionKeys.CanCreateRndAnalyticalMethod, PermissionKeys.CanEditRndAnalyticalMethod)]
    public void Lists_the_dialogs_choose_from_open_with_their_keys(Type controller, string action, params string[] keys)
    {
        var allowed = controller.GetMethods().Single(method => method.Name == action && method.GetCustomAttribute<HttpGetAttribute>()?.Template is null).GetCustomAttribute<API.Authorization.AnyPermissionAttribute>()!.Keys;
        Assert.All(keys, key => Assert.Contains(key, allowed));
    }
}
