using System.Reflection;
using API.Authorization;
using API.Controllers;
using APP.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace APP.Tests.Kpis;

public sealed class KpiPermissionTests
{
    [Theory]
    [InlineData(typeof(KpiReportsController), nameof(KpiReportsController.GetFinancialKpiReport), PermissionKeys.CanViewFinancialKpiReport)]
    [InlineData(typeof(KpiReportsController), nameof(KpiReportsController.GetEhsKpiReport), PermissionKeys.CanViewEhsKpiReport)]
    [InlineData(typeof(KpiReportsController), nameof(KpiReportsController.GetGlobalKpiReport), PermissionKeys.CanViewGlobalKpiReport)]
    [InlineData(typeof(EhsHoursController), nameof(EhsHoursController.GetEhsHours), PermissionKeys.CanViewEhsHours)]
    [InlineData(typeof(EhsHoursController), nameof(EhsHoursController.GetEhsClockedHours), PermissionKeys.CanRecordEhsHours)]
    [InlineData(typeof(EhsHoursController), nameof(EhsHoursController.SaveEhsHours), PermissionKeys.CanRecordEhsHours)]
    public void Each_address_asks_for_its_own_key(Type controller, string action, string key)
    {
        var method = controller.GetMethod(action)!;
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Fact]
    public void The_choices_open_for_any_of_the_three_reports_and_the_ledger_switch_guards_the_financial_one()
    {
        var choices = typeof(KpiReportsController).GetMethod(nameof(KpiReportsController.GetKpiReportChoices))!.GetCustomAttribute<AnyPermissionAttribute>()!;
        Assert.Equal([PermissionKeys.CanViewFinancialKpiReport, PermissionKeys.CanViewEhsKpiReport, PermissionKeys.CanViewGlobalKpiReport], choices.Keys);
        Assert.Equal(typeof(FinanceLedgerSwitchFilter), typeof(KpiReportsController).GetMethod(nameof(KpiReportsController.GetFinancialKpiReport))!.GetCustomAttribute<ServiceFilterAttribute>()!.ServiceType);
    }

    [Theory]
    [InlineData(PermissionKeys.CanViewFinancialKpiReport)]
    [InlineData(PermissionKeys.CanViewEhsKpiReport)]
    [InlineData(PermissionKeys.CanViewGlobalKpiReport)]
    [InlineData(PermissionKeys.CanViewEhsHours)]
    [InlineData(PermissionKeys.CanRecordEhsHours)]
    public void Each_key_is_registered_once(string key) => Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key);
}
