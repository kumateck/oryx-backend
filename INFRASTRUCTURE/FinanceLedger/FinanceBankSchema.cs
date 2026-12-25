namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for bank accounts, payments, receipts, bank statements and their matching. Used by the AddFinancePaymentsAndBank
/// migration: change a rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceBankSchema
{
    /// <summary>Each table, and the columns that may change after a row is written.</summary>
    private static readonly (string Table, string[] Changes, bool TwoPeople)[] Tables =
    [
        ("FinanceBankAccounts", ["Status", "DecidedAt", "DecidedById", "DecisionReason", "PaymentLimit", "DailyLimit", "NewPaymentLimit", "NewDailyLimit", "LimitsAskedById", "LimitsAskedAt", "LimitsDecidedById", "ClosedAt", "ClosedById", "Version"], true),
        ("FinancePartyBankDetails", ["Status", "DecidedAt", "DecidedById", "DecisionReason", "CalledPerson", "CalledOn", "EndedAt", "EndedById", "EndReason"], true),
        ("FinancePaymentHolds", ["ReleasedAt", "ReleasedById", "ReleaseReason"], false),
        ("FinancePaymentRuns", ["Status", "DecidedAt", "DecidedById", "DecisionReason", "FileFormat", "FileHash", "FileMadeAt", "FileMadeById"], true),
        ("FinancePayments", ["Status", "SentAt", "SentById", "BankReference", "PaidOn", "BankAmount", "PaidAt", "PaidById", "PaidEventId", "EndReason", "EndedAt", "EndedById", "ReturnedOn", "ReturnedEventId"], false),
        ("FinancePaymentItems", [], false),
        ("FinanceReceipts", ["ReturnedOn", "ReturnedEventId", "ReturnReason", "ReturnedAt", "ReturnedById"], false),
        ("FinanceBankStatements", [], false),
        ("FinanceBankStatementLines", ["Explanation", "ExplainedAt", "ExplainedById"], false),
        ("FinanceBankMatches", ["UndoneAt", "UndoneById", "UndoReason"], false),
        ("FinanceBankMatchLines", ["IsLive"], false),
        ("FinanceBankReconciliations", ["Status", "DecidedAt", "DecidedById", "DecisionReason", "ReopenedAt", "ReopenedById", "ReopenReason"], true),
    ];

    public static string Up => """
        -- The arguments are the columns that may change.
        CREATE FUNCTION finance_ledger_bank_fixed() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF (to_jsonb(NEW) - coalesce(TG_ARGV, ARRAY[]::text[])) IS DISTINCT FROM (to_jsonb(OLD) - coalesce(TG_ARGV, ARRAY[]::text[])) THEN
                RAISE EXCEPTION 'What this record says cannot change. Make a new one instead.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_two_people() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'A new record must wait for approval.' USING ERRCODE = 'FL001'; END IF;
                RETURN NEW;
            END IF;
            IF NEW."Status" = OLD."Status" THEN
                IF (NEW."DecidedAt", NEW."DecidedById", NEW."DecisionReason") IS DISTINCT FROM (OLD."DecidedAt", OLD."DecidedById", OLD."DecisionReason") THEN
                    RAISE EXCEPTION 'A decision cannot change.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 AND NOT (TG_TABLE_NAME = 'FinanceBankReconciliations' AND OLD."Status" = 1 AND NEW."Status" = 3) THEN
                RAISE EXCEPTION 'This is already decided.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 3 AND OLD."Status" <> 1 THEN RAISE EXCEPTION 'Only a signed reconciliation can be opened again.' USING ERRCODE = 'FL001'; END IF;
            IF NEW."DecidedById" IS NULL OR NEW."DecidedAt" IS NULL THEN RAISE EXCEPTION 'A decision needs the person and the time.' USING ERRCODE = 'FL001'; END IF;
            IF NEW."Status" = 1 AND NEW."DecidedById" = NEW."CreatedById" THEN
                RAISE EXCEPTION 'Another person must approve this.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_bank_limit_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF (NEW."PaymentLimit", NEW."DailyLimit") IS DISTINCT FROM (OLD."NewPaymentLimit", OLD."NewDailyLimit") OR NEW."LimitsDecidedById" IS NULL OR NEW."LimitsDecidedById" = OLD."LimitsAskedById" THEN
                RAISE EXCEPTION 'Another person must approve new limits.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_event_bank_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'UPDATE' THEN RAISE EXCEPTION 'What a fact says cannot change.' USING ERRCODE = 'FL001'; END IF;
            IF NOT EXISTS (SELECT 1 FROM "FinanceBankAccounts" WHERE "Id" = NEW."BankAccountId" AND "CompanyId" = NEW."CompanyId" AND "Status" = 1) THEN
                RAISE EXCEPTION 'A fact names an approved bank account of its own company.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- 0 proposed, 1 left out, 2 approved, 3 sent, 4 paid, 5 not paid, 6 returned.
        CREATE FUNCTION finance_ledger_payment_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'A new payment must wait for approval.' USING ERRCODE = 'FL001'; END IF;
            ELSIF NOT ((OLD."Status", NEW."Status") IN ((0, 1), (0, 2), (2, 3), (2, 5), (3, 4), (3, 5), (4, 6))) THEN
                RAISE EXCEPTION 'A payment cannot take this step.' USING ERRCODE = 'FL001';
            ELSIF OLD."Status" = 4 AND (NEW."PaidOn", NEW."BankAmount", NEW."PaidAt", NEW."PaidById", NEW."PaidEventId", NEW."BankReference")
                IS DISTINCT FROM (OLD."PaidOn", OLD."BankAmount", OLD."PaidAt", OLD."PaidById", OLD."PaidEventId", OLD."BankReference") THEN
                RAISE EXCEPTION 'What was paid cannot change.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- Runs when the transaction commits, once the run, its payments and their items are in.
        CREATE FUNCTION finance_ledger_payment_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE pay record; run record; bill record;
        BEGIN
            SELECT * INTO pay FROM "FinancePayments" WHERE "Id" = CASE WHEN TG_TABLE_NAME = 'FinancePayments' THEN (to_jsonb(NEW) ->> 'Id')::uuid ELSE (to_jsonb(NEW) ->> 'PaymentId')::uuid END;
            IF NOT FOUND THEN RETURN NULL; END IF;
            SELECT * INTO run FROM "FinancePaymentRuns" WHERE "Id" = pay."RunId";
            IF run."CompanyId" <> pay."CompanyId" OR (pay."Status" IN (2, 3, 4, 5, 6) AND run."Status" <> 1) THEN
                RAISE EXCEPTION 'Another person must approve the run before its payments go on.' USING ERRCODE = 'FL001';
            END IF;
            IF (SELECT coalesce(sum("Amount"), 0) FROM "FinancePaymentItems" WHERE "PaymentId" = pay."Id") <> pay."Amount" THEN
                RAISE EXCEPTION 'The bills of a payment must add up to its amount.' USING ERRCODE = 'FL001';
            END IF;
            IF run."Method" <> 2 AND NOT EXISTS (SELECT 1 FROM "FinancePartyBankDetails" detail WHERE detail."Id" = pay."BankDetailId" AND detail."PartyId" = pay."PartyId"
                AND detail."CurrencyId" = pay."CurrencyId" AND detail."Method" = run."Method" AND detail."Status" = 1) THEN
                RAISE EXCEPTION 'A payment goes to approved bank details of its own supplier only.' USING ERRCODE = 'FL001';
            END IF;
            IF pay."Status" IN (4, 6) AND NOT EXISTS (SELECT 1 FROM "FinanceEvents" fact WHERE fact."Id" = pay."PaidEventId" AND fact."Status" = 1 AND fact."CompanyId" = pay."CompanyId"
                AND fact."BankAccountId" = run."BankAccountId" AND fact."Type" IN (13, 15) AND (fact."Amounts" -> 0 ->> 'amount')::numeric = pay."BankAmount") THEN
                RAISE EXCEPTION 'A paid payment needs its posted entry.' USING ERRCODE = 'FL001';
            END IF;
            IF pay."Status" = 6 AND NOT EXISTS (SELECT 1 FROM "FinanceEvents" fact WHERE fact."Id" = pay."ReturnedEventId" AND fact."Status" = 1 AND fact."BankAccountId" = run."BankAccountId" AND fact."Type" IN (60, 61)) THEN
                RAISE EXCEPTION 'A returned payment needs its posted entry.' USING ERRCODE = 'FL001';
            END IF;
            IF pay."Status" NOT IN (0, 2, 3) THEN RETURN NULL; END IF;
            -- Two payments of one bill wait for each other here, so together they cannot take more than is open.
            FOR bill IN SELECT line.*, entry."CompanyId" AS company, entry."Status" AS posted FROM "FinanceEntryLines" line JOIN "FinanceEntries" entry ON entry."Id" = line."EntryId"
                WHERE line."Id" IN (SELECT "EntryLineId" FROM "FinancePaymentItems" WHERE "PaymentId" = pay."Id") ORDER BY line."Id" FOR UPDATE OF line LOOP
                IF bill.company <> pay."CompanyId" OR bill.posted <> 1 OR bill."Credit" = 0 OR (bill."AccountId", bill."PartyId", bill."CurrencyId") IS DISTINCT FROM (pay."AccountId", pay."PartyId", pay."CurrencyId") THEN
                    RAISE EXCEPTION 'A payment is for posted bills of one supplier, on one account and in one currency.' USING ERRCODE = 'FL001';
                END IF;
                IF TG_TABLE_NAME = 'FinancePaymentItems' AND (SELECT sum(item."Amount") FROM "FinancePaymentItems" item JOIN "FinancePayments" other ON other."Id" = item."PaymentId" WHERE item."EntryLineId" = bill."Id" AND other."Status" IN (0, 2, 3))
                    > bill."CurrencyAmount" - abs(coalesce((SELECT sum("CurrencyAmount") FROM "FinanceMatchLines" WHERE "EntryLineId" = bill."Id"), 0)) THEN
                    RAISE EXCEPTION 'More would be paid than is open on a bill.' USING ERRCODE = 'FL001';
                END IF;
            END LOOP;
            RETURN NULL;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_statement_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF (SELECT coalesce(sum("Amount"), 0) FROM "FinanceBankStatementLines" WHERE "BankAccountId" = NEW."BankAccountId" AND "Date" <= NEW."ToDate") <> NEW."Closing" THEN
                RAISE EXCEPTION 'The lines of the bank do not add up to the closing balance of the statement.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_bank_match_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE made record; sides record;
        BEGIN
            SELECT made_row.*, account."LedgerAccountId", account."CurrencyId", company."LedgerCurrencyId" INTO made FROM "FinanceBankMatches" made_row
                JOIN "FinanceBankAccounts" account ON account."Id" = made_row."BankAccountId" JOIN "FinanceCompanies" company ON company."Id" = made_row."CompanyId"
                WHERE made_row."Id" = CASE WHEN TG_TABLE_NAME = 'FinanceBankMatches' THEN (to_jsonb(NEW) ->> 'Id')::uuid ELSE (to_jsonb(NEW) ->> 'MatchId')::uuid END;
            IF NOT FOUND THEN RETURN NULL; END IF;
            SELECT count(*) AS lines, sum(CASE WHEN part."StatementLineId" IS NULL THEN -part."Amount" ELSE part."Amount" END) AS difference, bool_and(part."IsLive" = (made."UndoneAt" IS NULL)) AS live,
                bool_and(CASE WHEN part."StatementLineId" IS NOT NULL THEN bank."BankAccountId" = made."BankAccountId" AND bank."Amount" = part."Amount"
                    ELSE entry."Status" = 1 AND line."AccountId" = made."LedgerAccountId" AND part."Amount" = CASE WHEN made."CurrencyId" = made."LedgerCurrencyId" THEN line."Debit" - line."Credit"
                        WHEN line."CurrencyId" = made."CurrencyId" THEN sign(line."Debit" - line."Credit") * line."CurrencyAmount" ELSE 0 END END) AS fits
                INTO sides FROM "FinanceBankMatchLines" part LEFT JOIN "FinanceBankStatementLines" bank ON bank."Id" = part."StatementLineId"
                LEFT JOIN "FinanceEntryLines" line ON line."Id" = part."EntryLineId" LEFT JOIN "FinanceEntries" entry ON entry."Id" = line."EntryId" WHERE part."MatchId" = made."Id";
            IF sides.lines < 2 OR sides.lines <> made."LineCount" OR sides.difference <> 0 OR NOT sides.fits THEN
                RAISE EXCEPTION 'Lines of the bank and of the ledger are matched only when both sides are equal.' USING ERRCODE = 'FL001';
            END IF;
            IF NOT sides.live THEN RAISE EXCEPTION 'A match is undone as a whole.' USING ERRCODE = 'FL001'; END IF;
            RETURN NULL;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_receipt_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM "FinanceEvents" fact JOIN "FinanceParties" party ON party."Id" = NEW."PartyId" WHERE fact."Id" = NEW."EventId" AND fact."Status" = 1 AND fact."Type" = 16 AND fact."CompanyId" = NEW."CompanyId"
                AND fact."PartyKey" = party."Key" AND fact."BankAccountId" = NEW."BankAccountId" AND fact."Date" = NEW."Date" AND (fact."Amounts" -> 0 ->> 'amount')::numeric = NEW."Amount") THEN
                RAISE EXCEPTION 'A receipt needs its posted entry.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."ReturnedOn" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceEvents" fact WHERE fact."Id" = NEW."ReturnedEventId" AND fact."Status" = 1 AND fact."Type" = 62 AND fact."CompanyId" = NEW."CompanyId"
                AND fact."BankAccountId" = NEW."BankAccountId" AND (fact."Amounts" -> 0 ->> 'amount')::numeric = NEW."Amount") THEN
                RAISE EXCEPTION 'A returned receipt needs its posted entry.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        -- The way back of a payment or a receipt is its return, never a reversal of its entry alone.
        CREATE FUNCTION finance_ledger_money_reversal_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE made uuid;
        BEGIN
            SELECT "EventId" INTO made FROM "FinanceEntries" WHERE "Id" = NEW."ReversesEntryId";
            IF made IS NOT NULL AND (EXISTS (SELECT 1 FROM "FinancePayments" WHERE made IN ("PaidEventId", "ReturnedEventId")) OR EXISTS (SELECT 1 FROM "FinanceReceipts" WHERE made IN ("EventId", "ReturnedEventId"))) THEN
                RAISE EXCEPTION 'This entry belongs to a payment or a receipt. Record it as returned there instead.' USING ERRCODE = 'FL001';
            END IF;
            IF EXISTS (SELECT 1 FROM "FinanceBankMatchLines" part JOIN "FinanceEntryLines" line ON line."Id" = part."EntryLineId" WHERE part."IsLive" AND line."EntryId" = NEW."ReversesEntryId") THEN
                RAISE EXCEPTION 'This entry is matched with a line of the bank. Undo that match first.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        """ + string.Concat(Tables.Select(item => Guards(item.Table, item.Changes, item.TwoPeople))) + """
        CREATE TRIGGER finance_bank_limit_guard BEFORE UPDATE ON "FinanceBankAccounts" FOR EACH ROW
            WHEN ((NEW."PaymentLimit", NEW."DailyLimit") IS DISTINCT FROM (OLD."PaymentLimit", OLD."DailyLimit")) EXECUTE FUNCTION finance_ledger_bank_limit_guard();
        CREATE TRIGGER finance_event_bank_guard BEFORE INSERT ON "FinanceEvents" FOR EACH ROW WHEN (NEW."BankAccountId" IS NOT NULL) EXECUTE FUNCTION finance_ledger_event_bank_guard();
        CREATE TRIGGER finance_event_bank_fixed BEFORE UPDATE ON "FinanceEvents" FOR EACH ROW WHEN (NEW."BankAccountId" IS DISTINCT FROM OLD."BankAccountId") EXECUTE FUNCTION finance_ledger_event_bank_guard();
        CREATE TRIGGER finance_payment_guard BEFORE INSERT OR UPDATE ON "FinancePayments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_payment_guard();
        CREATE CONSTRAINT TRIGGER finance_payment_check AFTER INSERT OR UPDATE ON "FinancePayments" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_payment_check();
        CREATE CONSTRAINT TRIGGER finance_payment_item_check AFTER INSERT ON "FinancePaymentItems" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_payment_check();
        CREATE CONSTRAINT TRIGGER finance_receipt_check AFTER INSERT OR UPDATE ON "FinanceReceipts" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_receipt_check();
        CREATE TRIGGER finance_entry_money_guard BEFORE INSERT OR UPDATE OF "Status" ON "FinanceEntries" FOR EACH ROW WHEN (NEW."ReversesEntryId" IS NOT NULL AND NEW."Status" <> 2) EXECUTE FUNCTION finance_ledger_money_reversal_guard();
        CREATE CONSTRAINT TRIGGER finance_statement_check AFTER INSERT ON "FinanceBankStatements" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_statement_check();
        CREATE CONSTRAINT TRIGGER finance_bank_match_check AFTER INSERT OR UPDATE ON "FinanceBankMatches" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_bank_match_check();
        CREATE CONSTRAINT TRIGGER finance_bank_match_line_check AFTER INSERT OR UPDATE ON "FinanceBankMatchLines" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_bank_match_check();
        """;

    private static string Guards(string table, string[] changes, bool twoPeople)
    {
        var name = $"finance_{table.ToLowerInvariant()["finance".Length..]}";
        return $"""
            CREATE TRIGGER {name}_fixed BEFORE UPDATE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_bank_fixed({string.Join(", ", changes.Select(column => $"'{column}'"))});
            CREATE TRIGGER {name}_delete BEFORE DELETE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
            CREATE TRIGGER {name}_keep BEFORE TRUNCATE ON "{table}" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();

            """ + (twoPeople ? $"""
            CREATE TRIGGER {name}_people BEFORE INSERT OR UPDATE ON "{table}" FOR EACH ROW EXECUTE FUNCTION finance_ledger_two_people();

            """ : "");
    }

    /// <summary>Run before the new tables and columns are dropped. Dropping a function drops the triggers that use it.</summary>
    public const string Down = """
        DROP FUNCTION finance_ledger_bank_fixed() CASCADE;
        DROP FUNCTION finance_ledger_two_people() CASCADE;
        DROP FUNCTION finance_ledger_bank_limit_guard() CASCADE;
        DROP FUNCTION finance_ledger_event_bank_guard() CASCADE;
        DROP FUNCTION finance_ledger_payment_guard() CASCADE;
        DROP FUNCTION finance_ledger_payment_check() CASCADE;
        DROP FUNCTION finance_ledger_receipt_check() CASCADE;
        DROP FUNCTION finance_ledger_money_reversal_guard() CASCADE;
        DROP FUNCTION finance_ledger_statement_check() CASCADE;
        DROP FUNCTION finance_ledger_bank_match_check() CASCADE;
        """;
}
