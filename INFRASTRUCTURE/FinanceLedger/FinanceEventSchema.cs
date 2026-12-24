namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for facts and posting rules, and what they change in the ledger's own rules. Used by the
/// AddFinanceEvents migration: change a rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceEventSchema
{
    private static string Functions => FinanceLedgerSchema.Up[..FinanceLedgerSchema.Up.IndexOf("CREATE TRIGGER", StringComparison.Ordinal)].Replace("CREATE FUNCTION", "CREATE OR REPLACE FUNCTION");

    private static string With(this string text, string old, string changed) =>
        text.Split(old).Length == 2 ? text.Replace(old, changed) : throw new InvalidOperationException($"The ledger rule to change was not found once: {old}");

    /// <summary>The ledger's functions, with an entry written from a fact and the sample rates of a practice company added.</summary>
    private static string Changed => Functions
        .With("""
                IF NEW."DecidedById" IS NULL OR NEW."DecidedAt" IS NULL THEN
            """, """
                IF (NEW."EventId", NEW."RuleId") IS DISTINCT FROM (OLD."EventId", OLD."RuleId") THEN
                    RAISE EXCEPTION 'An entry waiting for approval can only be approved or rejected.' USING ERRCODE = 'FL001';
                END IF;
                IF NEW."EventId" IS NOT NULL AND NOT EXISTS (
                    SELECT 1 FROM "FinanceEvents" fact JOIN "FinancePostingRules" rule ON rule."Id" = NEW."RuleId"
                    WHERE fact."Id" = NEW."EventId" AND fact."CompanyId" = NEW."CompanyId" AND fact."Status" = 0 AND fact."Date" = NEW."Date"
                        AND rule."CompanyId" = NEW."CompanyId" AND rule."Type" = fact."Type" AND rule."Status" = 1 AND rule."FromDate" <= NEW."Date") THEN
                    RAISE EXCEPTION 'An entry from a fact needs a waiting fact and an approved rule of its own company.' USING ERRCODE = 'FL001';
                END IF;
                -- The approved rule stands in for the second person when ORYX writes the entry.
                IF (NEW."DecidedById" IS NULL AND NEW."EventId" IS NULL) OR NEW."DecidedAt" IS NULL THEN
            """)
        .With("""
            IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'A new rate must wait for approval.'
            """, """
            IF NEW."Status" <> 0 AND NOT (NEW."IsSample" AND NEW."Status" = 1 AND EXISTS (SELECT 1 FROM "FinanceCompanies" WHERE "Id" = NEW."CompanyId" AND "Kind" = 0)) THEN RAISE EXCEPTION 'A new rate must wait for approval.'
            """)
        .With("""
            NEW."Source", NEW."CreatedById")
            """, """
            NEW."Source", NEW."CreatedById", NEW."IsSample")
            """)
        .With("""
            OLD."Source", OLD."CreatedById")
            """, """
            OLD."Source", OLD."CreatedById", OLD."IsSample")
            """);

    public static string Up => Changed + """

        CREATE FUNCTION finance_ledger_keep() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE company uuid;
        BEGIN
            IF TG_TABLE_NAME = 'FinanceEntryLines' THEN
                SELECT "CompanyId" INTO company FROM "FinanceEntries" WHERE "Id" = OLD."EntryId";
            ELSE
                company := (to_jsonb(OLD) ->> 'CompanyId')::uuid;
            END IF;
            -- Only a reset of this very practice company, in this transaction, may remove its rows.
            IF current_setting('oryx.finance_reset', true) IS DISTINCT FROM company::text
                OR NOT EXISTS (SELECT 1 FROM "FinanceCompanies" WHERE "Id" = company AND "Kind" = 0) THEN
                RAISE EXCEPTION 'Finance ledger records are never deleted.' USING ERRCODE = 'FL001';
            END IF;
            RETURN OLD;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_event_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'A new fact must wait to be posted.' USING ERRCODE = 'FL001'; END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" = 1 THEN RAISE EXCEPTION 'A posted fact cannot change.' USING ERRCODE = 'FL001'; END IF;
            IF (NEW."Id", NEW."CompanyId", NEW."Type", NEW."SourceKey", NEW."EffectKey", NEW."Date", NEW."Description", NEW."Amounts", NEW."CreatedAt", NEW."CreatedById")
                IS DISTINCT FROM (OLD."Id", OLD."CompanyId", OLD."Type", OLD."SourceKey", OLD."EffectKey", OLD."Date", OLD."Description", OLD."Amounts", OLD."CreatedAt", OLD."CreatedById")
                OR NEW."Reference" IS DISTINCT FROM OLD."Reference" THEN
                RAISE EXCEPTION 'What a fact says cannot change.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 1 AND NOT EXISTS (SELECT 1 FROM "FinanceEntries" WHERE "EventId" = NEW."Id" AND "Status" = 1) THEN
                RAISE EXCEPTION 'A posted fact needs its posted entry.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 2 AND (NEW."DismissedById" IS NULL OR NEW."DismissedAt" IS NULL OR coalesce(btrim(NEW."DismissReason"), '') = '') THEN
                RAISE EXCEPTION 'Setting a fact aside needs a person and a reason.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_rule_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 AND NOT (NEW."Pack" IS NOT NULL AND NEW."Status" = 1 AND EXISTS (SELECT 1 FROM "FinanceCompanies" WHERE "Id" = NEW."CompanyId" AND "Kind" = 0)) THEN
                    RAISE EXCEPTION 'A new posting rule must wait for approval.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR (NEW."Id", NEW."CompanyId", NEW."Type", NEW."Version", NEW."FromDate", NEW."Lines", NEW."CreatedAt", NEW."CreatedById")
                IS DISTINCT FROM (OLD."Id", OLD."CompanyId", OLD."Type", OLD."Version", OLD."FromDate", OLD."Lines", OLD."CreatedAt", OLD."CreatedById")
                OR NEW."DifferenceRole" IS DISTINCT FROM OLD."DifferenceRole" OR NEW."Pack" IS DISTINCT FROM OLD."Pack" THEN
                RAISE EXCEPTION 'A posting rule cannot change. Prepare its next version.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById") THEN
                RAISE EXCEPTION 'Another person must approve a posting rule.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_event_guard BEFORE INSERT OR UPDATE ON "FinanceEvents" FOR EACH ROW EXECUTE FUNCTION finance_ledger_event_guard();
        CREATE TRIGGER finance_rule_guard BEFORE INSERT OR UPDATE ON "FinancePostingRules" FOR EACH ROW EXECUTE FUNCTION finance_ledger_rule_guard();
        CREATE TRIGGER finance_rule_keep BEFORE DELETE OR TRUNCATE ON "FinancePostingRules" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_event_keep BEFORE TRUNCATE ON "FinanceEvents" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_event_delete BEFORE DELETE ON "FinanceEvents" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();

        DROP TRIGGER finance_entry_keep ON "FinanceEntries";
        DROP TRIGGER finance_line_keep ON "FinanceEntryLines";
        DROP TRIGGER finance_rate_keep ON "FinanceRates";
        CREATE TRIGGER finance_entry_keep BEFORE TRUNCATE ON "FinanceEntries" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_line_keep BEFORE TRUNCATE ON "FinanceEntryLines" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_rate_keep BEFORE TRUNCATE ON "FinanceRates" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_entry_delete BEFORE DELETE ON "FinanceEntries" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_line_delete BEFORE DELETE ON "FinanceEntryLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_rate_delete BEFORE DELETE ON "FinanceRates" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        """;

    /// <summary>Puts the earlier rules back. Run after the new tables and columns are dropped.</summary>
    public static string Down => Functions + """

        DROP TRIGGER finance_entry_delete ON "FinanceEntries";
        DROP TRIGGER finance_line_delete ON "FinanceEntryLines";
        DROP TRIGGER finance_rate_delete ON "FinanceRates";
        DROP TRIGGER finance_entry_keep ON "FinanceEntries";
        DROP TRIGGER finance_line_keep ON "FinanceEntryLines";
        DROP TRIGGER finance_rate_keep ON "FinanceRates";
        CREATE TRIGGER finance_entry_keep BEFORE DELETE OR TRUNCATE ON "FinanceEntries" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_line_keep BEFORE DELETE OR TRUNCATE ON "FinanceEntryLines" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_rate_keep BEFORE DELETE OR TRUNCATE ON "FinanceRates" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        DROP FUNCTION finance_ledger_keep();
        DROP FUNCTION finance_ledger_event_guard();
        DROP FUNCTION finance_ledger_rule_guard();
        """;
}
