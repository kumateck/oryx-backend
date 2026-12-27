using System.Reflection;
using API.Controllers;
using APP.Repository;
using APP.Services.SpecificationLimits;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Forms.Request;
using DOMAIN.Entities.MaterialSpecifications;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductSpecifications;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

#nullable enable
namespace APP.Tests.SpecificationLimits;

public sealed class FormSectionLimitTests : IDisposable
{
    private const string Why = "Set from the BP 2026 monograph";
    private static int _claim = 910000;
    private readonly Guid user = Guid.NewGuid(), form = Guid.NewGuid(), assay = Guid.NewGuid(), look = Guid.NewGuid();
    private readonly Guid result = Guid.NewGuid(), spare = Guid.NewGuid(), seen = Guid.NewGuid(), signed = Guid.NewGuid();
    private readonly ApplicationDbContext db;

    private sealed class Actor(Guid id) : ICurrentUserService
    {
        public Guid? UserId => id;
        public Guid? DepartmentId => null;
        public string DepartmentType => "";
    }

    public FormSectionLimitTests()
    {
        db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor(user));
        db.Users.Add(new User { Id = user, UserName = "qc", Email = "qc@example.com", FirstName = "Ama", LastName = "Mensah" });
        db.Forms.Add(new Form { Id = form, Name = "Finished product" });
        db.FormSections.AddRange(new FormSection { Id = assay, FormId = form, Name = "<p>Assay</p>" }, new FormSection { Id = look, FormId = form, Name = "<p>Description</p>", Order = 1 });
        void Field(Guid id, Guid section, QuestionType type, params string[] options) => db.FormFields.Add(new FormField
        {
            Id = id, FormSectionId = section,
            Question = new Question { Id = Guid.NewGuid(), Label = type.ToString(), Type = type, Options = options.Select(name => new QuestionOption { Id = Guid.NewGuid(), Name = name }).ToList() },
        });
        Field(result, assay, QuestionType.Formula);
        Field(spare, assay, QuestionType.ShortAnswer);
        Field(signed, assay, QuestionType.Signature);
        Field(seen, look, QuestionType.Dropdown, "Do not Comply", "Complies");
        db.SaveChanges();
    }

    public void Dispose() => db.Dispose();

    private FormSectionLimitService Service => new(db);

    private void Grant(string key = PermissionKeys.CanEditTemplateLimits)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = key, NormalizedName = key.ToUpperInvariant(), DisplayName = key };
        var claim = new IdentityRoleClaim<Guid> { Id = ++_claim, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
        db.AddRange(role, claim, new IdentityUserRole<Guid> { UserId = user, RoleId = role.Id }, new PermissionType { Id = Guid.NewGuid(), Key = key, RoleClaimId = claim.Id, Type = "Access" });
        db.SaveChanges();
    }

    private void UseTemplate()
    {
        db.MaterialSpecifications.AddRange(
            new MaterialSpecification { Id = Guid.NewGuid(), SpecificationNumber = "RM/1", MaterialId = Guid.NewGuid(), FormId = form, IsVerified = true, VerifiedAt = DateTime.UtcNow, VerifiedById = user },
            new MaterialSpecification { Id = Guid.NewGuid(), SpecificationNumber = "RM/2", MaterialId = Guid.NewGuid(), FormId = Guid.NewGuid(), IsVerified = true });
        db.ProductSpecifications.Add(new ProductSpecification { Id = Guid.NewGuid(), SpecificationNumber = "FP/1", ProductId = Guid.NewGuid(), FormId = Guid.NewGuid(), MicrobialFormId = form, IsVerified = true });
        db.SaveChanges();
    }

    private static AcceptanceRule Range(decimal min = 95, decimal max = 110) => new() { Kind = AcceptanceRuleKind.Range, Minimum = min, Maximum = max, Unit = "%" };
    private FormSectionLimit On(Guid field, AcceptanceRule rule) => new() { FormFieldId = field, Rule = rule, Source = LimitSource.BritishPharmacopoeia, Edition = "2026" };
    private static SaveFormLimitsRequest Change(Guid section, int revision, string? reason, params FormSectionLimit[] limits) =>
        new() { Reason = reason, Sections = [new() { FormSectionId = section, Revision = revision, Limits = [.. limits] }] };
    private static string Code(Result refused) { Assert.True(refused.IsFailure); return refused.Errors[0].Code; }

    [Theory]
    [InlineData(nameof(FormController.GetTemplateLimits), PermissionKeys.CanViewTemplateLimits)]
    [InlineData(nameof(FormController.SaveTemplateLimits), PermissionKeys.CanEditTemplateLimits)]
    public void Each_task_has_one_registered_permission(string action, string permission)
    {
        var method = typeof(FormController).GetMethod(action)!;
        Assert.Equal(permission, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == permission);
    }

    [Theory]
    [InlineData(PermissionKeys.CanEditTemplate)]
    [InlineData(PermissionKeys.CanViewTemplateLimits)]
    public async Task Another_key_does_not_change_limits(string key)
    {
        Grant(key);
        Assert.Equal("TemplateLimit.Permission", Code(await Service.Save(form, Change(assay, 0, Why, On(result, Range())), user)));
        Assert.Empty(db.FormSectionLimitRevisions);
    }

    [Fact]
    public async Task A_saved_limit_is_read_back_with_its_source_and_text()
    {
        Grant();
        Assert.True((await Service.Save(form, Change(assay, 0, null, On(result, Range())), user)).IsSuccess);
        var read = (await Service.Get(form)).Value;
        var test = Assert.Single(read.Sections);
        Assert.Equal((assay, 1, "Ama Mensah", 0), (test.FormSectionId, test.Revision, test.SavedBy, read.Specifications));
        var saved = Assert.Single(test.Limits);
        Assert.Equal((result, 95m, 110m, "%", LimitSource.BritishPharmacopoeia, "2026"), (saved.Limit.FormFieldId, saved.Limit.Rule.Minimum!.Value, saved.Limit.Rule.Maximum!.Value, saved.Limit.Rule.Unit, saved.Limit.Source!.Value, saved.Limit.Edition));
        Assert.Equal(AcceptanceRuleText.Describe(Range()), saved.Text);
    }

    [Fact]
    public async Task A_change_needs_a_reason_keeps_the_old_limit_and_sends_only_the_specifications_that_use_it_for_approval()
    {
        Grant();
        UseTemplate();
        Assert.Equal("TemplateLimit.Reason", Code(await Service.Save(form, Change(assay, 0, null, On(result, Range())), user)));
        Assert.All(db.MaterialSpecifications, spec => Assert.True(spec.IsVerified));
        Assert.True((await Service.Save(form, Change(assay, 0, Why, On(result, Range())), user)).IsSuccess);
        Assert.Equal([("RM/1", false), ("RM/2", true)], db.MaterialSpecifications.OrderBy(spec => spec.SpecificationNumber).ToList().Select(spec => (spec.SpecificationNumber, spec.IsVerified)));
        Assert.False(db.ProductSpecifications.Single().IsVerified);
        Assert.Null(db.MaterialSpecifications.Single(spec => spec.SpecificationNumber == "RM/1").VerifiedById);

        Assert.True((await Service.Save(form, Change(assay, 1, Why, On(result, Range(98))), user)).IsSuccess);
        Assert.Equal([1, 2], db.FormSectionLimitRevisions.OrderBy(item => item.Number).Select(item => item.Number).ToList());
        var current = Assert.Single((await Service.Get(form)).Value.Sections);
        Assert.Equal((2, 98m), (current.Revision, Assert.Single(current.Limits).Limit.Rule.Minimum));
    }

    [Fact]
    public async Task Saving_the_same_limits_again_changes_nothing()
    {
        Grant();
        await Service.Save(form, Change(assay, 0, null, On(result, Range())), user);
        UseTemplate();
        Assert.True((await Service.Save(form, Change(assay, 1, null, On(result, Range())), user)).IsSuccess);
        Assert.Single(db.FormSectionLimitRevisions);
        Assert.False(await db.MaterialSpecifications.AnyAsync(spec => !spec.IsVerified));
    }

    [Fact]
    public async Task Taking_a_limit_away_is_a_change_with_its_own_reason()
    {
        Grant();
        await Service.Save(form, Change(assay, 0, null, On(result, Range())), user);
        Assert.Equal("TemplateLimit.Reason", Code(await Service.Save(form, Change(assay, 1, "short"), user)));
        Assert.True((await Service.Save(form, Change(assay, 1, "Assay is no longer tested here"), user)).IsSuccess);
        Assert.Empty(Assert.Single((await Service.Get(form)).Value.Sections).Limits);
        Assert.Equal(2, db.FormSectionLimitRevisions.Count());
    }

    [Fact]
    public async Task A_change_made_from_an_old_revision_is_refused()
    {
        Grant();
        await Service.Save(form, Change(assay, 0, null, On(result, Range())), user);
        Assert.Equal("TemplateLimit.Changed", Code(await Service.Save(form, Change(assay, 0, Why, On(result, Range(90))), user)));
    }

    [Fact]
    public async Task One_bad_test_saves_none_of_them()
    {
        Grant();
        var request = Change(assay, 0, null, On(result, Range()));
        request.Sections.Add(new() { FormSectionId = look, Limits = [On(seen, Range())] });
        Assert.Equal("TemplateLimit.Invalid", Code(await Service.Save(form, request, user)));
        Assert.Empty(db.FormSectionLimitRevisions);
    }

    [Fact]
    public async Task Limits_that_could_not_judge_a_result_are_refused_and_name_the_test()
    {
        Grant();
        async Task Refused(string message, Guid section, params FormSectionLimit[] limits)
        {
            var refused = await Service.Save(form, Change(section, 0, null, limits), user);
            Assert.Equal("TemplateLimit.Invalid", Code(refused));
            Assert.Contains(message, refused.Errors[0].Description);
        }
        await Refused("Assay: Enter the lowest and the highest value.", assay, On(result, Range() with { Maximum = null }));
        await Refused("Choose the question of this test", assay, On(seen, Range()));
        await Refused("cannot check the answer", assay, On(signed, Range()));
        await Refused("cannot check the answer", look, On(seen, Range()));
        await Refused("\"White\" is not one of the answers", look, On(seen, new() { Kind = AcceptanceRuleKind.ExpectedAnswer, ExpectedAnswers = ["White"] }));
        await Refused("Two limits of the same kind", assay, On(result, Range()), On(result, Range(90)));
        Assert.True((await Service.Save(form, Change(look, 0, null, On(seen, new() { Kind = AcceptanceRuleKind.ExpectedAnswer, ExpectedAnswers = ["Complies"], FailingAnswers = ["Do not Comply"] })), user)).IsSuccess);
        Assert.Equal("TemplateLimit.Test", Code(await Service.Save(form, Change(Guid.NewGuid(), 0, null), user)));
    }

    [Fact]
    public async Task The_question_under_a_limit_cannot_be_swapped_for_another()
    {
        Grant();
        await Service.Save(form, Change(assay, 0, null, On(result, Range())), user);
        var other = new Question { Id = Guid.NewGuid(), Label = "Other", Type = QuestionType.ShortAnswer };
        db.Questions.Add(other);
        await db.SaveChangesAsync();
        var mapper = new MapperConfiguration(cfg => cfg.CreateMap<UpdateFormFieldRequest, FormField>()).CreateMapper();
        var repository = new FormRepository(db, mapper, null!, null!, null!);
        Assert.Equal("FormField.Limit", Code(await repository.UpdateFormField(result, new() { QuestionId = other.Id }, user)));
    }
}
