using System.Text.Json;
using API.Dates;
using DOMAIN.Entities.Holidays;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;
using Npgsql;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Dates;

/// <summary>
/// Every date column is timestamptz and Npgsql refuses a DateTime that is not UTC, which is how saving a
/// customer packing list returned 500. Dates are made UTC when a request is read and again before every save.
/// </summary>
public class UtcDateTests
{
    private sealed class NoUser : ICurrentUserService { public Guid? UserId => null; public Guid? DepartmentId => null; public string DepartmentType => ""; }

    private sealed record Body(DateTime Day, DateTime? Optional);

    [Fact]
    public async Task Saving_marks_unspecified_dates_utc_keeping_the_day_and_converts_local_ones()
    {
        await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new NoUser());
        var picked = new Holiday { Id = Guid.NewGuid(), Name = "Picked", Date = new DateTime(2026, 12, 25) };
        var local = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Local);
        var converted = new Holiday { Id = Guid.NewGuid(), Name = "Local", Date = local };
        context.Holidays.AddRange(picked, converted);
        await context.SaveChangesAsync();
        Assert.Equal((DateTimeKind.Utc, new DateTime(2026, 12, 25)), (picked.Date.Kind, DateTime.SpecifyKind(picked.Date, DateTimeKind.Unspecified)));
        Assert.Equal(local.ToUniversalTime(), converted.Date);
        Assert.Equal(DateTimeKind.Utc, converted.Date.Kind);
        // An edit is normalised too.
        picked.Date = new DateTime(2027, 1, 1);
        await context.SaveChangesAsync();
        Assert.Equal(DateTimeKind.Utc, picked.Date.Kind);
    }

    [Fact]
    public void Request_bodies_read_a_plain_day_as_that_utc_day_and_convert_offsets()
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true }; options.Converters.Add(new UtcDateTimeJsonConverter());
        var body = JsonSerializer.Deserialize<Body>("""{"day":"2026-12-20","optional":"2026-12-20T10:00:00+02:00"}""", options)!;
        Assert.Equal(new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc), body.Day);
        Assert.Equal(DateTimeKind.Utc, body.Day.Kind);
        Assert.Equal(new DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc), body.Optional);
        Assert.Null(JsonSerializer.Deserialize<Body>("""{"day":"2026-12-20T00:00:00Z","optional":null}""", options)!.Optional);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Body>("""{"day":"not a date"}""", options));
    }

    [Theory]
    [InlineData("2026-12-20", "2026-12-20T00:00:00Z")]
    [InlineData("2026-12-20T10:00:00+02:00", "2026-12-20T08:00:00Z")]
    public async Task Query_strings_bind_dates_as_utc(string text, string expected)
    {
        var binding = Binding(typeof(DateTime?), text);
        await new UtcDateTimeModelBinder().BindModelAsync(binding);
        var value = Assert.IsType<DateTime>(binding.Result.Model);
        Assert.Equal(DateTimeKind.Utc, value.Kind);
        Assert.Equal(DateTime.Parse(expected).ToUniversalTime(), value);
    }

    [Fact]
    public async Task A_query_string_that_is_not_a_date_is_refused()
    {
        var binding = Binding(typeof(DateTime), "soon");
        await new UtcDateTimeModelBinder().BindModelAsync(binding);
        Assert.False(binding.Result.IsModelSet);
        Assert.False(binding.ModelState.IsValid);
    }

    [Fact]
    public async Task Postgres_accepts_a_picked_day_after_saving()
    {
        var admin = Environment.GetEnvironmentVariable("ORYX_FG_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(admin)) return; // Runs only with a disposable PostgreSQL test connection.
        var name = "oryx_dates_" + Guid.NewGuid().ToString("N");
        await using (var server = new NpgsqlConnection(admin)) { await server.OpenAsync(); await new NpgsqlCommand($"CREATE DATABASE {name}", server).ExecuteNonQueryAsync(); }
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(admin) { Database = name, Pooling = false }.ConnectionString;
            await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new NoUser());
            await context.Database.ExecuteSqlRawAsync("""
                CREATE TABLE "Holidays" ("Id" uuid PRIMARY KEY, "Name" text, "Date" timestamptz NOT NULL, "Description" text,
                  "CreatedAt" timestamptz NOT NULL, "UpdatedAt" timestamptz, "DeletedAt" timestamptz,
                  "CreatedById" uuid, "LastUpdatedById" uuid, "LastDeletedById" uuid);
                """);
            context.Holidays.Add(new Holiday { Id = Guid.NewGuid(), Name = "Picked", Date = new DateTime(2026, 12, 25) });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            Assert.Equal(new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc), (await context.Holidays.SingleAsync()).Date);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var server = new NpgsqlConnection(admin); await server.OpenAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", server).ExecuteNonQueryAsync();
        }
    }

    private static DefaultModelBindingContext Binding(Type type, string text)
    {
        var metadata = new EmptyModelMetadataProvider().GetMetadataForType(type);
        return new DefaultModelBindingContext
        {
            ModelMetadata = metadata, ModelName = "date", ModelState = new ModelStateDictionary(),
            ValueProvider = new QueryStringValueProvider(BindingSource.Query, new Microsoft.AspNetCore.Http.QueryCollection(new Dictionary<string, StringValues> { ["date"] = text }), System.Globalization.CultureInfo.InvariantCulture),
        };
    }
}
