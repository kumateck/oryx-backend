namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for the facts kept from daily work. Used by the AddFinanceDailyWork migration: change a rule with a new
/// migration, never by editing this text after release. None of them can refuse the save of a daily record: they look only at
/// changes made afterwards.
/// </summary>
public static class FinanceDailySchema
{
    private static readonly string[] Kept = ["FinanceDailyLinks", "FinanceDailyFacts", "FinanceBatchHours", "FinanceDailyChecks"];

    public static string Up => """
        CREATE FUNCTION finance_daily_fact_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF (to_jsonb(NEW) - ARRAY['Status', 'Reason', 'Attempts', 'NextAttemptAt', 'Facts', 'SettledAt', 'SettledById'])
                IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['Status', 'Reason', 'Attempts', 'NextAttemptAt', 'Facts', 'SettledAt', 'SettledById']) THEN
                RAISE EXCEPTION 'What daily work said to finance cannot change.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_daily_link_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF OLD."SwitchedOffAt" IS NOT NULL OR (to_jsonb(NEW) - ARRAY['SwitchedOffAt', 'SwitchedOffById', 'SwitchOffReason']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['SwitchedOffAt', 'SwitchedOffById', 'SwitchOffReason']) THEN
                RAISE EXCEPTION 'A connection to daily work cannot change. Switch it off and on again.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_batch_hours_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'New batch hours must wait for approval.' USING ERRCODE = 'FL001'; END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR (to_jsonb(NEW) - ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']) THEN
                RAISE EXCEPTION 'Batch hours cannot change. Reject them or enter new ones.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById" AND finance_ledger_second_person(NEW."CompanyId", 'approval.batch-hours', NEW."CreatedAt")) THEN
                RAISE EXCEPTION 'Another person must approve batch hours.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_daily_fact_guard BEFORE UPDATE ON "FinanceDailyFacts" FOR EACH ROW EXECUTE FUNCTION finance_daily_fact_guard();
        CREATE TRIGGER finance_daily_link_guard BEFORE UPDATE ON "FinanceDailyLinks" FOR EACH ROW EXECUTE FUNCTION finance_daily_link_guard();
        CREATE TRIGGER finance_batch_hours_guard BEFORE INSERT OR UPDATE ON "FinanceBatchHours" FOR EACH ROW EXECUTE FUNCTION finance_batch_hours_guard();
        CREATE TRIGGER finance_daily_check_fixed BEFORE UPDATE ON "FinanceDailyChecks" FOR EACH ROW EXECUTE FUNCTION finance_ledger_stock_fixed();
        """ + string.Concat(Kept.Select(table => $"""

        CREATE TRIGGER finance_daily_delete BEFORE DELETE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_daily_keep BEFORE TRUNCATE ON "{table}" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """));

    /// <summary>Run after the tables are dropped, which takes their triggers along.</summary>
    public const string Down = """
        DROP FUNCTION finance_daily_fact_guard();
        DROP FUNCTION finance_daily_link_guard();
        DROP FUNCTION finance_batch_hours_guard();
        """;
}
