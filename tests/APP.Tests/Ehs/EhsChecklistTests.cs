using System.Reflection;
using API.Controllers;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Checklists: made, changed, switched off, and deleted only when no inspection ever used them.</summary>
public sealed class EhsChecklistTests
{
    private static readonly string[] Keys = [PermissionKeys.CanViewEhsChecklists, PermissionKeys.CanCreateEhsChecklist, PermissionKeys.CanEditEhsChecklist, PermissionKeys.CanDeleteEhsChecklist];
    private readonly EhsFixture ehs = new();

    private static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;

    private static SaveEhsQuestionRequest Question(string text = "Is the fire exit free?", EhsQuestionType type = EhsQuestionType.Compliance, params string[] options) => new() { Section = " Exits ", Text = $" {text} ", Type = type, Options = [.. options], Required = true };
    private static SaveEhsChecklistRequest Form(string name = " Warehouse round ") => new() { Name = name, Description = "Each month", Questions = [Question(), Question("Colour of the tag", EhsQuestionType.Dropdown, " Red ", "Green")] };

    private async Task<(Guid Person, Guid Id)> Made() { var person = await ehs.Person(Keys); return (person, (await ehs.Checklists(person).Add(Form(), person)).Value); }
    private async Task<SaveEhsChecklistRequest> Read(Guid id)
    {
        var shown = (await ehs.Checklists(Guid.Empty).Get(id)).Value;
        return new() { Name = shown.Name, Description = shown.Description, Active = shown.Active, Version = shown.Version, Questions = shown.Questions.Select(item => new SaveEhsQuestionRequest { Id = item.Id, Section = item.Section, Text = item.Text, Type = item.Type, Options = item.Options, Required = item.Required }).ToList() };
    }

