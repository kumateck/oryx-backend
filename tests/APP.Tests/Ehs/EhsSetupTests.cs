using System.Reflection;
using API.Controllers;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

public sealed class EhsSetupTests
{
    private readonly EhsFixture ehs = new();

    [Theory]
    [InlineData("GetEhsList", PermissionKeys.CanViewEhsLists)]
    [InlineData("CreateEhsListItem", PermissionKeys.CanCreateEhsListItem)]
    [InlineData("UpdateEhsListItem", PermissionKeys.CanEditEhsListItem)]
    [InlineData("DeleteEhsListItem", PermissionKeys.CanDeleteEhsListItem)]
    [InlineData("GetEhsRules", PermissionKeys.CanViewEhsRules)]
    [InlineData("UpdateEhsRules", PermissionKeys.CanEditEhsRules)]
    [InlineData("AddEhsFile", PermissionKeys.CanAddEhsFile)]
    [InlineData("GetEhsFile", PermissionKeys.CanViewEhsFile)]
    [InlineData("RemoveEhsFile", PermissionKeys.CanRemoveEhsFile)]
    public void Each_address_needs_its_own_permission(string action, string key)
    {
        var method = typeof(EhsController).GetMethod(action);
        Assert.Equal(key, Assert.Single(method!.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key);
        // The list above names every address of the controller.
        Assert.Equal(9, typeof(EhsController).GetMethods().Count(item => item.GetCustomAttributes<HttpMethodAttribute>().Any()));
    }

    [Fact]
    public async Task Every_change_is_refused_without_its_own_key()
    {
        var other = await ehs.Person(PermissionKeys.CanViewEhsLists, PermissionKeys.CanViewEhsRules);
        var item = await Add("Slip");
        var results = new Result[]
        {
            await ehs.Setup(other).AddItem(new() { Kind = EhsListKind.IncidentType, Name = "Fall" }, other),
            await ehs.Setup(other).UpdateItem(item, new() { Name = "Fall", Order = 1, Active = true }, other),
            await ehs.Setup(other).DeleteItem(item, other),
            await ehs.Setup(other).UpdateRules(new() { RemindDaysBefore = 1, RepeatOverdueDays = 1 }, other),
        };
        Assert.All(results, result => Assert.Equal(ErrorType.Forbidden, result.Error.Type));
        Assert.Equal("Slip", Assert.Single(await List()).Name);
    }

    [Fact]
    public async Task Choices_are_added_at_the_end_and_can_be_moved()
    {
        await Add("Slip"); await Add("Burn"); var cut = await Add(" Cut ");
        Assert.Equal(["Slip", "Burn", "Cut"], (await List()).Select(item => item.Name));
        await Update(cut, "Cut or graze", 1);
        Assert.Equal([("Cut or graze", 1), ("Slip", 2), ("Burn", 3)], (await List()).Select(item => (item.Name, item.Order)));
    }

    [Fact]
    public async Task A_name_is_used_once_in_a_list_whatever_its_capitals()
    {
        var person = await ehs.Person(PermissionKeys.CanCreateEhsListItem);
        await Add("Slip");
        Assert.Equal("Ehs.ListName", (await ehs.Setup(person).AddItem(new() { Name = "SLIP " }, person)).Error.Code);
        Assert.True((await ehs.Setup(person).AddItem(new() { Kind = EhsListKind.CauseType, Name = "Slip" }, person)).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await ehs.Setup(person).AddItem(new() { Name = "  " }, person)).Error.Type);
        Assert.Equal(ErrorType.Validation, (await ehs.Setup(person).AddItem(new() { Name = new string('a', 101) }, person)).Error.Type);
    }

    [Fact]
    public async Task A_used_choice_is_switched_off_and_never_deleted()
    {
        var person = await ehs.Person(PermissionKeys.CanDeleteEhsListItem);
        var used = await Add("Slip"); var unused = await Add("Burn");
        var report = await ehs.Report(person);
        await using (var db = ehs.Db()) { db.EhsReportTypes.Add(new EhsReportType { Id = Guid.NewGuid(), ReportId = report, TypeId = used }); await db.SaveChangesAsync(); }

        Assert.Equal([true, false], (await List()).Select(item => item.Used));
        Assert.Equal("Ehs.ListUsed", (await ehs.Setup(person).DeleteItem(used, person)).Error.Code);
        await Update(used, "Slip", 1, active: false);
        Assert.Equal("Ehs.ListEmpty", (await ehs.Setup(person).DeleteItem(unused, person)).Error.Code);
        await Update(used, "Slip", 1);
        Assert.True((await ehs.Setup(person).DeleteItem(unused, person)).IsSuccess);
        Assert.Equal("Slip", Assert.Single(await List()).Name);
        // The name is free again after a deletion.
        await Add("Burn");
    }

    [Fact]
    public async Task The_last_choice_stays_switched_on()
    {
        var person = await ehs.Person(PermissionKeys.CanEditEhsListItem);
        var only = await Add("Slip");
        Assert.Equal("Ehs.ListEmpty", (await ehs.Setup(person).UpdateItem(only, new() { Name = "Slip", Order = 1 }, person)).Error.Code);
        Assert.Equal("Ehs.ListOrder", (await ehs.Setup(person).UpdateItem(only, new() { Name = "Slip", Order = 2, Active = true }, person)).Error.Code);
    }

