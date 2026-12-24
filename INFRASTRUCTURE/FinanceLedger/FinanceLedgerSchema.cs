namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// The ledger rules that hold even when something other than the ledger service writes to the database. A refusal uses
/// SQLSTATE FL001 and a message written for people; the service passes it on. Used by the AddFinanceLedger migration:
/// change a rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceLedgerSchema
{
    public const string Up = """
        CREATE FUNCTION finance_ledger_refuse() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            RAISE EXCEPTION 'Finance ledger records are never deleted.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_entry_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE debit numeric; credit numeric; line_count integer; period record; original record;
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 OR NEW."Number" IS NOT NULL OR NEW."DecidedById" IS NOT NULL THEN
                    RAISE EXCEPTION 'A new entry must wait for approval.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 THEN
                RAISE EXCEPTION 'A posted or rejected entry cannot change.' USING ERRCODE = 'FL001';
            END IF;
            IF (NEW."Id", NEW."CompanyId", NEW."RequestId", NEW."Date", NEW."PeriodId", NEW."Reason", NEW."CreatedAt", NEW."CreatedById")
                IS DISTINCT FROM (OLD."Id", OLD."CompanyId", OLD."RequestId", OLD."Date", OLD."PeriodId", OLD."Reason", OLD."CreatedAt", OLD."CreatedById")
                OR NEW."ReversesEntryId" IS DISTINCT FROM OLD."ReversesEntryId" THEN
                RAISE EXCEPTION 'An entry waiting for approval can only be approved or rejected.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."DecidedById" IS NULL OR NEW."DecidedAt" IS NULL THEN
                RAISE EXCEPTION 'A decision needs the person and the time.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 2 THEN
                IF NEW."Number" IS NOT NULL OR coalesce(btrim(NEW."DecisionReason"), '') = '' THEN
                    RAISE EXCEPTION 'A rejected entry needs a reason and takes no number.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF NEW."Status" <> 1 OR NEW."Number" IS NULL THEN
                RAISE EXCEPTION 'A posted entry needs a number.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."DecidedById" = NEW."CreatedById" THEN
                RAISE EXCEPTION 'Another person must approve an entry.' USING ERRCODE = 'FL001';
            END IF;
            -- Closing a period updates this row, so a post and a close wait for each other.
            SELECT * INTO period FROM "FinancePeriods" WHERE "Id" = NEW."PeriodId" FOR SHARE;
            IF period."CompanyId" <> NEW."CompanyId" OR NEW."Date" NOT BETWEEN period."StartDate" AND period."EndDate" THEN
                RAISE EXCEPTION 'The entry date does not belong to its period.' USING ERRCODE = 'FL001';
            END IF;
            IF period."Status" <> 0 THEN
                RAISE EXCEPTION 'This period is not open.' USING ERRCODE = 'FL001';
            END IF;
            SELECT coalesce(sum("Debit"), 0), coalesce(sum("Credit"), 0), count(*) INTO debit, credit, line_count
                FROM "FinanceEntryLines" WHERE "EntryId" = NEW."Id";
            IF line_count < 2 OR debit <> credit THEN
                RAISE EXCEPTION 'The entry does not balance: debit %, credit %.', trim_scale(debit), trim_scale(credit) USING ERRCODE = 'FL001';
            END IF;
            IF EXISTS (SELECT 1 FROM "FinanceEntryLines" line JOIN "FinanceAccounts" account ON account."Id" = line."AccountId"
                       WHERE line."EntryId" = NEW."Id" AND account."CompanyId" <> NEW."CompanyId") THEN
                RAISE EXCEPTION 'An entry uses accounts of its own company only.' USING ERRCODE = 'FL001';
            END IF;
            IF EXISTS (SELECT 1 FROM "FinanceEntryLines" line JOIN "FinanceRates" rate ON rate."Id" = line."RateId"
                       WHERE line."EntryId" = NEW."Id" AND (rate."CompanyId" <> NEW."CompanyId" OR rate."Status" <> 1)) THEN
                RAISE EXCEPTION 'An entry uses approved rates of its own company only.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."ReversesEntryId" IS NOT NULL THEN
                SELECT * INTO original FROM "FinanceEntries" WHERE "Id" = NEW."ReversesEntryId";
                IF original."CompanyId" <> NEW."CompanyId" OR original."Status" <> 1 OR EXISTS (
                    (SELECT "AccountId", "Debit", "Credit", "Order" FROM "FinanceEntryLines" WHERE "EntryId" = NEW."Id"
                     EXCEPT SELECT "AccountId", "Credit", "Debit", "Order" FROM "FinanceEntryLines" WHERE "EntryId" = original."Id")
                    UNION ALL
                    (SELECT "AccountId", "Credit", "Debit", "Order" FROM "FinanceEntryLines" WHERE "EntryId" = original."Id"
                     EXCEPT SELECT "AccountId", "Debit", "Credit", "Order" FROM "FinanceEntryLines" WHERE "EntryId" = NEW."Id")) THEN
                    RAISE EXCEPTION 'A reversal is the exact opposite of a posted entry.' USING ERRCODE = 'FL001';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_line_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE entry_status integer;
        BEGIN
            IF TG_OP = 'UPDATE' THEN
                RAISE EXCEPTION 'Entry lines cannot change.' USING ERRCODE = 'FL001';
            END IF;
            -- Waits for an approval in progress, then sees its result.
            SELECT "Status" INTO entry_status FROM "FinanceEntries" WHERE "Id" = NEW."EntryId" FOR SHARE;
            IF entry_status <> 0 THEN
                RAISE EXCEPTION 'Lines cannot be added to a posted or rejected entry.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_rate_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'A new rate must wait for approval.' USING ERRCODE = 'FL001'; END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR (NEW."Id", NEW."CompanyId", NEW."BaseCurrencyId", NEW."QuoteCurrencyId", NEW."Rate", NEW."Date", NEW."Source", NEW."CreatedById")
                IS DISTINCT FROM (OLD."Id", OLD."CompanyId", OLD."BaseCurrencyId", OLD."QuoteCurrencyId", OLD."Rate", OLD."Date", OLD."Source", OLD."CreatedById") THEN
                RAISE EXCEPTION 'A rate cannot change. Reject it or enter a new one.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById") THEN
                RAISE EXCEPTION 'Another person must approve a rate.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_setup_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE fixed text[]; column_name text;
        BEGIN
            fixed := CASE TG_TABLE_NAME
                WHEN 'FinanceCompanies' THEN ARRAY['Id', 'Kind', 'LedgerCurrencyId', 'LedgerDecimals']
                WHEN 'FinancePeriods' THEN ARRAY['Id', 'CompanyId', 'Year', 'Number', 'StartDate', 'EndDate']
                ELSE ARRAY['Id', 'CompanyId', 'Number', 'Type'] END;
            FOREACH column_name IN ARRAY fixed LOOP
                IF to_jsonb(NEW) -> column_name IS DISTINCT FROM to_jsonb(OLD) -> column_name THEN
                    RAISE EXCEPTION '% of a finance ledger record is fixed when it is created.', column_name USING ERRCODE = 'FL001';
                END IF;
            END LOOP;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_entry_guard BEFORE INSERT OR UPDATE ON "FinanceEntries" FOR EACH ROW EXECUTE FUNCTION finance_ledger_entry_guard();
        CREATE TRIGGER finance_line_guard BEFORE INSERT OR UPDATE ON "FinanceEntryLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_line_guard();
        CREATE TRIGGER finance_rate_guard BEFORE INSERT OR UPDATE ON "FinanceRates" FOR EACH ROW EXECUTE FUNCTION finance_ledger_rate_guard();
        CREATE TRIGGER finance_company_guard BEFORE UPDATE ON "FinanceCompanies" FOR EACH ROW EXECUTE FUNCTION finance_ledger_setup_guard();
        CREATE TRIGGER finance_period_guard BEFORE UPDATE ON "FinancePeriods" FOR EACH ROW EXECUTE FUNCTION finance_ledger_setup_guard();
        CREATE TRIGGER finance_account_guard BEFORE UPDATE ON "FinanceAccounts" FOR EACH ROW EXECUTE FUNCTION finance_ledger_setup_guard();

        CREATE TRIGGER finance_entry_keep BEFORE DELETE OR TRUNCATE ON "FinanceEntries" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_line_keep BEFORE DELETE OR TRUNCATE ON "FinanceEntryLines" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_rate_keep BEFORE DELETE OR TRUNCATE ON "FinanceRates" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_company_keep BEFORE DELETE OR TRUNCATE ON "FinanceCompanies" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_period_keep BEFORE DELETE OR TRUNCATE ON "FinancePeriods" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_account_keep BEFORE DELETE OR TRUNCATE ON "FinanceAccounts" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """;

    /// <summary>Run after the tables are dropped, which drops their triggers.</summary>
    public const string Down = """
        DROP FUNCTION finance_ledger_entry_guard();
        DROP FUNCTION finance_ledger_line_guard();
        DROP FUNCTION finance_ledger_rate_guard();
        DROP FUNCTION finance_ledger_setup_guard();
        DROP FUNCTION finance_ledger_refuse();
        """;
}
