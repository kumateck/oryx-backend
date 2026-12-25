using APP.Services.Attendance;
using APP.Utils;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>The hours worked per site, month and group of workers. Without them no injury rate can be given.</summary>
public sealed class EhsHoursBook(ApplicationDbContext db)
{
    private const decimal MostPerPerson = 744;
    private static readonly Error WrongMonth = Error.Validation("Ehs.Month", "Choose a month from 2000 up to the current one.");

    public async Task<Result<EhsHoursYearDto>> Year(int year)
    {
        if (year is < 2000 or > 2100) return WrongMonth;
        var (first, next) = (First(year, 1), First(year + 1, 1));
        var hours = await db.EhsHours.AsNoTracking().Where(item => item.Month >= first && item.Month < next).Select(item => new
        {
            item.Month, item.SiteId, Site = item.Site.Name, item.Workers, item.Hours, item.People, item.Note, item.Version,
        }).ToListAsync();
        return new EhsHoursYearDto
        {
            Year = year,
            Hours = hours.OrderBy(item => item.Month).ThenBy(item => item.Site).ThenBy(item => item.Workers).Select(item => new EhsHoursDto
            {
                Year = year, Month = item.Month.Month, SiteId = item.SiteId, Site = item.Site, Workers = item.Workers,
                Hours = item.Hours, People = item.People, Note = item.Note, Version = item.Version,
            }).ToList(),
            Sites = await db.Sites.AsNoTracking().OrderBy(item => item.Name).Select(item => new EhsChoiceDto { Id = item.Id, Name = item.Name }).ToListAsync(),
        };
    }

    public Task<Result<int>> Save(SaveEhsHoursRequest request, Guid actor) => EhsWork.Write<int>(db, "hours", PermissionKeys.CanRecordEhsHours, actor, async _ =>
    {
        if (!IsPast(request.Year, request.Month)) return WrongMonth;
        if (!Enum.IsDefined(request.Workers)) return Error.Validation("Ehs.Workers", "Choose employees or contractors.");
        if (request.People is < 0 or > 1_000_000) return Error.Validation("Ehs.HoursPeople", "Enter how many people worked, 0 or more.");
        // More than every hour of the month for each person is a typing mistake, and would make the rates look too good.
        if (request.Hours < 0 || request.Hours > request.People * MostPerPerson) return Error.Validation("Ehs.HoursWorked", $"Enter the hours of all these people together, at most {MostPerPerson:0} for each person.");
        if (request.Note?.Length > 500) return Error.Validation("Ehs.TooLong", "Keep the note to 500 characters or fewer.");
        var month = First(request.Year, request.Month);
        var row = await db.EhsHours.FirstOrDefaultAsync(item => item.Month == month && item.SiteId == request.SiteId && item.Workers == request.Workers);
        if ((row?.Version ?? 0) != request.Version) return EhsWork.Changed;
        if (row is null)
        {
            if (!await db.Sites.AnyAsync(item => item.Id == request.SiteId)) return Error.Validation("Ehs.Site", "Choose a site from the list.");
            db.EhsHours.Add(row = new EhsHours { Id = Guid.NewGuid(), Month = month, SiteId = request.SiteId, Workers = request.Workers });
        }
        (row.Hours, row.People, row.Note) = (request.Hours, request.People, string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim());
        row.Version++;
        await db.SaveChangesAsync();
        return row.Version;
    });

    /// <summary>What attendance recorded for a month, to help fill in the employees. It saves nothing.</summary>
    public async Task<Result<EhsClockedHoursDto>> Clocked(int year, int month)
    {
        if (!IsPast(year, month)) return WrongMonth;
        var first = First(year, month);
        var book = await AttendanceBook.Load(db, first, first.AddMonths(1).AddDays(-1), DateTime.UtcNow);
        var worked = book.Days.Where(day => day.WorkedHours > 0).ToList();
        return new EhsClockedHoursDto
        {
            Hours = Math.Round((decimal)worked.Sum(day => day.WorkedHours), 2), People = worked.Select(day => day.StaffNumber).Distinct().Count(),
            DaysWithMissingPunch = book.Days.Count(day => day.Status == AttendanceDayStatus.MissingPunch), DaysNotUploaded = book.NotUploaded.Count,
        };
    }

    private static bool IsPast(int year, int month) => year is >= 2000 and <= 2100 && month is >= 1 and <= 12 && First(year, month) <= DateTime.UtcNow;

    private static DateTime First(int year, int month) => new(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
}
