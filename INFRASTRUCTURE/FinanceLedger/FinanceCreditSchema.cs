namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for credit limits, collections and losses on customers. Used by the AddFinanceCreditCollections migration: change a
/// rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceCreditSchema
{
    private const string Decision = "'Status', 'DecidedAt', 'DecidedById', 'DecisionReason'";

    /// <summary>Each table, the columns that may change, and whether another person must always decide it.</summary>
    private static readonly (string Table, string Changes, bool TwoPeople)[] Tables =
    [
        ("FinanceCreditRules", Decision, true), ("FinanceLossRates", Decision, true), ("FinanceCreditLimits", Decision, true),
        ("FinanceLossRuns", $"{Decision}, 'EventId'", true), ("FinanceWriteOffs", $"{Decision}, 'EventId'", true), ("FinanceWriteOffRecoveries", $"{Decision}, 'EventId'", true),
        ("FinanceCreditReleases", $"{Decision}, 'EndedAt', 'EndedById', 'EndReason'", false),
        ("FinanceCreditChecks", null, false),
        ("FinanceReminders", "'Status', 'SentOn', 'SentHow', 'ClosedAt', 'ClosedById', 'CancelReason'", false),
        ("FinanceCollectionNotes", "'CancelledAt', 'CancelledById', 'CancelReason'", false),
        ("FinanceDisputes", "'OwnerId', 'Version', 'Status', 'Outcome', 'OutcomeText', 'SettledOn', 'SettledAt', 'SettledById'", false),
    ];

    public static string Up => """
        -- The records name a customer, an invoice and a fact of their own company, and what is approved has its fact.
        CREATE FUNCTION finance_ledger_credit_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE
            said jsonb := to_jsonb(NEW);
        BEGIN
            IF (said ->> 'PartyId') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceParties" WHERE "Id" = (said ->> 'PartyId')::uuid AND "CompanyId" = NEW."CompanyId") THEN
                RAISE EXCEPTION 'The customer belongs to another company.' USING ERRCODE = 'FL001';
            END IF;
            IF (said ->> 'EntryLineId') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceEntryLines" line JOIN "FinanceEntries" entry ON entry."Id" = line."EntryId" JOIN "FinanceAccounts" account ON account."Id" = line."AccountId"
                WHERE line."Id" = (said ->> 'EntryLineId')::uuid AND entry."CompanyId" = NEW."CompanyId" AND entry."Status" = 1 AND account."Control" = 1 AND line."Debit" > 0
                    AND line."PartyId" = (said ->> 'PartyId')::uuid AND line."CurrencyId" = (said ->> 'CurrencyId')::uuid AND line."CurrencyAmount" >= (said ->> 'Amount')::numeric) THEN
                RAISE EXCEPTION 'This is not an invoice of this customer, or it is not that large.' USING ERRCODE = 'FL001';
            END IF;
            IF (said ->> 'RatesId') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceLossRates" WHERE "Id" = (said ->> 'RatesId')::uuid AND "CompanyId" = NEW."CompanyId" AND "Status" = 1) THEN
                RAISE EXCEPTION 'Expected losses need approved rates of the same company.' USING ERRCODE = 'FL001';
            END IF;
            IF TG_TABLE_NAME = 'FinanceWriteOffRecoveries' THEN
                -- Two recoveries at the same moment wait for each other, so together they cannot take back more than was written off.
                PERFORM 1 FROM "FinanceWriteOffs" WHERE "Id" = NEW."WriteOffId" FOR UPDATE;
                IF NEW."Status" <> 2 AND NOT EXISTS (SELECT 1 FROM "FinanceWriteOffs" lost WHERE lost."Id" = NEW."WriteOffId" AND lost."CompanyId" = NEW."CompanyId" AND lost."Status" = 1 AND lost."Date" <= NEW."Date"
                    AND lost."Amount" >= NEW."Amount" + coalesce((SELECT sum("Amount") FROM "FinanceWriteOffRecoveries" WHERE "WriteOffId" = NEW."WriteOffId" AND "Id" <> NEW."Id" AND "Status" <> 2), 0)) THEN
                    RAISE EXCEPTION 'More cannot come back than was written off.' USING ERRCODE = 'FL001';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_credit_fact() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE
            kind int := CASE TG_TABLE_NAME WHEN 'FinanceLossRuns' THEN 140 WHEN 'FinanceWriteOffs' THEN 141 ELSE 142 END;
        BEGIN
            IF NEW."Status" <> 1 AND NEW."EventId" IS NOT NULL THEN
                RAISE EXCEPTION 'Only an approved record has a fact.' USING ERRCODE = 'FL001';
            END IF;
            IF TG_OP = 'UPDATE' AND OLD."Status" <> 0 AND NEW."EventId" IS DISTINCT FROM OLD."EventId" THEN
                RAISE EXCEPTION 'The fact of a decided record cannot change.' USING ERRCODE = 'FL001';
            END IF;
            -- An allowance that already holds what is needed has nothing to post.
            IF NEW."Status" = 1 AND NEW."EventId" IS NULL AND NOT (TG_TABLE_NAME = 'FinanceLossRuns' AND to_jsonb(NEW) -> 'Needed' = to_jsonb(NEW) -> 'Held') THEN
                RAISE EXCEPTION 'The approval must record its fact.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."EventId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceEvents" WHERE "Id" = NEW."EventId" AND "CompanyId" = NEW."CompanyId" AND "Type" = kind AND "Date" = NEW."Date") THEN
                RAISE EXCEPTION 'The fact belongs to something else.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_credit_release_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 OR NEW."EndedAt" IS NOT NULL OR btrim(NEW."Reason") = '' THEN RAISE EXCEPTION 'A release has a reason and waits for approval.' USING ERRCODE = 'FL001'; END IF;
                RETURN NEW;
            END IF;
            IF NEW."Status" = OLD."Status" THEN
                IF (NEW."DecidedAt", NEW."DecidedById", NEW."DecisionReason") IS DISTINCT FROM (OLD."DecidedAt", OLD."DecidedById", OLD."DecisionReason") THEN
                    RAISE EXCEPTION 'A decision cannot change.' USING ERRCODE = 'FL001';
                END IF;
                IF OLD."EndedAt" IS NOT NULL OR OLD."Status" <> 1 OR NEW."EndedAt" IS NULL OR NEW."EndedById" IS NULL OR btrim(coalesce(NEW."EndReason", '')) = '' THEN
                    RAISE EXCEPTION 'Only a release in use can be ended, once, with a reason.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR NEW."DecidedById" IS NULL OR NEW."DecidedAt" IS NULL OR NEW."EndedAt" IS NOT NULL THEN RAISE EXCEPTION 'This is already decided, or the decision names no person.' USING ERRCODE = 'FL001'; END IF;
            IF NEW."Status" = 1 AND NEW."DecidedById" = NEW."CreatedById" AND finance_ledger_second_person(NEW."CompanyId", 'approval.credit-release', NEW."CreatedAt") THEN
                RAISE EXCEPTION 'Another person must approve this.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- Deliveries name no company, so only one company may check them.
        CREATE FUNCTION finance_ledger_credit_one_company() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            PERFORM pg_advisory_xact_lock(hashtextextended('finance-ledger:credit-rule', 0));
            IF EXISTS (SELECT 1 FROM (SELECT DISTINCT ON ("CompanyId") "CompanyId", "Action" FROM "FinanceCreditRules" WHERE "Status" = 1 AND "CompanyId" <> NEW."CompanyId"
                ORDER BY "CompanyId", "FromDate" DESC, "DecidedAt" DESC) last WHERE last."Action" <> 0) THEN
                RAISE EXCEPTION 'Another company already checks deliveries.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- Reminders, promises and disputes are closed once and then stay.
        CREATE FUNCTION finance_ledger_collection_closed() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE
            was jsonb := to_jsonb(OLD);
        BEGIN
            IF (was ->> 'Status') <> '0' OR (was ->> 'CancelledAt') IS NOT NULL THEN
                RAISE EXCEPTION 'This is closed already.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_creditrules_company BEFORE UPDATE ON "FinanceCreditRules" FOR EACH ROW WHEN (NEW."Status" = 1 AND OLD."Status" = 0 AND NEW."Action" <> 0) EXECUTE FUNCTION finance_ledger_credit_one_company();
        CREATE TRIGGER finance_creditreleases_people BEFORE INSERT OR UPDATE ON "FinanceCreditReleases" FOR EACH ROW EXECUTE FUNCTION finance_ledger_credit_release_guard();
        CREATE TRIGGER finance_reminderlevels_delete BEFORE DELETE OR TRUNCATE ON "FinanceReminderLevels" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();

        """ + string.Concat(Tables.Select(Guards))
        + string.Concat(new[] { "FinanceCreditLimits", "FinanceCreditReleases", "FinanceCreditChecks", "FinanceReminders", "FinanceCollectionNotes", "FinanceDisputes", "FinanceLossRuns", "FinanceWriteOffs", "FinanceWriteOffRecoveries" }
            .Select(table => $"CREATE TRIGGER {Name(table)}_guard BEFORE INSERT OR UPDATE ON \"{table}\" FOR EACH ROW EXECUTE FUNCTION finance_ledger_credit_guard();\n"))
        + string.Concat(new[] { "FinanceLossRuns", "FinanceWriteOffs", "FinanceWriteOffRecoveries" }.Select(table => $"CREATE TRIGGER {Name(table)}_fact BEFORE INSERT OR UPDATE ON \"{table}\" FOR EACH ROW EXECUTE FUNCTION finance_ledger_credit_fact();\n"))
        + string.Concat(new[] { "FinanceReminders", "FinanceCollectionNotes", "FinanceDisputes" }.Select(table => $"CREATE TRIGGER {Name(table)}_closed BEFORE UPDATE ON \"{table}\" FOR EACH ROW EXECUTE FUNCTION finance_ledger_collection_closed();\n"));

    private static string Name(string table) => $"finance_{table.ToLowerInvariant()["finance".Length..]}";

    private static string Guards((string Table, string Changes, bool TwoPeople) rule) => $"""
        CREATE TRIGGER {Name(rule.Table)}_fixed BEFORE UPDATE ON "{rule.Table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_bank_fixed({rule.Changes});
        CREATE TRIGGER {Name(rule.Table)}_delete BEFORE DELETE ON "{rule.Table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER {Name(rule.Table)}_keep BEFORE TRUNCATE ON "{rule.Table}" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        {(rule.TwoPeople ? $"CREATE TRIGGER {Name(rule.Table)}_people BEFORE INSERT OR UPDATE ON \"{rule.Table}\" FOR EACH ROW EXECUTE FUNCTION finance_ledger_two_people();" : "")}

        """;

    /// <summary>Run before the new tables are dropped. Dropping a function drops the triggers that use it; the others go with their tables.</summary>
    public const string Down = """
        DROP FUNCTION finance_ledger_credit_guard() CASCADE;
        DROP FUNCTION finance_ledger_credit_fact() CASCADE;
        DROP FUNCTION finance_ledger_credit_release_guard() CASCADE;
        DROP FUNCTION finance_ledger_credit_one_company() CASCADE;
        DROP FUNCTION finance_ledger_collection_closed() CASCADE;
        """;
}