    [Theory]
    [InlineData(nameof(EhsChecklistsController.GetEhsChecklists), PermissionKeys.CanViewEhsChecklists)]
    [InlineData(nameof(EhsChecklistsController.GetEhsChecklist), PermissionKeys.CanViewEhsChecklists)]
    [InlineData(nameof(EhsChecklistsController.GetEhsChecklistHistory), PermissionKeys.CanViewEhsChecklists)]
    [InlineData(nameof(EhsChecklistsController.CreateEhsChecklist), PermissionKeys.CanCreateEhsChecklist)]
    [InlineData(nameof(EhsChecklistsController.UpdateEhsChecklist), PermissionKeys.CanEditEhsChecklist)]
    [InlineData(nameof(EhsChecklistsController.DeleteEhsChecklist), PermissionKeys.CanDeleteEhsChecklist)]
    public void Each_address_needs_its_own_permission(string action, string key)
    {
        var method = typeof(EhsChecklistsController).GetMethod(action)!;
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key);
    }

    [Fact]
    public async Task Every_change_is_refused_without_its_own_key_even_for_who_edits_quality_forms()
    {
        var (_, id) = await Made(); var form = await Read(id);
        async Task<string[]> Try(Guid person) => [Code(await ehs.Checklists(person).Add(Form("Other"), person)), Code(await ehs.Checklists(person).Save(id, form, person)), Code(await ehs.Checklists(person).Remove(id, form.Version, person))];
        var quality = await ehs.Person("CanEditTemplate", "CanCreateTemplate", "CanDeleteTemplate", PermissionKeys.CanViewEhsChecklists);
        Assert.All(await Try(quality), code => Assert.Equal("Ehs.Permission", code));
        Assert.Equal(["", "Ehs.Permission", "Ehs.Permission"], await Try(await ehs.Person(PermissionKeys.CanCreateEhsChecklist)));
        Assert.Equal(["Ehs.Permission", "", "Ehs.Permission"], await Try(await ehs.Person(PermissionKeys.CanEditEhsChecklist)));
        form.Version++;
        Assert.Equal(["Ehs.Permission", "Ehs.Permission", ""], await Try(await ehs.Person(PermissionKeys.CanDeleteEhsChecklist)));
    }

    [Fact]
    public async Task A_checklist_is_kept_as_it_was_written()
    {
        var (person, id) = await Made(); var shown = (await ehs.Checklists(person).Get(id)).Value;
        Assert.Equal(("Warehouse round", "Each month", true, false, 2, 0), (shown.Name, shown.Description, shown.Active, shown.Used, shown.QuestionCount, shown.Version));
        Assert.Equal([("Exits", "Is the fire exit free?", EhsQuestionType.Compliance), ("Exits", "Colour of the tag", EhsQuestionType.Dropdown)], shown.Questions.Select(item => (item.Section, item.Text, item.Type)));
        Assert.Equal(["Red", "Green"], shown.Questions[1].Options);
        Assert.Equal("Ehs.ChecklistName", Code(await ehs.Checklists(person).Add(Form("WAREHOUSE ROUND"), person)));
        Assert.Equal(id, Assert.Single((await ehs.Checklists(person).List()).Value).Id);
    }

    [Fact]
    public async Task Questions_that_cannot_be_answered_are_refused()
    {
        var person = await ehs.Person(Keys);
        async Task<string> Try(Action<SaveEhsChecklistRequest> change) { var form = Form(Guid.NewGuid().ToString()); change(form); return Code(await ehs.Checklists(person).Add(form, person)); }
        Assert.Equal("Ehs.ChecklistName", await Try(form => form.Name = " "));
        Assert.Equal("Ehs.Questions", await Try(form => form.Questions = []));
        Assert.Equal("Ehs.Questions", await Try(form => form.Questions = null));
        Assert.Equal("Ehs.Questions", await Try(form => form.Questions = Enumerable.Range(0, 201).Select(_ => Question()).ToList()));
        Assert.Equal("Ehs.Questions", await Try(form => form.Questions[0].Id = Guid.NewGuid()));
        Assert.Equal("Ehs.Question", await Try(form => form.Questions[0].Text = ""));
        // A formula of the quality forms has the number 10 there.
        Assert.Equal("Ehs.Question", await Try(form => form.Questions[0].Type = (EhsQuestionType)10));
        Assert.Equal("Ehs.Question", await Try(form => form.Questions[0].Options = ["Red"]));
        Assert.Equal("Ehs.Question", await Try(form => form.Questions[1].Options = ["Red"]));
        Assert.Equal("Ehs.Question", await Try(form => form.Questions[1].Options = ["Red", "red"]));
        Assert.Equal("Ehs.Question", await Try(form => form.Questions[1].Options = ["Red", " "]));
        Assert.Equal("Ehs.Question", await Try(form => form.Questions[1].Options = Enumerable.Range(0, 30).Select(number => number + new string('a', 190)).ToList()));
        Assert.Equal("", await Try(_ => { }));
    }

    [Fact]
    public async Task Questions_are_changed_moved_added_and_removed_with_a_history()
    {
        var (person, id) = await Made(); var form = await Read(id); var (exit, tag) = (form.Questions[0].Id, form.Questions[1].Id);
        form.Questions[1].Text = "Colour of the new tag"; form.Questions[1].Required = false;
        form.Questions = [form.Questions[1], form.Questions[0], Question("Signed", EhsQuestionType.Signature)];
        Assert.Equal("", Code(await ehs.Checklists(person).Save(id, form, person)));
        Assert.Equal("Ehs.Changed", Code(await ehs.Checklists(person).Save(id, form, person)));
        var shown = await Read(id);
        Assert.Equal([tag, exit], shown.Questions.Take(2).Select(item => item.Id)); Assert.Equal(3, shown.Questions.Count);

        shown.Questions.RemoveAt(1); shown.Active = false;
        Assert.Equal("", Code(await ehs.Checklists(person).Save(id, shown, person)));
        Assert.Equal(["Colour of the new tag", "Signed"], (await Read(id)).Questions.Select(item => item.Text));
        var history = (await ehs.Checklists(person).History(id)).Value;
        Assert.Equal(new[] { "Can be used", "Checklist added", "Order of the questions", "Question", "Question added", "Question removed" }, history.Select(item => item.Change).Order());
        Assert.Equal(("Exits: Colour of the tag (dropdown, required) Red / Green", "Exits: Colour of the new tag (dropdown) Red / Green"), history.Where(item => item.Change == "Question").Select(item => (item.OldValue, item.NewValue)).Single());
        Assert.Empty((await ehs.Checklists(person).Choices()).Value);
    }

    [Fact]
    public async Task A_used_checklist_is_switched_off_and_never_deleted()
    {
        var (person, id) = await Made(); var unused = (await ehs.Checklists(person).Add(Form("Unused"), person)).Value;
        var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanCreateEhsInspection);
        Assert.Equal("", Code(await ehs.Inspections(worker).Give(new() { ChecklistId = id, Title = "Round", SiteIds = [await ehs.Site()], InspectorId = worker, DueDate = DateOnly.FromDateTime(DateTime.UtcNow) }, worker)));
        Assert.Equal("Ehs.ChecklistUsed", Code(await ehs.Checklists(person).Remove(id, 0, person)));
        Assert.True((await ehs.Checklists(person).List()).Value.Single(item => item.Id == id).Used);
        Assert.Equal("Ehs.Changed", Code(await ehs.Checklists(person).Remove(unused, 1, person)));
        Assert.Equal("", Code(await ehs.Checklists(person).Remove(unused, 0, person)));
        Assert.Equal("Ehs.Checklist", Code(await ehs.Checklists(person).Get(unused)));
        // Its name is free again.
        Assert.Equal("", Code(await ehs.Checklists(person).Add(Form("Unused"), person)));
    }
}
