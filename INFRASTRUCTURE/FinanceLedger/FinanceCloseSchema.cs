namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for closing a month, its signatures, reopening and the year transfer. Used by the AddFinanceMonthClose
/// migration: change a rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceCloseSchema
{
    public const string Up = """
        CREATE FUNCTION finance_ledger_close_fixed() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            RAISE EXCEPTION 'A signature or a closing cannot change.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_signature_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE period record;
        BEGIN
            -- Closing the month updates this row, so a signature and a close wait for each other.
            SELECT * INTO period FROM "FinancePeriods" WHERE "Id" = NEW."PeriodId" FOR SHARE;
            IF period."CompanyId" <> NEW."CompanyId" OR period."Status" <> 0 THEN
                RAISE EXCEPTION 'Only a task of an open month can be signed.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Round" <> (SELECT count(*) FROM "FinancePeriodReopenings" WHERE "PeriodId" = NEW."PeriodId" AND "Status" = 1) THEN
                RAISE EXCEPTION 'The month was reopened since. Sign again.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_closing_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE period record;
        BEGIN
            -- Posting and matching hold this row, so everything read below includes what they posted before the close.
            SELECT * INTO period FROM "FinancePeriods" WHERE "Id" = NEW."PeriodId" FOR UPDATE;
            IF period."CompanyId" <> NEW."CompanyId" OR period."Status" <> 0
                OR NEW."Round" <> (SELECT count(*) FROM "FinancePeriodReopenings" WHERE "PeriodId" = NEW."PeriodId" AND "Status" = 1) THEN
                RAISE EXCEPTION 'Only an open month can be closed.' USING ERRCODE = 'FL001';
            END IF;
            IF EXISTS (SELECT 1 FROM "FinanceCloseSignatures" WHERE "PeriodId" = NEW."PeriodId" AND "Round" = NEW."Round" AND "CreatedById" = NEW."CreatedById") THEN
                RAISE EXCEPTION 'Another person must close a month whose tasks you signed.' USING ERRCODE = 'FL001';
            END IF;
            IF EXISTS (SELECT 1 FROM "FinanceEntries" WHERE "CompanyId" = NEW."CompanyId" AND "Status" = 0 AND "Date" <= period."EndDate") THEN
                RAISE EXCEPTION 'An entry of this month still waits for approval.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."LastEntryNumber" <> (SELECT "LastEntryNumber" FROM "FinanceCompanies" WHERE "Id" = NEW."CompanyId") THEN
                RAISE EXCEPTION 'An entry was posted while the month was closing. Try again.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_reopening_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE period record;
        BEGIN
            IF TG_OP = 'INSERT' THEN
                SELECT * INTO period FROM "FinancePeriods" WHERE "Id" = NEW."PeriodId" FOR SHARE;
                IF NEW."Status" <> 0 OR period."CompanyId" <> NEW."CompanyId" OR period."Status" <> 2 OR btrim(NEW."Reason") = '' THEN
                    RAISE EXCEPTION 'A request to reopen names a closed month and a reason, and waits for another person.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR (to_jsonb(NEW) - ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']) THEN
                RAISE EXCEPTION 'A request to reopen can only be approved or rejected, once.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."DecidedById" IS NULL OR NEW."DecidedAt" IS NULL OR NEW."Status" = 1 AND NEW."DecidedById" = NEW."CreatedById" THEN
                RAISE EXCEPTION 'Another person must approve opening a month again.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 2 AND coalesce(btrim(NEW."DecisionReason"), '') = '' THEN
                RAISE EXCEPTION 'Rejecting a request needs a reason.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_period_status_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE closings integer; reopenings integer;
        BEGIN
            -- A reset of this very practice company, in this transaction, opens its months again.
            IF NEW."Status" = 0 AND current_setting('oryx.finance_reset', true) IS NOT DISTINCT FROM NEW."CompanyId"::text
                AND EXISTS (SELECT 1 FROM "FinanceCompanies" WHERE "Id" = NEW."CompanyId" AND "Kind" = 0) THEN
                RETURN NEW;
            END IF;
            SELECT count(*) INTO closings FROM "FinancePeriodClosings" WHERE "PeriodId" = NEW."Id";
            SELECT count(*) INTO reopenings FROM "FinancePeriodReopenings" WHERE "PeriodId" = NEW."Id" AND "Status" = 1;
            IF NEW."Status" = 2 THEN
                IF closings <> reopenings + 1 THEN
                    RAISE EXCEPTION 'A month closes only with the record of its closing.' USING ERRCODE = 'FL001';
                END IF;
                IF EXISTS (SELECT 1 FROM "FinancePeriods" WHERE "CompanyId" = NEW."CompanyId" AND "StartDate" < NEW."StartDate" AND "Status" <> 2) THEN
                    RAISE EXCEPTION 'Months close in order. An earlier one is open.' USING ERRCODE = 'FL001';
                END IF;
            ELSIF NEW."Status" = 0 THEN
                IF closings <> reopenings THEN
                    RAISE EXCEPTION 'A closed month opens only when two people agreed.' USING ERRCODE = 'FL001';
                END IF;
                IF EXISTS (SELECT 1 FROM "FinancePeriods" WHERE "CompanyId" = NEW."CompanyId" AND "StartDate" > NEW."StartDate" AND "Status" = 2) THEN
                    RAISE EXCEPTION 'Only the last closed month can open again.' USING ERRCODE = 'FL001';
                END IF;
            ELSE
                RAISE EXCEPTION 'A month is open or closed.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_period_new() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF NEW."Status" <> 0 OR NEW."EndDate" < NEW."StartDate" OR EXISTS (SELECT 1 FROM "FinancePeriods" WHERE "CompanyId" = NEW."CompanyId"
                AND ("StartDate" <= NEW."EndDate" AND "EndDate" >= NEW."StartDate" OR "Status" <> 0 AND "StartDate" > NEW."StartDate")) THEN
                RAISE EXCEPTION 'A new month is open, overlaps no other and comes after every closed one.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- Runs when the transaction commits: a closing or an approved request without the change of the month is refused.
        CREATE FUNCTION finance_ledger_close_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE closed boolean;
        BEGIN
            SELECT "Status" = 2 INTO closed FROM "FinancePeriods" WHERE "Id" = NEW."PeriodId";
            IF closed IS DISTINCT FROM ((SELECT count(*) FROM "FinancePeriodClosings" WHERE "PeriodId" = NEW."PeriodId")
                > (SELECT count(*) FROM "FinancePeriodReopenings" WHERE "PeriodId" = NEW."PeriodId" AND "Status" = 1)) THEN
                RAISE EXCEPTION 'The month and the record of its closing do not agree.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_entry_kind_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'UPDATE' AND NEW."Kind" IS DISTINCT FROM OLD."Kind" THEN
                RAISE EXCEPTION 'An entry waiting for approval can only be approved or rejected.' USING ERRCODE = 'FL001';
            END IF;
            IF EXISTS (SELECT 1 FROM "FinanceEntries" WHERE "Id" = NEW."ReversesEntryId" AND "Kind" = 1) THEN
                RAISE EXCEPTION 'The profit of a year is not moved back. Prepare its transfer again.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Kind" = 1 THEN
                IF NEW."EventId" IS NOT NULL OR NEW."ReversesEntryId" IS NOT NULL
                    OR NOT EXISTS (SELECT 1 FROM "FinancePeriods" WHERE "Id" = NEW."PeriodId" AND "Number" = 1 AND "StartDate" = NEW."Date") THEN
                    RAISE EXCEPTION 'The profit of a year moves on the first day of the next one.' USING ERRCODE = 'FL001';
                END IF;
                IF TG_OP = 'UPDATE' AND NEW."Status" = 1 AND EXISTS (SELECT 1 FROM "FinanceEntryLines" line JOIN "FinanceAccounts" account ON account."Id" = line."AccountId"
                    WHERE line."EntryId" = NEW."Id" AND account."Type" IN (0, 1)) THEN
                    RAISE EXCEPTION 'Moving the profit of a year touches income, cost and equity only.' USING ERRCODE = 'FL001';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_signature_guard BEFORE INSERT ON "FinanceCloseSignatures" FOR EACH ROW EXECUTE FUNCTION finance_ledger_signature_guard();
        CREATE TRIGGER finance_signature_fixed BEFORE UPDATE ON "FinanceCloseSignatures" FOR EACH ROW EXECUTE FUNCTION finance_ledger_close_fixed();
        CREATE TRIGGER finance_signature_delete BEFORE DELETE ON "FinanceCloseSignatures" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_signature_keep BEFORE TRUNCATE ON "FinanceCloseSignatures" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_closing_guard BEFORE INSERT ON "FinancePeriodClosings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_closing_guard();
        CREATE TRIGGER finance_closing_fixed BEFORE UPDATE ON "FinancePeriodClosings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_close_fixed();
        CREATE TRIGGER finance_closing_delete BEFORE DELETE ON "FinancePeriodClosings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_closing_keep BEFORE TRUNCATE ON "FinancePeriodClosings" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE CONSTRAINT TRIGGER finance_closing_check AFTER INSERT ON "FinancePeriodClosings" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_close_check();
        CREATE TRIGGER finance_reopening_guard BEFORE INSERT OR UPDATE ON "FinancePeriodReopenings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_reopening_guard();
        CREATE TRIGGER finance_reopening_delete BEFORE DELETE ON "FinancePeriodReopenings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_reopening_keep BEFORE TRUNCATE ON "FinancePeriodReopenings" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE CONSTRAINT TRIGGER finance_reopening_check AFTER UPDATE ON "FinancePeriodReopenings" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_close_check();
        CREATE TRIGGER finance_period_status_guard BEFORE UPDATE ON "FinancePeriods" FOR EACH ROW WHEN (NEW."Status" IS DISTINCT FROM OLD."Status") EXECUTE FUNCTION finance_ledger_period_status_guard();
        CREATE TRIGGER finance_period_new BEFORE INSERT ON "FinancePeriods" FOR EACH ROW EXECUTE FUNCTION finance_ledger_period_new();
        CREATE TRIGGER finance_entry_kind_guard BEFORE INSERT OR UPDATE ON "FinanceEntries" FOR EACH ROW EXECUTE FUNCTION finance_ledger_entry_kind_guard();
        """;

    /// <summary>Run before the new tables and columns are dropped.</summary>
    public const string Down = """
        DROP TRIGGER finance_entry_kind_guard ON "FinanceEntries";
        DROP TRIGGER finance_period_status_guard ON "FinancePeriods";
        DROP TRIGGER finance_period_new ON "FinancePeriods";
        DROP TRIGGER finance_signature_guard ON "FinanceCloseSignatures";
        DROP TRIGGER finance_signature_fixed ON "FinanceCloseSignatures";
        DROP TRIGGER finance_closing_guard ON "FinancePeriodClosings";
        DROP TRIGGER finance_closing_fixed ON "FinancePeriodClosings";
        DROP TRIGGER finance_closing_check ON "FinancePeriodClosings";
        DROP TRIGGER finance_reopening_guard ON "FinancePeriodReopenings";
        DROP TRIGGER finance_reopening_check ON "FinancePeriodReopenings";
        DROP FUNCTION finance_ledger_entry_kind_guard();
        DROP FUNCTION finance_ledger_period_status_guard();
        DROP FUNCTION finance_ledger_period_new();
        DROP FUNCTION finance_ledger_signature_guard();
        DROP FUNCTION finance_ledger_closing_guard();
        DROP FUNCTION finance_ledger_reopening_guard();
        DROP FUNCTION finance_ledger_close_check();
        DROP FUNCTION finance_ledger_close_fixed();
        """;
}
