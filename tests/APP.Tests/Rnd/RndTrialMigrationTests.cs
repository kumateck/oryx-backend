using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Rnd;

/// <summary>Upgrading a database that already has R&amp;D rows and roles, rolling it back, and upgrading again.</summary>
public class RndTrialMigrationTests
{
    private const string Before = "20261213090000_UnlockAlertRulesPeopleCreated";

    [RndDatabaseFact]
    public async Task Existing_roles_and_rows_survive_upgrade_rollback_and_upgrade()
    {
        var builder = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ORYX_ISSUE_REPAIR_TEST_CONNECTION"));
        Assert.Contains(builder.Host, new[] { "localhost", "127.0.0.1", "::1", "/tmp" });
        var admin = builder.ConnectionString;
        builder.Database = "oryx_rnd_migration_test_" + Guid.NewGuid().ToString("N");
        await Run(admin, $"CREATE DATABASE \"{builder.Database}\"");
        try
        {
            await using var db = new ApplicationDbContext(
                new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(builder.ConnectionString).Options, new Nobody());
            db.Database.SetCommandTimeout(600);
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(Before);
            // Foreign keys are irrelevant here; what matters is repeated versions and codes, which old code could create.
            await Run(builder.ConnectionString, """
                SET session_replication_role = replica;
                INSERT INTO "RndFormulations" ("Id", "RndProjectId", "Version", "Status", "Approved", "CreatedAt") VALUES
                  ('00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-0000000000aa', 1, 2, true, now() - interval '2 days'),
                  ('00000000-0000-0000-0000-000000000002', '00000000-0000-0000-0000-0000000000aa', 1, 0, false, now()),
                  ('00000000-0000-0000-0000-000000000003', '00000000-0000-0000-0000-0000000000bb', 4, 0, false, now());
                INSERT INTO "RndTrialBatches" ("Id", "RndProjectId", "RndFormulationId", "BatchCode", "ScaleType", "BatchSize", "Status", "CreatedAt") VALUES
                  ('00000000-0000-0000-0000-0000000000f1', '00000000-0000-0000-0000-0000000000aa', '00000000-0000-0000-0000-000000000001', 'TRB-2026-0001', 0, 1, 2, now() - interval '1 day'),
                  (gen_random_uuid(), '00000000-0000-0000-0000-0000000000aa', '00000000-0000-0000-0000-000000000001', 'TRB-2026-0001', 0, 1, 0, now());
                INSERT INTO "RndProjects" ("Id", "Code", "Title", "Status", "Approved", "CreatedAt", "DepartmentId", "RequestedById") VALUES
                  ('00000000-0000-0000-0000-0000000000aa', 'RND-2026-0001', 'One', 5, true, now() - interval '1 day', gen_random_uuid(), gen_random_uuid()),
                  (gen_random_uuid(), 'RND-2026-0001', 'Two', 0, false, now(), gen_random_uuid(), gen_random_uuid());
                INSERT INTO "RndStabilityStudies" ("Id", "RndProjectId", "RndTrialBatchId", "RndStabilityChamberId", "StartDate", "Status", "CreatedAt") VALUES
                  ('00000000-0000-0000-0000-0000000000ee', '00000000-0000-0000-0000-0000000000aa', '00000000-0000-0000-0000-0000000000f1', '00000000-0000-0000-0000-0000000000f2', now(), 0, now());
                INSERT INTO "RndStabilityChambers" ("Id", "Code", "Name", "TargetTemperature", "CreatedAt") VALUES ('00000000-0000-0000-0000-0000000000f2', 'CH-1', 'Chamber', 30, now());
                INSERT INTO "roles" ("Id", "Name", "CreatedAt", "Type", "IsManager") VALUES ('00000000-0000-0000-0000-0000000000cc', 'R&D', now(), 0, false), ('00000000-0000-0000-0000-0000000000dd', 'Stores', now(), 0, false);
                INSERT INTO "roleclaims" ("Id", "RoleId", "ClaimType", "ClaimValue") VALUES (900001, '00000000-0000-0000-0000-0000000000cc', 'permission', 'CanEditRndTrialBatch');
                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type") VALUES (gen_random_uuid(), 'CanEditRndTrialBatch', 900001, 'Access');
                """);

            for (var pass = 0; pass < 2; pass++)
            {
                await migrator.MigrateAsync();
                Assert.Equal([1, 2, 4], await db.RndFormulations.OrderBy(item => item.Version).Select(item => item.Version).ToListAsync());
                Assert.Equal(["TRB-2026-0001", "TRB-2026-0001-2"], await db.RndTrialBatches.OrderBy(item => item.BatchCode).Select(item => item.BatchCode).ToListAsync());
                var granted = await db.RoleClaims.Where(item => item.RoleId == Guid.Parse("00000000-0000-0000-0000-0000000000cc")).Select(item => item.ClaimValue).ToListAsync();
                Assert.Equal(33, granted.Count);
                Assert.Contains("CanStartRndTrial", granted);
                Assert.DoesNotContain("CanDecideRndTestRequest", granted);
                Assert.DoesNotContain("CanReviewRndTrialRecord", granted);
                Assert.Equal(33, await db.PermissionTypes.CountAsync(item => item.Key.Contains("Rnd")));
                Assert.Empty(await db.RoleClaims.Where(item => item.RoleId == Guid.Parse("00000000-0000-0000-0000-0000000000dd")).ToListAsync());
                Assert.DoesNotContain("CanApproveRndProcedure", granted);
                var projects = await db.RndProjects.OrderBy(item => item.Code).ToListAsync();
                Assert.Equal(["RND-2026-0001", "RND-2026-0001-2"], projects.Select(item => item.Code));
                Assert.Equal(DOMAIN.Entities.RndProjects.RndProjectStatus.InDevelopment, projects[0].StatusBeforeHold);
                Assert.Equal(1L, await Count(builder.ConnectionString, "SELECT count(*) FROM \"RndArchive\" WHERE \"Row\"->>'Id' = '00000000-0000-0000-0000-0000000000ee'"));
                Assert.Empty(await db.RndStabilityStudies.ToListAsync());
                if (pass == 0)
                {
                    await migrator.MigrateAsync(Before);
                    Assert.Equal(1L, await Count(builder.ConnectionString, "SELECT count(*) FROM \"RndStabilityStudies\""));
                }
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await Run(admin, $"DROP DATABASE IF EXISTS \"{builder.Database}\" WITH (FORCE)");
        }
    }

    private static async Task Run(string connection, string sql)
    {
        await using var open = new NpgsqlConnection(connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open) { CommandTimeout = 600 };
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> Count(string connection, string sql)
    {
        await using var open = new NpgsqlConnection(connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open);
        return (long)await command.ExecuteScalarAsync();
    }

    private sealed class Nobody : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }
}
