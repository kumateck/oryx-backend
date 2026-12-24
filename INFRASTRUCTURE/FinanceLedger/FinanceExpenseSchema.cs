namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for expense documents, petty cash, prepaid costs and projects. Used by the AddFinanceExpenses migration:
/// change a rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceExpenseSchema
{
    private static readonly string[] Kept =
        ["FinanceExpenseDocuments", "FinanceExpenseCategories", "FinanceExpenseSettings", "FinanceTravelAllowances", "FinanceExpenseReceipts", "FinancePettyCashBoxes", "FinancePrepaidCosts", "FinanceProjects", "FinanceExpenseMoves"];

    public static string Up => """
        -- 0 draft, 1 submitted, 2 approved, 3 rejected, 4 cancelled, 5 reversed. Kind 6 is a count of petty cash.
        CREATE FUNCTION finance_ledger_expense_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE decision text[] := ARRAY['Status', 'Version', 'Date', 'DecidedAt', 'DecidedById', 'DecisionReason', 'AcceptedWarnings', 'AccountId'];
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" > 1 AND NOT (NEW."Status" = 2 AND NEW."Kind" = 6 AND NEW."Amount" = NEW."Expected") THEN
                    RAISE EXCEPTION 'A new document must wait for approval.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF (NEW."CompanyId", NEW."Kind", NEW."Number", NEW."CreatedById", NEW."RequestId") IS DISTINCT FROM (OLD."CompanyId", OLD."Kind", OLD."Number", OLD."CreatedById", OLD."RequestId") THEN
                RAISE EXCEPTION 'A document keeps its kind, its number and who made it.' USING ERRCODE = 'FL001';
            END IF;
            IF OLD."Status" = 0 AND NEW."Status" IN (0, 1, 4) THEN RETURN NEW; END IF;
            IF OLD."Status" = 1 AND NEW."Status" IN (2, 3, 4) AND (to_jsonb(NEW) - decision) = (to_jsonb(OLD) - decision) THEN
                IF NEW."Status" = 2 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById") THEN
                    RAISE EXCEPTION 'Another person must approve a document.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" = 2 AND NEW."Status" = 5 AND (to_jsonb(NEW) - ARRAY['Status', 'Version', 'ReversedAt']) = (to_jsonb(OLD) - ARRAY['Status', 'Version', 'ReversedAt']) THEN RETURN NEW; END IF;
            -- An approved advance that nobody paid can be taken back.
            IF OLD."Status" = 2 AND NEW."Status" = 4 AND OLD."Kind" = 1 AND OLD."PaidOn" IS NULL
                AND (to_jsonb(NEW) - ARRAY['Status', 'Version']) = (to_jsonb(OLD) - ARRAY['Status', 'Version']) THEN RETURN NEW; END IF;
            -- An advance is paid once. The box it came from is known only then.
            IF OLD."Status" = 2 AND NEW."Status" = 2 AND OLD."Kind" = 1 AND OLD."PaidOn" IS NULL AND NEW."PaidOn" IS NOT NULL
                AND (to_jsonb(NEW) - ARRAY['PaidOn', 'PaidById', 'BoxId', 'Version']) = (to_jsonb(OLD) - ARRAY['PaidOn', 'PaidById', 'BoxId', 'Version']) THEN RETURN NEW; END IF;
            RAISE EXCEPTION 'A document that was sent or decided cannot change. Reverse its entry instead.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_expense_line_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE document record; wanted uuid := CASE WHEN TG_OP = 'DELETE' THEN OLD."DocumentId" ELSE NEW."DocumentId" END;
        BEGIN
            SELECT "Status", "CompanyId", "CreatedAt" INTO document FROM "FinanceExpenseDocuments" WHERE "Id" = wanted;
            IF TG_OP = 'DELETE' THEN
                IF document."Status" = 0 OR (current_setting('oryx.finance_reset', true) = OLD."CompanyId"::text AND EXISTS (SELECT 1 FROM "FinanceCompanies" WHERE "Id" = OLD."CompanyId" AND "Kind" = 0)) THEN RETURN OLD; END IF;
            ELSIF document."CompanyId" IS DISTINCT FROM NEW."CompanyId" THEN
                RAISE EXCEPTION 'A line belongs to a document of the same company.' USING ERRCODE = 'FL001';
            ELSIF TG_OP = 'INSERT' THEN
                IF document."Status" = 0 OR (document."Status" = 1 AND NOT EXISTS (SELECT 1 FROM "FinanceExpenseLines" WHERE "DocumentId" = wanted AND "Order" >= NEW."Order")) THEN RETURN NEW; END IF;
            ELSIF OLD."DocumentId" = NEW."DocumentId" AND (document."Status" = 0 OR (document."Status" = 1 AND (to_jsonb(NEW) - 'AccountId') = (to_jsonb(OLD) - 'AccountId'))) THEN RETURN NEW;
            END IF;
            RAISE EXCEPTION 'The lines of a document that was sent or decided cannot change.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_expense_fixed() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE free text[] := CASE TG_TABLE_NAME WHEN 'FinancePrepaidCosts' THEN ARRAY['StoppedAt'] ELSE ARRAY[]::text[] END;
        BEGIN
            IF (to_jsonb(NEW) - free) IS DISTINCT FROM (to_jsonb(OLD) - free) THEN
                RAISE EXCEPTION 'This record cannot change. Reverse the entry instead.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_allowance_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'A new allowance must wait for approval.' USING ERRCODE = 'FL001'; END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR (to_jsonb(NEW) - ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']) THEN
                RAISE EXCEPTION 'An allowance cannot change. Enter a new one from a later day.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById") THEN
                RAISE EXCEPTION 'Another person must approve an allowance.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_expense_settings_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE decided text[] := ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason', 'FromDate'];
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'New expense rules must wait for approval.' USING ERRCODE = 'FL001'; END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR NEW."FromDate" < OLD."FromDate" OR (to_jsonb(NEW) - decided) IS DISTINCT FROM (to_jsonb(OLD) - decided) THEN
                RAISE EXCEPTION 'Expense rules cannot change. Ask for new ones.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById") THEN
                RAISE EXCEPTION 'Another person must approve expense rules.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_box_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF (NEW."CurrencyId", NEW."CompanyId") IS DISTINCT FROM (OLD."CurrencyId", OLD."CompanyId") THEN
                RAISE EXCEPTION 'A petty cash box keeps its currency.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- Runs when the transaction commits, once the entry and all its moves are in. Register 0 is petty cash, 1 prepaid costs.
        CREATE FUNCTION finance_ledger_expense_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE entry record; item uuid; book int;
        BEGIN
            IF TG_TABLE_NAME = 'FinanceEntries' THEN
                SELECT * INTO entry FROM "FinanceEntries" WHERE "Id" = (to_jsonb(NEW) ->> 'Id')::uuid;
            ELSE
                SELECT * INTO entry FROM "FinanceEntries" WHERE "Id" = (to_jsonb(NEW) ->> 'EntryId')::uuid;
                item := (to_jsonb(NEW) ->> 'ItemId')::uuid;
                book := (to_jsonb(NEW) ->> 'Register')::int;
            END IF;
            IF entry."Id" IS NULL THEN RETURN NULL; END IF;
            IF item IS NOT NULL THEN
                IF entry."Status" <> 1 OR entry."CompanyId" <> (to_jsonb(NEW) ->> 'CompanyId')::uuid OR NOT EXISTS (
                    SELECT 1 FROM "FinancePettyCashBoxes" WHERE book = 0 AND "Id" = item AND "CompanyId" = entry."CompanyId"
                    UNION ALL SELECT 1 FROM "FinancePrepaidCosts" WHERE book = 1 AND "Id" = item AND "CompanyId" = entry."CompanyId"
                    UNION ALL SELECT 1 FROM "FinanceProjects" WHERE book = 2 AND "Id" = item AND "CompanyId" = entry."CompanyId") THEN
                    RAISE EXCEPTION 'These moves belong to a posted entry and to a record of the same company.' USING ERRCODE = 'FL001';
                END IF;
                IF book = 0 AND EXISTS (
                    SELECT 1 FROM (SELECT sum(sum(move."CurrencyAmount")) OVER (ORDER BY made."Date") AS held FROM "FinanceExpenseMoves" move
                        JOIN "FinanceEntries" made ON made."Id" = move."EntryId" WHERE move."Register" = 0 AND move."ItemId" = item GROUP BY made."Date") history WHERE held < 0) THEN
                    RAISE EXCEPTION 'A petty cash box cannot hold less than nothing on any day.' USING ERRCODE = 'FL001';
                END IF;
                IF book = 1 AND (SELECT sum("Amount") FROM "FinanceExpenseMoves" WHERE "Register" = 1 AND "ItemId" = item) < 0 THEN
                    RAISE EXCEPTION 'More of a prepaid cost would be used than was paid.' USING ERRCODE = 'FL001';
                END IF;
            END IF;
            IF EXISTS (SELECT 1 FROM "FinanceExpenseMoves" WHERE "EntryId" = entry."Id") AND EXISTS (
                SELECT 1 FROM (
                    SELECT "Register" + 77 AS use, "Amount" AS amount FROM "FinanceExpenseMoves" WHERE "EntryId" = entry."Id" AND "Register" IN (0, 1)
                    UNION ALL SELECT account."Register", line."Credit" - line."Debit" FROM "FinanceEntryLines" line JOIN "FinanceAccounts" account ON account."Id" = line."AccountId"
                        WHERE line."EntryId" = entry."Id" AND account."Register" IS NOT NULL) both_sides
                GROUP BY use HAVING sum(amount) <> 0) THEN
                RAISE EXCEPTION 'Petty cash and prepaid costs must add up to the lines of the entry.' USING ERRCODE = 'FL001';
            END IF;
            IF entry."ReversesEntryId" IS NOT NULL AND EXISTS (
                (SELECT "Order", "Register", "ItemId", "AccountId", "CurrencyId", "CurrencyAmount", "Amount" FROM "FinanceExpenseMoves" WHERE "EntryId" = entry."Id"
                 EXCEPT SELECT "Order", "Register", "ItemId", "AccountId", "CurrencyId", -"CurrencyAmount", -"Amount" FROM "FinanceExpenseMoves" WHERE "EntryId" = entry."ReversesEntryId")
                UNION ALL
                (SELECT "Order", "Register", "ItemId", "AccountId", "CurrencyId", -"CurrencyAmount", -"Amount" FROM "FinanceExpenseMoves" WHERE "EntryId" = entry."ReversesEntryId"
                 EXCEPT SELECT "Order", "Register", "ItemId", "AccountId", "CurrencyId", "CurrencyAmount", "Amount" FROM "FinanceExpenseMoves" WHERE "EntryId" = entry."Id")) THEN
                RAISE EXCEPTION 'A reversal takes back exactly what the entry changed.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        CREATE TRIGGER finance_expense_guard BEFORE INSERT OR UPDATE ON "FinanceExpenseDocuments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_expense_guard();
        CREATE TRIGGER finance_expense_line_guard BEFORE INSERT OR UPDATE OR DELETE ON "FinanceExpenseLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_expense_line_guard();
        CREATE TRIGGER finance_expense_line_keep BEFORE TRUNCATE ON "FinanceExpenseLines" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_allowance_guard BEFORE INSERT OR UPDATE ON "FinanceTravelAllowances" FOR EACH ROW EXECUTE FUNCTION finance_ledger_allowance_guard();
        CREATE TRIGGER finance_expense_settings_guard BEFORE INSERT OR UPDATE ON "FinanceExpenseSettings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_expense_settings_guard();
        CREATE TRIGGER finance_box_guard BEFORE UPDATE ON "FinancePettyCashBoxes" FOR EACH ROW EXECUTE FUNCTION finance_ledger_box_guard();
        CREATE TRIGGER finance_receipt_fixed BEFORE UPDATE ON "FinanceExpenseReceipts" FOR EACH ROW EXECUTE FUNCTION finance_ledger_expense_fixed();
        CREATE TRIGGER finance_prepaid_fixed BEFORE UPDATE ON "FinancePrepaidCosts" FOR EACH ROW EXECUTE FUNCTION finance_ledger_expense_fixed();
        CREATE TRIGGER finance_expense_move_fixed BEFORE UPDATE ON "FinanceExpenseMoves" FOR EACH ROW EXECUTE FUNCTION finance_ledger_expense_fixed();
        CREATE CONSTRAINT TRIGGER finance_expense_move_check AFTER INSERT ON "FinanceExpenseMoves" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_expense_check();
        CREATE CONSTRAINT TRIGGER finance_entry_expense_check AFTER UPDATE ON "FinanceEntries" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
            WHEN (NEW."Status" = 1 AND NEW."ReversesEntryId" IS NOT NULL) EXECUTE FUNCTION finance_ledger_expense_check();

        """ + string.Join("\n", Kept.Select(table => $"""
        CREATE TRIGGER finance_expense_delete BEFORE DELETE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_expense_keep BEFORE TRUNCATE ON "{table}" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """));

    /// <summary>Run after the new tables are dropped, which takes their triggers with them.</summary>
    public const string Down = """
        DROP TRIGGER finance_entry_expense_check ON "FinanceEntries";
        DROP FUNCTION finance_ledger_expense_check();
        DROP FUNCTION finance_ledger_expense_guard();
        DROP FUNCTION finance_ledger_expense_line_guard();
        DROP FUNCTION finance_ledger_expense_fixed();
        DROP FUNCTION finance_ledger_allowance_guard();
        DROP FUNCTION finance_ledger_expense_settings_guard();
        DROP FUNCTION finance_ledger_box_guard();
        """;
}