    [Fact]
    public async Task Rules_start_with_safe_values_and_notice_a_change_in_between()
    {
        var person = await ehs.Person(PermissionKeys.CanEditEhsRules);
        var start = (await ehs.Setup(person).GetRules()).Value;
        Assert.Equal((true, true, 3, 7, true, 0), (start.ActionsAreChecked, start.RootCauseNeeded, start.RemindDaysBefore, start.RepeatOverdueDays, start.TellManagerWhenOverdue, start.Version));

        var first = await ehs.Setup(person).UpdateRules(new() { RemindDaysBefore = 5, RepeatOverdueDays = 2 }, person);
        Assert.Equal((5, 1), (first.Value.RemindDaysBefore, first.Value.Version));
        Assert.Equal("Ehs.Changed", (await ehs.Setup(person).UpdateRules(start, person)).Error.Code);
        Assert.False((await ehs.Setup(person).GetRules()).Value.ActionsAreChecked);

        // An older page does not send the rule about auditors, and must not switch it off.
        Assert.True(start.AuditorsNotResponsible); Assert.True(first.Value.AuditorsNotResponsible);
        Assert.False((await ehs.Setup(person).UpdateRules(new() { RepeatOverdueDays = 7, AuditorsNotResponsible = false, Version = 1 }, person)).Value.AuditorsNotResponsible);
        Assert.False((await ehs.Setup(person).UpdateRules(new() { RepeatOverdueDays = 7, Version = 2 }, person)).Value.AuditorsNotResponsible);
    }

    [Fact]
    public async Task The_days_for_licences_and_checks_start_at_90_and_14_and_stay_when_left_out()
    {
        var person = await ehs.Person(PermissionKeys.CanEditEhsRules);
        var start = (await ehs.Setup(person).GetRules()).Value;
        Assert.Equal((90, 14), (start.WarnLicenceDaysBefore, start.RemindCheckDaysBefore));
        var saved = (await ehs.Setup(person).UpdateRules(new() { RepeatOverdueDays = 7, WarnLicenceDaysBefore = 60, RemindCheckDaysBefore = 0 }, person)).Value;
        Assert.Equal((60, 0), (saved.WarnLicenceDaysBefore, saved.RemindCheckDaysBefore));
        saved = (await ehs.Setup(person).UpdateRules(new() { RepeatOverdueDays = 7, Version = 1 }, person)).Value;
        Assert.Equal((60, 0), (saved.WarnLicenceDaysBefore, saved.RemindCheckDaysBefore));
        foreach (var days in new[] { -1, 366 })
        {
            Assert.Equal("Ehs.WarnDays", (await ehs.Setup(person).UpdateRules(new() { RepeatOverdueDays = 7, WarnLicenceDaysBefore = days, Version = 2 }, person)).Error.Code);
            Assert.Equal("Ehs.CheckDays", (await ehs.Setup(person).UpdateRules(new() { RepeatOverdueDays = 7, RemindCheckDaysBefore = days, Version = 2 }, person)).Error.Code);
        }
    }

    [Fact]
    public async Task Governing_bodies_and_types_in_use_are_kept_and_only_the_bodies_may_be_empty()
    {
        var person = await ehs.Person(PermissionKeys.CanDeleteEhsListItem, PermissionKeys.CanEditEhsListItem, PermissionKeys.CanViewEhsRegulations, PermissionKeys.CanViewEhsLicences, PermissionKeys.CanCreateEhsRegulation, PermissionKeys.CanCreateEhsLicence);
        var type = await ehs.Choice(EhsListKind.RegulationType, "Fire"); var body = await ehs.Choice(EhsListKind.GoverningBody, "Authority"); var issuer = await ehs.Choice(EhsListKind.GoverningBody, "Office"); var free = await ehs.Choice(EhsListKind.GoverningBody, "Unused");
        Assert.True((await ehs.Regulations(person).Add(new() { Title = "Fire", Reference = "F1", TypeIds = [type], GoverningBodyId = body, ResponsibleId = person }, person)).IsSuccess);
        Assert.True((await ehs.Licences(person).Add(new() { Name = "Fire", IssuedById = issuer, ResponsibleId = person }, person)).IsSuccess);
        foreach (var used in new[] { type, body, issuer }) Assert.Equal("Ehs.ListUsed", (await ehs.Setup(person).DeleteItem(used, person)).Error.Code);
        Assert.True((await ehs.Setup(person).DeleteItem(free, person)).IsSuccess);
        Assert.Equal("Ehs.ListEmpty", (await ehs.Setup(person).UpdateItem(type, new() { Name = "Fire", Order = 1 }, person)).Error.Code);
        foreach (var used in new[] { body, issuer }) Assert.True((await ehs.Setup(person).UpdateItem(used, new() { Name = used.ToString(), Order = 1 }, person)).IsSuccess);
    }

    [Theory]
    [InlineData(-1, 7)] [InlineData(61, 7)] [InlineData(3, 0)] [InlineData(3, 61)]
    public async Task Days_outside_the_limits_are_refused(int before, int repeat)
    {
        var person = await ehs.Person(PermissionKeys.CanEditEhsRules);
        Assert.Equal(ErrorType.Validation, (await ehs.Setup(person).UpdateRules(new() { RemindDaysBefore = before, RepeatOverdueDays = repeat }, person)).Error.Type);
    }

    private async Task<Guid> Add(string name)
    {
        var person = await ehs.Person(PermissionKeys.CanCreateEhsListItem);
        var added = await ehs.Setup(person).AddItem(new() { Kind = EhsListKind.IncidentType, Name = name }, person);
        Assert.True(added.IsSuccess, added.IsSuccess ? "" : added.Error.Description);
        return added.Value;
    }

    private async Task Update(Guid id, string name, int order, bool active = true)
    {
        var person = await ehs.Person(PermissionKeys.CanEditEhsListItem);
        Assert.True((await ehs.Setup(person).UpdateItem(id, new() { Name = name, Order = order, Active = active }, person)).IsSuccess);
    }

    private async Task<List<EhsListItemDto>> List() => (await ehs.Setup(Guid.Empty).GetList(EhsListKind.IncidentType)).Value;
}
