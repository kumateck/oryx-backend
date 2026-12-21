using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    /// <summary>
    /// Every date column is <c>timestamp with time zone</c>, and Npgsql refuses a <see cref="DateTime"/> that is not UTC.
    /// A day a person picks arrives as <see cref="DateTimeKind.Unspecified"/>; that calendar day and time are kept and marked
    /// UTC. A local time is converted to UTC. Running this over every added or changed entity before saving means no write
    /// path has to remember it.
    /// </summary>
    private void NormaliseDatesToUtc()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            foreach (var property in entry.Properties)
            {
                if (property.CurrentValue is not DateTime value || value.Kind == DateTimeKind.Utc) continue;
                // EF compares dates without their kind, so assigning CurrentValue the same clock time marked UTC is
                // skipped as "unchanged". Write it to the entity itself; EF reads the entity when it builds the command.
                var utc = AsUtc(value);
                if (property.Metadata.PropertyInfo is { CanWrite: true } clr) clr.SetValue(entry.Entity, utc);
                else if (property.Metadata.FieldInfo is { } field) field.SetValue(entry.Entity, utc);
                else property.CurrentValue = utc;
            }
        }
    }

    /// <summary>A date as UTC: unspecified keeps its wall-clock value, local is converted.</summary>
    public static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
