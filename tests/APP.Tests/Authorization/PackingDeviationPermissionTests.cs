using System.Reflection;
using API.Controllers;
using APP.Utils;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace APP.Tests.Authorization;

public class PackingDeviationPermissionTests
{
    [Theory]
    [InlineData(nameof(ProductionScheduleController.GetPackingDeviationStatus), PermissionKeys.CanViewPackingDeviationStatus)]
    [InlineData(nameof(ProductionScheduleController.GetQaPackingDeviation), PermissionKeys.CanViewQaPackingDeviations)]
    [InlineData(nameof(ProductionScheduleController.ApprovePackingDeviation), PermissionKeys.CanApproveQaPackingDeviation)]
    [InlineData(nameof(ProductionScheduleController.RejectPackingDeviation), PermissionKeys.CanRejectQaPackingDeviation)]
    [InlineData(nameof(ProductionScheduleController.CreateFinalPacking), PermissionKeys.CanRecordFinalPacking)]
    [InlineData(nameof(ProductionScheduleController.UpdateFinalPacking), PermissionKeys.CanRecordFinalPacking)]
    public void Each_packing_action_has_one_registered_permission(string action, string permission)
    {
        var method = typeof(ProductionScheduleController).GetMethod(action)!;
        Assert.Equal(permission, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == permission);
    }
}
