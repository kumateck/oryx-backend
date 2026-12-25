using System.Reflection;
using API.Controllers;
using APP.Utils;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace APP.Tests.Authorization;

public sealed class ApprovalRoutingPermissionTests
{
    [Fact]
    public void Routing_read_requires_the_registered_requester_permission()
    {
        var action = typeof(ApprovalController).GetMethod(nameof(ApprovalController.GetOwnApprovalRouting))!;
        Assert.Equal(PermissionKeys.CanViewOwnApprovalRouting, Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), key => key.Key == PermissionKeys.CanViewOwnApprovalRouting);
    }
}
