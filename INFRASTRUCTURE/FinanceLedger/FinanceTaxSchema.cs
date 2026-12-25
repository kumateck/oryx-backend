namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for tax codes, tax lines, returns and income tax. Used by the AddFinanceTax migration: change a rule with a new
/// migration, never by editing this text after release.
/// </summary>
public static class FinanceTaxSchema
{
    public const string Up = """
        -- What waits for approval is decided once, by another person, and never changes after that.
        CREATE FUNCTION finance_ledger_tax_decision_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE may text[] := ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason'];
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'A new tax record must wait for approval.' USING ERRCODE = 'FL001'; END IF;
                RETURN NEW;
            END IF;
            -- The receipt of the tax office is noted once, on an approved return.
            IF TG_TABLE_NAME = 'FinanceTaxReturns' AND OLD."Status" = 1 THEN
                IF to_jsonb(OLD) ->> 'FiledReference' IS NOT NULL OR (to_jsonb(NEW) - ARRAY['FiledReference', 'FiledOn', 'FiledById']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['FiledReference', 'FiledOn', 'FiledById']) THEN
                    RAISE EXCEPTION 'An approved return cannot change. Correct it in the next return.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR (to_jsonb(NEW) - may) IS DISTINCT FROM (to_jsonb(OLD) - may) THEN
                RAISE EXCEPTION 'A tax record cannot change. Reject it or prepare a new one.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById") THEN
                RAISE EXCEPTION 'Another person must approve a tax record.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_tax_line_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE entry record; code record; line record; proof text[] := ARRAY['Evidence', 'EvidenceDate', 'EvidenceById'];
        BEGIN
            IF TG_OP = 'UPDATE' THEN
                IF OLD."Evidence" IS NOT NULL OR NEW."Evidence" IS NULL OR (to_jsonb(NEW) - proof) IS DISTINCT FROM (to_jsonb(OLD) - proof) THEN
                    RAISE EXCEPTION 'A tax line cannot change. Only its proof can be added, once.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            SELECT * INTO entry FROM "FinanceEntries" WHERE "Id" = NEW."EntryId" FOR SHARE;
            SELECT * INTO code FROM "FinanceTaxCodes" WHERE "Id" = NEW."CodeId";
            IF entry."Status" <> 0 OR entry."CompanyId" <> NEW."CompanyId" OR code."CompanyId" <> NEW."CompanyId" OR code."Status" <> 1 THEN
                RAISE EXCEPTION 'A tax line belongs to a waiting entry and an approved tax code of its own company.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."EntryLineId" IS NOT NULL THEN
                SELECT * INTO line FROM "FinanceEntryLines" WHERE "Id" = NEW."EntryLineId";
                -- 0 sale and 3 withheld from a supplier are on the credit side.
                IF line."EntryId" <> NEW."EntryId" OR NEW."LedgerAmount" <> (CASE WHEN code."Kind" IN (0, 3) THEN line."Credit" - line."Debit" ELSE line."Debit" - line."Credit" END) THEN
                    RAISE EXCEPTION 'A tax line must be the same amount as its entry line.' USING ERRCODE = 'FL001';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_tax_fixed() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            RAISE EXCEPTION 'This tax record cannot change.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_tax_taken_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM "FinanceTaxLines" line JOIN "FinanceEntries" entry ON entry."Id" = line."EntryId"
                           WHERE line."Id" = NEW."TaxLineId" AND line."CompanyId" = NEW."CompanyId" AND entry."Status" = 1)
                OR NOT EXISTS (SELECT 1 FROM "FinanceTaxReturns" WHERE "Id" = NEW."ReturnId" AND "CompanyId" = NEW."CompanyId" AND "Status" = 0
                               UNION ALL SELECT 1 FROM "FinanceIncomeTaxPapers" WHERE "Id" = NEW."PaperId" AND "CompanyId" = NEW."CompanyId" AND "Status" = 0) THEN
                RAISE EXCEPTION 'A return takes posted tax lines of its own company while it is being approved.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- A month whose return is approved takes no more tax of that return, whoever writes it.
        CREATE FUNCTION finance_ledger_tax_filed_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE filed record;
        BEGIN
            -- The return being approved and an entry with its tax wait for each other.
            PERFORM pg_advisory_xact_lock(hashtextextended('finance-tax:' || NEW."CompanyId", 0));
            SELECT * INTO filed FROM "FinanceTaxReturns" done WHERE done."CompanyId" = NEW."CompanyId" AND done."Status" = 1 AND NEW."Date" BETWEEN done."FromDate" AND done."ToDate" AND (
                EXISTS (SELECT 1 FROM "FinanceTaxLines" line JOIN "FinanceTaxCodes" code ON code."Id" = line."CodeId" WHERE line."EntryId" = NEW."Id" AND code."Return" = done."Return")
                OR EXISTS (SELECT 1 FROM "FinanceEntryLines" line JOIN "FinanceAccounts" account ON account."Id" = line."AccountId"
                           JOIN "FinanceEntryLines" settled ON settled."EntryId" = done."EntryId" AND settled."AccountId" = line."AccountId"
                           WHERE line."EntryId" = NEW."Id" AND account."Role" IN (35, 36, 38) AND NOT EXISTS (SELECT 1 FROM "FinanceTaxLines" WHERE "EntryLineId" = line."Id"))) LIMIT 1;
            IF FOUND THEN
                RAISE EXCEPTION 'The % for % is approved, so no more tax can be posted in that month.', filed."Name", to_char(filed."FromDate", 'FMMonth YYYY') USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_tax_return_lock() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            PERFORM pg_advisory_xact_lock(hashtextextended('finance-tax:' || NEW."CompanyId", 0));
            IF NEW."EntryId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceEntries" WHERE "Id" = NEW."EntryId" AND "CompanyId" = NEW."CompanyId" AND "Status" = 1) THEN
                RAISE EXCEPTION 'Its entry must be posted first.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_tax_payment_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM "FinanceEntries" WHERE "Id" = NEW."EntryId" AND "CompanyId" = NEW."CompanyId" AND "Status" = 0)
                OR NEW."ReturnId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceTaxReturns" WHERE "Id" = NEW."ReturnId" AND "CompanyId" = NEW."CompanyId" AND "Status" = 1) THEN
                RAISE EXCEPTION 'A tax payment belongs to a waiting entry and an approved return of its own company.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_tax_code_guard BEFORE INSERT OR UPDATE ON "FinanceTaxCodes" FOR EACH ROW EXECUTE FUNCTION finance_ledger_tax_decision_guard();
        CREATE TRIGGER finance_tax_return_guard BEFORE INSERT OR UPDATE ON "FinanceTaxReturns" FOR EACH ROW EXECUTE FUNCTION finance_ledger_tax_decision_guard();
        CREATE TRIGGER finance_tax_paper_guard BEFORE INSERT OR UPDATE ON "FinanceIncomeTaxPapers" FOR EACH ROW EXECUTE FUNCTION finance_ledger_tax_decision_guard();
        CREATE TRIGGER finance_tax_return_lock BEFORE UPDATE ON "FinanceTaxReturns" FOR EACH ROW WHEN (NEW."Status" = 1 AND OLD."Status" = 0) EXECUTE FUNCTION finance_ledger_tax_return_lock();
        CREATE TRIGGER finance_tax_paper_lock BEFORE UPDATE ON "FinanceIncomeTaxPapers" FOR EACH ROW WHEN (NEW."Status" = 1 AND OLD."Status" = 0) EXECUTE FUNCTION finance_ledger_tax_return_lock();
        CREATE TRIGGER finance_tax_line_guard BEFORE INSERT OR UPDATE ON "FinanceTaxLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_tax_line_guard();
        CREATE TRIGGER finance_tax_taken_guard BEFORE INSERT ON "FinanceTaxReturnLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_tax_taken_guard();
        CREATE TRIGGER finance_tax_taken_fixed BEFORE UPDATE ON "FinanceTaxReturnLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_tax_fixed();
        CREATE TRIGGER finance_tax_payment_guard BEFORE INSERT ON "FinanceTaxPayments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_tax_payment_guard();
        CREATE TRIGGER finance_tax_payment_fixed BEFORE UPDATE ON "FinanceTaxPayments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_tax_fixed();
        CREATE TRIGGER finance_entry_tax_filed_guard BEFORE UPDATE ON "FinanceEntries" FOR EACH ROW WHEN (NEW."Status" = 1 AND OLD."Status" = 0) EXECUTE FUNCTION finance_ledger_tax_filed_guard();
        CREATE TRIGGER finance_event_tax_guard BEFORE UPDATE ON "FinanceEvents" FOR EACH ROW WHEN (NEW."Taxes" IS DISTINCT FROM OLD."Taxes") EXECUTE FUNCTION finance_ledger_event_party_guard();

        CREATE TRIGGER finance_tax_code_delete BEFORE DELETE ON "FinanceTaxCodes" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_tax_line_delete BEFORE DELETE ON "FinanceTaxLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_tax_return_delete BEFORE DELETE ON "FinanceTaxReturns" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_tax_taken_delete BEFORE DELETE ON "FinanceTaxReturnLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_tax_payment_delete BEFORE DELETE ON "FinanceTaxPayments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_tax_paper_delete BEFORE DELETE ON "FinanceIncomeTaxPapers" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_tax_code_keep BEFORE TRUNCATE ON "FinanceTaxCodes" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_tax_line_keep BEFORE TRUNCATE ON "FinanceTaxLines" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_tax_return_keep BEFORE TRUNCATE ON "FinanceTaxReturns" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_tax_taken_keep BEFORE TRUNCATE ON "FinanceTaxReturnLines" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_tax_payment_keep BEFORE TRUNCATE ON "FinanceTaxPayments" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_tax_paper_keep BEFORE TRUNCATE ON "FinanceIncomeTaxPapers" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """;

    /// <summary>Run before the new tables and columns are dropped.</summary>
    public const string Down = """
        DROP TRIGGER finance_event_tax_guard ON "FinanceEvents";
        DROP TRIGGER finance_entry_tax_filed_guard ON "FinanceEntries";
        DROP FUNCTION finance_ledger_tax_decision_guard() CASCADE;
        DROP FUNCTION finance_ledger_tax_line_guard() CASCADE;
        DROP FUNCTION finance_ledger_tax_fixed() CASCADE;
        DROP FUNCTION finance_ledger_tax_taken_guard() CASCADE;
        DROP FUNCTION finance_ledger_tax_filed_guard();
        DROP FUNCTION finance_ledger_tax_return_lock() CASCADE;
        DROP FUNCTION finance_ledger_tax_payment_guard() CASCADE;
        """;
}
