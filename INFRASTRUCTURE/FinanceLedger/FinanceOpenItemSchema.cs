namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for names, open items and matches. Used by the AddFinanceOpenItems migration: change a rule with a new
/// migration, never by editing this text after release.
/// </summary>
public static class FinanceOpenItemSchema
{
    public const string Up = """
        -- 1 customers, 2 suppliers, 3 other creditors, 4 claims on suppliers.
        UPDATE "FinanceAccounts" SET "Control" = "Role" WHERE "Role" IN (1, 2, 3, 4);

        CREATE FUNCTION finance_ledger_party_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF (NEW."Id", NEW."CompanyId", NEW."Key") IS DISTINCT FROM (OLD."Id", OLD."CompanyId", OLD."Key") THEN
                RAISE EXCEPTION 'Only the name and the payment days can change.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_line_party_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM "FinanceParties" party JOIN "FinanceEntries" entry ON entry."CompanyId" = party."CompanyId"
                           WHERE party."Id" = NEW."PartyId" AND entry."Id" = NEW."EntryId") THEN
                RAISE EXCEPTION 'An entry names customers and suppliers of its own company only.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_event_party_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            RAISE EXCEPTION 'What a fact says cannot change.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_match_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'UPDATE' THEN RAISE EXCEPTION 'A match cannot change. Undo it instead.' USING ERRCODE = 'FL001'; END IF;
            IF TG_TABLE_NAME = 'FinanceMatches' THEN
                -- Closing a period updates this row, so a match and a close wait for each other.
                PERFORM 1 FROM "FinancePeriods" WHERE "CompanyId" = NEW."CompanyId" AND NEW."Date" BETWEEN "StartDate" AND "EndDate" AND "Status" = 0 FOR SHARE;
                IF NOT FOUND THEN RAISE EXCEPTION 'The month of this match is not open.' USING ERRCODE = 'FL001'; END IF;
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- Runs when the transaction commits, once the match and all its lines are in.
        CREATE FUNCTION finance_ledger_match_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE wanted record; sides record; item record;
        BEGIN
            SELECT * INTO wanted FROM "FinanceMatches" WHERE "Id" = CASE WHEN TG_TABLE_NAME = 'FinanceMatches' THEN (to_jsonb(NEW) ->> 'Id')::uuid ELSE (to_jsonb(NEW) ->> 'MatchId')::uuid END;
            IF NOT FOUND THEN RETURN NULL; END IF;
            SELECT count(*) AS lines, coalesce(sum(part."Amount"), 1) AS total, count(DISTINCT line."AccountId") AS accounts,
                   count(DISTINCT coalesce(line."PartyId", '00000000-0000-0000-0000-000000000000')) AS names,
                   bool_and(entry."CompanyId" = wanted."CompanyId" AND entry."Status" = 1 AND entry."Date" <= wanted."Date" AND account."Control" IS NOT NULL) AS fits
                INTO sides FROM "FinanceMatchLines" part JOIN "FinanceEntryLines" line ON line."Id" = part."EntryLineId"
                JOIN "FinanceEntries" entry ON entry."Id" = line."EntryId" JOIN "FinanceAccounts" account ON account."Id" = line."AccountId" WHERE part."MatchId" = wanted."Id";
            IF sides.lines < 2 OR sides.lines <> wanted."LineCount" OR sides.total <> 0 THEN
                RAISE EXCEPTION 'A match takes the same amount from both sides.' USING ERRCODE = 'FL001';
            END IF;
            IF sides.accounts <> 1 OR sides.names <> 1 OR NOT sides.fits THEN
                RAISE EXCEPTION 'A match joins posted items of one name on one account, on or after their dates.' USING ERRCODE = 'FL001';
            END IF;
            IF wanted."UndoesMatchId" IS NOT NULL AND EXISTS (
                (SELECT "EntryLineId", "Amount", "CurrencyAmount" FROM "FinanceMatchLines" WHERE "MatchId" = wanted."Id"
                 EXCEPT SELECT "EntryLineId", -"Amount", -"CurrencyAmount" FROM "FinanceMatchLines" WHERE "MatchId" = wanted."UndoesMatchId")
                UNION ALL
                (SELECT "EntryLineId", -"Amount", -"CurrencyAmount" FROM "FinanceMatchLines" WHERE "MatchId" = wanted."UndoesMatchId"
                 EXCEPT SELECT "EntryLineId", "Amount", "CurrencyAmount" FROM "FinanceMatchLines" WHERE "MatchId" = wanted."Id")) THEN
                RAISE EXCEPTION 'Undoing a match gives back exactly what it took.' USING ERRCODE = 'FL001';
            END IF;
            -- Two matches of one item wait for each other here, so together they cannot take more than it holds.
            FOR item IN SELECT line."Id", line."Debit" - line."Credit" AS signed FROM "FinanceEntryLines" line
                WHERE line."Id" IN (SELECT "EntryLineId" FROM "FinanceMatchLines" WHERE "MatchId" = wanted."Id") ORDER BY line."Id" FOR UPDATE LOOP
                IF EXISTS (
                    SELECT 1 FROM (SELECT sum(sum(part."Amount")) OVER (ORDER BY made."Date") AS taken FROM "FinanceMatchLines" part
                        JOIN "FinanceMatches" made ON made."Id" = part."MatchId" WHERE part."EntryLineId" = item."Id" GROUP BY made."Date") history
                    WHERE taken * sign(item.signed) < 0 OR taken * sign(item.signed) > abs(item.signed)) THEN
                    RAISE EXCEPTION 'More would be matched than the item holds.' USING ERRCODE = 'FL001';
                END IF;
            END LOOP;
            RETURN NULL;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_match_line_keep() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            -- Only a reset of this very practice company, in this transaction, may remove its rows.
            IF NOT EXISTS (SELECT 1 FROM "FinanceMatches" made JOIN "FinanceCompanies" company ON company."Id" = made."CompanyId"
                           WHERE made."Id" = OLD."MatchId" AND company."Kind" = 0 AND company."Id"::text = current_setting('oryx.finance_reset', true)) THEN
                RAISE EXCEPTION 'Finance ledger records are never deleted.' USING ERRCODE = 'FL001';
            END IF;
            RETURN OLD;
        END;
        $ledger$;

        CREATE TRIGGER finance_party_guard BEFORE UPDATE ON "FinanceParties" FOR EACH ROW EXECUTE FUNCTION finance_ledger_party_guard();
        CREATE TRIGGER finance_party_delete BEFORE DELETE ON "FinanceParties" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_party_keep BEFORE TRUNCATE ON "FinanceParties" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_line_party_guard BEFORE INSERT ON "FinanceEntryLines" FOR EACH ROW WHEN (NEW."PartyId" IS NOT NULL) EXECUTE FUNCTION finance_ledger_line_party_guard();
        CREATE TRIGGER finance_event_party_guard BEFORE UPDATE ON "FinanceEvents" FOR EACH ROW
            WHEN ((NEW."PartyKey", NEW."PartyName", NEW."DueDate", NEW."Settles") IS DISTINCT FROM (OLD."PartyKey", OLD."PartyName", OLD."DueDate", OLD."Settles"))
            EXECUTE FUNCTION finance_ledger_event_party_guard();
        CREATE TRIGGER finance_match_guard BEFORE INSERT OR UPDATE ON "FinanceMatches" FOR EACH ROW EXECUTE FUNCTION finance_ledger_match_guard();
        CREATE TRIGGER finance_match_line_guard BEFORE UPDATE ON "FinanceMatchLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_match_guard();
        CREATE CONSTRAINT TRIGGER finance_match_check AFTER INSERT ON "FinanceMatches" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_match_check();
        CREATE CONSTRAINT TRIGGER finance_match_line_check AFTER INSERT ON "FinanceMatchLines" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_match_check();
        CREATE TRIGGER finance_match_delete BEFORE DELETE ON "FinanceMatches" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_match_keep BEFORE TRUNCATE ON "FinanceMatches" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_match_line_delete BEFORE DELETE ON "FinanceMatchLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_match_line_keep();
        CREATE TRIGGER finance_match_line_keep BEFORE TRUNCATE ON "FinanceMatchLines" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """;

    /// <summary>Run before the new tables and columns are dropped.</summary>
    public const string Down = """
        DROP TRIGGER finance_line_party_guard ON "FinanceEntryLines";
        DROP TRIGGER finance_event_party_guard ON "FinanceEvents";
        DROP TRIGGER finance_party_guard ON "FinanceParties";
        DROP TRIGGER finance_match_guard ON "FinanceMatches";
        DROP TRIGGER finance_match_check ON "FinanceMatches";
        DROP TRIGGER finance_match_line_guard ON "FinanceMatchLines";
        DROP TRIGGER finance_match_line_check ON "FinanceMatchLines";
        DROP TRIGGER finance_match_line_delete ON "FinanceMatchLines";
        DROP FUNCTION finance_ledger_party_guard();
        DROP FUNCTION finance_ledger_line_party_guard();
        DROP FUNCTION finance_ledger_event_party_guard();
        DROP FUNCTION finance_ledger_match_guard();
        DROP FUNCTION finance_ledger_match_check();
        DROP FUNCTION finance_ledger_match_line_keep();
        """;
}
