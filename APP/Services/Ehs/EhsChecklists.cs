using System.Text.Json;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>The checklists inspections and audits are made from. They have keys and tables of their own, because whoever edits a quality form may not change them.</summary>
public sealed class EhsChecklists(ApplicationDbContext db)
{
    private const int MostQuestions = 200, MostOptions = 30, LongestOption = 200;
    private static readonly Error NoChecklist = Error.NotFound("Ehs.Checklist", "The checklist was not found.");
    private static readonly Error SameName = Error.Conflict("Ehs.ChecklistName", "There already is a checklist with that name.");

    public async Task<Result<List<EhsChecklistLineDto>>> List()
    {
        var used = (await db.EhsInspections.IgnoreQueryFilters().Where(item => item.ChecklistId != null).Select(item => item.ChecklistId.Value).Distinct().ToListAsync()).ToHashSet();
        var lines = await db.EhsChecklists.AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new EhsChecklistLineDto { Id = item.Id, Name = item.Name, Active = item.Active, UsedFor = item.UsedFor, QuestionCount = item.Questions.Count, Version = item.Version }).ToListAsync();
        foreach (var line in lines) line.Used = used.Contains(line.Id);
        return lines;
    }

    /// <summary>What a new inspection or audit can be made from.</summary>
    public async Task<Result<List<EhsChoiceDto>>> Choices(EhsInspectionKind kind = EhsInspectionKind.Inspection) => await Usable(db, kind).AsNoTracking().OrderBy(item => item.Name)
        .Select(item => new EhsChoiceDto { Id = item.Id, Name = item.Name }).ToListAsync();

    internal static IQueryable<EhsChecklist> Usable(ApplicationDbContext db, EhsInspectionKind kind)
    {
        var use = kind == EhsInspectionKind.Audit ? EhsChecklistUse.Audits : EhsChecklistUse.Inspections;
        return db.EhsChecklists.Where(item => item.Active && (item.UsedFor == use || item.UsedFor == EhsChecklistUse.Both));
    }

    public async Task<Result<EhsChecklistDto>> Get(Guid id)
    {
        var checklist = await db.EhsChecklists.AsNoTracking().Include(item => item.Questions).FirstOrDefaultAsync(item => item.Id == id);
        if (checklist is null) return NoChecklist;
        return new EhsChecklistDto
        {
            Id = checklist.Id, Name = checklist.Name, Description = checklist.Description, Active = checklist.Active, UsedFor = checklist.UsedFor, QuestionCount = checklist.Questions.Count, Used = await Used(id), Version = checklist.Version,
            Questions = checklist.Questions.OrderBy(item => item.Order).Select(item => new EhsQuestionDto { Id = item.Id, Section = item.Section, Text = item.Text, Type = item.Type, Options = item.Options, Required = item.Required }).ToList(),
        };
    }

    public async Task<Result<List<EhsHistoryDto>>> History(Guid id) => await db.EhsChecklists.AnyAsync(item => item.Id == id)
        ? await EhsReportViews.Lines(db, db.EhsHistory.Where(item => item.ChecklistId == id)) : NoChecklist;

    public Task<Result<Guid>> Add(SaveEhsChecklistRequest request, Guid actor) => EhsWork.Write<Guid>(db, "lists", PermissionKeys.CanCreateEhsChecklist, actor, async _ =>
    {
        if (await Problem(request, null) is { } problem) return problem;
        var checklist = new EhsChecklist { Id = Guid.NewGuid() };
        Fill(checklist, request);
        db.EhsChecklists.Add(checklist);
        db.EhsChecklistQuestions.AddRange(request.Questions.Select((question, place) => Filled(new() { Id = Guid.NewGuid(), ChecklistId = checklist.Id }, question, place)));
        Note(checklist, "Checklist added", null, $"{checklist.Name}; {request.Questions.Count} questions");
        await db.SaveChangesAsync();
        return checklist.Id;
    });

    /// <summary>Changes a checklist. Inspections made from it before keep their own copy of the questions.</summary>
    public Task<Result<Guid>> Save(Guid id, SaveEhsChecklistRequest request, Guid actor) => EhsWork.Write<Guid>(db, id.ToString(), PermissionKeys.CanEditEhsChecklist, actor, async _ =>
    {
        var checklist = await db.EhsChecklists.Include(item => item.Questions).FirstOrDefaultAsync(item => item.Id == id);
        if (checklist is null) return NoChecklist;
        if (checklist.Version != request.Version) return EhsWork.Changed;
        await EhsWork.Lock(db, "lists");
        if (await Problem(request, checklist) is { } problem) return problem;

        foreach (var (field, was, now) in new[] { ("Name", checklist.Name, request.Name.Trim()), ("Description", checklist.Description, EhsReports.Clean(request.Description)), ("Can be used", OnOff(checklist.Active), OnOff(request.Active)), ("Used for", UseNames[checklist.UsedFor], UseNames[request.UsedFor ?? checklist.UsedFor]) })
            if (was != now) Note(checklist, field, was, now);
        Fill(checklist, request);

        var old = checklist.Questions.OrderBy(item => item.Order).ToList();
        var kept = request.Questions.Select(item => item.Id).OfType<Guid>().ToList();
        foreach (var question in old.Where(item => !kept.Contains(item.Id)))
        {
            Note(checklist, "Question removed", Shown(question), null);
            db.EhsChecklistQuestions.Remove(question);
        }
        if (!old.Select(item => item.Id).Where(kept.Contains).SequenceEqual(kept)) Note(checklist, "Order of the questions", null, null);
        for (var place = 0; place < request.Questions.Count; place++)
        {
            var sent = request.Questions[place];
            if (sent.Id is null)
            {
                var added = Filled(new() { Id = Guid.NewGuid(), ChecklistId = id }, sent, place);
                db.EhsChecklistQuestions.Add(added);
                Note(checklist, "Question added", null, Shown(added));
                continue;
            }
            var question = old.Single(item => item.Id == sent.Id);
            var was = Shown(question);
            Filled(question, sent, place);
            if (Shown(question) is var now && was != now) Note(checklist, "Question", was, now);
        }
        checklist.Version++;
        await db.SaveChangesAsync();
        return id;
    });

    /// <summary>Deletes a checklist no inspection was ever made from. A used one can be switched off.</summary>
    public Task<Result<Guid>> Remove(Guid id, int version, Guid actor) => EhsWork.Write<Guid>(db, id.ToString(), PermissionKeys.CanDeleteEhsChecklist, actor, async _ =>
    {
        var checklist = await db.EhsChecklists.Include(item => item.Questions).FirstOrDefaultAsync(item => item.Id == id);
        if (checklist is null) return NoChecklist;
        if (checklist.Version != version) return EhsWork.Changed;
        if (await Used(id)) return Error.Conflict("Ehs.ChecklistUsed", "Inspections or audits were made from this checklist. Switch it off instead.");
        db.EhsChecklistQuestions.RemoveRange(checklist.Questions);
        db.EhsChecklists.Remove(checklist);
        await db.SaveChangesAsync();
        // Afterwards, because removing a record takes it out of the new lines that name it.
        Note(checklist, "Checklist deleted", checklist.Name, null);
        await db.SaveChangesAsync();
        return id;
    });

    internal static bool Chosen(EhsQuestionType type) => type is EhsQuestionType.SingleChoice or EhsQuestionType.Dropdown or EhsQuestionType.Checkbox;
    /// <summary>Whether it is answered with a file instead of a text.</summary>
    internal static bool Filed(EhsQuestionType type) => type is EhsQuestionType.File or EhsQuestionType.Signature;

    private Task<bool> Used(Guid id) => db.EhsInspections.IgnoreQueryFilters().AnyAsync(item => item.ChecklistId == id);

    private async Task<Error> Problem(SaveEhsChecklistRequest request, EhsChecklist checklist)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || EhsReports.TooLong(request.Name, 200)) return Error.Validation("Ehs.ChecklistName", "Give the checklist a name of 200 characters or fewer.");
        if (EhsReports.TooLong(request.Description, 2000)) return Error.Validation("Ehs.Details", "Keep the description to 2000 characters or fewer.");
        if (request.UsedFor is { } use && !Enum.IsDefined(use)) return Error.Validation("Ehs.ChecklistUse", "Say whether it is for inspections, audits or both.");
        if (request.Questions is not { Count: > 0 and <= MostQuestions }) return Error.Validation("Ehs.Questions", $"A checklist has 1 to {MostQuestions} questions.");
        var ids = request.Questions.Select(item => item.Id).OfType<Guid>().ToList();
        if (ids.Distinct().Count() != ids.Count || ids.Any(id => checklist is null || checklist.Questions.All(item => item.Id != id))) return Error.Validation("Ehs.Questions", "One of the questions is not in this checklist. Reload it and try again.");
        for (var place = 0; place < request.Questions.Count; place++)
            if (Problem(request.Questions[place]) is { } problem) return Error.Validation("Ehs.Question", $"Question {place + 1}: {problem}");
        var key = EhsSetup.KeyOf(request.Name);
        var id = checklist?.Id;
        return await db.EhsChecklists.AnyAsync(item => item.NameKey == key && item.Id != id) ? SameName : null;
    }

    private static string Problem(SaveEhsQuestionRequest question)
    {
        if (string.IsNullOrWhiteSpace(question.Text) || EhsReports.TooLong(question.Text, 1000)) return "write it in 1000 characters or fewer.";
        if (EhsReports.TooLong(question.Section, 200)) return "keep the name of its section to 200 characters or fewer.";
        if (!Enum.IsDefined(question.Type)) return "choose how it is answered.";
        var options = Options(question);
        if (!Chosen(question.Type)) return options.Count == 0 ? null : "only a choice, dropdown or checkbox has options.";
        if (options.Count is < 2 or > MostOptions) return $"give 2 to {MostOptions} options.";
        if (options.Any(item => item.Length is 0 or > LongestOption)) return $"write each option in {LongestOption} characters or fewer.";
        if (options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Count) return "each option can be there only once.";
        // Every option can be ticked at once, and the answer must still fit.
        return Together(options).Length > 4000 ? "the options are too long together." : null;
    }

    private static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    /// <summary>Several ticked options as one stored answer.</summary>
    internal static string Together(List<string> options) => JsonSerializer.Serialize(options, Plain);
    internal static List<string> Apart(string answer) => string.IsNullOrEmpty(answer) ? [] : JsonSerializer.Deserialize<List<string>>(answer);

    private static List<string> Options(SaveEhsQuestionRequest question) => (question.Options ?? []).Select(item => item?.Trim() ?? "").ToList();

    private static void Fill(EhsChecklist checklist, SaveEhsChecklistRequest request)
    {
        checklist.Name = request.Name.Trim();
        checklist.NameKey = EhsSetup.KeyOf(request.Name);
        checklist.Description = EhsReports.Clean(request.Description);
        checklist.Active = request.Active;
        checklist.UsedFor = request.UsedFor ?? checklist.UsedFor;
    }

    private static EhsChecklistQuestion Filled(EhsChecklistQuestion question, SaveEhsQuestionRequest sent, int place)
    {
        question.Section = EhsReports.Clean(sent.Section);
        question.Text = sent.Text.Trim();
        question.Type = sent.Type;
        question.Required = sent.Required;
        question.Order = place + 1;
        var options = Options(sent);
        if (!question.Options.SequenceEqual(options)) question.Options = options;
        return question;
    }

    /// <summary>A question as the history shows it, with everything about it that can change.</summary>
    private static string Shown(EhsChecklistQuestion question)
    {
        var text = $"{(question.Section is null ? "" : $"{question.Section}: ")}{question.Text} ({TypeNames[question.Type]}{(question.Required ? ", required" : "")}){(question.Options.Count == 0 ? "" : $" {string.Join(" / ", question.Options)}")}";
        return text.Length > 4000 ? text[..3999] + "…" : text;
    }

    private static readonly Dictionary<EhsQuestionType, string> TypeNames = new()
    {
        [EhsQuestionType.ShortAnswer] = "short answer", [EhsQuestionType.LongAnswer] = "long answer", [EhsQuestionType.Paragraph] = "paragraph", [EhsQuestionType.Date] = "date", [EhsQuestionType.SingleChoice] = "single choice",
        [EhsQuestionType.Dropdown] = "dropdown", [EhsQuestionType.Checkbox] = "checkbox", [EhsQuestionType.File] = "file", [EhsQuestionType.Signature] = "signature", [EhsQuestionType.Compliance] = "compliant or not",
    };

    private static readonly Dictionary<EhsChecklistUse, string> UseNames = new() { [EhsChecklistUse.Inspections] = "Inspections", [EhsChecklistUse.Audits] = "Audits", [EhsChecklistUse.Both] = "Inspections and audits" };

    private static string OnOff(bool value) => value ? "Yes" : "No";

    private void Note(EhsChecklist checklist, string change, string was, string now) =>
        db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), ChecklistId = checklist.Id, Change = change, OldValue = was, NewValue = now });
}
